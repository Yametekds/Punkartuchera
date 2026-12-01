namespace Punkartuchera.Core.Storage;

/// <summary>Reduce una foto para mandarla por el relé, donde cada mensaje tiene un tope de tamaño.</summary>
public interface IPhotoShrinker
{
    /// <summary>
    /// Devuelve la foto como JPEG de como mucho <paramref name="maxSide"/> píxeles de lado,
    /// o null si no se puede leer.
    /// </summary>
    Task<byte[]?> ShrinkAsync(byte[] data, string contentType, int maxSide, double quality, CancellationToken cancellationToken = default);
}
