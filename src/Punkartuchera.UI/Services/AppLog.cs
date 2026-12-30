using Microsoft.Extensions.Logging;

namespace Punkartuchera.UI.Services;

/// <summary>Mensajes del registro de la app, con su plantilla preparada una sola vez.</summary>
internal static partial class AppLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "{What} que no se puede leer ({Length} caracteres): se deja fuera.")]
    public static partial void UnreadableSaved(this ILogger logger, Exception exception, string what, int length);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Perfil guardado que no se puede leer: se usan los valores de serie.")]
    public static partial void UnreadableProfile(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo guardar la foto de la partida")]
    public static partial void MatchPhotoNotSaved(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudieron guardar las notas de la partida")]
    public static partial void MatchNotesNotSaved(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo abrir la foto")]
    public static partial void PhotoNotOpened(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo guardar la foto")]
    public static partial void PhotoNotSaved(this ILogger logger, Exception exception);
}
