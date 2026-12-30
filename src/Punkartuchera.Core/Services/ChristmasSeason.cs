namespace Punkartuchera.Core.Services;

/// <summary>Del 25 de diciembre al 6 de enero los logos llevan gorro y nariz roja.</summary>
public static class ChristmasSeason
{
    public static bool Includes(DateOnly date) =>
        (date.Month == 12 && date.Day >= 25) || (date.Month == 1 && date.Day <= 6);

    /// <summary>Ruta del logo que toca hoy: la variante «-navidad» en fiestas, la de siempre el resto del año.</summary>
    public static string Logo(string name, DateOnly date) =>
        $"_content/Punkartuchera.UI/img/logo/punkartuchera-{name}{(Includes(date) ? "-navidad" : "")}.svg";
}
