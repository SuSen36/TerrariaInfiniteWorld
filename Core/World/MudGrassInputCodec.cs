using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.CompilerServices;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed class MudGrassInputCodec
{
    private MudGrassInputCodec() { }
    internal const byte Brotli = 0, PaletteRuns = 1;
    private const int TableSize = 8192, RunFlag = 1 << 15, PaletteMask = RunFlag - 1;
    private static readonly int RecordBytes = Unsafe.SizeOf<TileSnapshot>();
    internal static int Encode(ReadOnlySpan<byte> source, Span<byte> target)
    {
        if (source.Length % RecordBytes != 0 || source.Length / RecordBytes > short.MaxValue || RecordBytes < sizeof(ulong) * 4)
            throw new ArgumentOutOfRangeException(nameof(source));
        target = target.Slice(0, Math.Min(target.Length, source.Length / 8));
        // 每种新快照至少占 RecordBytes 字节，1/8预算保证哈希表填充率低于一半。
        Span<ushort> table = stackalloc ushort[TableSize];
        table.Fill(ushort.MaxValue);
        Span<ushort> positions = stackalloc ushort[target.Length / RecordBytes];
        int count = source.Length / RecordBytes, position = 0, written = 0, unique = 0;
        while (position < count && written >= 0)
        {
            ReadOnlySpan<byte> value = source.Slice(position * RecordBytes, RecordBytes);
            ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(value) * 11400714785074694791UL;
            hash ^= BinaryPrimitives.ReadUInt64LittleEndian(value.Slice(RecordBytes / 4)) * 14029467366897019727UL;
            hash ^= BinaryPrimitives.ReadUInt64LittleEndian(value.Slice(RecordBytes / 2)) * 1609587929392839161UL;
            hash ^= BinaryPrimitives.ReadUInt64LittleEndian(value.Slice(RecordBytes - sizeof(ulong))) * 9650029242287828579UL;
            int slot = (int)(hash ^ (hash >> 32)) & (TableSize - 1);
            while (table[slot] != ushort.MaxValue && !value.SequenceEqual(source.Slice(positions[table[slot]] * RecordBytes, RecordBytes))) slot = (slot + 1) & (TableSize - 1);
            int index = table[slot] == ushort.MaxValue ? unique : table[slot];
            int end = position + 1;
            while (end < count && value.SequenceEqual(source.Slice(end * RecordBytes, RecordBytes))) end++;
            int length = end - position;
            int required = 2 + (length > 1 ? 2 : 0) + (index == unique ? RecordBytes : 0);
            if (required > target.Length - written || (index == unique && unique == positions.Length)) written = -1;
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(written), (ushort)(index | (length > 1 ? RunFlag : 0)));
                written += 2;
                if (length > 1)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(written), (ushort)length);
                    written += 2;
                }
                if (index == unique)
                {
                    value.CopyTo(target.Slice(written));
                    written += RecordBytes;
                    table[slot] = (ushort)unique;
                    positions[unique++] = (ushort)position;
                }
                position = end;
            }
        }
        return written;
    }
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> target)
    {
        if (target.Length % RecordBytes != 0 || source.Length > target.Length / 8)
            throw new InvalidDataException("Invalid regional mud grass input size.");
        Span<int> positions = stackalloc int[source.Length / RecordBytes];
        int read = 0, written = 0, unique = 0;
        while (read < source.Length)
        {
            if (source.Length - read < 2) throw new InvalidDataException("Truncated regional mud grass token.");
            ushort token = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(read));
            read += 2;
            int index = token & PaletteMask, count = 1;
            if ((token & RunFlag) != 0)
            {
                if (source.Length - read < 2) throw new InvalidDataException("Truncated regional mud grass run.");
                count = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(read));
                read += 2;
            }
            int bytes = count * RecordBytes;
            if (count == 0 || bytes > target.Length - written || index > unique) throw new InvalidDataException("Invalid regional mud grass run.");
            if (index == unique)
            {
                if (unique == positions.Length || source.Length - read < RecordBytes) throw new InvalidDataException("Truncated regional mud grass value.");
                source.Slice(read, RecordBytes).CopyTo(target.Slice(written));
                read += RecordBytes;
                positions[unique++] = written;
            }
            else target.Slice(positions[index], RecordBytes).CopyTo(target.Slice(written));
            int filled = RecordBytes;
            while (filled < bytes)
            {
                int copy = Math.Min(filled, bytes - filled);
                target.Slice(written, copy).CopyTo(target.Slice(written + filled));
                filled += copy;
            }
            written += bytes;
        }
        if (written != target.Length) throw new InvalidDataException("Invalid regional mud grass length.");
    }
}
