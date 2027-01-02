using System.Text.Json;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Serialization;
using Punkartuchera.Core.Storage;
using Punkartuchera.Core.Users;

namespace Punkartuchera.Core.Sharing;

/// <summary>
/// Exporta una banda propia en un archivo <c>.punkband</c> (con fotos) o en el texto de un QR (sin fotos).
/// Como rival se quitan las balas, las notas y las minis que pueden infiltrarse, y llega como banda de solo lectura.
/// Como amigo va entera (menos las notas) y quien la recibe la guarda como suya para copiarla.
/// La banda exportada lleva el nickname de quien la pasa (sección Usuario).
/// </summary>
public sealed class BandExchangeService(IBandRepository bands, IPhotoStore photos, IRulesCatalog rules, IUserProfileStore? profiles = null, UnitRules? unitRules = null)
{
    public const string FileExtension = ".punkband";
    public const string ContentType = "application/json";

    /// <summary>Tamaño máximo aceptado al importar.</summary>
    public const long MaxFileBytes = 20 * 1024 * 1024;

    public async Task<ExportedBand> ExportAsync(Guid bandId, BandShare share = BandShare.Rival, CancellationToken cancellationToken = default)
    {
        var source = await GetExportableAsync(bandId, cancellationToken);
        var band = BandSerializer.Clone(source);
        band.Notes = null;
        band.SourceId = null;
        band.PlayerName = await SenderNameAsync(cancellationToken);

        var package = new BandPackage { Band = band, Friend = share == BandShare.Friend };
        if (share == BandShare.Rival)
        {
            band.Ownership = BandOwnership.Rival;
            band.TotalCost = null;
            band.KeepOnlyTotalCost();
            RemoveInfiltrators(band, source);
        }

        foreach (var member in band.Members)
        {
            if (share == BandShare.Rival)
            {
                member.Ammo = 0;
            }

            if (member.Photo is not { Source: PhotoSource.Stored } photo)
            {
                continue;
            }

            if (package.Photos.Any(p => p.Key == photo.Key))
            {
                continue;
            }

            var stored = await photos.GetAsync(photo.Key, cancellationToken);
            if (stored is null)
            {
                member.Photo = null;
                continue;
            }

            package.Photos.Add(new PackagedPhoto { Key = photo.Key, ContentType = stored.ContentType, Data = stored.Data });
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(package, PunkJsonContext.Default.BandPackage);
        return new ExportedBand(FileNameFor(source.Name), json);
    }

    /// <summary>Texto del QR con la banda sin fotos ni balas, para una partida en línea (van todas las minis).</summary>
    /// <exception cref="BandExchangeException">Si la banda no cabe en un QR.</exception>
    public async Task<BandQrPayload> ExportQrAsync(Guid bandId, CancellationToken cancellationToken = default)
    {
        var source = await GetExportableAsync(bandId, cancellationToken);
        return BandQrCodec.Encode(source, rules.Stats.Select(s => s.Key).ToList(), await SenderNameAsync(cancellationToken));
    }

    /// <summary>
    /// Texto del QR para pasar la banda a mano: como rival, sin balas ni minis que pueden infiltrarse;
    /// como amigo, con balas y el coste de cada mini.
    /// </summary>
    /// <exception cref="BandExchangeException">Si la banda no cabe en un QR.</exception>
    public async Task<BandQrPayload> ExportQrAsync(Guid bandId, BandShare share, CancellationToken cancellationToken = default)
    {
        var source = await GetExportableAsync(bandId, cancellationToken);
        var statOrder = rules.Stats.Select(s => s.Key).ToList();
        var player = await SenderNameAsync(cancellationToken);
        if (share == BandShare.Friend)
        {
            return BandQrCodec.Encode(source, statOrder, player, friend: true);
        }

        var band = BandSerializer.Clone(source);
        band.TotalCost = source.Cost;
        band.Ownership = BandOwnership.Rival;
        RemoveInfiltrators(band, source);
        return BandQrCodec.Encode(band, statOrder, player);
    }

    /// <summary>
    /// Quita las minis que pueden empezar fuera de la mesa. El coste total ya está calculado
    /// y las sigue contando: el rival sabe cuántos puntos lleva, no dónde están.
    /// </summary>
    private void RemoveInfiltrators(Band band, Band source)
    {
        if (unitRules is null)
        {
            return;
        }

        var hidden = source.Members
            .Where(m => Infiltration.Has(unitRules.For(m, source.FactionId, source.SubfactionId)))
            .Select(m => m.Id)
            .ToHashSet();
        band.Members.RemoveAll(m => hidden.Contains(m.Id));
    }

    private async Task<string> SenderNameAsync(CancellationToken cancellationToken) =>
        profiles is null ? UserProfile.DefaultNickname : (await profiles.GetAsync(cancellationToken)).DisplayName;

    /// <summary>
    /// Guarda la banda del archivo: como rival (si ya había una copia de esa misma banda, la sustituye)
    /// o, si llega como amigo, como banda propia nueva.
    /// </summary>
    public async Task<Band> ImportAsync(Stream content, CancellationToken cancellationToken = default)
    {
        var package = await ReadAsync(content, cancellationToken);
        var packaged = package.Photos
            .OfType<PackagedPhoto>()
            .Where(p => !string.IsNullOrEmpty(p.Key) && RivalBandSanitizer.IsImage(p.Data, p.ContentType))
            .GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => g.First());
        return package.Friend
            ? await SaveFriendAsync(package.Band, packaged, cancellationToken)
            : await SaveRivalAsync(package.Band, packaged, cancellationToken);
    }

    /// <summary>
    /// Guarda como rival la banda leída de un QR. Si ya se tenía esa banda (por ejemplo, del archivo),
    /// la sustituye y conserva las fotos de los miembros que siguen llamándose igual.
    /// </summary>
    public Task<Band> ImportQrAsync(string qrText, CancellationToken cancellationToken = default) =>
        SaveRivalAsync(BandQrCodec.Decode(qrText), [], cancellationToken);

    /// <summary>
    /// Guarda la banda de un QR pasado a mano: como rival, o como banda propia nueva si llega como amigo.
    /// </summary>
    public Task<Band> ImportSharedQrAsync(string qrText, CancellationToken cancellationToken = default)
    {
        var band = BandQrCodec.Decode(qrText);
        return band.IsReadOnly
            ? SaveRivalAsync(band, [], cancellationToken)
            : SaveFriendAsync(band, [], cancellationToken);
    }

    /// <summary>
    /// Pone a un miembro de una banda rival la foto que llega en una partida en línea: la oficial
    /// (si es una de las que conoce la app) o una propia del rival. Devuelve false si no se puede.
    /// </summary>
    public async Task<bool> SetRivalPhotoAsync(Guid bandId, Guid memberId, string? officialUrl, byte[]? data, string? contentType, CancellationToken cancellationToken = default)
    {
        var band = await bands.GetAsync(bandId, cancellationToken);
        var member = band is { IsReadOnly: true } ? band.FindMember(memberId) : null;
        if (band is null || member is null)
        {
            return false;
        }

        PhotoRef photo;
        if (officialUrl is not null)
        {
            if (!rules.IsOfficialPhoto(officialUrl))
            {
                return false;
            }

            photo = PhotoRef.Official(officialUrl);
        }
        else if (RivalBandSanitizer.IsImage(data, contentType))
        {
            photo = PhotoRef.Stored(await photos.SaveAsync(data!, contentType!.ToLowerInvariant(), cancellationToken));
        }
        else
        {
            return false;
        }

        var old = member.Photo;
        member.Photo = photo;
        band.UpdatedAt = DateTimeOffset.UtcNow;
        await bands.SaveAsync(band, cancellationToken);

        if (old is { Source: PhotoSource.Stored } stored && !band.Members.Any(m => m.Photo == stored))
        {
            await photos.DeleteAsync(stored.Key, cancellationToken);
        }

        return true;
    }

    private async Task<Band> GetExportableAsync(Guid bandId, CancellationToken cancellationToken)
    {
        var source = await bands.GetAsync(bandId, cancellationToken)
            ?? throw new BandExchangeException("La banda no existe.");
        return source.IsReadOnly
            ? throw new BandExchangeException("Las bandas rivales no se pueden volver a pasar.")
            : source;
    }

    private async Task<Band> SaveRivalAsync(Band band, Dictionary<string, PackagedPhoto> packaged, CancellationToken cancellationToken)
    {
        var sourceId = band.Id;
        RivalBandSanitizer.Sanitize(band, rules);

        // Solo sustituye la copia que pasó el mismo jugador. El identificador de una banda va en su archivo
        // y en su QR, así que otro podría copiarlo para machacar en este móvil la banda de un tercero.
        var previous = (await bands.GetAllAsync(cancellationToken))
            .FirstOrDefault(b => b.IsReadOnly && b.SourceId == sourceId && SamePlayer(b.PlayerName, band.PlayerName));
        band.Id = previous?.Id ?? Guid.NewGuid();
        band.SourceId = sourceId;
        band.CreatedAt = previous?.CreatedAt ?? DateTimeOffset.UtcNow;
        band.UpdatedAt = DateTimeOffset.UtcNow;
        band.SchemaVersion = Band.CurrentSchemaVersion;

        var saved = new Dictionary<string, string>();
        var kept = new HashSet<string>();

        foreach (var member in band.Members)
        {
            if (member.Photo is null
                && previous?.Members.FirstOrDefault(m => m.Name == member.Name)?.Photo is { Source: PhotoSource.Stored } earlier)
            {
                member.Photo = earlier;
                kept.Add(earlier.Key);
                continue;
            }

            if (member.Photo is not { Source: PhotoSource.Stored } photo)
            {
                continue;
            }

            if (!saved.TryGetValue(photo.Key, out var key))
            {
                if (!packaged.TryGetValue(photo.Key, out var data))
                {
                    member.Photo = null;
                    continue;
                }

                key = await photos.SaveAsync(data.Data, data.ContentType, cancellationToken);
                saved[photo.Key] = key;
            }

            member.Photo = PhotoRef.Stored(key);
        }

        await bands.SaveAsync(band, cancellationToken);

        if (previous is not null)
        {
            foreach (var member in previous.Members)
            {
                if (member.Photo is { Source: PhotoSource.Stored } old && !kept.Contains(old.Key))
                {
                    await photos.DeleteAsync(old.Key, cancellationToken);
                }
            }
        }

        return band;
    }

    /// <summary>Guarda una copia editable: identificadores nuevos, sin notas ni enlace con la original.</summary>
    private async Task<Band> SaveFriendAsync(Band band, Dictionary<string, PackagedPhoto> packaged, CancellationToken cancellationToken)
    {
        RivalBandSanitizer.LimitContent(band, rules);
        band.Id = Guid.NewGuid();
        band.Ownership = BandOwnership.Own;
        band.SourceId = null;
        band.Notes = null;
        band.TotalCost = null;
        band.Name = band.Name.Length == 0 ? "Banda sin nombre" : band.Name;
        band.CreatedAt = DateTimeOffset.UtcNow;
        band.UpdatedAt = band.CreatedAt;
        band.SchemaVersion = Band.CurrentSchemaVersion;

        var saved = new Dictionary<string, string>();
        foreach (var member in band.Members)
        {
            member.Id = Guid.NewGuid();
            if (member.Photo is not { Source: PhotoSource.Stored } photo)
            {
                continue;
            }

            if (!saved.TryGetValue(photo.Key, out var key))
            {
                if (!packaged.TryGetValue(photo.Key, out var data))
                {
                    member.Photo = null;
                    continue;
                }

                key = await photos.SaveAsync(data.Data, data.ContentType, cancellationToken);
                saved[photo.Key] = key;
            }

            member.Photo = PhotoRef.Stored(key);
        }

        await bands.SaveAsync(band, cancellationToken);
        return band;
    }

    /// <summary>Las copias de antes del nickname no traen jugador: esas se pueden sustituir.</summary>
    private static bool SamePlayer(string? saved, string? incoming) =>
        string.IsNullOrEmpty(saved) || string.Equals(saved, incoming, StringComparison.Ordinal);

    private static async Task<BandPackage> ReadAsync(Stream content, CancellationToken cancellationToken)
    {
        // Se lee con tope: quien llame no tiene por qué haber limitado el tamaño del flujo.
        using var buffer = await ReadLimitedAsync(content, MaxFileBytes, cancellationToken);

        BandPackage? package;
        try
        {
            package = await JsonSerializer.DeserializeAsync(buffer, PunkJsonContext.Default.BandPackage, cancellationToken);
        }
        catch (JsonException)
        {
            throw new BandExchangeException("Eso no es una banda de Punkartuchera. Pide al rival que te la pase otra vez.");
        }

        if (package is null || package.Format != BandPackage.FormatName || package.Band is null)
        {
            throw new BandExchangeException("Eso no es una banda de Punkartuchera. Pide al rival que te la pase otra vez.");
        }

        if (package.Version > BandPackage.CurrentVersion)
        {
            throw new BandExchangeException("La banda viene de una versión más nueva de la app. Actualiza y vuelve a probar.");
        }

        package.Band.Members ??= [];
        package.Photos ??= [];
        return package;
    }

    private static async Task<MemoryStream> ReadLimitedAsync(Stream content, long maxBytes, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                await buffer.DisposeAsync();
                throw new BandExchangeException("El archivo pesa demasiado para ser una banda.");
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        return buffer;
    }

    private static string FileNameFor(string bandName)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var safe = new string(bandName.Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim(' ', '.', '-');
        return $"{(safe.Length == 0 ? "banda" : safe)}{FileExtension}";
    }
}

public sealed record ExportedBand(string FileName, byte[] Content);

public sealed class BandExchangeException(string message) : Exception(message);
