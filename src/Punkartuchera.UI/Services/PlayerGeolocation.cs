using Microsoft.JSInterop;
using Punkartuchera.Core.Players;

namespace Punkartuchera.UI.Services;

/// <summary>Ubicación del navegador ya redondeada con <see cref="Geo.Blur"/>, o el motivo de que no la haya.</summary>
public sealed class PlayerGeolocation(IJSRuntime js) : JsModule(js, "playerGeo.js")
{
    public sealed record Result(double? Latitude, double? Longitude, string? Error);

    public async Task<Result> LocateAsync()
    {
        var module = await Module;
        var raw = await module.InvokeAsync<Result>("locate");
        if (raw.Latitude is not { } lat || raw.Longitude is not { } lon)
        {
            return raw with { Latitude = null, Longitude = null, Error = raw.Error ?? "unavailable" };
        }

        var (blurredLat, blurredLon) = Geo.Blur(lat, lon);
        return new Result(blurredLat, blurredLon, null);
    }
}
