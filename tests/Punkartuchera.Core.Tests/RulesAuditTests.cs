using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

/// <summary>Compras y perfiles comprobados contra los libros oficiales de Bandas, Reglas y subfacciones.</summary>
public class RulesAuditTests
{
    private static readonly Rulebook Book = RulebookLoader.LoadEmbedded();
    private readonly RosterBuilder _builder = new(Book, new RulebookCatalog(Book));
    private readonly UnitCostCalculator _costs = new(Book);
    private readonly LoadoutAdvisor _advisor = new(Book, new GearLookup(Book), new UnitCostCalculator(Book));
    private readonly LoadoutModifiers _modifiers = new(Book, new GearLookup(Book), new UnitCostCalculator(Book));
    private readonly BandComposition _composition = new(Book);

    private Miniature Recruit(string factionId, string? subfactionId, string troop) =>
        _builder.FromTroop(_builder.ChoicesFor(factionId, subfactionId).First(c => c.Troop.Name == troop).Troop, factionId);

    private static LoadoutOption Option(Loadout loadout, string name) =>
        loadout.Gear.Concat(loadout.Skills).Single(o => o.Name == name);

    private static Miniature With(Miniature member, params string[] gear)
    {
        member.Gear.AddRange(gear.Select(g => new Equipment { Name = g }));
        return member;
    }

    private Band Band(string factionId, string? subfactionId, params string[] troops) => new()
    {
        Name = "Prueba",
        FactionId = factionId,
        SubfactionId = subfactionId,
        Members = [.. troops.Select(t => Recruit(factionId, subfactionId, t))],
    };

    [Fact]
    public void A_piston_can_carry_two_ballistic_fists()
    {
        var piston = With(Recruit("chatarreros", null, "Pistón"), "Puño balístico");

        Assert.Null(Option(_advisor.Advise(piston, "chatarreros"), "Puño balístico").Blocked);

        piston.Gear.Add(new Equipment { Name = "Puño balístico" });
        var loadout = _advisor.Advise(piston, "chatarreros");
        Assert.Equal("Ya lleva 2 armas", Option(loadout, "Puño balístico").Blocked);
        Assert.Empty(loadout.Warnings);
        Assert.Equal(42, _costs.Calculate(piston, "chatarreros").Total);
    }

    [Fact]
    public void A_second_two_handed_weapon_of_the_same_kind_is_not_allowed()
    {
        var bruto = With(Recruit("pandilleros", null, "Bruto"), "Maza pesada");

        Assert.Equal("Ya lleva algo A dos manos", Option(_advisor.Advise(bruto, "pandilleros"), "Maza pesada").Blocked);
    }

    [Fact]
    public void Scarce_weapons_count_units_not_miniatures()
    {
        var first = With(Recruit("chatarreros", null, "Pistón"), "Puño balístico", "Puño balístico");
        var second = With(Recruit("chatarreros", null, "Pistón"), "Puño balístico");
        var third = Recruit("chatarreros", null, "Pistón");

        Assert.Equal("Escasa: ya hay 3 en la banda", Option(_advisor.Advise(third, "chatarreros", null, [first, second, third]), "Puño balístico").Blocked);
        Assert.Equal("Escasa: ya hay 3 en la banda", Option(_advisor.Advise(second, "chatarreros", null, [first, second, third]), "Puño balístico").Blocked);
    }

    [Fact]
    public void Bombs_on_one_miniature_count_once_for_scarce()
    {
        var dinamo = With(Recruit("chatarreros", null, "Dinamo"), "Bomba incendiaria x3");
        var other = With(Recruit("chatarreros", null, "Dinamo"), "Bomba incendiaria");
        var third = Recruit("chatarreros", null, "Dinamo");

        Assert.Null(Option(_advisor.Advise(third, "chatarreros", null, [dinamo, other, third]), "Bomba incendiaria").Blocked);
    }

    [Fact]
    public void A_roaring_spark_must_pick_exactly_one_vehicle()
    {
        var chispa = With(Recruit("sangre-negra", "rugientes", "Chispa rugiente"), "Pistola");
        Assert.Contains("Tiene que llevar al menos una de Vehículos del Chispa.", _advisor.Advise(chispa, "sangre-negra", "rugientes").Warnings);

        chispa.Skills.Add("Quad");
        var loadout = _advisor.Advise(chispa, "sangre-negra", "rugientes");
        Assert.Empty(loadout.Warnings);
        Assert.Equal("Solo puede llevar una de Vehículos del Chispa", Option(loadout, "Motocicleta").Blocked);
        Assert.Equal(40 + 5 + 25, _costs.Calculate(chispa, "sangre-negra", "rugientes").Total);
        Assert.Equal(-2, _modifiers.For(chispa, "sangre-negra", "rugientes")["ag"].Delta);
    }

    [Fact]
    public void Only_the_ash_buys_the_thunder_lance()
    {
        Assert.Contains(_advisor.Advise(Recruit("sangre-negra", "rugientes", "Ceniza"), "sangre-negra", "rugientes").Gear, o => o.Name == "Lanzatrueno" && o.Cost == 6);
        Assert.DoesNotContain(_advisor.Advise(Recruit("sangre-negra", "rugientes", "Chispa rugiente"), "sangre-negra", "rugientes").Gear, o => o.Name == "Lanzatrueno");
    }

    [Fact]
    public void A_scientific_subhuman_picks_one_modification_and_none_repeats_more_than_three_times()
    {
        const string V = "v-reich";
        const string Lab = "division-cientifica";
        var subhuman = Recruit(V, Lab, "Subhumano científico");
        Assert.Contains("Tiene que llevar al menos una de Modificaciones de Subhumano.", _advisor.Advise(subhuman, V, Lab).Warnings);
        Assert.DoesNotContain(_advisor.Advise(subhuman, V, Lab).Gear, o => o.Name == "Zancos");

        var others = Enumerable.Range(0, 3).Select(_ =>
        {
            var m = Recruit(V, Lab, "Subhumano científico");
            m.Skills.Add("Zancos");
            return m;
        }).ToList();
        var loadout = _advisor.Advise(subhuman, V, Lab, [.. others, subhuman]);
        Assert.Equal("Como máximo 3 en la banda", Option(loadout, "Zancos").Blocked);
        Assert.Null(Option(loadout, "Explosivos").Blocked);
    }

    [Fact]
    public void A_gorilla_buys_its_gear_and_one_unique_training()
    {
        const string S = "sangre-negra";
        const string N = "nuevos-hijos";
        var gorila = Recruit(S, N, "Gorila");
        var loadout = _advisor.Advise(gorila, S, N);

        Assert.Equal(10, Option(loadout, "Filo medio").Cost);
        Assert.Equal(15, Option(loadout, "Pura chapa").Cost);
        Assert.Contains("Tiene que llevar al menos una de Entrenamiento del Gorila.", loadout.Warnings);

        gorila.Skills.Add("Tanque");
        Assert.Equal(2, _modifiers.For(gorila, S, N)["d"].Delta);
        Assert.Equal(-1, _modifiers.For(gorila, S, N)["ag"].Delta);

        var other = Recruit(S, N, "Gorila");
        Assert.Equal("Única en la banda: ya está en otra miniatura", Option(_advisor.Advise(other, S, N, [gorila, other]), "Tanque").Blocked);
    }

    [Fact]
    public void A_psycho_killer_pays_for_its_role_and_family_is_taken_by_the_cabin_family()
    {
        const string I = "idos";
        const string S = "slashers";
        var killer = With(Recruit(I, S, "Psycho-killer"), "Filo medio");
        var loadout = _advisor.Advise(killer, I, S);

        Assert.Contains("Tiene que llevar al menos una de Papel del Psycho-killer.", loadout.Warnings);
        Assert.Equal(25, Option(loadout, "Imparable").Cost);
        Assert.Equal(15, Option(loadout, "Sobrenatural").Cost);
        Assert.Equal(5, Option(loadout, "Familia").Cost);

        var family = Recruit(I, S, "La Familia de la Cabaña");
        Assert.NotNull(Option(_advisor.Advise(killer, I, S, [killer, family]), "Familia").Blocked);
        Assert.Null(Option(_advisor.Advise(killer, I, S, [killer, family]), "Imparable").Blocked);

        killer.Skills.Add("Imparable");
        Assert.Equal(40 + 10 + 25, _costs.Calculate(killer, I, S).Total);
        Assert.Equal(1, _modifiers.For(killer, I, S)["f"].Delta);
    }

    [Fact]
    public void The_grandpa_needs_the_cabin_family_and_takes_no_personality_slot()
    {
        Assert.Empty(_composition.Check(Band("idos", "slashers", "La Familia de la Cabaña", "El Abuelo de la Cabaña", "Glotón")));
        Assert.Contains(_composition.Check(Band("idos", "slashers", "El Abuelo de la Cabaña", "Glotón")),
            i => i.Rule == "El Abuelo solo va con la Familia de la Cabaña.");
        Assert.NotEmpty(_composition.Check(Band("idos", "slashers", "La Familia de la Cabaña", "El Hombre de los Gusanos", "Glotón")));
    }

    [Fact]
    public void Each_hungover_miniature_can_buy_one_drink()
    {
        var marinero = Recruit("craabianos", "resacados", "Marinero");
        var loadout = _advisor.Advise(marinero, "craabianos", "resacados");
        Assert.Equal(8, Option(loadout, "Piña Colada «All Inclusive»").Cost);

        marinero.Skills.Add("Piña Colada «All Inclusive»");
        Assert.Equal("Solo puede llevar una de Bebidas de la carta", Option(_advisor.Advise(marinero, "craabianos", "resacados"), "Bellini de Melocotón Blanco").Blocked);
    }

    [Theory]
    [InlineData("Sombra")]
    [InlineData("Trueno")]
    [InlineData("Viento")]
    public void Outcasts_are_not_offered_hallucinogenic_herbs(string troop) =>
        Assert.DoesNotContain(_advisor.Advise(Recruit("unami", "descastados", troop), "unami", "descastados").Gear, o => o.Name == "Hierbas alucinógenas");

    [Fact]
    public void The_freak_show_has_the_saddest_rarity_and_no_rarity_beyond_three_per_band()
    {
        var bicho = Recruit("troupe", "freak-show", "Bicho raro");
        Assert.Equal(15, Option(_advisor.Advise(bicho, "troupe", "freak-show"), "Tristísimo").Cost);

        var others = Enumerable.Range(0, 3).Select(_ =>
        {
            var m = Recruit("troupe", "freak-show", "Bicho raro");
            m.Skills.Add("Faquir");
            return m;
        }).ToList();
        Assert.Equal("Como máximo 3 en la banda", Option(_advisor.Advise(bicho, "troupe", "freak-show", [.. others, bicho]), "Faquir").Blocked);
    }

    [Theory]
    [InlineData("mutardos", "macumba", "Caimanomorfo", "c", "4")]
    [InlineData("mutardos", "macumba", "Mamá Guedé", "f", "2 (4)")]
    public void Profiles_match_the_official_books(string factionId, string subfactionId, string troop, string stat, string value) =>
        Assert.Equal(value, _costs.FindTroop(troop, factionId, subfactionId)!.Stats[stat]);

    [Fact]
    public void Aberrations_of_the_beast_brotherhood_are_not_monguer()
    {
        Assert.DoesNotContain("Mónguer", _costs.FindTroop("Aberración", "idos", "hermandad-de-la-bestia")!.SpecialRules);
        Assert.Contains("Mónguer", _costs.FindTroop("Aberración", "idos")!.SpecialRules);
    }

    [Fact]
    public void Weapons_show_their_real_reload_and_fuel_numbers()
    {
        var weapons = Book.Factions.SelectMany(f => f.Subfactions.Prepend(f)).SelectMany(f => f.Weapons).ToList();

        Assert.DoesNotContain(weapons, w => w.Rules.Contains("Lentorra (X)") || w.Rules.Contains("Combustible (X)"));
    }

    [Fact]
    public void The_second_scrapper_sheet_carries_the_gear_printed_on_it()
    {
        var list = Book.FindList("chatarreros-2")!;
        var minis = _builder.FromList(list);

        Assert.All(minis, m => Assert.Empty(_advisor.Advise(m, "chatarreros", null, minis).Warnings));
        Assert.Contains(minis[0].Gear, g => g.Name == "Filo pequeño");
    }

    [Fact]
    public void Cirque_acrobats_fit_six_catapults_but_three_of_any_other_speciality()
    {
        const string T = "troupe";
        const string C = "cirque-du-no-se";
        var others = Enumerable.Range(0, 6).Select(n =>
        {
            var m = Recruit(T, C, "Acróbata");
            m.Skills.Add(n < 3 ? "Malabarista" : "Acróbata");
            return m;
        }).ToList();
        var acrobat = Recruit(T, C, "Acróbata");
        var band = new List<Miniature>([.. others, acrobat]);

        Assert.Equal("Como máximo 3 en la banda", Option(_advisor.Advise(acrobat, T, C, band), "Malabarista").Blocked);
        Assert.Null(Option(_advisor.Advise(acrobat, T, C, band), "Acróbata").Blocked);

        foreach (var m in others.Take(3))
        {
            m.Skills[0] = "Acróbata";
        }

        Assert.Equal("Como máximo 6 en la banda", Option(_advisor.Advise(acrobat, T, C, band), "Acróbata").Blocked);
    }

    [Fact]
    public void A_mutant_dawn_head_picks_one_psychic_power()
    {
        const string M = "mutardos";
        const string A = "amanecer-mutante";
        var head = Recruit(M, A, "Cabezón");
        var loadout = _advisor.Advise(head, M, A);

        Assert.Contains("Tiene que llevar al menos una de Poder del Cabezón.", loadout.Warnings);
        Assert.Equal(0, Option(loadout, "Titiritero").Cost);

        head.Skills.Add("Titiritero");
        loadout = _advisor.Advise(head, M, A);
        Assert.DoesNotContain(loadout.Warnings, w => w.Contains("Poder del Cabezón", StringComparison.Ordinal));
        Assert.NotNull(Option(loadout, "Desarme").Blocked);
    }

    [Theory]
    [InlineData("cambiapieles", "Yee naaldlooshii")]
    [InlineData("apostadores", "Croupier")]
    public void Unami_personalities_buy_tomahawks_one_by_one(string subfactionId, string troop) =>
        Assert.True(Option(_advisor.Advise(Recruit("unami", subfactionId, troop), "unami", subfactionId), "Tomahawk").Each);

    [Fact]
    public void Official_sheets_win_over_the_book_but_extra_purchases_still_warn()
    {
        foreach (var member in _builder.FromList(Book.FindList("mutardos-2")!))
        {
            Assert.Empty(_advisor.Advise(member, "mutardos").Warnings);
        }

        var penitent = _builder.FromList(Book.FindList("irradiados")!).First(m => m.Role == "Penitente");
        Assert.Empty(_advisor.Advise(penitent, "irradiados").Warnings);

        penitent.Gear.Add(new Equipment { Name = "Maza" });
        Assert.Contains(_advisor.Advise(penitent, "irradiados").Warnings, w => w.StartsWith("Lleva 3 armas", StringComparison.Ordinal));
    }

    [Fact]
    public void Poisoned_claws_already_carry_the_claws()
    {
        var mutant = Recruit("mutardos", null, "Mutante");
        mutant.Skills.AddRange(["Garras", "Corredor", "Espinas", "Garras envenenadas"]);

        Assert.DoesNotContain(_advisor.Advise(mutant, "mutardos").Warnings, w => w.Contains("Mutaciones", StringComparison.Ordinal));
        Assert.Equal(38, _costs.Calculate(mutant, "mutardos").Total);

        var other = Recruit("mutardos", null, "Mutante");
        other.Skills.Add("Garras envenenadas");
        Assert.Equal("Ya va con Garras envenenadas", Option(_advisor.Advise(other, "mutardos"), "Garras").Blocked);
    }

    [Fact]
    public void Every_official_sheet_costs_what_the_book_says()
    {
        var wrong = new List<string>();
        foreach (var list in Book.Lists)
        {
            foreach (var sheet in _builder.FromList(list))
            {
                var troop = _costs.FindTroop(sheet.Role, list.FactionId, list.SubfactionId)!;
                if (troop.Personality)
                {
                    Assert.Equal(troop.Cost, sheet.Cost);
                    continue;
                }

                var fresh = _builder.FromTroop(troop, list.FactionId);
                var left = fresh.Gear.Select(g => g.Name).ToList();
                fresh.Gear.AddRange(sheet.Gear.Where(g => !left.Remove(g.Name)).Select(g => new Equipment { Name = g.Name }));
                fresh.Gear.RemoveAll(g => left.Remove(g.Name));
                fresh.Skills.AddRange(sheet.Skills.Where(s => !fresh.Skills.Contains(s)));
                fresh.Ammo = sheet.Ammo;
                var total = _costs.Calculate(fresh, list.FactionId, list.SubfactionId).Total;
                if (total != sheet.Cost)
                {
                    wrong.Add($"{list.Id} {sheet.Name}: ficha {sheet.Cost}, libro {total}");
                }
            }
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public void The_slashers_sheet_is_a_legal_slashers_band()
    {
        var list = Book.FindList("slashers")!;
        var band = new Band { Name = "Slashers", FactionId = "idos", SubfactionId = "slashers", Members = [.. _builder.FromList(list)] };

        Assert.Equal(399, list.Cost);
        Assert.Equal(399, band.Members.Sum(m => _costs.Calculate(m, "idos", "slashers").Total));
        Assert.All(band.Members, m => Assert.Empty(_advisor.Advise(m, "idos", "slashers", band.Members).Warnings));
        Assert.Empty(_composition.Check(band));
    }
}
