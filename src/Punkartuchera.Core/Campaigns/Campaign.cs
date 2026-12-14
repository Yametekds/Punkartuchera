using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;

namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Campaña: una banda que encadena partidas. Puede seguir una lista de pasos (las misiones de una
/// minicampaña o los que monte cada uno) y llevar sus propios bichos y NPC.
/// Las partidas terminadas se guardan aquí, en orden, en vez de borrarse.
/// </summary>
public sealed class Campaign
{
    public const int MaxNameLength = 60;

    public const int MaxDescriptionLength = 2000;

    /// <summary>Partidas que caben en una campaña.</summary>
    public const int MaxMatches = 100;

    public const int MaxSteps = 30;

    public const int MaxProfiles = 60;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public PhotoRef? Cover { get; set; }

    /// <summary>Banda que juega toda la campaña.</summary>
    public Guid BandId { get; set; }

    /// <summary>Nombre de la banda al crearla; se queda aunque la banda se borre.</summary>
    public string BandName { get; set; } = string.Empty;

    /// <summary>Minicampaña oficial de la que salen los pasos, si se eligió una.</summary>
    public string? Minicampaign { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Pasos en orden: la partida N juega el paso N. Sin pasos, cada partida elige su misión.</summary>
    public List<CampaignStep> Steps { get; set; } = [];

    /// <summary>Bichos y NPC de la campaña.</summary>
    public List<CampaignProfile> Profiles { get; set; } = [];

    /// <summary>Partidas terminadas, de la primera a la última.</summary>
    public List<ActiveMatch> Matches { get; set; } = [];

    public int Wins => Matches.Count(m => m.OwnScore > m.RivalScore);

    public int Losses => Matches.Count(m => m.OwnScore < m.RivalScore);

    public int Draws => Matches.Count - Wins - Losses;

    /// <summary>Paso de la partida número <paramref name="number"/> (empieza en 1); null si ya no quedan pasos.</summary>
    public CampaignStep? StepOf(int number) => number >= 1 ? Steps.ElementAtOrDefault(number - 1) : null;

    /// <summary>Paso que toca en la siguiente partida.</summary>
    public CampaignStep? NextStep => StepOf(Matches.Count + 1);

    /// <summary>Perfiles que salen en la partida número <paramref name="number"/>: todos menos los que su paso esconde.</summary>
    public IEnumerable<CampaignProfile> ProfilesFor(int number) =>
        StepOf(number) is { } step ? Profiles.Where(p => !step.HiddenProfiles.Contains(p.Id)) : Profiles;

    /// <summary>Fotos guardadas en el dispositivo que usa la campaña (portada, pasos, perfiles y partidas).</summary>
    public IEnumerable<string> StoredPhotoKeys() =>
        new[] { Cover }
            .Concat(Steps.Select(s => s.Photo))
            .Concat(Profiles.Select(p => p.Photo))
            .OfType<PhotoRef>()
            .Where(p => p.Source == PhotoSource.Stored)
            .Select(p => p.Key)
            .Concat(Matches.SelectMany(m => m.Photos).Select(p => p.Key))
            .Distinct();
}

/// <summary>Un paso de la campaña: una misión de la app o una escrita a mano.</summary>
public sealed class CampaignStep
{
    public const int MaxTitleLength = 80;

    public const int MaxTextLength = 4000;

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Misión de la app; si es null, el paso es una misión escrita a mano.</summary>
    public string? MissionId { get; set; }

    public string? Title { get; set; }

    public string? Text { get; set; }

    public PhotoRef? Photo { get; set; }

    /// <summary>Perfiles de la campaña que no salen en este paso. Los nuevos salen por defecto.</summary>
    public List<Guid> HiddenProfiles { get; set; } = [];
}

public enum CampaignProfileKind
{
    /// <summary>Bicho que trae una misión de la app.</summary>
    Mission,

    /// <summary>Bicho hecho desde cero.</summary>
    Creature,

    /// <summary>Tropa oficial de una facción, con su equipo, que no es de ninguna banda.</summary>
    Npc,
}

/// <summary>Bicho o NPC de la campaña.</summary>
public sealed class CampaignProfile
{
    public const int MaxCount = 20;

    public const int MaxTextLength = 1000;

    public Guid Id { get; set; } = Guid.NewGuid();

    public CampaignProfileKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Cuántos hay en la mesa.</summary>
    public int Count { get; set; } = 1;

    public PhotoRef? Photo { get; set; }

    /// <summary>Misión y bicho de la app, en los de <see cref="CampaignProfileKind.Mission"/>.</summary>
    public string? MissionId { get; set; }

    public string? CreatureId { get; set; }

    /// <summary>Atributos de un bicho desde cero, con las claves del reglamento.</summary>
    public Dictionary<string, int> Stats { get; set; } = [];

    public string? Weapon { get; set; }

    public string? Rules { get; set; }

    /// <summary>Facción de la tropa, en los NPC.</summary>
    public string? FactionId { get; set; }

    /// <summary>La ficha del NPC, con su equipo y sus balas.</summary>
    public Miniature? Npc { get; set; }
}
