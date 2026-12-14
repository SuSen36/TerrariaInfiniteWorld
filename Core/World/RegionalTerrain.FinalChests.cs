using System;

namespace TerrariaInfiniteWorld.Core.World;

public interface IFinalChestPrefixes
{
    byte[] ImproveWorldgenPrefixes(byte[] itemTag, Random random);
}
