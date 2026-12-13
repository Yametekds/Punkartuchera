using Microsoft.JSInterop;

namespace Punkartuchera.UI.Services;

/// <summary>Marcas sueltas de este navegador (por ejemplo, un aviso ya cerrado) en localStorage.</summary>
public sealed class DeviceFlags(IJSRuntime js) : JsModule(js, "punkPrefs.js")
{
    public async Task<bool> IsSetAsync(string name)
    {
        var module = await Module;
        return await module.InvokeAsync<bool>("hasFlag", name);
    }

    public async Task SetAsync(string name)
    {
        var module = await Module;
        await module.InvokeVoidAsync("setFlag", name);
    }

    /// <summary>Texto guardado con <see cref="SetValueAsync"/>, o null si no hay ninguno.</summary>
    public async Task<string?> GetValueAsync(string name)
    {
        var module = await Module;
        return await module.InvokeAsync<string?>("getValue", name);
    }

    public async Task SetValueAsync(string name, string value)
    {
        var module = await Module;
        await module.InvokeVoidAsync("setValue", name, value);
    }

    /// <summary>Fecha guardada con <see cref="SetDateAsync"/>, o null si no hay ninguna.</summary>
    public async Task<DateTimeOffset?> GetDateAsync(string name)
    {
        var module = await Module;
        var value = await module.InvokeAsync<string?>("getValue", name);
        return DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var date) ? date : null;
    }

    public async Task SetDateAsync(string name, DateTimeOffset date)
    {
        var module = await Module;
        await module.InvokeVoidAsync("setValue", name, date.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }
}
