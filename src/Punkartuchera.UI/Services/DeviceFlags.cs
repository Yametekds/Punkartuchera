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
}
