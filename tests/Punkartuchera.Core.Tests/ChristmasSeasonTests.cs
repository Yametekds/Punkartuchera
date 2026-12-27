using Punkartuchera.Core.Services;

namespace Punkartuchera.Core.Tests;

public class ChristmasSeasonTests
{
    [Theory]
    [InlineData(2026, 12, 24, false)]
    [InlineData(2026, 12, 25, true)]
    [InlineData(2026, 12, 31, true)]
    [InlineData(2027, 1, 1, true)]
    [InlineData(2027, 1, 6, true)]
    [InlineData(2027, 1, 7, false)]
    [InlineData(2027, 6, 15, false)]
    public void Solo_entre_navidad_y_reyes(int year, int month, int day, bool expected)
    {
        Assert.Equal(expected, ChristmasSeason.Includes(new DateOnly(year, month, day)));
    }

    [Fact]
    public void El_logo_cambia_de_fichero_en_fiestas()
    {
        Assert.Equal("_content/Punkartuchera.UI/img/logo/punkartuchera-isotipo-navidad.svg", ChristmasSeason.Logo("isotipo", new DateOnly(2026, 12, 27)));
        Assert.Equal("_content/Punkartuchera.UI/img/logo/punkartuchera-isotipo.svg", ChristmasSeason.Logo("isotipo", new DateOnly(2027, 1, 7)));
    }
}
