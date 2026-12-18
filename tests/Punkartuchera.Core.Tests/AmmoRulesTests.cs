using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

public class AmmoRulesTests
{
    private static readonly Rulebook Book = RulebookLoader.LoadEmbedded();
    private static readonly GearLookup Lookup = new(Book);
    private static readonly UnitCostCalculator Costs = new(Book);
    private readonly RosterBuilder _builder = new(Book, new RulebookCatalog(Book));
    private readonly LoadoutAdvisor _advisor = new(Book, Lookup, Costs);
    private readonly MemberWeapons _weapons = new(Lookup);

    private Miniature Recruit(string factionId, string troop, string? subfactionId = null) =>
        _builder.FromTroop(Costs.FindTroop(troop, factionId, subfactionId)!, factionId);

    private IReadOnlyList<LoadoutOption> Gear(Miniature member, string factionId, string? subfactionId = null) =>
        _advisor.Advise(member, factionId, subfactionId).Gear;

    private AmmoStatus Ammo(Miniature member, string factionId, string? subfactionId = null) =>
        _weapons.Ammo(member, factionId, true, Gear(member, factionId, subfactionId));

    [Fact]
    public void Official_troops_without_a_firearm_cannot_buy_bullets()
    {
        Assert.False(_weapons.CanBuyAmmo(Recruit("craabianos", "Grumete"), "craabianos", officialTroop: true));
        Assert.False(_weapons.CanBuyAmmo(Recruit("mutardos", "Mutante"), "mutardos", officialTroop: true));
        Assert.False(_weapons.CanBuyAmmo(Recruit("chatarreros", "El Viejo Sajarratas"), "chatarreros", officialTroop: true));
        Assert.False(_weapons.CanBuyAmmo(Recruit("pandilleros", "Ochodedos"), "pandilleros", officialTroop: true));
    }

    [Fact]
    public void Hand_made_members_keep_bullets_when_their_gear_is_unknown()
    {
        Assert.True(_weapons.CanBuyAmmo(new Miniature { Name = "Chusma" }, "chatarreros"));
        Assert.True(_weapons.CanBuyAmmo(new Miniature { Gear = [new Equipment { Name = "Cacharro raro" }] }, "chatarreros"));
    }

    [Fact]
    public void Ammo_state_tells_what_the_member_needs()
    {
        var engranaje = Recruit("chatarreros", "Engranaje");
        var status = Ammo(engranaje, "chatarreros");
        Assert.Equal(AmmoState.NeedsFirearm, status.State);
        Assert.Equal(["Pistola", "Rifle"], status.Firearms.Select(o => o.Name).Order());

        Assert.Equal(AmmoState.Never, Ammo(Recruit("chatarreros", "Dinamo"), "chatarreros").State);

        engranaje.Gear.Add(new Equipment { Name = "Pistola" });
        Assert.Equal(AmmoState.Ready, Ammo(engranaje, "chatarreros").State);

        var dinamo = Recruit("chatarreros", "Dinamo");
        dinamo.Ammo = 2;
        Assert.Equal(AmmoState.Surplus, Ammo(dinamo, "chatarreros").State);
    }

    [Fact]
    public void Innovadores_only_let_the_piston_carry_firearms()
    {
        foreach (var troop in new[] { "Ingenio", "Dinamo" })
        {
            Assert.Equal(AmmoState.Never, Ammo(Recruit("chatarreros", troop, "innovadores"), "chatarreros", "innovadores").State);
        }

        Assert.Equal(AmmoState.NeedsFirearm, Ammo(Recruit("chatarreros", "Pistón", "innovadores"), "chatarreros", "innovadores").State);
    }

    [Theory]
    [InlineData("chatarreros", null, "Engranaje", "Pistola", "Bala apañada", 10)]
    [InlineData("irradiados", null, "Discípulo", "Pistola", "Munición irradiada", 15)]
    [InlineData("irradiados", null, "Discípulo", "Pistola", "Munición contaminada", 15)]
    [InlineData("irradiados", "rebelion-isotopica", "Discípulo", "Pistola", "Munición atómica", 15)]
    [InlineData("chatarreros", null, "Engranaje", "Rifle", "Mira telescópica", 10)]
    public void Special_ammo_and_scopes_need_the_right_weapon(string factionId, string? subfactionId, string troop, string weapon, string item, int cost)
    {
        var member = Recruit(factionId, troop, subfactionId);
        Assert.False(Gear(member, factionId, subfactionId).Single(o => o.Name == item).CanAdd);

        member.Gear.Add(new Equipment { Name = weapon });
        var option = Gear(member, factionId, subfactionId).Single(o => o.Name == item);
        Assert.True(option.CanAdd, option.Blocked);
        Assert.Equal(cost, option.Cost);
    }

    [Theory]
    [InlineData("chatarreros", null, "Cacharras del oficio", "Dinamo", "Engranaje")]
    [InlineData("chatarreros", "carroneros", "Trampa", "Vigía", "Sonda")]
    [InlineData("chatarreros", "pioneros", "Mochila cohete", "Cohetero", "Dinamo")]
    [InlineData("chatarreros", "pioneros", "Ciclohete", "Cohetero", "Engranaje")]
    [InlineData("unami", "descastados", "Hierbas alucinógenas", "Sombra", "Renegado")]
    [InlineData("craabianos", null, "Aceite de ballenorca", "Marinero", "Grumete")]
    [InlineData("troupe", null, "Chismeciclo", "Pachacho", "Domador")]
    public void Troop_gear_is_only_offered_to_the_troops_that_list_it(string factionId, string? subfactionId, string item, string buyer, string other)
    {
        Assert.Contains(Gear(Recruit(factionId, buyer, subfactionId), factionId, subfactionId), o => o.Name == item);
        Assert.DoesNotContain(Gear(Recruit(factionId, other, subfactionId), factionId, subfactionId), o => o.Name == item);
    }

    [Theory]
    [InlineData("troupe", null, "Pachacho", "Cañón lanzador")]
    [InlineData("troupe", null, "Pachacho", "Coche de Pachachos")]
    [InlineData("v-reich", "organizacion-kraken", "Soldat", "Die Glocke (la Campana)")]
    [InlineData("unami", "descastados", "Sombra", "Tótem")]
    public void Deployable_items_are_bought_for_the_whole_band(string factionId, string? subfactionId, string troop, string item)
    {
        Assert.Contains(new BandExtras(Book).For(factionId, subfactionId), g => g.Name == item);
        Assert.DoesNotContain(Gear(Recruit(factionId, troop, subfactionId), factionId, subfactionId), o => o.Name == item);
    }

    [Theory]
    [InlineData("chatarreros", null, "Engranaje", "Bala apañada", 10)]
    [InlineData("irradiados", null, "Discípulo", "Munición irradiada", 15)]
    [InlineData("irradiados", "rebelion-isotopica", "Discípulo", "Munición atómica", 15)]
    public void Special_bullets_are_bought_one_by_one_with_no_cap_of_three(string factionId, string? subfactionId, string troop, string item, int cost)
    {
        var member = Recruit(factionId, troop, subfactionId);
        member.Gear.Add(new Equipment { Name = "Pistola" });
        var before = Costs.Calculate(member, factionId, subfactionId).Total;

        for (var i = 0; i < 5; i++)
        {
            var option = Gear(member, factionId, subfactionId).Single(o => o.Name == item);
            Assert.True(option.CanAdd, option.Blocked);
            var names = member.Gear.Select(g => g.Name).ToList();
            LoadoutAdvisor.Add(names, option);
            member.Gear = names.Select(n => new Equipment { Name = n }).ToList();
        }

        Assert.Equal(5, MemberWeapons.SpecialBullets(member));
        Assert.Equal(before + (5 * cost), Costs.Calculate(member, factionId, subfactionId).Total);
    }

    [Fact]
    public void Plural_firearms_take_bullets()
    {
        Assert.True(_weapons.CanBuyAmmo(Recruit("banda-del-comic", "Dan"), "banda-del-comic", officialTroop: true));
    }

    [Fact]
    public void Saved_bands_with_useless_bullets_load_and_are_flagged()
    {
        var dinamo = Recruit("chatarreros", "Dinamo");
        dinamo.Ammo = 2;
        var engranaje = Recruit("chatarreros", "Engranaje");
        engranaje.Gear.Add(new Equipment { Name = "Bala apañada x2" });
        var piston = Recruit("chatarreros", "Pistón");
        piston.Gear.Add(new Equipment { Name = "Pistola" });
        piston.Ammo = 3;
        var band = new Band { FactionId = "chatarreros", Members = [dinamo, engranaje, piston] };

        Assert.Equal([dinamo, engranaje], _weapons.SurplusAmmo(band, Costs));
        Assert.Equal(30, Costs.Calculate(dinamo, "chatarreros").Lines.Single(l => l.Kind == CostLineKind.Ammo).Points);
    }
}
