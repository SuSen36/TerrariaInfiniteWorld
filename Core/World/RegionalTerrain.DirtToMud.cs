using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField : RegionalTileField
    {
        private void GenerateDirtToMud()
        {
            double count = (double)_settings.Width * _settings.Height * 0.001;
            int top = _settings.Remix ? _region._worldSurface : _region._rockLow;
            int bottom = _settings.Remix ? _region._rockLow : _settings.Height;
            for (int attempt = 0; attempt < count; attempt++)
            {
                int x = _random.Next(_settings.Width);
                int y = _random.Next(top, bottom);
                RunDirtToMud((x, y), (_random.Next(2, 6), _random.Next(2, 40)));
            }
        }

        private void RunDirtToMud((int X, int Y) start, (int Strength, int Steps) path)
        {
            double strength = path.Strength;
            int steps = path.Steps;
            if (_settings.Drunk)
            {
                strength *= 1.0 + _random.Next(-80, 81) * 0.01;
                steps = (int)(steps * (1.0 + _random.Next(-80, 81) * 0.01));
            }
            else if (_settings.Remix) strength *= 1.0 + _random.Next(-50, 51) * 0.01;
            else if (_settings.Good)
            {
                strength *= 1.0 + _random.Next(-80, 81) * 0.015;
                steps += _random.Next(3);
            }

            double cx = start.X, cy = start.Y;
            double vx = _random.Next(-10, 11) * 0.1, vy = _random.Next(-10, 11) * 0.1;
            // 母本为所有材质抽取岩浆标志，本次写泥不使用结果。
            if (_settings.Good) _random.Next(4);
            int remaining = steps;
            while (strength > 0.0 && remaining > 0)
            {
                if (_settings.Drunk && _random.Next(30) == 0)
                {
                    cx += _random.Next(-100, 101) * 0.05;
                    cy += _random.Next(-100, 101) * 0.05;
                }
                if (cy < 0.0) remaining = 0;
                double size = strength * ((double)remaining / steps);
                remaining--;
                StampDirtToMud((cx, cy), (strength * 0.5, size * 0.5));
                cx += vx;
                cy += vy;
                // 本步最大强度小于 50，母本仍先取醉酒世界的随机分支。
                if (_settings.Drunk) _random.Next(3);
                vx += _random.Next(-10, 11) * 0.05;
                if (_settings.Drunk) vx += _random.Next(-10, 11) * 0.25;
                vx = Math.Clamp(vx, -1.0, 1.0);
                vy = Math.Clamp(vy + _random.Next(-10, 11) * 0.05, -0.5, 0.5);
                if (cy < _region._rockLayer + 100.0) vy = 1.0;
                if (cy > _settings.Height - 300) vy = -1.0;
            }
        }

        private void StampDirtToMud((double X, double Y) center, (double Strength, double Bounds) radius)
        {
            int left = Math.Max(1, (int)(center.X - radius.Bounds));
            int right = Math.Min(_settings.Width - 1, (int)(center.X + radius.Bounds));
            int top = Math.Max(1, (int)(center.Y - radius.Bounds));
            int bottom = Math.Min(_settings.Height - 1, (int)(center.Y + radius.Bounds));
            for (int x = left; x < right; x++)
            {
                for (int y = top; y < bottom; y++)
                {
                    ref TileSnapshot tile = ref Cell(x, y);
                    // 活动沙块跳过距离抽样，空气格保留的沙类型仍参与抽样。
                    if (tile.HasTile && tile.TileType == TileID.Sand) continue;
                    double limit = radius.Strength * (1.0 + _random.Next(-10, 11) * 0.015);
                    if (Math.Abs(x - center.X) + Math.Abs(y - center.Y) >= limit) continue;
                    WriteSediment((x, y), TileID.Mud);
                }
            }
        }

        private void WriteSediment((int X, int Y) position, ushort material)
        {
            (int x, int y) = position;
            ref TileSnapshot tile = ref Cell(x, y);
            ushort original = tile.TileType;
            // 两种材质都是非矿物。这里合并母本 TileRunner 的固定保护项和 1.4.4.9 的清除保护表。
            bool blocked = original is TileID.GoldBrick or TileID.SnowBlock or TileID.Cloud or TileID.MushroomBlock
                or TileID.RainCloud or TileID.SnowCloud or TileID.Sandstone or TileID.HardenedSand
                or TileID.CorruptSandstone or TileID.CrimsonSandstone or TileID.CorruptHardenedSand or TileID.CrimsonHardenedSand
                or TileID.DesertFossil or TileID.Marble or TileID.Granite or TileID.LihzahrdBrick or TileID.LihzahrdAltar;
            if (original == TileID.Sand)
                blocked = material == TileID.Mud ? _region.DesertState.Underground.Contains(x, y) : y < _region._worldSurface;
            else if (original == TileID.Stone && material == TileID.Mud)
                blocked = y < _region._worldSurface + _random.Next(-50, 50);

            bool replace = !blocked && original != material;
            bool drain = material == TileID.Mud && y > _region._holeWaterLine && tile.LiquidAmount > 0;
            if (replace || drain)
            {
                ref TileSnapshot edited = ref Cell(x, y, true);
                if (replace) edited.TileType = material;
                if (drain)
                {
                    edited.LiquidAmount = 0;
                    if (edited.LiquidKind is LiquidKind.Lava or LiquidKind.Water) edited.LiquidKind = LiquidKind.None;
                }
            }
        }
    }
}
