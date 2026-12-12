using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal IEnumerable<(long X, int Y)> InitialChestOrder
    {
        get
        {
            foreach (BatchField? field in _batch)
            {
                if (field == null) break;
                foreach ((int x, int y, _) in field.StructureChestOrder) yield return (x, y);
            }
        }
    }

    internal IReadOnlyList<(Rectangle Bounds, bool Protected)> InitialMicroStructures =>
        _batch[ChunkGenerator.RegionalMicroBiomesVersion - ChunkGenerator.RegionalMarbleVersion]!.MicroStructures;

    private sealed partial class BatchField
    {
        internal readonly List<(int X, int Y, byte[][] Items)> StructureChestOrder = new();
        internal readonly HashSet<Point> MicroUpdatedChests = new();
        internal readonly List<(Rectangle Bounds, bool Protected)> MicroStructures = new();
        private readonly List<Rectangle> _microProtected = new();

        private void GenerateMicroBiomes()
        {
            _lateInput = _region._batch[ChunkGenerator.RegionalPilesVersion - ChunkGenerator.RegionalMarbleVersion]!._lateInput;
            _lateSolid = _latePassSolid;
            _smoothFrameTables = CreateSmoothFrameMaterials(_settings);
            Array.Copy(_lateSolid, _smoothFrameTables.Solid, _smoothFrameTables.Solid.Length);
            _coastalFrameEnabled = true;
            _microTiles = (IMicroBiomeTileRules)_settings.StructureRules;
            FramingPiles = true;
            foreach (int stage in new[] { ChunkGenerator.RegionalShimmerVersion, ChunkGenerator.RegionalHivesVersion, ChunkGenerator.RegionalJungleChestsVersion, ChunkGenerator.RegionalBuriedChestsVersion })
                _microProtected.AddRange(_region._batch[stage - ChunkGenerator.RegionalMarbleVersion]!.Structures);
            JungleLootIndex = _region._batch[ChunkGenerator.RegionalJungleChestsPlacementVersion - ChunkGenerator.RegionalMarbleVersion]!.JungleLootIndex;
            MicroBiomeSettings config = _settings.MicroBiomes;
            Point Sample(int top, int right, int bottom, int left) => new(_random.Next(left, _settings.Width - right), _random.Next(top, _settings.Height - bottom));
            int Quota(MicroBiomeRange range)
            {
                (int min, int max) = range.Bounds(_settings);
                return _random.Next(min, max + 1);
            }
            int surface = (int)_region._worldSurface;
            int rock = (int)_region.Rock[^1];

            // 资格预检本身会抽机关数量，必须在死亡宝箱配额之前完成。
            List<Point> candidates = FindMicroChestCandidates();
            int chestQuota = Quota(config.DeadManChests);
            for (int attempt = 0; attempt < chestQuota && attempt < 2999 && candidates.Count > 0; attempt++)
            {
                int index = _random.Next(candidates.Count);
                PlaceDeadManChest(candidates[index]);
                candidates.RemoveAt(index);
            }

            bool undergroundPatches = !_settings.NotTheBees || _settings.Remix;
            if (undergroundPatches)
            {
                int quota = Quota(config.ThinIcePatchCount);
                for (int patch = 0; patch < quota; patch++)
                    for (int attempt = 0; attempt <= 1000; attempt++)
                        if (PlaceMicroThinIce(Sample(surface + 20, 50, 200, 50))) break;
            }

            int shrineAttempts = Quota(config.SwordShrineAttempts) * (_settings.Anniversary ? 2 : 1);
            double shrineChance = config.SwordShrinePlacementChance / (_settings.Anniversary ? 2.0 : 1.0);
            for (int shrine = 0; shrine < shrineAttempts; shrine++)
            {
                if (!(shrine == 0 && _settings.Anniversary) && _random.NextDouble() > shrineChance) continue;
                for (int attempt = 0; attempt <= _settings.Width; attempt++)
                {
                    int y = (int)_region.Surface[^1] + _random.Next(50, 100);
                    int x = _random.Next(2) == 0 ? _random.Next(50, (int)(_settings.Width * 0.3)) : _random.Next((int)(_settings.Width * 0.7), _settings.Width - 50);
                    if (PlaceMicroEnchantedSword(new Point(x, y))) break;
                }
            }

            if (undergroundPatches)
            {
                int campsites = Quota(config.CampsiteCount);
                for (int attempt = 1; attempt < 1000 && campsites > 0; attempt++)
                    if (PlaceMicroCampsite(Sample(surface, BeachDistance, 200, BeachDistance))) campsites--;

                int explosives = Quota(config.ExplosiveTrapCount);
                if ((_settings.Good || _settings.NoTraps) && !_settings.NotTheBees) explosives = (int)(explosives * 1.5);
                int top = _settings.Remix ? surface : rock;
                int bottom = _settings.Remix ? rock : 200;
                for (int attempt = 1; attempt < 3000 && explosives > 0; attempt++)
                    if (PlaceMicroMiningExplosives(Sample(top, BeachDistance, bottom, BeachDistance))) explosives--;
            }

            int trees = Quota(config.LivingTreeCount);
            for (int attempt = 0; attempt < 20000 && trees > 0; attempt++)
                if (PlaceMicroMahoganyTree(Sample(surface + 50, 50, 500, 50))) trees--;

            // 两批共用一个生成器，首批成功路径留下的通道高度会影响次批。
            MicroTracks tracks = new(this);
            for (int batch = 0; batch < 2; batch++)
            {
                int count = batch == 0 ? Quota(config.LongTrackCount) : Quota(config.StandardTrackCount);
                (int minLength, int maxLength) = (batch == 0 ? config.LongTrackLength : config.StandardTrackLength).Bounds(_settings);
                for (int path = 0; path < count; path++)
                    for (int attempt = 0; attempt <= _settings.Width; attempt++)
                        if (tracks.Place(Sample(surface, 10, 200, 10), minLength, maxLength)) break;
            }

            if (!_settings.NotTheBees)
            {
                for (int trap = 0; trap < _settings.Width * 0.02; trap++)
                    for (int attempt = 0; attempt < 10150; attempt++)
                    {
                        int x = _random.Next(200, _settings.Width - 200);
                        int y = _random.Next(_region._holeLavaLine - 100, _settings.Height - 210);
                        if (PlaceMicroLavaTrap(x, y)) break;
                    }
            }
        }
    }
}
