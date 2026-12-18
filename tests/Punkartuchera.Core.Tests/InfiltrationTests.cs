using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

public class InfiltrationTests
{
    private static readonly Rulebook Book = RulebookLoader.LoadEmbedded();
    private readonly UnitRules _rules = new(Book, new UnitCostCalculator(Book), new GearLookup(Book));

    [Fact]
    public void Troops_with_the_rule_or_the_bought_skill_can_infiltrate()
    {
        Assert.True(Infiltration.Has(_rules.For(new Miniature { Name = "Sonda", Role = "Sonda" }, "chatarreros")));
        Assert.True(Infiltration.Has(_rules.For(new Miniature { Name = "Gusanos", Role = "El Hombre de los Gusanos" }, "idos", "slashers")));
        Assert.False(Infiltration.Has(_rules.For(new Miniature { Name = "Dinamo", Role = "Dinamo" }, "chatarreros")));

        // Las Sondas de Carroñeros no la traen: solo con Infiltrador, y con Ajustador salen cuando quieran.
        var sonda = new Miniature { Name = "Sonda", Role = "Sonda" };
        Assert.False(Infiltration.Has(_rules.For(sonda, "chatarreros", "carroneros")));
        sonda.Skills = ["Infiltrador", "Ajustador"];
        var rules = _rules.For(sonda, "chatarreros", "carroneros");
        Assert.True(Infiltration.Has(rules));
        Assert.True(Infiltration.AnyRound(rules));
    }

    [Fact]
    public void Infiltrates_before_round_two_and_appears_from_two_to_four()
    {
        Assert.True(Infiltration.CanInfiltrate(1));
        Assert.False(Infiltration.CanInfiltrate(2));
        Assert.Equal([false, true, true, true, false, false], Enumerable.Range(1, 6).Select(Infiltration.CanAppear));
    }

    [Fact]
    public void Entry_line_carries_the_mini_name_and_never_repeats_the_last_one()
    {
        var random = new Random(7);
        int? previous = null;
        for (var i = 0; i < 200; i++)
        {
            var (index, text) = Infiltration.Line("Lucky la Sonda", random, previous);
            Assert.NotEqual(previous, index);
            Assert.Contains("Lucky la Sonda", text);
            previous = index;
        }

        Assert.All(Infiltration.Lines, l => Assert.Contains("{0}", l));
    }
}
