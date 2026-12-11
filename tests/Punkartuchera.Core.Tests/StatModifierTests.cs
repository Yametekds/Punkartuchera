using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

public class StatModifierTests
{
    private static readonly Rulebook Book = RulebookLoader.LoadEmbedded();
    private static readonly GearLookup Lookup = new(Book);
    private static readonly UnitCostCalculator Costs = new(Book);
    private static readonly RosterBuilder Roster = new(Book, new RulebookCatalog(Book).Stats);
    private readonly LoadoutModifiers _modifiers = new(Book, Lookup, Costs);

    [Fact]
    public void Mixed_bonus_and_malus_both_change_the_sheet()
    {
        var bicho = Troop("troupe", "Bicho raro", "freak-show");
        bicho.Skills.Add("Gigantismo");

        var sheet = _modifiers.For(bicho, "troupe", "freak-show");
        Assert.Equal(2, sheet["f"].Pending);
        Assert.Equal(-1, sheet["ag"].Pending);
        Assert.Equal("Gigantismo", Assert.Single(sheet["ag"].Fixed).Source);
    }

    [Theory]
    [InlineData("Pedregoso", "d", 2)]
    [InlineData("Ojos esquivos", "p", 2)]
    [InlineData("Siamés", "a", 1)]
    [InlineData("Cálculo avanzado", "ag", 3)]
    [InlineData("Modelo militar", "c", 3)]
    [InlineData("Proyectil acoplado", "p", 2)]
    public void Bonus_followed_by_other_rules_still_counts(string purchase, string stat, int delta)
    {
        var member = new Miniature { Name = "Prueba", Role = "Prueba", Skills = [purchase] };

        Assert.Equal(delta, _modifiers.For(member, null)[stat].Delta);
    }

    [Fact]
    public void Montada_lowers_precision_unless_jinete_experto()
    {
        var chispa = Troop("sangre-negra", "Chispa");
        Assert.Equal(-1, _modifiers.For(chispa, "sangre-negra")["p"].Pending);

        var viento = Troop("unami", "Viento");
        Assert.False(_modifiers.For(viento, "unami").ContainsKey("p"));
    }

    [Fact]
    public void Sidecar_and_quad_lower_agility()
    {
        var chispa = Troop("sangre-negra", "Chispa rugiente", "rugientes");
        chispa.Gear.Add(new Equipment { Name = "Motocicleta con sidecar" });
        Assert.Equal(-1, _modifiers.For(chispa, "sangre-negra", "rugientes")["ag"].Delta);

        chispa.Gear[^1].Name = "Quad";
        Assert.Equal(-2, _modifiers.For(chispa, "sangre-negra", "rugientes")["ag"].Delta);
    }

    [Fact]
    public void Weapon_rules_are_conditional_and_do_not_change_the_number()
    {
        var member = new Miniature { Name = "Prueba", Role = "Prueba", Gear = [new Equipment { Name = "Arco" }] };

        var precision = _modifiers.For(member, null)["p"];
        Assert.Equal(0, precision.Delta);
        Assert.Equal(0, precision.Pending);
        var arco = Assert.Single(precision.Conditional);
        Assert.Equal(-1, arco.Delta);
        Assert.Equal("Arco (Difícil de usar)", arco.Source);
        Assert.Equal("solo al disparar con Arco", arco.Condition);
    }

    [Fact]
    public void Melee_weapons_add_combat_and_strength_only_in_close_combat()
    {
        var member = new Miniature { Name = "Prueba", Role = "Prueba", Gear = [new Equipment { Name = "Filo medio" }, new Equipment { Name = "Maza pesada" }] };

        var sheet = _modifiers.For(member, null);
        Assert.Equal(0, sheet["c"].Delta);
        Assert.Equal(0, sheet["f"].Delta);
        Assert.Contains(sheet["c"].Conditional, m => m.Source == "Filo medio" && m.Delta == 1 && m.Condition == "en cuerpo a cuerpo");
        Assert.Contains(sheet["c"].Conditional, m => m.Source == "Maza pesada" && m.Delta == -1);
        Assert.Contains(sheet["f"].Conditional, m => m.Source == "Maza pesada" && m.Delta == 4);
    }

    [Fact]
    public void Ranged_weapons_that_fight_as_a_mace_show_its_strength()
    {
        var member = new Miniature { Name = "Prueba", Role = "Prueba", Gear = [new Equipment { Name = "Arco" }] };

        var strength = Assert.Single(_modifiers.For(member, null)["f"].Conditional);
        Assert.Equal(1, strength.Delta);
        Assert.Equal("Arco (como maza ligera)", strength.Source);
    }

    [Fact]
    public void Thrown_weapons_change_strength_by_range()
    {
        var thrown = Book.Weapons.First(w => w.Kind == WeaponKind.Ranged && w.Strength == "F+1/F/F-1");
        var member = new Miniature { Name = "Prueba", Role = "Prueba", Gear = [new Equipment { Name = thrown.Name }] };

        var strength = _modifiers.For(member, thrown.FactionId)["f"].Conditional;
        Assert.Contains(strength, m => m.Delta == 1 && m.Condition!.EndsWith("a distancia corta", StringComparison.Ordinal));
        Assert.Contains(strength, m => m.Delta == -1 && m.Condition!.EndsWith("a distancia larga", StringComparison.Ordinal));
    }

    [Fact]
    public void Troop_rules_with_a_situation_are_conditional()
    {
        var chispa = Troop("sangre-negra", "Chispa");

        var combat = _modifiers.For(chispa, "sangre-negra")["c"];
        Assert.Equal(0, combat.Delta);
        Assert.Contains(combat.Conditional, m => m.Source == "Darle caña" && m.Delta == 2);
        Assert.Contains(_modifiers.For(chispa, "sangre-negra")["d"].Conditional, m => m.Source == "Bajo la mirada llameante");
    }

    [Fact]
    public void Effects_on_the_rival_do_not_touch_the_member()
    {
        var bicho = Troop("troupe", "Bicho raro", "freak-show");
        bicho.Skills.Add("Mata de pelos");

        var combat = _modifiers.For(bicho, "troupe", "freak-show").GetValueOrDefault("c");
        Assert.Equal(0, combat?.Delta ?? 0);
        Assert.DoesNotContain(combat?.Conditional ?? [], m => m.Source == "Mata de pelos");
        var effect = Assert.Single(_modifiers.Rival(bicho, "troupe", "freak-show"));
        Assert.Equal("Mata de pelos", effect.Source);
        Assert.Contains("−1 a Combate", effect.Text);
    }

    [Fact]
    public void Every_table_entry_names_something_in_the_rulebook()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? name)
        {
            if (name is not null)
            {
                names.Add(RulesText.Fold(name));
            }
        }

        foreach (var rule in Book.SpecialRules) Add(rule.Name);
        foreach (var weapon in Book.Weapons) Add(weapon.Name);
        foreach (var armor in Book.Armors) Add(armor.Name);
        foreach (var gear in Book.Gear) Add(gear.Name);
        foreach (var faction in Book.Factions.Concat(Book.Factions.SelectMany(f => f.Subfactions)))
        {
            foreach (var rule in faction.Rules) Add(rule.Name);
            foreach (var group in faction.Extras) foreach (var item in group.Items) Add(item.Name);
            foreach (var troop in faction.Troops)
            {
                foreach (var rule in troop.Rules) Add(rule.Name);
                foreach (var option in troop.EquipmentOptions) Add(option.Name);
            }
        }

        foreach (var entry in Book.Modifiers)
        {
            Assert.True(names.Contains(RulesText.Fold(entry.Name)), entry.Name);
            Assert.True(entry.Rival is not null ^ entry.Stat is not null, entry.Name);
            Assert.True(entry.Stat is null || Book.Attributes.Any(a => a.Key == entry.Stat), entry.Name);
        }
    }

    private static Miniature Troop(string factionId, string role, string? subfactionId = null) =>
        Roster.FromTroop(Costs.FindTroop(role, factionId, subfactionId)!, factionId);
}
