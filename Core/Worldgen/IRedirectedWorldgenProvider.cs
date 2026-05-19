namespace TerrariaInfiniteWorld.Core.Worldgen;

/// <summary>
/// Generates a global strip by redirecting worldgen writes into the active window.
/// </summary>
public interface IRedirectedWorldgenProvider
{
	bool TryGenerate(RedirectedWorldgenContext context);
}
