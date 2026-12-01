namespace Punkartuchera.UI.Services;

/// <summary>
/// Mudanza de la web a otra dirección. Lo guardado (bandas, partidas, fotos) vive en el navegador
/// y cada dirección tiene lo suyo, así que hay que avisar para que el jugador se lleve su copia.
/// La dirección nueva sale de <c>Site:PublicUrl</c> en <c>appsettings.json</c>; vacía = sin aviso.
/// </summary>
public static class SiteMove
{
    /// <summary>Dirección donde vivía la app antes de la mudanza.</summary>
    public static readonly Uri PreviousUrl = new("https://yametekds.github.io/Punkartuchera/");

    public static Uri? PublicUrl(string? configured) =>
        Uri.TryCreate(configured, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url : null;

    /// <summary>Qué aviso toca en la dirección <paramref name="current"/>.</summary>
    public static SiteMoveSide Where(Uri current, Uri? publicUrl)
    {
        if (publicUrl is null)
        {
            return SiteMoveSide.None;
        }

        if (string.Equals(current.Host, publicUrl.Host, StringComparison.OrdinalIgnoreCase))
        {
            return SiteMoveSide.New;
        }

        return string.Equals(current.Host, PreviousUrl.Host, StringComparison.OrdinalIgnoreCase)
            ? SiteMoveSide.Old
            : SiteMoveSide.None;
    }
}

public enum SiteMoveSide
{
    /// <summary>Sin mudanza configurada, o en otra dirección (por ejemplo en local).</summary>
    None,

    /// <summary>En la dirección antigua: hay que hacer la copia e irse.</summary>
    Old,

    /// <summary>En la dirección nueva: quien venga de la antigua puede restaurar su copia.</summary>
    New,
}
