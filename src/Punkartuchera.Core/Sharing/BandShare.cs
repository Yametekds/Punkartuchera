namespace Punkartuchera.Core.Sharing;

/// <summary>Cómo se pasa una banda a otro jugador.</summary>
public enum BandShare
{
    /// <summary>Para jugar contra ella: sin balas ni minis que pueden infiltrarse, y de solo lectura.</summary>
    Rival,

    /// <summary>Para copiarla: entera, y quien la recibe la guarda como suya.</summary>
    Friend,
}
