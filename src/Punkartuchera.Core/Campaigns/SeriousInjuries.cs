namespace Punkartuchera.Core.Campaigns;

/// <summary>Qué hace una herida grave.</summary>
public enum InjuryEffect
{
    /// <summary>−1 a un Atributo.</summary>
    Stat,

    /// <summary>−2 cm al moverse.</summary>
    Movement,

    /// <summary>Pierde las balas o una pieza de equipo, a elegir.</summary>
    Loss,

    /// <summary>Muerta para el resto de la campaña.</summary>
    Dead,
}

public sealed record Injury(int Roll, string Name, InjuryEffect Effect, string? StatKey = null, string Detail = "");

/// <summary>
/// Regla de la casa opcional para campañas: cada mini que acaba abatida tira 1D10 en esta tabla
/// al guardar la partida. No es del reglamento oficial.
/// </summary>
public static class SeriousInjuries
{
    /// <summary>Lo que pierde al moverse con un clavo en el pie: de 10 cm a 8.</summary>
    public const int NailMovement = -2;

    public static IReadOnlyList<Injury> Table { get; } =
    [
        new(1, "Pierna rota", InjuryEffect.Stat, "ag", "−1 a la Agilidad"),
        new(2, "Brazo roto", InjuryEffect.Stat, "f", "−1 a la Fuerza"),
        new(3, "Ojo tuerto", InjuryEffect.Stat, "p", "−1 a la Precisión"),
        new(4, "Mano destrozada", InjuryEffect.Stat, "c", "−1 al Combate"),
        new(5, "Costillas hundidas", InjuryEffect.Stat, "d", "−1 a la Dureza"),
        new(6, "Conmoción", InjuryEffect.Stat, "t", "−1 a la Técnica"),
        new(7, "Espalda jodida", InjuryEffect.Stat, "a", "−1 a las Acciones (nunca por debajo de 1)"),
        new(8, "Clavo en el pie", InjuryEffect.Movement, null, "Mueve 8 cm en vez de 10"),
        new(9, "Desplumado", InjuryEffect.Loss, null, "Pierde las balas o una pieza de equipo, a elegir"),
        new(10, "Muerta", InjuryEffect.Dead, null, "No juega más partidas de la campaña"),
    ];

    public static Injury Of(int roll) => Table[Math.Clamp(roll, 1, 10) - 1];

    public static Injury Roll(Random random) => Of(random.Next(1, 11));

    /// <summary>Pieza que se elige en un 9 para perder las balas en vez de equipo.</summary>
    public const string Ammo = "balas";

    /// <summary>
    /// Qué puede perder una mini con un 9: las balas solo si le quedan, y cada pieza de equipo que aún tenga.
    /// Vacío si no tiene nada que perder.
    /// </summary>
    public static IReadOnlyList<string> LossOptions(Models.Miniature? member, MemberCarry? carry)
    {
        var options = new List<string>();
        if (member is { Ammo: > 0 } && carry is not { LostAmmo: true })
        {
            options.Add(Ammo);
        }

        options.AddRange((member?.Gear ?? [])
            .Select(g => g.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !(carry?.LostGear.Contains(n) ?? false))
            .Distinct());
        return options;
    }

    /// <summary>
    /// Apunta la herida en lo que arrastra la mini. En un 9, <paramref name="lostGear"/> es lo que
    /// pierde: <see cref="Ammo"/> para las balas o el nombre de una pieza; null si no tenía nada que perder.
    /// </summary>
    public static void Apply(MemberCarry carry, Injury injury, string? lostGear = null)
    {
        switch (injury.Effect)
        {
            case InjuryEffect.Stat:
                carry.Stats[injury.StatKey!] = carry.StatDelta(injury.StatKey!) - 1;
                break;
            case InjuryEffect.Movement:
                carry.Movement += NailMovement;
                break;
            case InjuryEffect.Loss when string.IsNullOrWhiteSpace(lostGear):
                break;
            case InjuryEffect.Loss when lostGear == Ammo:
                carry.LostAmmo = true;
                break;
            case InjuryEffect.Loss:
                carry.LostGear.Add(lostGear!.Trim());
                break;
            case InjuryEffect.Dead:
                carry.Dead = true;
                break;
        }

        var what = injury.Effect == InjuryEffect.Loss
            ? $"{injury.Name}: {(string.IsNullOrWhiteSpace(lostGear) ? "no tenía nada que perder" : $"sin {lostGear!.Trim()}")}"
            : $"{injury.Name} ({injury.Detail})";
        carry.Injuries.Add(what);
        carry.Tidy();
    }
}
