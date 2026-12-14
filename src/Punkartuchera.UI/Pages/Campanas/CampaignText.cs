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
    public static string StepName(CampaignStep step) =>
        Core.Missions.MissionCatalog.Find(step.MissionId)?.Name ?? step.Title ?? "Paso sin nombre";

    public static string Outcome(ActiveMatch match) =>
        match.OwnScore > match.RivalScore ? "Ganada" : match.OwnScore < match.RivalScore ? "Perdida" : "Empate";

    public static string Day(DateTimeOffset at) =>
        at.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
