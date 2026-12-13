namespace Punkartuchera.UI.Navigation;

/// <summary>
/// Secciones de la barra de navegación. Para activar una sección nueva,
/// crea su página con la ruta indicada y marca <see cref="NavItem.Available"/> a true.
/// </summary>
public static class AppNavigation
{
    public sealed record NavItem(string Href, string Label, string Icon, bool Available, bool MatchAll = false);

    public static IReadOnlyList<NavItem> Items { get; } =
    [
        new("", "Bandas", Icons.Band, Available: true, MatchAll: true),
        new("reglas", "Reglas", Icons.Book, Available: true),
        new("mapa", "Mapa", Icons.Map, Available: true),
        new("partida", "Partida", Icons.Dice, Available: true),
        new("campanas", "Campañas", Icons.Route, Available: true),
        new("misiones", "Misiones", Icons.Flag, Available: true),
        new("torneo", "Torneo", Icons.Trophy, Available: true),
        new("tutoriales", "Tutoriales", Icons.Signpost, Available: true),
        new("usuario", "Usuario", Icons.User, Available: true),
    ];
}
