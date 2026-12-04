using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

public class AgilityOrderTests
{
    [Fact]
    public void Ordena_de_mayor_a_menor_agilidad()
    {
        Assert.Equal([1, 2, 0], AgilityOrder.Sort([3, 5, 4]));
    }

    [Fact]
    public void Los_empates_conservan_el_orden_de_la_banda()
    {
        Assert.Equal([1, 0, 3, 2], AgilityOrder.Sort([4, 5, 2, 4]));
    }

    [Fact]
    public void Sin_agilidad_va_al_final()
    {
        Assert.Equal([1, 2, 0, 3], AgilityOrder.Sort([null, 1, 0, null]));
    }

    [Fact]
    public void La_agilidad_cuenta_los_cambios_fijos_del_equipo()
    {
        var mini = new Miniature { Stats = { ["ag"] = 4 } };
        Assert.Equal(3, AgilityOrder.Of(mini, new StatAdjustment(-1, -1, ["Armadura pesada (Armatoste)"])));
        Assert.Equal(4, AgilityOrder.Of(mini, new StatAdjustment(-1, 0, ["Armadura pesada (Armatoste)"])));
        Assert.Equal(4, AgilityOrder.Of(mini, null));
    }

    [Fact]
    public void Sin_ficha_o_sin_atributo_no_hay_agilidad()
    {
        Assert.Null(AgilityOrder.Of(null, null));
        Assert.Null(AgilityOrder.Of(new Miniature(), null));
    }

    [Fact]
    public void Nunca_baja_de_cero()
    {
        var mini = new Miniature { Stats = { ["ag"] = 0 } };
        Assert.Equal(0, AgilityOrder.Of(mini, new StatAdjustment(-1, -1, ["x"])));
    }
}
