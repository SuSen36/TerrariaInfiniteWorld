namespace TerrariaInfiniteWorld.Core.Worldgen;

public interface IRedirectedWorldgenProvider
{
	bool TryGenerate(RedirectedWorldgenContext context);
}
