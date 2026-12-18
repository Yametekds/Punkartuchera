using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Matches;

/// <summary>
/// Infiltración en partida: quién puede quedarse fuera de la mesa, cuándo puede aparecer
/// y la frase con la que entra.
/// </summary>
public static class Infiltration
{
    /// <summary>Primer Turno en el que puede aparecer.</summary>
    public const int FirstRound = 2;

    /// <summary>Último Turno en el que puede aparecer, salvo con Ajustador.</summary>
    public const int LastRound = 4;

    /// <summary>Frases de entrada; {0} es el nombre de la mini.</summary>
    public static readonly IReadOnlyList<string> Lines =
    [
        "{0} llega a cerrar el chiringuito.",
        "¡Sorpresa! {0} llevaba aquí todo el rato.",
        "{0} sale de la chatarra con ganas de bronca.",
        "Nadie lo vio venir: {0} ya está en la mesa.",
        "{0} se ha colado sin pagar la entrada.",
        "Del polvo sale {0}, y no viene a charlar.",
        "{0} aparece por la espalda. Mala suerte.",
        "¿Oís eso? Es {0}, y viene a por vosotros.",
        "{0} entra en escena. Que empiece la fiesta.",
        "Sorpresa en el yermo: {0} os estaba esperando.",
        "{0} trae la emboscada y la mala leche.",
        "Ni radar ni nada: {0} ya está aquí.",
        "{0} sale de las sombras a repartir estopa.",
        "Llamad a vuestras madres: llega {0}.",
        "{0} se cuela por la puerta de atrás del Apocalipsis.",
        "Mientras mirabais a otro lado, {0} se ha plantado aquí.",
    ];

    /// <summary>Tiene Infiltración, de su tropa o comprada (Infiltrador).</summary>
    public static bool Has(IEnumerable<UnitRule> rules) =>
        rules.Any(r => Is(r.Name, "Infiltración") || Is(r.Name, "Infiltrador"));

    /// <summary>Con Ajustador puede aparecer en cualquier Turno, también después del cuarto.</summary>
    public static bool AnyRound(IEnumerable<UnitRule> rules) => rules.Any(r => Is(r.Name, "Ajustador"));

    /// <summary>Se puede dejar infiltrada: solo antes de que empiece el Turno 2.</summary>
    public static bool CanInfiltrate(int round) => round < FirstRound;

    /// <summary>Turno en el que el aviso recuerda que puede aparecer.</summary>
    public static bool CanAppear(int round) => round is >= FirstRound and <= LastRound;

    /// <summary>
    /// Frase de entrada al azar con el nombre de la mini. No repite <paramref name="previous"/>
    /// (índice de la última que salió) para que cada entrada suene distinta.
    /// </summary>
    public static (int Index, string Text) Line(string name, Random random, int? previous = null)
    {
        var index = random.Next(Lines.Count - (previous is null ? 0 : 1));
        if (previous is { } last && index >= last)
        {
            index++;
        }

        return (index, Lines[index].Replace("{0}", string.IsNullOrWhiteSpace(name) ? "La mini" : name.Trim(), StringComparison.Ordinal));
    }

    private static bool Is(string name, string rule) =>
        RulesText.Fold(RulesText.StripParameter(name)) == RulesText.Fold(rule);
}
