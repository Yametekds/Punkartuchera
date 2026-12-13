using Punkartuchera.Core.Matches;

namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Campaña: una banda que encadena partidas. Las partidas terminadas se guardan aquí, en orden,
/// en vez de borrarse.
/// </summary>
public sealed class Campaign
{
    public const int MaxNameLength = 60;

    /// <summary>Partidas que caben en una campaña.</summary>
    public const int MaxMatches = 100;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Banda que juega toda la campaña.</summary>
    public Guid BandId { get; set; }

    /// <summary>Nombre de la banda al crearla; se queda aunque la banda se borre.</summary>
    public string BandName { get; set; } = string.Empty;

    /// <summary>Minicampaña de misiones que se sigue en orden, si se eligió una.</summary>
    public string? Minicampaign { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Partidas terminadas, de la primera a la última.</summary>
    public List<ActiveMatch> Matches { get; set; } = [];

    public int Wins => Matches.Count(m => m.OwnScore > m.RivalScore);

    public int Losses => Matches.Count(m => m.OwnScore < m.RivalScore);

    public int Draws => Matches.Count - Wins - Losses;
}
