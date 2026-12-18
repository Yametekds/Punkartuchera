// Añade la política de seguridad de contenido (CSP) al index.html publicado.
//
// Los scripts en línea del index.html (el que ajusta la base, el mapa de importación que
// genera la compilación y el registro del service worker) se autorizan uno a uno por su hash
// SHA-256: cualquier otro script en línea, por ejemplo uno inyectado, el navegador no lo ejecuta.
//
// Si junto al index.html hay un appsettings.json con Relay:BaseUrl (el relé de partidas en
// línea), se permite conectar con ese origen por HTTPS y por WebSocket.
//
// Dos formas de entregarla:
//   - Sin opciones, en una etiqueta <meta http-equiv="Content-Security-Policy"> dentro de cada
//     .html (GitHub Pages no deja configurar cabeceras HTTP).
//   - Con --headers <archivo>, en un archivo _headers de Cloudflare Pages, que la manda como
//     cabecera HTTP junto a otras de seguridad. Como cabecera admite además frame-ancestors,
//     que impide meter la app en un iframe de otra web.
//
// Uso: dotnet run build/csp.cs -- [--headers <ruta a _headers>] <index.html> [más archivos .html]

using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;

string? headersPath = null;
var pages = new List<string>();
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--headers" && i + 1 < args.Length)
    {
        headersPath = args[++i];
    }
    else
    {
        pages.Add(args[i]);
    }
}

if (pages.Count == 0)
{
    Console.Error.WriteLine("Uso: dotnet run build/csp.cs -- [--headers <_headers>] <index.html> [...]");
    return 1;
}

if (headersPath is not null)
{
    // Una sola política para todo el sitio: autoriza los scripts en línea de todas las páginas.
    var htmls = pages.Select(File.ReadAllText).ToList();
    if (htmls.Any(h => h.Contains("Content-Security-Policy", StringComparison.Ordinal)))
    {
        Console.Error.WriteLine("Alguna página ya trae la CSP en un meta: con --headers va solo en la cabecera.");
        return 1;
    }

    var policy = Policy(htmls.SelectMany(InlineScriptHashes).Distinct().ToList(), RelayOrigin(pages[0]), asHeader: true);
    File.WriteAllText(headersPath, $"""
        # Cabeceras de Cloudflare Pages. Lo genera build/csp.cs al publicar: no se edita a mano.
        /*
          Content-Security-Policy: {policy}
          X-Content-Type-Options: nosniff
          X-Frame-Options: DENY
          Referrer-Policy: strict-origin-when-cross-origin
          Permissions-Policy: camera=(self), microphone=(), geolocation=(self), payment=(), usb=()
          Cross-Origin-Opener-Policy: same-origin

        # Todo lo de _framework lleva la huella en el nombre: si cambia, cambia la dirección.
        /_framework/*
          Cache-Control: public, max-age=31536000, immutable

        # El service worker y su lista de archivos se comprueban siempre, así las versiones nuevas llegan enseguida.
        /service-worker.js
          Cache-Control: no-cache
        /service-worker-assets.js
          Cache-Control: no-cache

        """.ReplaceLineEndings("\n"));
    Console.WriteLine($"{headersPath}: CSP en cabecera para {pages.Count} página(s).");
    return 0;
}

foreach (var path in pages)
{
    var html = File.ReadAllText(path);
    if (html.Contains("Content-Security-Policy", StringComparison.Ordinal))
    {
        Console.WriteLine($"{path}: ya tiene CSP, no se toca.");
        continue;
    }

    var hashes = InlineScriptHashes(html).ToList();
    var meta = $"""<meta http-equiv="Content-Security-Policy" content="{Policy(hashes, RelayOrigin(path), asHeader: false)}" />""";
    var charset = Regex.Match(html, @"<meta charset=[^>]*>");
    if (!charset.Success)
    {
        Console.Error.WriteLine($"{path}: no encuentro <meta charset>, no sé dónde ponerla.");
        return 1;
    }

    // Justo después del charset, antes de cualquier script o estilo.
    html = html.Insert(charset.Index + charset.Length, "\n    " + meta);
    File.WriteAllText(path, html);
    Console.WriteLine($"{path}: CSP añadida ({hashes.Count} scripts en línea autorizados).");
}

return 0;

// Hash de cada script en línea, calculado sobre el texto exacto entre <script> y </script>.
static IEnumerable<string> InlineScriptHashes(string html) =>
    Regex.Matches(html, @"<script(?![^>]*\bsrc=)[^>]*>(.*?)</script>", RegexOptions.Singleline)
        .Select(m => m.Groups[1].Value)
        .Where(body => body.Trim().Length > 0)
        .Select(body => $"'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(body)))}'")
        .Distinct();

static string Policy(IReadOnlyList<string> hashes, Uri? relay, bool asHeader)
{
    // Las fotos oficiales también: el service worker las descarga para guardarlas y verlas sin conexión.
    var connect = new List<string> { "'self'", "https://www.badrollgames.com", "https://badrollgames.com" };
    if (relay is not null)
    {
        // HTTP para crear, entrar y salir; WebSocket (wss:// o ws:// en local) para la partida.
        connect.AddRange([relay.GetLeftPart(UriPartial.Authority), new UriBuilder(relay) { Scheme = relay.Scheme == "https" ? "wss" : "ws" }.Uri.GetLeftPart(UriPartial.Authority)]);
    }

    List<string> policy =
    [
        "default-src 'self'",
        // 'wasm-unsafe-eval' deja compilar WebAssembly (lo necesita .NET) sin permitir eval() de JavaScript.
        $"script-src 'self' 'wasm-unsafe-eval' {string.Join(' ', hashes)}",
        // Los componentes usan atributos style; las hojas externas solo de aquí y de Google Fonts.
        "style-src 'self' 'unsafe-inline'",
        "font-src 'self'",
        // data: y blob: para las fotos guardadas y el encuadre; la tienda oficial para las fotos de las miniaturas.
        // La tienda redirige www.badrollgames.com a badrollgames.com: hacen falta las dos.
        "img-src 'self' data: blob: https://www.badrollgames.com https://badrollgames.com",
        "media-src 'self' blob:",
        $"connect-src {string.Join(' ', connect)}",
        "worker-src 'self'",
        "manifest-src 'self'",
        "object-src 'none'",
        "base-uri 'self'",
        "form-action 'self'",
    ];

    if (asHeader)
    {
        // Solo vale en cabecera: en un meta el navegador la ignora.
        policy.Add("frame-ancestors 'none'");
    }

    return string.Join("; ", policy);
}

// Dirección del relé configurado en el appsettings.json junto a la página, o null si no hay.
static Uri? RelayOrigin(string htmlPath)
{
    var appSettingsPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(htmlPath))!, "appsettings.json");
    if (!File.Exists(appSettingsPath))
    {
        return null;
    }

    using var json = JsonDocument.Parse(File.ReadAllText(appSettingsPath));
    return json.RootElement.TryGetProperty("Relay", out var relay)
        && relay.TryGetProperty("BaseUrl", out var url)
        && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "http"
        ? uri
        : null;
}
