using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Punkartuchera.Core.Campaigns;

/// <summary>Dónde se guardan las campañas. Hoy, en el propio navegador.</summary>
public interface ICampaignStore
{
    Task<IReadOnlyList<Campaign>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Campaign?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(Campaign campaign, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public sealed class InMemoryCampaignStore : ICampaignStore
{
    private readonly ConcurrentDictionary<Guid, string> _items = new();

    public Task<IReadOnlyList<Campaign>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Campaign> all = _items.Values.Select(Read).ToList();
        return Task.FromResult(all);
    }

    public Task<Campaign?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(id, out var json) ? Read(json) : null);

    public Task SaveAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        _items[campaign.Id] = JsonSerializer.Serialize(campaign, CampaignJsonContext.Default.Campaign);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _items.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    private static Campaign Read(string json) =>
        JsonSerializer.Deserialize(json, CampaignJsonContext.Default.Campaign)!;
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Campaign))]
public sealed partial class CampaignJsonContext : JsonSerializerContext;
