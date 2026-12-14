using System.Globalization;
using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Matches;

namespace Punkartuchera.UI.Pages.Campanas;

/// <summary>Textos de resumen de campañas y de sus partidas.</summary>
public static class CampaignText
{
    /// <summary>Por ejemplo «3 partidas · 2 ganadas, 1 perdida».</summary>
    public static string Record(Campaign campaign)
    {
        var count = campaign.Matches.Count;
        if (count == 0)
        {
            return "sin estrenar";
        }

        var parts = new List<string>();
        if (campaign.Wins > 0)
        {
            parts.Add(Count(campaign.Wins, "ganada", "ganadas"));
        }

        if (campaign.Losses > 0)
        {
            parts.Add(Count(campaign.Losses, "perdida", "perdidas"));
        }

        if (campaign.Draws > 0)
        {
            parts.Add(Count(campaign.Draws, "empatada", "empatadas"));
        }

        return $"{Count(count, "partida", "partidas")} · {string.Join(", ", parts)}";
    }

    /// <summary>Nombre de un paso: el de su misión o el título escrito a mano.</summary>
    /// <summary>Resumen de cada forma de montar una campaña: a mano o con una minicampaña de la Punkomunidad.</summary>
    public static string KindSummary(string? minicampaign) => minicampaign switch
    {
        null => "Los pasos los pones tú: misiones de la app o escritas a mano, con sus bichos y NPC. O no pongas ninguno y juega lo que salga, que también vale.",
        "Minicampaña veraniega del Páramo" => "Tres misiones a pleno sol: saquear una nevera de birras frías, chupar polos de uranio y pegarse por una piscina fosforito. Lo que pilles o te rompan se arrastra a la siguiente.",
        "Minicampaña El día de todos tus muertos" => "Noche de difuntos en Puentechatarra: profanar las tumbas del rival, reventarle la cabeza a la Carabasera a palos y acabar en una rave con pogo y verbena.",
        _ => "Una minicampaña de la Punkomunidad, misión tras misión.",
    };

    public static string StepName(CampaignStep step) =>
        Core.Missions.MissionCatalog.Find(step.MissionId)?.Name ?? step.Title ?? "Paso sin nombre";

    public static string Outcome(ActiveMatch match) =>
        match.OwnScore > match.RivalScore ? "Ganada" : match.OwnScore < match.RivalScore ? "Perdida" : "Empate";

    public static string Day(DateTimeOffset at) =>
        at.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
