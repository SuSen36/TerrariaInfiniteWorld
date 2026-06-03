using System;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// Tracks whether world generation is running inside an isolated sandbox flow.
/// While active, InfiniteWorld must not strip vanilla/mod generation passes.
/// </summary>
internal static class InfiniteWorldWorldGenScope
{
	[ThreadStatic]
	private static int _sandboxDepth;

	public static bool IsSandboxWorldGenActive => _sandboxDepth > 0;

	public static IDisposable BeginSandboxWorldGen()
	{
		_sandboxDepth++;
		return new SandboxScope();
	}

	private readonly struct SandboxScope : IDisposable
	{
		public void Dispose()
		{
			if (_sandboxDepth > 0)
			{
				_sandboxDepth--;
			}
		}
	}
}
