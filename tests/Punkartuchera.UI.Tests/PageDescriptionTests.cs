using Punkartuchera.UI.Components;

namespace Punkartuchera.UI.Tests;

public class PageDescriptionTests
{
    [Fact]
    public void Leaves_short_text_alone()
    {
        Assert.Equal("Reglas de Punkapocalyptic.", PageDescription.Short("  Reglas de Punkapocalyptic. "));
    }

    [Fact]
    public void Cuts_at_the_last_whole_sentence_that_fits()
    {
        var first = new string('a', 100) + ".";
        var text = first + " " + new string('b', 80) + ".";

        Assert.Equal(first, PageDescription.Short(text));
    }

    [Fact]
    public void Cuts_at_a_word_when_no_sentence_fits()
    {
        var text = string.Join(' ', Enumerable.Repeat("palabra", 40));

        var result = PageDescription.Short(text);

        Assert.True(result.Length <= PageDescription.MaxLength);
        Assert.EndsWith("palabra…", result, StringComparison.Ordinal);
    }
}
