using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 异步区块生成泵。
///
/// 模型：请求 → 优先级队列 → 后台线程生成（过 _generatorGate 串行）
///       → 完成队列 → 主线程按帧预算提交。
///
/// 线程边界（已对现有管线核实）：
///   1. 所有 Pass 只读写 ChunkData，不触碰 Main.tile，因此生成可以离开主线程；
///   2. Pass 读取的 Terraria 全局（Main.tileSolid / Main.tileStone / WorldGen.*WorldGen）
///      都是只读表；
///   3. StructureOriginRegistry、TerrainProfile 的 checkpoint 缓存、BiomeStream 的
///      segment 缓存都是普通 Dictionary，Prepare 与 Generate 必须在同一把 gate 上串行；
///   4. 写 Main.tile（ApplyChunk）、SectionTileFrame、VanillaPersistenceAdapter 一律留在主线程。
///
/// 调用方只需要：主线程每 tick 调一次 <see cref="Pump"/>，回调里做 ApplyChunk。
/// </summary>
public sealed class AsyncChunkGenerationPump : IDisposable
{
    private readonly struct PendingRequest
    {
        public readonly ChunkCoord Coord;
        public readonly ChunkGenPriority Priority;
        public readonly long Sequence;
        public readonly long QueuedTimestamp;

        public PendingRequest(ChunkCoord coord, ChunkGenPriority priority, long sequence, long queuedTimestamp)
        {
            Coord = coord;
            Priority = priority;
            Sequence = sequence;
            QueuedTimestamp = queuedTimestamp;
        }
    }

    private readonly IChunkGenerator _generator;
    private readonly IChunkGeneratorPreloader? _preloader;
    private readonly ChunkGeometry _geometry;
    private readonly ChunkPumpSettings _settings;

    /// <summary>生成器独占锁：Prepare 与 Generate 都必须持有它。</summary>
    private readonly SemaphoreSlim _generatorGate = new(1, 1);

    private readonly object _sync = new();
    private readonly List<PendingRequest> _pending = new();
    private readonly HashSet<ChunkCoord> _queued = new();
    private readonly HashSet<ChunkCoord> _prepared = new();
    private readonly List<ChunkData> _completed = new();

    private CancellationTokenSource _cts = new();
    private int _epoch;
    private int _inFlight;
    private long _sequence;
    private long _generatedTotal;
    private long _appliedTotal;
    private long _droppedStale;
    private long _droppedOverflow;
    private long _discardedByConsumer;
    private double _averageGenerationMs;
    private Exception? _lastError;
    private bool _disposed;

    public AsyncChunkGenerationPump(
        IChunkGenerator generator,
        ChunkGeometry geometry,
        ChunkPumpSettings? settings = null)
    {
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _settings = settings ?? ChunkPumpSettings.Default;
        if (_settings.MaxConcurrency < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "MaxConcurrency must be >= 1");
        }

        _preloader = generator as IChunkGeneratorPreloader;
    }

    /// <summary>后台最近一次生成抛出的异常（用于日志，不打断主流程）。</summary>
    public Exception? LastError
    {
        get { lock (_sync) { return _lastError; } }
    }

    /// <summary>是否还有待处理、在途或已完成未提交的工作。</summary>
    public bool HasWork
    {
        get { lock (_sync) { return _pending.Count > 0 || _completed.Count > 0 || _inFlight > 0; } }
    }

    /// <summary>请求生成一个 chunk。已排队或在途时重复请求只做优先级提升。</summary>
    /// <returns>true 表示新入队；false 表示已存在被合并，或因队列上限被拒绝。</returns>
    public bool Request(ChunkCoord coord, ChunkGenPriority priority, int streamKey = -1)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return false;
            }

            if (_queued.Contains(coord))
            {
                UpgradePriority(coord, priority);
                return false;
            }

            if (_pending.Count >= _settings.MaxQueued)
            {
                if (priority == ChunkGenPriority.Background || !TryEvictWorstPending())
                {
                    return false;
                }
            }

            if (priority == ChunkGenPriority.Background &&
                CountPending(ChunkGenPriority.Background) >= _settings.MaxQueuedBackground)
            {
                return false;
            }

            _queued.Add(coord);
            InsertSorted(new PendingRequest(coord, priority, ++_sequence, Stopwatch.GetTimestamp()));
            return true;
        }
    }

    /// <summary>批量请求。已存在的坐标只提升优先级。</summary>
    public int RequestMany(IReadOnlyCollection<ChunkCoord> coords, ChunkGenPriority priority, int streamKey = -1)
    {
        if (coords == null || coords.Count == 0)
        {
            return 0;
        }

        int added = 0;
        foreach (ChunkCoord coord in coords)
        {
            if (Request(coord, priority, streamKey))
            {
                added++;
            }
        }

        return added;
    }

    /// <summary>
    /// 主线程每帧调用：先按预算提交后台完成的 chunk，再补充在途任务。
    /// </summary>
    /// <param name="apply">
    /// 主线程应用回调（写 Main.tile / 恢复持久化对象）。返回 false 表示该结果已失效、直接丢弃。
    /// 回调内不要调用本泵的其他方法，以免与生成 gate 互锁。
    /// </param>
    /// <returns>本帧实际提交的 chunk 数。</returns>
    public int Pump(Func<ChunkData, bool>? apply = null)
    {
        int applied = 0;
        long frameStart = Stopwatch.GetTimestamp();

        while (true)
        {
            ChunkData? chunk;
            lock (_sync)
            {
                if (_completed.Count == 0)
                {
                    break;
                }

                chunk = _completed[0];
                _completed.RemoveAt(0);
            }

            // 第 1 个总是提交，保证每帧仍有推进；之后的同时受数量与时间片限制。
            if (applied > 0 &&
                (applied >= _settings.MaxCommitsPerFrame ||
                 ElapsedMs(frameStart) >= _settings.AdditionalCommitBudgetMs))
            {
                lock (_sync)
                {
                    _completed.Insert(0, chunk);
                }

                break;
            }

            bool consumed = apply == null || apply(chunk);
            if (consumed)
            {
                applied++;
                Interlocked.Increment(ref _appliedTotal);
            }
            else
            {
                Interlocked.Increment(ref _discardedByConsumer);
            }

            if (ElapsedMs(frameStart) >= _settings.FrameBudgetMs)
            {
                break;
            }
        }

        StartWorkers();
        return applied;
    }

    /// <summary>
    /// 立即同步生成（recenter 必须就绪、世界加载等场合）。
    /// 会等待在途任务让出生成器，因此不要在持有生成 gate 的上下文里嵌套调用。
    /// </summary>
    public ChunkData GenerateNow(ChunkCoord coord)
    {
        lock (_sync)
        {
            _queued.Remove(coord);
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Coord == coord)
                {
                    _pending.RemoveAt(i);
                }
            }
        }

        _generatorGate.Wait();
        try
        {
            PrepareIfNeeded(coord);
            ChunkData chunk = _generator.Generate(coord, _geometry);
            Interlocked.Increment(ref _generatedTotal);
            return chunk;
        }
        finally
        {
            _generatorGate.Release();
        }
    }

    /// <summary>
    /// 作废所有排队与在途工作（窗口 recenter、世界重建、种子变更时调用）。
    /// 在途任务完成后会因 epoch 不匹配被丢弃。
    /// </summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            _epoch++;
            _pending.Clear();
            _queued.Clear();
            _completed.Clear();
            _prepared.Clear();
        }
    }

    /// <summary>清空队列（语义同 Invalidate）。</summary>
    public void Clear() => Invalidate();

    /// <summary>
    /// 等待所有在途生成任务结束（窗口移动 / 世界重建前调用，之后主线程可直接操作生成器）。
    /// 返回 false 表示超时。
    /// </summary>
    public bool WaitForIdle(int timeoutMs = 5000)
    {
        long deadline = Stopwatch.GetTimestamp() + (long)(timeoutMs / 1000.0 * Stopwatch.Frequency);
        while (Stopwatch.GetTimestamp() < deadline)
        {
            lock (_sync)
            {
                if (_inFlight == 0)
                {
                    return true;
                }
            }

            Thread.Sleep(1);
        }

        lock (_sync)
        {
            return _inFlight == 0;
        }
    }

    public ChunkPumpStats GetStats()
    {
        lock (_sync)
        {
            return new ChunkPumpStats(
                _pending.Count,
                _inFlight,
                _completed.Count,
                _generatedTotal,
                _appliedTotal,
                _droppedStale,
                _droppedOverflow,
                _discardedByConsumer,
                _averageGenerationMs);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _pending.Clear();
            _queued.Clear();
            _completed.Clear();
        }

        try
        {
            _cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _cts.Dispose();
        _generatorGate.Dispose();
    }

    // ---------- 内部：任务调度 ----------

    private void StartWorkers()
    {
        int free;
        lock (_sync)
        {
            free = _settings.MaxConcurrency - _inFlight;
        }

        for (int i = 0; i < free; i++)
        {
            PendingRequest request;
            lock (_sync)
            {
                if (_pending.Count == 0)
                {
                    break;
                }

                request = _pending[0];
                _pending.RemoveAt(0);
                _inFlight++;
            }

            StartWorker(request);
        }
    }

    private void StartWorker(PendingRequest request)
    {
        int epoch = Volatile.Read(ref _epoch);
        CancellationToken token = _cts.Token;

        _ = Task.Run(async () =>
        {
            ChunkData? result = null;
            try
            {
                await _generatorGate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    if (epoch != Volatile.Read(ref _epoch))
                    {
                        return;
                    }

                    PrepareIfNeeded(request.Coord);

                    long started = Stopwatch.GetTimestamp();
                    result = _generator.Generate(request.Coord, _geometry);
                    RecordGenerationTime(started);
                    Interlocked.Increment(ref _generatedTotal);
                }
                finally
                {
                    _generatorGate.Release();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                lock (_sync)
                {
                    _lastError = ex;
                }
            }
            finally
            {
                lock (_sync)
                {
                    _inFlight--;
                    _queued.Remove(request.Coord);

                    if (result != null)
                    {
                        if (epoch == _epoch)
                        {
                            if (_completed.Count < _settings.MaxCompletedResults)
                            {
                                _completed.Add(result);
                            }
                            else
                            {
                                _droppedOverflow++;
                            }
                        }
                        else
                        {
                            _droppedStale++;
                        }
                    }
                }
            }
        }, token);
    }

    // ---------- 内部：预热与队列维护 ----------

    /// <summary>
    /// 预热。必须在持有 _generatorGate 的线程上调用：Prepare 会写 TerrainProfile /
    /// BiomeStream 的缓存字典，而生成线程同时是这些缓存的读方。
    /// </summary>
    private void PrepareIfNeeded(ChunkCoord coord)
    {
        if (_preloader == null)
        {
            return;
        }

        List<ChunkCoord> batch;
        lock (_sync)
        {
            if (_prepared.Contains(coord))
            {
                return;
            }

            if (_prepared.Count >= _settings.MaxPreparedMemory)
            {
                _prepared.Clear();
            }

            batch = new List<ChunkCoord>(_settings.MaxPrepareBatch);
            _prepared.Add(coord);
            batch.Add(coord);

            for (int i = 0; i < _pending.Count && batch.Count < _settings.MaxPrepareBatch; i++)
            {
                ChunkCoord queuedCoord = _pending[i].Coord;
                if (_prepared.Add(queuedCoord))
                {
                    batch.Add(queuedCoord);
                }
            }
        }

        _preloader.Prepare(batch, _geometry);
    }

    private void UpgradePriority(ChunkCoord coord, ChunkGenPriority priority)
    {
        for (int i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Coord != coord)
            {
                continue;
            }

            if (priority < _pending[i].Priority)
            {
                PendingRequest upgraded = new(
                    _pending[i].Coord,
                    priority,
                    _pending[i].Sequence,
                    _pending[i].QueuedTimestamp);
                _pending.RemoveAt(i);
                InsertSorted(upgraded);
            }

            return;
        }
    }

    private bool TryEvictWorstPending()
    {
        if (_pending.Count == 0)
        {
            return false;
        }

        int worst = -1;
        for (int i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Priority == ChunkGenPriority.Background)
            {
                worst = i;
                break;
            }
        }

        if (worst < 0)
        {
            // 没有 Background 可丢：丢队尾（最低优先级里最后入队的那个）。
            worst = _pending.Count - 1;
        }

        ChunkCoord evicted = _pending[worst].Coord;
        _pending.RemoveAt(worst);
        _queued.Remove(evicted);
        return true;
    }

    private void InsertSorted(PendingRequest request)
    {
        int index = _pending.Count;
        for (int i = 0; i < _pending.Count; i++)
        {
            if (request.Priority < _pending[i].Priority)
            {
                index = i;
                break;
            }
        }

        _pending.Insert(index, request);
    }

    private int CountPending(ChunkGenPriority priority)
    {
        int count = 0;
        for (int i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Priority == priority)
            {
                count++;
            }
        }

        return count;
    }

    private void RecordGenerationTime(long startedTimestamp)
    {
        double ms = ElapsedMs(startedTimestamp);
        lock (_sync)
        {
            _averageGenerationMs = _averageGenerationMs <= 0.0
                ? ms
                : _averageGenerationMs * 0.9 + ms * 0.1;
        }
    }

    private static double ElapsedMs(long startedTimestamp)
    {
        return (Stopwatch.GetTimestamp() - startedTimestamp) * 1000.0 / Stopwatch.Frequency;
    }
}
