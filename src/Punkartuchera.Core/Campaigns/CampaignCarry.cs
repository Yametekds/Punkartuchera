namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Un trozo de texto o una foto. Las reglas de la campaña y los pasos escritos a mano se montan
/// con una lista de bloques, así se pueden meter fotos entre medias o al final.
/// </summary>
public sealed class CampaignBlock
{
    public const int MaxTextLength = 4000;

    /// <summary>Bloques que caben en una lista.</summary>
    public const int MaxBlocks = 20;

    /// <summary>Fotos que caben en una lista.</summary>
    public const int MaxPhotos = 8;

    public string? Text { get; set; }

    public Models.PhotoRef? Photo { get; set; }

    public static CampaignBlock OfText(string? text) => new() { Text = text };

    public static CampaignBlock OfPhoto(Models.PhotoRef photo) => new() { Photo = photo };
}

/// <summary>
/// Lo que una miniatura arrastra de una partida a la siguiente en una campaña con persistencia
/// o con heridas graves: atributos tocados, movimiento, objetos, estados y lo que ha perdido.
/// </summary>
public sealed class MemberCarry
{
    public const int MaxDelta = 5;

    public const int MaxEntries = 12;

    public const int MaxTextLength = 60;

    public const int MaxItemCount = 99;

    /// <summary>Lo que sube o baja cada Atributo, por clave del reglamento.</summary>
    public Dictionary<string, int> Stats { get; set; } = [];

    /// <summary>Centímetros que gana o pierde al moverse (−2 con un clavo en el pie).</summary>
    public int Movement { get; set; }

    /// <summary>Objetos especiales y consumibles que aún no ha gastado.</summary>
    public List<CarryItem> Items { get; set; } = [];

    /// <summary>Estados que se acumulan, como un golpe de calor.</summary>
    public List<string> States { get; set; } = [];

    /// <summary>Equipo que ha perdido por una herida grave.</summary>
    public List<string> LostGear { get; set; } = [];

    /// <summary>Ha perdido todas sus balas por una herida grave.</summary>
    public bool LostAmmo { get; set; }

    /// <summary>Muerta: no juega más partidas de la campaña.</summary>
    public bool Dead { get; set; }

    /// <summary>Heridas graves que ha sufrido, para tenerlas a la vista.</summary>
    public List<string> Injuries { get; set; } = [];

    public bool IsEmpty =>
        Stats.Values.All(v => v == 0) && Movement == 0 && Items.Count == 0 && States.Count == 0
        && LostGear.Count == 0 && !LostAmmo && !Dead && Injuries.Count == 0;

    public int StatDelta(string key) => Stats.GetValueOrDefault(key);

    public MemberCarry Copy() => new()
    {
        Stats = new Dictionary<string, int>(Stats, StringComparer.OrdinalIgnoreCase),
        Movement = Movement,
        Items = Items.Select(i => new CarryItem { Name = i.Name, Count = i.Count }).ToList(),
        States = [.. States],
        LostGear = [.. LostGear],
        LostAmmo = LostAmmo,
        Dead = Dead,
        Injuries = [.. Injuries],
    };

    /// <summary>Deja la ficha sin nulos, sin ceros y con topes, venga de donde venga.</summary>
    public void Tidy()
    {
        Stats = (Stats ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s.Key) && s.Value != 0)
            .ToDictionary(s => s.Key.Trim().ToLowerInvariant(), s => Math.Clamp(s.Value, -MaxDelta, MaxDelta), StringComparer.OrdinalIgnoreCase);
        Movement = Math.Clamp(Movement, -10, 10);
        Items = (Items ?? [])
            .OfType<CarryItem>()
            .Select(i => new CarryItem { Name = Clean(i.Name), Count = Math.Clamp(i.Count, 0, MaxItemCount) })
            .Where(i => i.Name.Length > 0 && i.Count > 0)
            .Take(MaxEntries)
            .ToList();
        States = CleanList(States);
        LostGear = CleanList(LostGear);
        Injuries = CleanList(Injuries);
    }

    private static List<string> CleanList(IEnumerable<string>? list) =>
        (list ?? []).Select(Clean).Where(t => t.Length > 0).Take(MaxEntries).ToList();

    private static string Clean(string? text)
    {
        var clean = new string((text ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > MaxTextLength ? clean[..MaxTextLength] : clean;
    }
}

public sealed class CarryItem
{
    public string Name { get; set; } = string.Empty;

    public int Count { get; set; } = 1;
}

/// <summary>Lo que arrastra una miniatura de una banda en la campaña.</summary>
public sealed class CampaignCarry
{
    public Guid BandId { get; set; }

    public Guid MemberId { get; set; }

    /// <summary>Nombre de la mini al guardarlo, por si luego la banda cambia.</summary>
    public string MemberName { get; set; } = string.Empty;

    public string BandName { get; set; } = string.Empty;

    public MemberCarry Carry { get; set; } = new();
}

/// <summary>Cómo se nota en la partida lo que arrastra una mini.</summary>
public static class CarryEffects
{
    /// <summary>
    /// La ficha tal y como sale a jugar: sin el equipo que perdió y sin balas si se las quitaron.
    /// Si no ha perdido nada devuelve la misma ficha.
    /// </summary>
    public static Models.Miniature? Apply(Models.Miniature? mini, MemberCarry? carry)
    {
        if (mini is null || carry is null || (carry.LostGear.Count == 0 && !carry.LostAmmo))
        {
            return mini;
        }

        var gear = mini.Gear.Select(g => new Models.Equipment { Name = g.Name, Notes = g.Notes }).ToList();
        foreach (var lost in carry.LostGear)
        {
            var index = gear.FindIndex(g => string.Equals(g.Name.Trim(), lost, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                gear.RemoveAt(index);
            }
        }

        return new Models.Miniature
        {
            Id = mini.Id,
            Name = mini.Name,
            Role = mini.Role,
            Photo = mini.Photo,
            Stats = mini.Stats,
            Skills = mini.Skills,
            Gear = gear,
            Ammo = carry.LostAmmo ? 0 : mini.Ammo,
            Cost = mini.Cost,
            BaseCost = mini.BaseCost,
            Included = mini.Included,
            BulletPrice = mini.BulletPrice,
            Notes = mini.Notes,
        };
    }

    /// <summary>Atributo con lo que arrastra: nunca por debajo de 0, y los Ataques nunca por debajo de 1.</summary>
    public static int Stat(string key, int value, int delta) =>
        delta == 0 ? value : Math.Max(string.Equals(key, "a", StringComparison.OrdinalIgnoreCase) ? Math.Min(1, value) : 0, value + delta);
}
