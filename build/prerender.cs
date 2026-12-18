// Prerenderiza las páginas públicas (portada, reglas, facciones, misiones, mapas, tutoriales) a HTML estático.
//
// La app se pinta en el navegador con WebAssembly, así que el index.html publicado viene vacío
// y un buscador que no ejecute la app no ve nada que indexar. Este script pinta cada página
// pública con los mismos componentes de la app y la guarda como archivo .html con el contenido
// ya dentro, su título, su descripción, la dirección canónica y los datos Open Graph. Al cargar,
// la app arranca encima igual que siempre y sustituye ese contenido por el interactivo.
//
// También escribe sitemap.xml y robots.txt, añade Open Graph al index.html y actualiza su
// huella en service-worker-assets.js (si no coincide, el service worker no se instala). Deja
// además una copia del index.html, carcasa.html, que es la que guarda el service worker.
//
// La portada se guarda en inicio.html con su dirección canónica; en la raíz del dominio,
// _redirects hace que Cloudflare Pages la sirva en / (el index.html sigue siendo el de las
// demás rutas). Cada página lleva sus migas de pan (schema.org) a partir de los h1.
//
// Las páginas se guardan planas (reglas.html, reglas/faccion/chatarreros.html): tanto
// GitHub Pages como Cloudflare Pages sirven /reglas desde reglas.html sin redirigir.
//
// Uso: dotnet run build/prerender.cs -- <carpeta wwwroot publicada> <dirección pública del sitio> [--base <ruta>]
//
// La dirección del sitio es la canónica: la que sale en Google, en el sitemap y al compartir.
// --base es la ruta donde está alojada esta copia, si no coincide con la de la dirección
// canónica (por ejemplo, la copia de GitHub Pages en /Punkartuchera/ cuando la canónica es
// el dominio propio).
// Ejemplo: dotnet run build/prerender.cs -- publish/wwwroot https://yametekds.github.io/Punkartuchera

#:project ../src/Punkartuchera.UI/Punkartuchera.UI.csproj
#:property PublishAot=false

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Punkartuchera.Core.Missions;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Storage;
using Punkartuchera.Core.Tutorials;
using Punkartuchera.UI;
using Punkartuchera.UI.Layout;
using Punkartuchera.UI.Pages;
using Punkartuchera.UI.Pages.Bands;
using Punkartuchera.UI.Pages.Mapa;
using Punkartuchera.UI.Pages.Misiones;
using Punkartuchera.UI.Pages.Rules;
using Punkartuchera.UI.Pages.Torneo;
using Punkartuchera.UI.Pages.Tutoriales;

if (args.Length is not (2 or 4) || (args.Length == 4 && args[2] != "--base")
    || !Uri.TryCreate(args[1].TrimEnd('/') + "/", UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps)
{
    Console.Error.WriteLine("Uso: dotnet run build/prerender.cs -- <wwwroot> <https://dirección-del-sitio> [--base <ruta>]");
    return 1;
}

var basePath = args.Length == 4 ? "/" + args[3].Trim('/') + "/" : site.AbsolutePath;
basePath = basePath == "//" ? "/" : basePath;

var root = Path.GetFullPath(args[0]);
var indexPath = Path.Combine(root, "index.html");
var template = File.ReadAllText(indexPath);

var services = new ServiceCollection()
    .AddPunkartucheraUi()
    .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
    .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
    .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
    .AddScoped<NavigationManager, StaticNavigationManager>()
    .AddScoped<IJSRuntime, NoJsRuntime>()
    .AddScoped<INavigationInterception, NoNavigationInterception>()
    .AddScoped<IScrollToLocationHash, NoScrollToLocationHash>()
    .AddScoped<IErrorBoundaryLogger, FailingErrorBoundaryLogger>()
    // La portada lista las bandas guardadas: aquí no hay ninguna, como en la primera visita.
    .AddScoped<IBandRepository, InMemoryBandRepository>()
    // [SupplyParameterFromQuery]: lo que viene en la dirección (?codigo=… del generador de mapas).
    .AddSupplyValueFromQueryProvider()
    .BuildServiceProvider();

var book = services.GetRequiredService<Rulebook>();
var pages = PublicPages(book).ToList();
// Archivo de la portada prerenderizada (la raíz del sitio).
const string HomeFile = "inicio";
const string ShellFile = "carcasa.html";
var sitemap = new List<string>();
var results = new List<(PublicPage Page, Rendered Rendered)>();

foreach (var page in pages)
{
    var rendered = await RenderAt(services, site, page, page.Path);
    if (rendered.Redirected is { } target && page.FollowQuery && IsSamePathWithQuery(site, page.Path, target))
    {
        // El generador de mapas se abre siempre con un mapa en la dirección: se pinta ese.
        rendered = await RenderAt(services, site, page, site.MakeRelativeUri(new Uri(target)).ToString());
    }

    if (rendered.Redirected is { } redirected)
    {
        Console.Error.WriteLine($"{page.Path}: la página redirige a {redirected}, no se puede prerenderizar.");
        return 1;
    }

    results.Add((page, rendered.Page));
}

// Nombre corto de cada página (su h1), para las migas de pan.
var names = results.ToDictionary(r => r.Page.Path, r => Heading(r.Rendered.Body));

foreach (var (page, rendered) in results)
{
    var html = Page(template, site, basePath, page.Path, rendered, Breadcrumbs(site, page.Path, names));
    if (page.Path.Length == 0)
    {
        html = html.Replace("</head>", StructuredData(site, PageDescriptionOf(rendered)) + "</head>", StringComparison.Ordinal);
    }

    var file = Path.Combine(root, (page.Path.Length == 0 ? HomeFile : page.Path).Replace('/', Path.DirectorySeparatorChar) + ".html");
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, html);
    sitemap.Add(page.Path);
}

// La portada prerenderizada solo se sirve en la raíz: el index.html sigue siendo el de todas las
// demás rutas. Cloudflare Pages lo hace con _redirects (200 = sirve el archivo sin redirigir);
// en un subdirectorio (GitHub Pages) no hay forma y la raíz sigue con el index.html.
if (basePath == "/")
{
    File.WriteAllText(Path.Combine(root, "_redirects"), $"/ /{HomeFile} 200\n");
}

// La portada también es la que sirve las rutas sin prerenderizar (bandas, partida, mapa…), así
// que su contenido no se toca ni lleva dirección canónica (todas esas rutas dirían ser la portada):
// solo Open Graph y los datos estructurados, para que el enlace se vea bien al compartirlo y el
// buscador sepa qué es.
var title = Regex.Match(template, "<title>(.*?)</title>").Groups[1].Value;
var description = Regex.Match(template, """<meta name="description" content="([^"]*)" />""").Groups[1].Value;
File.WriteAllText(indexPath, template.Replace("</head>", Social(site, string.Empty, WebUtility.HtmlDecode(title), WebUtility.HtmlDecode(description), canonical: false) + StructuredData(site, WebUtility.HtmlDecode(description)) + "</head>"));
UpdateServiceWorkerHash(root, "index.html");

// Copia del index.html para el service worker, que abre con ella cualquier ruta sin conexión.
// Del index.html no se puede fiar: Cloudflare Pages redirige /index.html a /, donde sirve la portada.
File.Copy(indexPath, Path.Combine(root, ShellFile), overwrite: true);
AddServiceWorkerAsset(root, ShellFile);

XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
// Sin fecha de modificación: cada publicación las regeneraría todas y Google deja de hacerle caso.
var urlset = new XDocument(new XElement(ns + "urlset", sitemap.Select(path =>
    new XElement(ns + "url", new XElement(ns + "loc", new Uri(site, path).AbsoluteUri)))));
using (var writer = System.Xml.XmlWriter.Create(Path.Combine(root, "sitemap.xml"), new() { Encoding = new UTF8Encoding(false), Indent = true }))
{
    urlset.Save(writer);
}

// Las rutas de bandas, partidas, campañas y torneos solo tienen datos guardados en el navegador de cada uno.
File.WriteAllText(Path.Combine(root, "robots.txt"), $"""
    User-agent: *
    Disallow: {site.AbsolutePath}bandas/
    Disallow: {site.AbsolutePath}partida
    Disallow: {site.AbsolutePath}campanas
    Disallow: {site.AbsolutePath}usuario
    Disallow: {site.AbsolutePath}torneo/
    Disallow: {site.AbsolutePath}carcasa
    Allow: {site.AbsolutePath}torneo/reglas

    Sitemap: {new Uri(site, "sitemap.xml").AbsoluteUri}

    """);

Console.WriteLine($"{pages.Count} páginas prerenderizadas, sitemap.xml y robots.txt para {site}");
return 0;

// Páginas con contenido igual para todo el mundo: lo que tiene sentido que encuentre un buscador.
static IEnumerable<PublicPage> PublicPages(Rulebook book)
{
    yield return new(string.Empty, typeof(BandList));
    yield return new("mapa", typeof(MapPage), FollowQuery: true);
    yield return new("reglas", typeof(RulesHome));
    yield return new("reglas/basicas", typeof(RulesBasics));
    yield return new("reglas/especiales", typeof(RulesSpecial));
    yield return new("reglas/equipo", typeof(RulesGear));
    yield return new("torneo/reglas", typeof(TournamentRules));
    yield return new("misiones", typeof(MissionsPage));
    foreach (var mission in MissionCatalog.All)
    {
        yield return new($"misiones/{mission.Id}", typeof(MissionPage), new() { ["Id"] = mission.Id });
    }

    yield return new("tutoriales", typeof(TutorialHome));
    foreach (var tutorial in TutorialCatalog.All)
    {
        yield return new($"tutoriales/{tutorial.Id}", typeof(TutorialPage), new() { ["Id"] = tutorial.Id });
    }

    foreach (var faction in book.Factions)
    {
        // La pestaña de reglas es la de entrada (sin pestaña en la dirección).
        yield return new($"reglas/faccion/{faction.Id}", typeof(RulesFaction), new() { ["Id"] = faction.Id });
        string[] tabs = faction.Subfactions.Count > 0 ? ["miembros", "equipo", "subfacciones"] : ["miembros", "equipo"];
        foreach (var tab in tabs)
        {
            yield return new($"reglas/faccion/{faction.Id}/{tab}", typeof(RulesFaction), new() { ["Id"] = faction.Id, ["Tab"] = tab });
        }

        foreach (var subfaction in faction.Subfactions)
        {
            yield return new($"reglas/faccion/{faction.Id}/subfaccion/{subfaction.Id}", typeof(RulesSubfaction),
                new() { ["Id"] = faction.Id, ["SubId"] = subfaction.Id });
        }
    }
}

static async Task<(Rendered Page, string? Redirected)> RenderAt(IServiceProvider services, Uri site, PublicPage page, string address)
{
    await using var scope = services.CreateAsyncScope();
    var navigation = (StaticNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>();
    navigation.Start(site, address);
    var rendered = await Render(scope.ServiceProvider, page);
    return (rendered, navigation.Redirected);
}

static bool IsSamePathWithQuery(Uri site, string path, string target)
{
    var uri = new Uri(new Uri(site, path), target);
    return uri.AbsolutePath == new Uri(site, path).AbsolutePath && uri.Query.Length > 1;
}

// Texto del primer h1 de la página.
static string Heading(string body)
{
    var match = Regex.Match(body, "<h1[^>]*>(.*?)</h1>", RegexOptions.Singleline);
    return match.Success ? WebUtility.HtmlDecode(Regex.Replace(match.Groups[1].Value, "<[^>]+>", string.Empty)).Trim() : string.Empty;
}

static string PageDescriptionOf(Rendered rendered) =>
    WebUtility.HtmlDecode(Regex.Match(rendered.Head, """<meta name="description" content="([^"]*)"\s*/?>""").Groups[1].Value);

// Migas de pan (schema.org) con las páginas que hay por encima de esta: Reglas › Facción › Subfacción.
static string Breadcrumbs(Uri site, string path, IReadOnlyDictionary<string, string> names)
{
    if (path.Length == 0)
    {
        return string.Empty;
    }

    var segments = path.Split('/');
    var trail = Enumerable.Range(1, segments.Length)
        .Select(n => string.Join('/', segments.Take(n)))
        .Where(p => names.TryGetValue(p, out var name) && name.Length > 0)
        .Select((p, i) => new Dictionary<string, object>
        {
            ["@type"] = "ListItem",
            ["position"] = i + 2,
            ["name"] = names[p],
            ["item"] = new Uri(site, p).AbsoluteUri,
        })
        .Prepend(new Dictionary<string, object> { ["@type"] = "ListItem", ["position"] = 1, ["name"] = "Punkartuchera", ["item"] = site.AbsoluteUri })
        .ToList();

    return trail.Count < 2 ? string.Empty : JsonLd(new Dictionary<string, object>
    {
        ["@context"] = "https://schema.org",
        ["@type"] = "BreadcrumbList",
        ["itemListElement"] = trail,
    });
}

// Pinta la página dentro del diseño de la app y recoge lo que deja en el <head> (título y descripción).
static async Task<Rendered> Render(IServiceProvider provider, PublicPage page)
{
    await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
    return await renderer.Dispatcher.InvokeAsync(async () =>
    {
        var routeData = new RouteData(page.Component, page.Parameters ?? []);
        var body = await renderer.RenderComponentAsync<RouteView>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(RouteView.RouteData)] = routeData,
            [nameof(RouteView.DefaultLayout)] = typeof(MainLayout),
        }));
        var head = await renderer.RenderComponentAsync<HeadOutlet>();
        return new Rendered(head.ToHtmlString(), body.ToHtmlString());
    });
}

static string Page(string template, Uri site, string basePath, string path, Rendered rendered, string breadcrumbs)
{
    var title = Regex.Match(rendered.Head, "<title>(.*?)</title>", RegexOptions.Singleline);
    var description = Regex.Match(rendered.Head, """<meta name="description" content="([^"]*)"\s*/?>""");
    if (!title.Success || !description.Success)
    {
        throw new InvalidOperationException($"{path}: le falta <PageTitle> o <PageDescription>.");
    }

    var pageTitle = WebUtility.HtmlDecode(title.Groups[1].Value);
    var pageDescription = WebUtility.HtmlDecode(description.Groups[1].Value);
    var html = Replace(template, "<title>.*?</title>", $"<title>{Text(pageTitle)}</title>");
    html = Replace(html, """<meta name="description" content="[^"]*" />""", $"""<meta name="description" content="{Text(pageDescription)}" />""");
    // Los enlaces de la app son relativos a la base: en un subdirectorio (GitHub Pages) tiene que ir ya
    // bien puesta para quien lea el HTML sin ejecutar el script que la ajusta.
    html = html.Replace("""<base href="/" />""", $"""<base href="{basePath}" />""", StringComparison.Ordinal);
    html = html.Replace("</head>", Social(site, path, pageTitle, pageDescription) + breadcrumbs + "</head>", StringComparison.Ordinal);
    // El contenido sustituye a la chapa de carga, que se queda para las rutas sin prerenderizar.
    return Replace(html, """<div id="app">.*?</div>\s*(?=<div id="blazor-error-ui">)""", $"<div id=\"app\">{rendered.Body}</div>\n\n    ");
}

static string Replace(string html, string pattern, string replacement)
{
    var match = Regex.Match(html, pattern, RegexOptions.Singleline);
    if (!match.Success)
    {
        throw new InvalidOperationException($"No encuentro {pattern} en el index.html.");
    }

    return string.Concat(html.AsSpan(0, match.Index), replacement, html.AsSpan(match.Index + match.Length));
}

// Dirección canónica y vista previa al compartir el enlace (WhatsApp, Telegram, Discord, redes).
static string Social(Uri site, string path, string title, string description, bool canonical = true)
{
    var url = new Uri(site, path).AbsoluteUri;
    // og-image.jpg: 1200 × 630, el tamaño de la vista previa grande en redes y mensajería.
    var image = new Uri(site, "og-image.jpg").AbsoluteUri;
    var link = canonical ? $"""    <link rel="canonical" href="{Text(url)}" />""" + "\n" : string.Empty;
    return link + $"""
            <meta property="og:type" content="website" />
            <meta property="og:site_name" content="Punkartuchera" />
            <meta property="og:locale" content="es_ES" />
            <meta property="og:title" content="{Text(title)}" />
            <meta property="og:description" content="{Text(description)}" />
            <meta property="og:url" content="{Text(url)}" />
            <meta property="og:image" content="{Text(image)}" />
            <meta property="og:image:width" content="1200" />
            <meta property="og:image:height" content="630" />
            <meta property="og:image:alt" content="Punkartuchera, gestor de bandas de Punkapocalyptic" />
            <meta name="twitter:card" content="summary_large_image" />

        """;
}

// Escapa solo lo imprescindible para texto y atributos: las tildes y eñes se quedan legibles.
static string Text(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
    .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

// Ficha de la app para los buscadores (schema.org). No se ejecuta, así que la CSP no la bloquea.
static string StructuredData(Uri site, string description)
{
    // WebSite hace que Google enseñe «Punkartuchera» como nombre del sitio en los resultados.
    return JsonLd(new Dictionary<string, object>
    {
        ["@context"] = "https://schema.org",
        ["@graph"] = new object[]
        {
            new Dictionary<string, object>
            {
                ["@type"] = "WebSite",
                ["name"] = "Punkartuchera",
                ["alternateName"] = "Gestor de bandas de Punkapocalyptic",
                ["url"] = site.AbsoluteUri,
                ["inLanguage"] = "es",
            },
            new Dictionary<string, object>
            {
                ["@type"] = "WebApplication",
                ["name"] = "Punkartuchera",
                ["url"] = site.AbsoluteUri,
                ["description"] = description,
                ["applicationCategory"] = "GameApplication",
                ["operatingSystem"] = "Cualquiera con navegador",
                ["inLanguage"] = "es",
                ["isAccessibleForFree"] = true,
                ["offers"] = new Dictionary<string, object> { ["@type"] = "Offer", ["price"] = "0", ["priceCurrency"] = "EUR" },
            },
        },
    });
}

// Datos estructurados en un <script type="application/ld+json">. No se ejecuta, así que la CSP no lo bloquea.
static string JsonLd(Dictionary<string, object> data)
{
    var json = System.Text.Json.JsonSerializer.Serialize(data, JsonLdOptions.Value);
    return $"""    <script type="application/ld+json">{json.Replace("</", "<\\/", StringComparison.Ordinal)}</script>""" + "\n";
}

// El service worker descarga los archivos comprobando su huella: si el index.html cambia después
// de publicar y la huella no, la instalación falla.
static void UpdateServiceWorkerHash(string root, string file)
{
    var manifestPath = Path.Combine(root, "service-worker-assets.js");
    if (!File.Exists(manifestPath))
    {
        return;
    }

    var hash = "sha256-" + Convert.ToBase64String(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, file))));
    var manifest = File.ReadAllText(manifestPath);
    var pattern = $"""("hash":\s*")[^"]+("\s*,\s*"url":\s*"{Regex.Escape(file)}")""";
    if (!Regex.IsMatch(manifest, pattern))
    {
        throw new InvalidOperationException($"No encuentro {file} en service-worker-assets.js.");
    }

    File.WriteAllText(manifestPath, Regex.Replace(manifest, pattern, m => m.Groups[1].Value + hash + m.Groups[2].Value));
}

// Añade un archivo a la lista del service worker, detrás del index.html, con su huella.
static void AddServiceWorkerAsset(string root, string file)
{
    var manifestPath = Path.Combine(root, "service-worker-assets.js");
    if (!File.Exists(manifestPath))
    {
        return;
    }

    var manifest = File.ReadAllText(manifestPath);
    if (manifest.Contains($"\"url\": \"{file}\"", StringComparison.Ordinal))
    {
        UpdateServiceWorkerHash(root, file);
        return;
    }

    var index = Regex.Match(manifest, """\{\s*"hash":\s*"[^"]+"\s*,\s*"url":\s*"index\.html"\s*\}""");
    if (!index.Success)
    {
        throw new InvalidOperationException("No encuentro index.html en service-worker-assets.js.");
    }

    var hash = "sha256-" + Convert.ToBase64String(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, file))));
    var entry = $$"""{"hash": "{{hash}}", "url": "{{file}}"}""";
    File.WriteAllText(manifestPath, manifest.Insert(index.Index + index.Length, ",\n    " + entry));
}

/// <param name="FollowQuery">La página se abre siempre con datos en la dirección (?codigo=…): se pinta con los que pone.</param>
sealed record PublicPage(string Path, Type Component, Dictionary<string, object?>? Parameters = null, bool FollowQuery = false);

sealed record Rendered(string Head, string Body);

/// <summary>Navegación fija en la dirección de la página; si la página intenta ir a otra, se apunta.</summary>
sealed class StaticNavigationManager : NavigationManager
{
    public string? Redirected { get; private set; }

    public void Start(Uri site, string path) => Initialize(site.AbsoluteUri, new Uri(site, path).AbsoluteUri);

    protected override void NavigateToCore(string uri, NavigationOptions options) => Redirected = uri;
}

/// <summary>
/// Sin navegador no hay JavaScript: las llamadas devuelven el valor por defecto, como si no hubiera
/// nada guardado (sin bandas, sin partida en marcha).
/// </summary>
sealed class NoJsRuntime : IJSRuntime
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => Nothing<TValue>();

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => Nothing<TValue>();

    // Los módulos importados (import) devuelven otro objeto igual de mudo.
    internal static ValueTask<TValue> Nothing<TValue>() =>
        ValueTask.FromResult(typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)new NoJsObject() : default!);
}

sealed class NoJsObject : IJSObjectReference
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => NoJsRuntime.Nothing<TValue>();

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => NoJsRuntime.Nothing<TValue>();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Si una página revienta, la app enseña «Esto ha petado»: eso no se publica.</summary>
sealed class FailingErrorBoundaryLogger : IErrorBoundaryLogger
{
    public ValueTask LogErrorAsync(Exception exception) => throw new InvalidOperationException("La página ha petado al prerenderizarla.", exception);
}

sealed class NoNavigationInterception : INavigationInterception
{
    public Task EnableNavigationInterceptionAsync() => Task.CompletedTask;
}

sealed class NoScrollToLocationHash : IScrollToLocationHash
{
    public Task RefreshScrollPositionForHash(string locationAbsoluteUri) => Task.CompletedTask;
}

static class JsonLdOptions
{
    public static readonly System.Text.Json.JsonSerializerOptions Value = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
