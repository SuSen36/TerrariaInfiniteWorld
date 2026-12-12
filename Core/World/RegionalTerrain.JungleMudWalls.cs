namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateJungleMudWalls()
        {
            LatePassIndex latePass = _region._latePassIndex!;
            int min = 0, max = 0, end = _region._worldSurface + 20;
            bool foundLeft = false;
            long origin = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            foreach ((long globalX, ulong[]?[] groups) in latePass.Columns)
            {
                int x = ChunkGeometry.FloorMod(globalX, _settings.Width);
                if (x < 5 || x > _settings.Width - 5) continue;
                foreach (int y in LatePassIndex.Rows(groups[1]))
                {
                    if (y >= end) break;
                    if (Cell(x, y) is not { HasTile: true, TileType: 60 }) continue;
                    if (!foundLeft && x < _settings.Width - 5) { min = x; foundLeft = true; }
                    if (x > 5) max = x;
                    break;
                }
            }
            _region.InitialLateJungleBounds = (checked(origin + min), checked(origin + max));
            for (int x = min; x <= max; x++)
            {
                if (x >= min + 3 && x <= max - 3)
                {
                    if (latePass.Columns.TryGetValue(checked(origin + x), out ulong[]?[]? groups))
                        foreach (int y in LatePassIndex.Rows(groups[7])) Cell(x, y, true).WallType = 15;
                    continue;
                }
                // 边缘即使没有可写的墙也逐行消耗两次条件随机。
                for (int y = 0; y < end; y++)
                {
                    if ((x < min + 2 || x > max - 2) && _random.Next(2) == 0) continue;
                    if (_random.Next(3) != 0 && Cell(x, y).WallType is 2 or 59) Cell(x, y, true).WallType = 15;
                }
            }
        }
    }
}
