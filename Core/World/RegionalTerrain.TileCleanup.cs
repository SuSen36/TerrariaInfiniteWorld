namespace TerrariaInfiniteWorld.Core.World;

internal interface ICleanupChestReader
{
    int ReadVanillaItem(byte[] payload);
}
