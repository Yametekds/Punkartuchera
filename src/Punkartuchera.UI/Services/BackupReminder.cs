using Punkartuchera.Core.Backup;

namespace Punkartuchera.UI.Services;

/// <summary>Hace la copia de seguridad y recuerda cada semana que toca hacer otra.</summary>
public sealed class BackupReminder(BackupService backups, FileSharer sharer, DeviceFlags flags)
{
    /// <summary>Fecha de la última copia sacada en este navegador.</summary>
    public const string LastFlag = "copia-ultima";

    /// <summary>Primer día en que la app vio alguna banda propia, si aún no hay copia.</summary>
    public const string SinceFlag = "copia-desde";

    /// <summary>Fecha hasta la que el aviso no se repite tras «Ahora no».</summary>
    public const string SnoozeFlag = "copia-hasta";

    /// <summary>Tiempo entre avisos.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromDays(7);

    /// <summary>Se lanza al sacar una copia, desde el aviso o desde Usuario.</summary>
    public event Action? Made;

    /// <summary>Fecha desde la que se cuenta: la última copia o, si no hay, el primer día con bandas.</summary>
    public static DateTimeOffset? CountFrom(DateTimeOffset? lastBackup, DateTimeOffset? since) => lastBackup ?? since;

    /// <summary>
    /// El aviso sale con alguna banda propia, una semana después de la última copia (o del primer día
    /// con bandas), si no está aplazado y no coincide con el aviso de beta de la primera visita.
    /// </summary>
    public static bool ShowNotice(bool betaPending, bool hasOwnBands, DateTimeOffset? countFrom, DateTimeOffset? snoozedUntil, DateTimeOffset now) =>
        !betaPending && hasOwnBands && countFrom is { } from && now - from >= Interval
        && (snoozedUntil is null || now >= snoozedUntil);

    /// <summary>Saca la copia con el menú de compartir. Null si se cancela.</summary>
    public async Task<BackupResult?> MakeAsync()
    {
        var backup = await backups.CreateAsync();
        var outcome = await sharer.ShareAsync(backup.FileName, backup.Content, "Copia de Punkartuchera",
            $"Copia de seguridad de {backup.Summary.Nickname}");
        if (outcome == ShareOutcome.Cancelled)
        {
            return null;
        }

        await flags.SetDateAsync(LastFlag, DateTimeOffset.UtcNow);
        Made?.Invoke();
        return backup;
    }

    public Task SnoozeAsync() => flags.SetDateAsync(SnoozeFlag, DateTimeOffset.UtcNow + Interval);
}
