namespace TerrariaInfiniteWorld.Core.Chunks;

public struct TileSnapshot
{
    public bool HasTile { get; set; }

    public ushort TileType { get; set; }

    public ushort WallType { get; set; }

    public short FrameX { get; set; }

    public short FrameY { get; set; }

    public byte TileColor { get; set; }

    public byte WallColor { get; set; }

    public byte LiquidAmount { get; set; }

    public LiquidKind LiquidKind { get; set; }

    public byte Slope { get; set; }

    public bool HalfBlock { get; set; }

    public bool WireRed { get; set; }

    public bool WireBlue { get; set; }

    public bool WireGreen { get; set; }

    public bool WireYellow { get; set; }

    public bool Actuator { get; set; }

    public bool Inactive { get; set; }

    public bool InvisibleBlock { get; set; }

    public bool InvisibleWall { get; set; }

    public bool FullbrightBlock { get; set; }

    public bool FullbrightWall { get; set; }

    public bool IsAir => !HasTile && WallType == 0 && LiquidAmount == 0 && !WireRed && !WireBlue && !WireGreen && !WireYellow;
}
