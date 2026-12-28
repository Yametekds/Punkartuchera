using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

/// <summary>Las subfacciones que cambian el equipo de serie o el nombre de las armas de su facción madre.</summary>
public class SubfactionGearTests
{
    private const string Pandilleros = "pandilleros";
    private const string Ninjas = "flipaos-de-los-ninjas";

    private static readonly Rulebook Book = RulebookLoader.LoadEmbedded();
    private readonly RosterBuilder _builder = new(Book, new RulebookCatalog(Book));
    private readonly GearLookup _lookup = new(Book);
    private readonly UnitCostCalculator _costs = new(Book);
    private readonly LoadoutAdvisor _advisor = new(Book, new GearLookup(Book), new UnitCostCalculator(Book));

    private Miniature Recruit(string subfactionId, string troop) =>
        _builder.FromTroop(_builder.ChoicesFor(Pandilleros, subfactionId).First(c => c.Troop.Name == troop).Troop, Pandilleros);

    private List<string> Offered(Miniature member, string subfactionId) =>
        [.. _advisor.Advise(member, Pandilleros, subfactionId).Gear.Select(o => o.Name)];

    [Fact]
    public void Ninjas_get_their_weapons_with_ninja_names_and_the_same_price()
    {
        var offered = _advisor.Advise(Recruit(Ninjas, "Machaca"), Pandilleros, Ninjas).Gear.ToDictionary(o => o.Name, o => o.Cost);

        Assert.Equal(3, offered["Shuriken (cuchillos arrojadizos)"]);
        Assert.Equal(3, offered["Tonfa (maza ligera)"]);
        Assert.Equal(4, offered["Sai (filo pequeño)"]);
        Assert.Equal(5, offered["Nunchakus (maza)"]);
        Assert.Equal(10, offered["Katana (filo medio)"]);
        Assert.Equal(10, offered["Yumi (arco)"]);
        Assert.DoesNotContain("Maza ligera", offered.Keys);
    }

    [Fact]
    public void Each_ninja_keeps_the_options_of_its_base_troop()
    {
        Assert.Equal(
            ["Nunchakus (maza)", "Katana (filo medio)", "Protección contra la contaminación"],
            Offered(Recruit(Ninjas, "Curtido"), Ninjas));
    }

    [Fact]
    public void White_ninja_wears_tough_clothes_at_the_same_cost()
    {
        var jefe = Recruit(Ninjas, "Jefe");

        Assert.Equal(["Ropas resistentes"], jefe.Gear.Select(g => g.Name));
        Assert.Equal(70, _costs.Calculate(jefe, Pandilleros, Ninjas).Total);
    }

    [Theory]
    [InlineData("Piltrafa")]
    [InlineData("Machaca")]
    [InlineData("Curtido")]
    [InlineData("Jefe")]
    public void Ninjas_are_not_offered_firearms_crossbows_armour_or_bayonets(string troop)
    {
        var loadout = _advisor.Advise(Recruit(Ninjas, troop), Pandilleros, Ninjas);

        Assert.All(loadout.Gear, o => Assert.True(o.CanAdd, o.Name));
        Assert.DoesNotContain(loadout.Gear, o => o.Slot == LoadoutSlot.Armor || o.Name is "Pistola" or "Ballesta" or "Bayoneta");
    }

    [Fact]
    public void Renamed_weapon_is_priced_and_read_as_its_base_weapon()
    {
        var machaca = Recruit(Ninjas, "Machaca");
        machaca.Gear.Add(new Equipment { Name = "Katana (filo medio)" });

        Assert.Equal(40, _costs.Calculate(machaca, Pandilleros, Ninjas).Total);
        Assert.Equal("Filo medio", _lookup.Find("Katana (filo medio)", Pandilleros)?.Name);
        Assert.Equal(GearInfoKind.MeleeWeapon, _lookup.Find("Katana (filo medio)", Pandilleros)?.Kind);
    }

    [Fact]
    public void Other_subfactions_keep_the_parent_weapon_names()
    {
        Assert.Contains("Maza ligera", Offered(Recruit("fraus", "Machaca"), "fraus"));
        Assert.Contains("Maza ligera", _advisor.Advise(_builder.FromTroop(Book.FindFaction(Pandilleros)!.Troops.First(t => t.Name == "Machaca"), Pandilleros), Pandilleros).Gear.Select(o => o.Name));
    }

    [Theory]
    [InlineData("Bruto")]
    [InlineData("Jefe")]
    public void Fraus_wear_tough_clothes(string troop)
    {
        var frau = Recruit("fraus", troop);

        Assert.Equal(["Ropas resistentes"], frau.Gear.Select(g => g.Name));
        Assert.DoesNotContain(_advisor.Advise(frau, Pandilleros, "fraus").Gear, o => o.Slot == LoadoutSlot.Armor && o.CanAdd);
    }

    [Theory]
    [InlineData("Piltrafa")]
    [InlineData("Machaca")]
    [InlineData("Curtido")]
    public void Blue_oyster_wears_free_hardened_leather_and_no_other_armour(string troop)
    {
        var member = Recruit("ostra-azul", troop);
        var loadout = _advisor.Advise(member, Pandilleros, "ostra-azul");

        Assert.Equal(["Cuero endurecido"], member.Gear.Select(g => g.Name));
        Assert.Equal(member.BaseCost, _costs.Calculate(member, Pandilleros, "ostra-azul").Total);
        Assert.DoesNotContain(loadout.Gear, o => o.Slot == LoadoutSlot.Armor && o.CanAdd);
        Assert.DoesNotContain(loadout.Warnings, w => w.Contains("Nos mola el cuero", StringComparison.Ordinal));
    }
}
