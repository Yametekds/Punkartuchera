using System.Text.Json;
using System.Text.Json.Serialization;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;

namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Pasa campañas a otros jugadores en un archivo <c>.punkcampaign</c>: pasos, bichos, NPC y fotos.
/// Nunca lleva la banda; las partidas jugadas, solo si se elige exportar con el progreso.
/// </summary>
public sealed class CampaignExchangeService(ICampaignStore store, IBandRepository bands, IPhotoStore photos, IRulesCatalog rules)
{
    public const string FileExtension = ".punkcampaign";

    /// <summary>Tamaño máximo al importar: da para una campaña con muchas fotos de la mesa.</summary>
    public const long MaxFileBytes = 60 * 1024 * 1024;

    public async Task<ExportedCampaign> ExportAsync(Guid campaignId, bool withProgress, CancellationToken cancellationToken = default)
    {
        var source = await store.GetAsync(campaignId, cancellationToken)
            ?? throw new CampaignException("Esa campaña ya no existe.");

        // Copia a través del propio formato para no tocar la guardada.
        var campaign = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(source, CampaignJsonContext.Default.Campaign), CampaignJsonContext.Default.Campaign)!;
        // Lo que arrastran las minis de la banda de la campaña viaja marcado, para colgarlo de la banda de quien lo abra.
        foreach (var carry in campaign.Carry.Where(c => c.BandId == source.BandId))
        {
            carry.BandId = Campaign.CampaignBandMarker;
        }

        campaign.BandId = Guid.Empty;
        if (!withProgress)
        {
            campaign.Matches = [];
            campaign.Carry = [];
            campaign.BandName = string.Empty;
        }

        var file = new CampaignFile { Campaign = campaign, WithProgress = withProgress };
        foreach (var key in campaign.StoredPhotoKeys().ToList())
        {
            if (await photos.GetAsync(key, cancellationToken) is { } stored)
            {
                file.Photos.Add(new PackagedPhoto { Key = key, ContentType = stored.ContentType, Data = stored.Data });
            }
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(file, CampaignFileJsonContext.Default.CampaignFile);
        return new ExportedCampaign(FileNameFor(source.Name, withProgress), json);
    }

    /// <summary>Lee y comprueba el archivo sin guardar nada.</summary>
    /// <exception cref="CampaignException">Si no es una campaña de Punkartuchera.</exception>
    public async Task<CampaignFile> ReadAsync(Stream content, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxFileBytes)
            {
                throw new CampaignException("El archivo pesa demasiado para ser una campaña.");
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        CampaignFile? file;
        try
        {
            file = await JsonSerializer.DeserializeAsync(buffer, CampaignFileJsonContext.Default.CampaignFile, cancellationToken);
        }
        catch (JsonException)
        {
            file = null;
        }

        if (file is not { Format: CampaignFile.FormatName, Campaign: not null })
        {
            throw new CampaignException("Eso no es una campaña de Punkartuchera. Busca el archivo .punkcampaign que te pasaron.");
        }

        if (file.Version > CampaignFile.CurrentVersion)
        {
            throw new CampaignException("La campaña viene de una versión más nueva de la app. Actualiza y vuelve a probar.");
        }

        file.Photos = (file.Photos ?? []).OfType<PackagedPhoto>().ToList();
        CampaignSanitizer.Tidy(file.Campaign, rules);
        if (file.Campaign.Name.Length == 0)
        {
            file.Campaign.Name = "Campaña sin nombre";
        }

        return file;
    }

    /// <summary>
    /// Guarda la campaña del archivo para jugarla con una banda propia. Si ya se tenía (mismo identificador),
    /// se actualizan pasos, bichos y NPC; las partidas se sustituyen solo si el archivo trae progreso.
    /// </summary>
    public async Task<Campaign> ImportAsync(CampaignFile file, Guid bandId, CancellationToken cancellationToken = default)
    {
        var band = await bands.GetAsync(bandId, cancellationToken)
            ?? throw new CampaignException("Esa banda ya no existe.");
        if (band.IsReadOnly)
        {
            throw new CampaignException("La campaña la juega una banda tuya, no la de un rival.");
        }

        var incoming = file.Campaign;
        var previous = await store.GetAsync(incoming.Id, cancellationToken);

        var packaged = file.Photos
            .Where(p => !string.IsNullOrEmpty(p.Key) && RivalBandSanitizer.IsImage(p.Data, p.ContentType) && p.Data.Length <= RivalBandSanitizer.MaxPhotoBytes)
            .GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => g.First());
        var saved = new Dictionary<string, string>();

        async Task<PhotoRef?> RestoreAsync(PhotoRef? photo)
        {
            if (photo is not { Source: PhotoSource.Stored })
            {
                return photo;
            }

            if (!saved.TryGetValue(photo.Key, out var key))
            {
                if (!packaged.TryGetValue(photo.Key, out var data))
                {
                    return null;
                }

                key = await photos.SaveAsync(data.Data, data.ContentType, cancellationToken);
                saved[photo.Key] = key;
            }

            return PhotoRef.Stored(key);
        }

        incoming.Cover = await RestoreAsync(incoming.Cover);
        foreach (var step in incoming.Steps)
        {
            step.Photo = await RestoreAsync(step.Photo);
            await RestoreBlocksAsync(step.Blocks);
        }

        await RestoreBlocksAsync(incoming.Rules);

        async Task RestoreBlocksAsync(List<CampaignBlock> blocks)
        {
            foreach (var block in blocks.Where(b => b.Photo is not null))
            {
                block.Photo = await RestoreAsync(block.Photo);
            }

            blocks.RemoveAll(b => b.Photo is null && string.IsNullOrEmpty(b.Text));
        }

        foreach (var profile in incoming.Profiles)
        {
            profile.Photo = await RestoreAsync(profile.Photo);
            if (profile.Npc is not null)
            {
                profile.Npc.Photo = profile.Photo;
            }
        }

        foreach (var match in incoming.Matches)
        {
            var kept = new List<Matches.MatchPhoto>();
            foreach (var photo in match.Photos)
            {
                if (await RestoreAsync(PhotoRef.Stored(photo.Key)) is { } restored)
                {
                    photo.Key = restored.Key;
                    kept.Add(photo);
                }
            }

            match.Photos = kept;
            if (match.Campaign is { } link)
            {
                match.Campaign = link with { Id = incoming.Id, Name = incoming.Name };
            }
        }

        incoming.BandId = band.Id;
        incoming.BandName = band.Name;
        foreach (var carry in incoming.Carry.Where(c => c.BandId == Campaign.CampaignBandMarker))
        {
            carry.BandId = band.Id;
        }
        incoming.UpdatedAt = DateTimeOffset.UtcNow;
        if (previous is not null)
        {
            incoming.CreatedAt = previous.CreatedAt;
            if (!file.WithProgress)
            {
                incoming.Matches = previous.Matches;
                incoming.Carry = previous.Carry;
            }
        }

        await store.SaveAsync(incoming, cancellationToken);

        if (previous is not null)
        {
            var kept = incoming.StoredPhotoKeys().ToHashSet();
            foreach (var key in previous.StoredPhotoKeys().Where(k => !kept.Contains(k)))
            {
                await photos.DeleteAsync(key, cancellationToken);
            }
        }

        return incoming;
    }

    private static string FileNameFor(string name, bool withProgress)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var safe = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim(' ', '.', '-');
        return $"{(safe.Length == 0 ? "campaña" : safe)}{(withProgress ? " (con progreso)" : "")}{FileExtension}";
    }
}

/// <summary>Contenido de un archivo <c>.punkcampaign</c>.</summary>
public sealed class CampaignFile
{
    public const string FormatName = "punkartuchera-campaign";
    public const int CurrentVersion = 1;

    public string Format { get; set; } = FormatName;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Si trae las partidas jugadas.</summary>
    public bool WithProgress { get; set; }

    public Campaign Campaign { get; set; } = new();

    public List<PackagedPhoto> Photos { get; set; } = [];
}

public sealed record ExportedCampaign(string FileName, byte[] Content);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(CampaignFile))]
public sealed partial class CampaignFileJsonContext : JsonSerializerContext;
