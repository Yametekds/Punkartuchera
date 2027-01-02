using System.Text.Json;

namespace Punkartuchera.Core.Maps;

/// <summary>Dónde se guardan las piezas y presets del jugador. Hoy, en el propio navegador.</summary>
public interface ITerrainLibraryStore
{
    /// <summary>Lo guardado, o una biblioteca vacía si no hay nada.</summary>
    Task<TerrainLibrary> GetAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(TerrainLibrary library, CancellationToken cancellationToken = default);
}

public sealed class InMemoryTerrainLibraryStore : ITerrainLibraryStore
{
    private string? _json;

    public Task<TerrainLibrary> GetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_json is null ? new TerrainLibrary() : JsonSerializer.Deserialize(_json, TerrainJsonContext.Default.TerrainLibrary)!);

    public Task SaveAsync(TerrainLibrary library, CancellationToken cancellationToken = default)
    {
        _json = JsonSerializer.Serialize(library, TerrainJsonContext.Default.TerrainLibrary);
        return Task.CompletedTask;
    }
}
