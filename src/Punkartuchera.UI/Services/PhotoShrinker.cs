using Microsoft.JSInterop;
using Punkartuchera.Core.Storage;

namespace Punkartuchera.UI.Services;

/// <summary>Reduce fotos en el navegador para mandarlas al rival en las partidas en línea.</summary>
public sealed class PhotoShrinker(IJSRuntime js) : JsModule(js, "photoShrink.js"), IPhotoShrinker
{
    public async Task<byte[]?> ShrinkAsync(byte[] data, string contentType, int maxSide, double quality, CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await Module;
            return await module.InvokeAsync<byte[]?>("shrink", cancellationToken, data, contentType, maxSide, quality);
        }
        catch (JSException)
        {
            return null;
        }
    }
}
