using System.Text.Json;
using Microsoft.Extensions.Logging;
using Punkartuchera.Core.Maps;
using Punkartuchera.UI.Services;

namespace Punkartuchera.UI.Storage;

/// <summary>Piezas y presets propios en el almacén <c>terrain</c> de IndexedDB, todo en una entrada.</summary>
public sealed class IndexedDbTerrainLibraryStore(KeyValueDb db, ILogger<IndexedDbTerrainLibraryStore> logger) : ITerrainLibraryStore
{
    private const string Key = "biblioteca";

    public async Task<TerrainLibrary> GetAsync(CancellationToken cancellationToken = default)
    {
        var json = await db.GetAsync(KeyValueDb.TerrainStore, Key, cancellationToken);
        if (json is null)
        {
            return new TerrainLibrary();
        }

        try
        {
            return JsonSerializer.Deserialize(json, TerrainJsonContext.Default.TerrainLibrary) ?? new TerrainLibrary();
        }
        catch (JsonException ex)
        {
            logger.UnreadableSaved(ex, "Chatarra guardada", json.Length);
            return new TerrainLibrary();
        }
    }

    public Task SaveAsync(TerrainLibrary library, CancellationToken cancellationToken = default) =>
        db.PutAsync(KeyValueDb.TerrainStore, Key, JsonSerializer.Serialize(library, TerrainJsonContext.Default.TerrainLibrary), cancellationToken);
}
