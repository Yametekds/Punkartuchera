using Microsoft.JSInterop;

namespace Punkartuchera.UI.Services;

/// <summary>Cómo está la app en este navegador respecto a instalarla.</summary>
/// <param name="Standalone">Se ha abierto ya instalada.</param>
/// <param name="CanPrompt">El navegador permite lanzar su ventana de instalación.</param>
/// <param name="Ios">iPhone o iPad: se instala a mano desde Compartir.</param>
/// <param name="InApp">Navegador metido dentro de otra app (Instagram, Facebook…): no deja instalar.</param>
public sealed record InstallState(bool Standalone, bool CanPrompt, bool Ios, bool InApp = false)
{
    public static readonly InstallState Unknown = new(false, false, false);
}

public enum InstallOffer
{
    /// <summary>Ya está instalada o el navegador no permite ofrecerlo.</summary>
    None,

    /// <summary>Botón que abre la ventana de instalación del navegador.</summary>
    Prompt,

    /// <summary>Pasos para instalarla a mano en iPhone o iPad.</summary>
    IosSteps,

    /// <summary>iPhone o iPad dentro de otra app: hay que abrirla en Safari.</summary>
    OpenInSafari,
}

/// <summary>Ofrecer la instalación de la app (aviso y apartado de Usuario).</summary>
public sealed class AppInstall(IJSRuntime js) : JsModule(js, "punkInstall.js")
{
    /// <summary>Marca con la fecha hasta la que el aviso no se repite.</summary>
    public const string SnoozeFlag = "instalar-hasta";

    /// <summary>Días sin repetir el aviso tras «Ahora no».</summary>
    public static readonly TimeSpan SnoozeTime = TimeSpan.FromDays(30);

    private DotNetObjectReference<AppInstall>? _self;

    /// <summary>Cambia cuando el navegador permite o deja de permitir instalar.</summary>
    public event Action<InstallState>? Changed;

    public static InstallOffer OfferFor(InstallState state) =>
        state.Standalone ? InstallOffer.None
        : state.CanPrompt ? InstallOffer.Prompt
        : state.Ios ? (state.InApp ? InstallOffer.OpenInSafari : InstallOffer.IosSteps)
        : InstallOffer.None;

    /// <summary>
    /// El aviso sale si hay algo que ofrecer, no se ha aplazado y no coincide con el aviso de beta
    /// (la primera visita ya trae uno: el de instalar espera a la siguiente).
    /// </summary>
    public static bool ShowNotice(InstallState state, bool betaPending, DateTimeOffset? snoozedUntil, DateTimeOffset now) =>
        OfferFor(state) != InstallOffer.None && !betaPending && (snoozedUntil is null || now >= snoozedUntil);

    public async Task<InstallState> GetStateAsync()
    {
        var module = await Module;
        if (_self is null)
        {
            _self = DotNetObjectReference.Create(this);
            await module.InvokeVoidAsync("watch", _self);
        }

        return await module.InvokeAsync<InstallState?>("state") ?? InstallState.Unknown;
    }

    /// <summary>Abre la ventana de instalación del navegador. True si se ha instalado.</summary>
    public async Task<bool> PromptAsync()
    {
        var module = await Module;
        return await module.InvokeAsync<string?>("prompt") == "accepted";
    }

    [JSInvokable]
    public void OnInstallChanged(InstallState state) => Changed?.Invoke(state);

    protected override async Task OnDisposingAsync(IJSObjectReference jsModule)
    {
        await jsModule.InvokeVoidAsync("unwatch");
        _self?.Dispose();
    }
}
