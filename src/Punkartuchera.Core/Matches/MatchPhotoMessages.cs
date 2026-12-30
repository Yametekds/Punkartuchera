using Punkartuchera.Core.Models;
using Punkartuchera.Core.Storage;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Matches;

/// <summary>Prepara el mensaje con la foto de un miembro propio para mandarla al rival.</summary>
/// <param name="shrinker">Reduce las fotos propias; sin él se mandan tal cual si caben.</param>
internal sealed class MatchPhotoMessages(IPhotoStore photos, IPhotoShrinker? shrinker)
{
    /// <summary>Lado de la foto que se manda al rival y lado de reserva si a ese tamaño no cabe en un mensaje.</summary>
    public const int PhotoSide = 256;

    private const int SmallPhotoSide = 192;

    /// <summary>La foto oficial va por su dirección; la propia, reducida para que quepa en un mensaje.</summary>
    public async Task<MatchMessage?> CreateAsync(int index, PhotoRef? photo, CancellationToken cancellationToken)
    {
        if (photo is { Source: PhotoSource.Official, Key.Length: > 0 and <= MatchMessage.MaxUrlLength })
        {
            return new MatchMessage { Type = MessageTypes.Photo, Index = index, Url = photo.Key };
        }

        if (photo is not { Source: PhotoSource.Stored } || await photos.GetAsync(photo.Key, cancellationToken) is not { } stored)
        {
            return null;
        }

        if (shrinker is null)
        {
            return ImageMessage(index, stored.Data, stored.ContentType);
        }

        return ImageMessage(index, await shrinker.ShrinkAsync(stored.Data, stored.ContentType, PhotoSide, 0.72, cancellationToken), "image/jpeg")
            ?? ImageMessage(index, await shrinker.ShrinkAsync(stored.Data, stored.ContentType, SmallPhotoSide, 0.6, cancellationToken), "image/jpeg");
    }

    /// <summary>Null si no hay foto o no cabe en un mensaje.</summary>
    private static MatchMessage? ImageMessage(int index, byte[]? data, string contentType) =>
        data is { Length: > 0 } && (data.Length + 2) / 3 * 4 <= MatchMessage.MaxImageChars
            ? new MatchMessage { Type = MessageTypes.Photo, Index = index, Image = Convert.ToBase64String(data), Mime = contentType }
            : null;
}
