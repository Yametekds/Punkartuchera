using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Missions;
using Punkartuchera.Core.Storage;

namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Crea y borra campañas, mete en ellas las partidas que se empiezan desde una campaña
/// y, al terminar, guarda la partida en la campaña en vez de borrarla.
/// </summary>
public sealed class CampaignService(ICampaignStore store, IBandRepository bands, IPhotoStore photos, IMatchService matches)
{
    /// <summary>Minicampañas de misiones que se pueden seguir en orden.</summary>
    public static IReadOnlyList<string> Minicampaigns { get; } =
        MissionCatalog.All.Select(m => m.Campaign).OfType<string>().Distinct().ToList();

    /// <summary>Todas las campañas, de la que se tocó la última a la más antigua.</summary>
    public async Task<IReadOnlyList<Campaign>> GetAllAsync(CancellationToken cancellationToken = default) =>
        (await store.GetAllAsync(cancellationToken)).OrderByDescending(c => c.UpdatedAt).ToList();

    public Task<Campaign?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.GetAsync(id, cancellationToken);

    public async Task<Campaign> CreateAsync(string? name, Guid bandId, string? minicampaign = null, CancellationToken cancellationToken = default)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new CampaignException("Ponle nombre a la campaña, que esto no es una banda de anónimos.");
        }

        if (name.Length > Campaign.MaxNameLength)
        {
            throw new CampaignException($"El nombre puede tener como mucho {Campaign.MaxNameLength} letras.");
        }

        var band = await bands.GetAsync(bandId, cancellationToken)
            ?? throw new CampaignException("Esa banda ya no existe.");
        if (band.IsReadOnly)
        {
            throw new CampaignException("La campaña la juega una banda tuya, no la de un rival.");
        }

        if (minicampaign is not null && !Minicampaigns.Contains(minicampaign))
        {
            throw new CampaignException("Esa minicampaña no existe.");
        }

        var campaign = new Campaign { Name = name, BandId = band.Id, BandName = band.Name, Minicampaign = minicampaign };
        await store.SaveAsync(campaign, cancellationToken);
        return campaign;
    }

    /// <summary>Borra la campaña con sus partidas y las fotos de la mesa.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (await store.GetAsync(id, cancellationToken) is not { } campaign)
        {
            return;
        }

        foreach (var photo in campaign.Matches.SelectMany(m => m.Photos))
        {
            await photos.DeleteAsync(photo.Key, cancellationToken);
        }

        await store.DeleteAsync(id, cancellationToken);
    }

    /// <summary>
    /// Misión que toca en la siguiente partida: la del paso siguiente de la minicampaña,
    /// o ninguna si no sigue una o ya se jugaron todas.
    /// </summary>
    public static string? NextMissionId(Campaign campaign) =>
        campaign.Minicampaign is { } mini
            ? MissionCatalog.All.FirstOrDefault(m => m.Campaign == mini && m.CampaignStep == campaign.Matches.Count + 1)?.Id
            : null;

    /// <summary>Mete en la campaña la partida que acaba de empezar.</summary>
    public async Task JoinCurrentAsync(Guid campaignId, CancellationToken cancellationToken = default)
    {
        var campaign = await store.GetAsync(campaignId, cancellationToken)
            ?? throw new CampaignException("Esa campaña ya no existe.");
        await matches.SetCampaignAsync(new MatchCampaign(campaign.Id, campaign.Name, campaign.Matches.Count + 1), cancellationToken);
    }

    /// <summary>
    /// Termina la partida de pantalla y la guarda al final de su campaña, con marcador, misión, notas y fotos.
    /// Si la campaña ya no existe, la partida se queda suelta y no se termina.
    /// </summary>
    public async Task<Campaign> SaveCurrentAsync(CancellationToken cancellationToken = default)
    {
        if (matches.Current?.Campaign is not { } link)
        {
            throw new CampaignException("Esta partida no es de ninguna campaña.");
        }

        if (await store.GetAsync(link.Id, cancellationToken) is not { } campaign)
        {
            await matches.SetCampaignAsync(null, cancellationToken);
            throw new CampaignException("Esa campaña ya no existe. La partida se queda suelta.");
        }

        if (campaign.Matches.Count >= Campaign.MaxMatches)
        {
            throw new CampaignException($"Una campaña aguanta {Campaign.MaxMatches} partidas. Empieza otra.");
        }

        var match = await matches.EndKeepingAsync(cancellationToken)
            ?? throw new CampaignException("No hay ninguna partida en marcha.");

        // Lo que solo sirve para jugar en línea no se guarda.
        match.Ticket = null;
        match.OwnPayload = null;
        match.RivalPayload = null;
        match.OwnReady = null;
        match.RivalReady = null;
        match.Campaign = link with { Name = campaign.Name, Number = campaign.Matches.Count + 1 };

        campaign.Matches.Add(match);
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        await store.SaveAsync(campaign, cancellationToken);
        return campaign;
    }
}

public sealed class CampaignException(string message) : Exception(message);
