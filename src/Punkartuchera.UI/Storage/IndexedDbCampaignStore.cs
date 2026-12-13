using System.Text.Json;
using Microsoft.Extensions.Logging;
using Punkartuchera.Core.Campaigns;

namespace Punkartuchera.UI.Storage;

/// <summary>Campañas en el almacén <c>campaigns</c> de IndexedDB, una por entrada (la clave es su Id).</summary>
public sealed class IndexedDbCampaignStore(KeyValueDb db, ILogger<IndexedDbCampaignStore> logger) : ICampaignStore
{
    public async Task<IReadOnlyList<Campaign>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var values = await db.GetAllAsync(KeyValueDb.CampaignsStore, cancellationToken);
        return values.Select(Read).OfType<Campaign>().ToList();
    }

    public async Task<Campaign?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Read(await db.GetAsync(KeyValueDb.CampaignsStore, Key(id), cancellationToken));

    public Task SaveAsync(Campaign campaign, CancellationToken cancellationToken = default) =>
        db.PutAsync(KeyValueDb.CampaignsStore, Key(campaign.Id), JsonSerializer.Serialize(campaign, CampaignJsonContext.Default.Campaign), cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.RemoveAsync(KeyValueDb.CampaignsStore, Key(id), cancellationToken);

    private static string Key(Guid id) => id.ToString("N");

    /// <summary>Lee una campaña; si su formato ya no vale, se deja fuera con aviso en el registro.</summary>
    private Campaign? Read(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, CampaignJsonContext.Default.Campaign);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Campaña guardada que no se puede leer ({Length} caracteres): se deja fuera.", json.Length);
            return null;
        }
    }
}
