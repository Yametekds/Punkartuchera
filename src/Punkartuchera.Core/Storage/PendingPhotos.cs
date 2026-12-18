namespace Punkartuchera.Core.Storage;

/// <summary>
/// Fotos guardadas desde una pantalla de edición que todavía no forman parte de nada guardado.
/// Al guardar se quedan las que se usan y se borran las demás; al salir sin guardar se borran todas.
/// </summary>
public sealed class PendingPhotos(IPhotoStore store) : IAsyncDisposable
{
    private readonly List<string> _keys = [];
    private bool _kept;

    public void Add(string key) => _keys.Add(key);

    /// <summary>Se ha guardado: borra las fotos nuevas que no están en <paramref name="inUse"/>.</summary>
    public async Task KeepAsync(IEnumerable<string?> inUse)
    {
        _kept = true;
        var keep = inUse.OfType<string>().ToHashSet(StringComparer.Ordinal);
        await DeleteAsync(_keys.Where(k => !keep.Contains(k)).ToList());
    }

    /// <summary>Al salir de la pantalla sin haber guardado, borra todas las fotos nuevas.</summary>
    public async ValueTask DisposeAsync()
    {
        if (!_kept)
        {
            await DeleteAsync(_keys.ToList());
        }
    }

    private async Task DeleteAsync(IReadOnlyList<string> keys)
    {
        foreach (var key in keys)
        {
            await store.DeleteAsync(key);
        }

        _keys.Clear();
    }
}
