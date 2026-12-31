using Punkartuchera.Core.Missions;

namespace Punkartuchera.UI.Components.Missions;

/// <summary>
/// Imágenes de cada misión sacadas del PDF oficial de Escenarios: la foto de cabecera y el plano
/// de colocación (despliegue, objetivos y direcciones). Están en <c>img/misiones/</c>.
/// </summary>
public static class MissionImages
{
    private const string Folder = "_content/Punkartuchera.UI/img/misiones";

    public static string Photo(Mission mission) => $"{Folder}/{mission.Id}.webp";

    public static string Map(Mission mission) => $"{Folder}/{mission.Id}-mapa.webp";

    /// <summary>Página <paramref name="n"/> (desde 1) de la misión en su documento, tal cual sale.</summary>
    public static string Page(Mission mission, int n) =>
        n > 1 ? $"{Folder}/paginas/{mission.Id}-{n}.webp" : $"{Folder}/paginas/{mission.Id}.webp";

    /// <summary>Pegatina de la publicación (ilustración, nombre y año), con su sombra ya pintada.</summary>
    public static string Sticker(MissionSource source) => $"{Folder}/pegatina-{source.Id}.webp";
}
