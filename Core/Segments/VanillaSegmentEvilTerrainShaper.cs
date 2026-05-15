using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Segments;

public static class VanillaSegmentEvilTerrainShaper
{
    private const int CorruptionChasmSpacing = 110;
    private const int CrimsonCellWidth = 72;
    private const int CrimsonCellHeight = 58;

    public static void Apply(ChunkData chunk, ChunkGeometry geometry, VanillaSegmentLayout layout, IVanillaSegmentProvider segmentProvider, IVanillaSegmentEvilProvider evilProvider)
    {
        VanillaSegmentEvil sourceEvil = evilProvider.GetSegmentEvil(0);
        long chunkStartX = geometry.GetChunkStartX(chunk.Coord);
        int chunkStartY = geometry.GetChunkStartY(chunk.Coord);

        for (int x = 0; x < chunk.Width; x++)
        {
            long globalX = chunkStartX + x;
            long segmentIndex = layout.MapGlobalX(globalX).SegmentIndex;
            VanillaSegmentEvil targetEvil = evilProvider.GetSegmentEvil(segmentIndex);
            if (sourceEvil == targetEvil)
            {
                continue;
            }

            int segmentSeed = segmentProvider.GetSegmentSeed(segmentIndex);
            if (targetEvil == VanillaSegmentEvil.Corruption)
            {
                ApplyCorruptionColumn(chunk, x, globalX, chunkStartY, segmentSeed);
            }
            else
            {
                ApplyCrimsonFillColumn(chunk, x, chunkStartY);
            }
        }

        for (int x = 0; x < chunk.Width; x++)
        {
            long globalX = chunkStartX + x;
            long segmentIndex = layout.MapGlobalX(globalX).SegmentIndex;
            VanillaSegmentEvil targetEvil = evilProvider.GetSegmentEvil(segmentIndex);
            if (sourceEvil == targetEvil || targetEvil != VanillaSegmentEvil.Crimson)
            {
                continue;
            }

            int segmentSeed = segmentProvider.GetSegmentSeed(segmentIndex);
            ApplyCrimsonCavesColumn(chunk, x, globalX, chunkStartY, segmentSeed);
        }
    }

    private static void ApplyCorruptionColumn(ChunkData chunk, int x, long globalX, int chunkStartY, int segmentSeed)
    {
        for (int y = 0; y < chunk.Height; y++)
        {
            int globalY = chunkStartY + y;
            if (!HasNearbyEvil(chunk, x, y, 14, VanillaSegmentEvil.Corruption))
            {
                continue;
            }

            double signedDistance = GetCorruptionChasmDistance(globalX, globalY, segmentSeed);
            double distance = Math.Abs(signedDistance);
            double carveRadius = 5.5 + UnitNoise(ChunkGeometry.FloorDiv(globalY, 18), segmentSeed, 31) * 2.5;
            double shellRadius = carveRadius + 4.0;
            if (distance <= carveRadius)
            {
                SetAir(chunk, x, y, WallID.EbonstoneUnsafe);
            }
            else if (distance <= shellRadius)
            {
                SetSolid(chunk, x, y, TileID.Ebonstone, WallID.EbonstoneUnsafe);
            }
            else
            {
                ConvertCrimsonMassToCorruption(chunk, x, y);
            }
        }
    }

    private static void ApplyCrimsonFillColumn(ChunkData chunk, int x, int chunkStartY)
    {
        for (int y = 0; y < chunk.Height; y++)
        {
            if (!HasNearbyEvil(chunk, x, y, 11, VanillaSegmentEvil.Crimson))
            {
                continue;
            }

            TileSnapshot tile = chunk[x, y];
            if (!tile.HasTile && tile.LiquidAmount == 0 && chunkStartY + y > 25)
            {
                SetSolid(chunk, x, y, TileID.Crimstone, WallID.CrimstoneUnsafe);
            }
            else
            {
                ConvertCorruptionMassToCrimson(chunk, x, y);
            }
        }
    }

    private static void ApplyCrimsonCavesColumn(ChunkData chunk, int x, long globalX, int chunkStartY, int segmentSeed)
    {
        for (int y = 0; y < chunk.Height; y++)
        {
            int globalY = chunkStartY + y;
            if (!HasNearbyEvil(chunk, x, y, 18, VanillaSegmentEvil.Crimson))
            {
                continue;
            }

            double caveDistance = GetCrimsonCaveDistance(globalX, globalY, segmentSeed);
            if (caveDistance < 0.58)
            {
                SetAir(chunk, x, y, WallID.CrimstoneUnsafe);
            }
            else if (caveDistance < 0.82)
            {
                SetSolid(chunk, x, y, TileID.Crimstone, WallID.CrimstoneUnsafe);
            }
        }
    }

    private static double GetCorruptionChasmDistance(long globalX, int globalY, int segmentSeed)
    {
        long cell = ChunkGeometry.FloorDiv(globalX, CorruptionChasmSpacing);
        double best = double.MaxValue;
        for (long probe = cell - 1; probe <= cell + 1; probe++)
        {
            long baseX = probe * CorruptionChasmSpacing + CorruptionChasmSpacing / 2;
            double jitter = SignedNoise(probe, segmentSeed, 17) * 28.0;
            double sway = SignedNoise(probe, ChunkGeometry.FloorDiv(globalY, 22), segmentSeed, 23) * 7.0;
            best = Math.Min(best, Math.Abs(globalX - (baseX + jitter + sway)));
        }

        return best;
    }

    private static double GetCrimsonCaveDistance(long globalX, int globalY, int segmentSeed)
    {
        long cellX = ChunkGeometry.FloorDiv(globalX, CrimsonCellWidth);
        int cellY = ChunkGeometry.FloorDiv(globalY, CrimsonCellHeight);
        double best = double.MaxValue;
        for (long probeX = cellX - 1; probeX <= cellX + 1; probeX++)
        {
            for (int probeY = cellY - 1; probeY <= cellY + 1; probeY++)
            {
                double centerX = probeX * CrimsonCellWidth + CrimsonCellWidth * (0.45 + UnitNoise(probeX, probeY, segmentSeed, 41) * 0.22);
                double centerY = probeY * CrimsonCellHeight + CrimsonCellHeight * (0.40 + UnitNoise(probeX, probeY, segmentSeed, 43) * 0.28);
                double radiusX = 18.0 + UnitNoise(probeX, probeY, segmentSeed, 47) * 16.0;
                double radiusY = 12.0 + UnitNoise(probeX, probeY, segmentSeed, 53) * 14.0;
                double dx = (globalX - centerX) / radiusX;
                double dy = (globalY - centerY) / radiusY;
                best = Math.Min(best, Math.Sqrt(dx * dx + dy * dy));
            }
        }

        double tunnelCenter = cellY * CrimsonCellHeight + CrimsonCellHeight * 0.5 + SignedNoise(cellY, segmentSeed, 59) * 20.0;
        tunnelCenter += SignedNoise(ChunkGeometry.FloorDiv(globalX, 28), cellY, segmentSeed, 61) * 8.0;
        double tunnelRadius = 5.0 + UnitNoise(cellY, segmentSeed, 67) * 5.0;
        best = Math.Min(best, Math.Abs(globalY - tunnelCenter) / tunnelRadius);
        return best;
    }

    private static bool HasNearbyEvil(ChunkData chunk, int x, int y, int radius, VanillaSegmentEvil evil)
    {
        int left = Math.Max(0, x - radius);
        int right = Math.Min(chunk.Width - 1, x + radius);
        int top = Math.Max(0, y - radius);
        int bottom = Math.Min(chunk.Height - 1, y + radius);
        for (int scanX = left; scanX <= right; scanX++)
        {
            for (int scanY = top; scanY <= bottom; scanY++)
            {
                TileSnapshot tile = chunk[scanX, scanY];
                if (IsEvilTile(tile, evil) || IsEvilWall(tile.WallType, evil))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void ConvertCorruptionMassToCrimson(ChunkData chunk, int x, int y)
    {
        TileSnapshot tile = chunk[x, y];
        if (tile.HasTile && tile.TileType == TileID.Ebonstone)
        {
            tile.TileType = TileID.Crimstone;
        }

        if (tile.WallType == WallID.EbonstoneUnsafe)
        {
            tile.WallType = WallID.CrimstoneUnsafe;
        }

        chunk.SetTileWithoutDirty(x, y, tile);
    }

    private static void ConvertCrimsonMassToCorruption(ChunkData chunk, int x, int y)
    {
        TileSnapshot tile = chunk[x, y];
        if (tile.HasTile && tile.TileType == TileID.Crimstone)
        {
            tile.TileType = TileID.Ebonstone;
        }

        if (tile.WallType == WallID.CrimstoneUnsafe)
        {
            tile.WallType = WallID.EbonstoneUnsafe;
        }

        chunk.SetTileWithoutDirty(x, y, tile);
    }

    private static void SetAir(ChunkData chunk, int x, int y, ushort wallType)
    {
        TileSnapshot tile = chunk[x, y];
        tile.HasTile = false;
        tile.TileType = 0;
        tile.FrameX = 0;
        tile.FrameY = 0;
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.WallType = wallType;
        chunk.SetTileWithoutDirty(x, y, tile);
    }

    private static void SetSolid(ChunkData chunk, int x, int y, ushort tileType, ushort wallType)
    {
        TileSnapshot tile = chunk[x, y];
        tile.HasTile = true;
        tile.TileType = tileType;
        tile.FrameX = -1;
        tile.FrameY = -1;
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.WallType = wallType;
        chunk.SetTileWithoutDirty(x, y, tile);
    }

    private static bool IsEvilTile(TileSnapshot tile, VanillaSegmentEvil evil)
    {
        if (!tile.HasTile)
        {
            return false;
        }

        return evil == VanillaSegmentEvil.Corruption
            ? IsCorruptionTile(tile.TileType)
            : IsCrimsonTile(tile.TileType);
    }

    private static bool IsCorruptionTile(ushort type)
    {
        return type is TileID.Ebonstone or TileID.CorruptGrass or TileID.CorruptPlants or TileID.CorruptThorns or TileID.Ebonsand or TileID.EbonstoneBrick or TileID.Ebonwood or TileID.CorruptIce or TileID.CorruptHardenedSand or TileID.CorruptSandstone or TileID.LesionBlock or TileID.CorruptVines or TileID.CorruptJungleGrass;
    }

    private static bool IsCrimsonTile(ushort type)
    {
        return type is TileID.Crimstone or TileID.CrimsonGrass or TileID.CrimsonPlants or TileID.CrimsonThorns or TileID.Crimsand or TileID.CrimstoneBrick or TileID.Shadewood or TileID.FleshIce or TileID.CrimsonHardenedSand or TileID.CrimsonSandstone or TileID.FleshBlock or TileID.CrimsonVines or TileID.CrimsonJungleGrass;
    }

    private static bool IsEvilWall(ushort type, VanillaSegmentEvil evil)
    {
        return evil == VanillaSegmentEvil.Corruption
            ? type is WallID.EbonstoneUnsafe or WallID.CorruptGrassUnsafe or WallID.CorruptionUnsafe1 or WallID.CorruptionUnsafe2 or WallID.CorruptionUnsafe3 or WallID.CorruptionUnsafe4 or WallID.CorruptHardenedSand or WallID.CorruptSandstone
            : type is WallID.CrimstoneUnsafe or WallID.CrimsonGrassUnsafe or WallID.CrimsonUnsafe1 or WallID.CrimsonUnsafe2 or WallID.CrimsonUnsafe3 or WallID.CrimsonUnsafe4 or WallID.CrimsonHardenedSand or WallID.CrimsonSandstone;
    }

    private static double UnitNoise(long x, int seed, int salt)
    {
        return (Hash(x, seed, salt) & 0xffff) / 65535.0;
    }

    private static double UnitNoise(long x, int y, int seed, int salt)
    {
        return (Hash(x, y, seed, salt) & 0xffff) / 65535.0;
    }

    private static double SignedNoise(long x, int seed, int salt)
    {
        return UnitNoise(x, seed, salt) * 2.0 - 1.0;
    }

    private static double SignedNoise(long x, int y, int seed, int salt)
    {
        return UnitNoise(x, y, seed, salt) * 2.0 - 1.0;
    }

    private static int Hash(long x, int seed, int salt)
    {
        unchecked
        {
            long value = seed;
            value ^= x * -7046029254386353131L;
            value ^= (long)salt * -4658895280553007687L;
            value = (value ^ (value >> 30)) * -4658895280553007687L;
            value = (value ^ (value >> 27)) * -7723592293110705685L;
            value ^= value >> 31;
            return (int)value;
        }
    }

    private static int Hash(long x, int y, int seed, int salt)
    {
        unchecked
        {
            long value = seed;
            value ^= x * -7046029254386353131L;
            value ^= (long)y * -4658895280553007687L;
            value ^= (long)salt * -7723592293110705685L;
            value = (value ^ (value >> 30)) * -4658895280553007687L;
            value = (value ^ (value >> 27)) * -7723592293110705685L;
            value ^= value >> 31;
            return (int)value;
        }
    }
}
