# Publicar la web

La app es estática: el flujo `.github/workflows/pages.yml` la compila una vez en cada push a `main` y la sube a dos sitios.

| Sitio | Dirección | Rutas | CSP |
| --- | --- | --- | --- |
| Cloudflare Pages | `https://punkartuchera.com` (y `https://punkartuchera.pages.dev`) | Cualquier ruta (`/reglas`, `/bandas/...`) responde 200 con el `index.html` | Cabecera HTTP en `_headers` |
| GitHub Pages | `https://yametekds.github.io/Punkartuchera/` | Las rutas de la app responden 404 con una copia del `index.html` (`404.html`) | Etiqueta `meta` |

Cloudflare Pages es la dirección principal. GitHub Pages se mantiene para que quien tenga sus bandas allí pueda sacar su copia (ver [Mudanza](#mudanza)).

## Qué hace el flujo

1. Pasa los tests, escribe `appsettings.json` con `RELAY_URL` y `SITE_URL` y publica con `dotnet publish`.
2. Copia `publish/wwwroot` a `publish/cloudflare` antes de tocar nada.
3. GitHub Pages: CSP en `meta`, `404.html` y `.nojekyll`.
4. Cloudflare Pages: `build/csp.cs --headers` escribe `_headers` con la CSP (más `frame-ancestors 'none'`, `X-Frame-Options`, `X-Content-Type-Options`, `Referrer-Policy`, `Permissions-Policy` y `Cross-Origin-Opener-Policy`). No hay `404.html`, así que Pages sirve el sitio como una SPA. Se borran los `.br` y `.gz`: Cloudflare comprime por su cuenta. `build/prerender.cs` guarda la portada en `inicio.html` y escribe `_redirects` (`/ /inicio 200`) para que Pages la sirva en la raíz sin redirigir; el resto de rutas siguen recibiendo el `index.html`.
5. Sube cada carpeta a su sitio. La subida a Cloudflare usa Wrangler instalado con `npm ci` desde `relay/package-lock.json` (todas las dependencias con versión fija, porque ese paso tiene la llave de Cloudflare) y crea el proyecto la primera vez.

Cloudflare Pages redirige `/index.html` a `/`, y en `/` sirve la portada prerenderizada (`inicio.html`), que no cuadra con la huella del `index.html`. Por eso `build/prerender.cs` deja una copia, `carcasa.html`, y la añade a `service-worker-assets.js`: es la que guarda el service worker para abrir cualquier ruta. Pages también la redirige (`/carcasa.html` → `/carcasa`); al servirla para abrir una página, el service worker la copia en una respuesta nueva, porque el navegador rechaza respuestas redirigidas en una navegación.

El service worker no toca las peticiones a otras webs (las fotos de la tienda oficial): las cabeceras de `_headers` también se aplican al propio service worker, y su `connect-src` las bloquearía.

## Configuración en GitHub

En *Settings → Secrets and variables → Actions*:

| Tipo | Nombre | Valor |
| --- | --- | --- |
| Secreto del entorno `cloudflare` | `CLOUDFLARE_API_TOKEN` | Token de Cloudflare solo para Pages (ver abajo). |
| Variable | `CLOUDFLARE_ACCOUNT_ID` | Identificador de la cuenta de Cloudflare. Sin esta variable no se publica en Cloudflare. |
| Variable | `CLOUDFLARE_PAGES_PROJECT` | Opcional. Nombre del proyecto de Pages; por defecto `punkartuchera`. |
| Variable | `RELAY_URL` | Dirección del relé de partidas en línea ([PARTIDAS-EN-LINEA.md](PARTIDAS-EN-LINEA.md)). |
| Variable | `SITE_URL` | Dirección pública definitiva: `https://punkartuchera.com/`. Activa el aviso de mudanza. |

### Entornos

La llave va en un entorno y no en el repositorio, para que solo la rama `main` pueda usarla. En *Settings → Environments*:

- `cloudflare` (lo usa `pages.yml`): en *Deployment branches and tags* elige *Selected branches and tags* y añade `main`. Dentro, el secreto `CLOUDFLARE_API_TOKEN` con el token de Pages.
- `relay` (lo usa `relay.yml`): la misma regla de rama y su propio `CLOUDFLARE_API_TOKEN` con el token de Workers.

Cuando los dos entornos tengan su secreto, borra el `CLOUDFLARE_API_TOKEN` del repositorio. `CLOUDFLARE_ACCOUNT_ID` puede seguir como variable del repositorio.

### Token de Cloudflare

En [dash.cloudflare.com](https://dash.cloudflare.com) → *Manage account → Account API tokens* (o *My Profile → API Tokens*) → **Create token** → *Create custom token*:

Uno para cada entorno, cada uno con lo justo:

- Web (entorno `cloudflare`): `Account · Cloudflare Pages · Edit`.
- Relé (entorno `relay`): `Account · Workers Scripts · Edit`.
- Recursos de la cuenta: solo tu cuenta.

El identificador de la cuenta aparece en la portada del panel (*Account ID*) y en la salida de `npx wrangler whoami`.

## Primera publicación

Con el secreto y la variable puestos, lanza *Publicar la web* en la pestaña *Actions* (o haz push a `main`). El paso *Publicar en Cloudflare Pages* crea el proyecto y muestra la dirección.

Si el nombre `punkartuchera` ya está cogido en `pages.dev`, Cloudflare añade un sufijo (por ejemplo `punkartuchera-3x1.pages.dev`). En ese caso añade esa dirección a `ALLOWED_ORIGINS` del relé.

Comprobación:

```bash
curl -sI https://punkartuchera.pages.dev/reglas | grep -iE '^(HTTP|content-security-policy)'
```

Debe responder `200` y traer la cabecera `content-security-policy`.

## Dominio propio

`punkartuchera.com` está registrado en Cloudflare Registrar, en la misma cuenta, así que su DNS ya lo gestiona Cloudflare.

1. En *Workers & Pages → punkartuchera → Custom domains* → **Set up a custom domain**: añade `punkartuchera.com` y después `www.punkartuchera.com`. Cloudflare crea los registros DNS y el certificado; tarda unos minutos.
2. Para que `www` lleve al dominio sin `www`: en el dominio, *Rules → Redirect Rules* → plantilla *Redirect from WWW to root*.
3. Pon la variable `SITE_URL` y vuelve a lanzar *Publicar la web*.

El `index.html` lleva a `https://punkartuchera.com` a quien entre por `punkartuchera.pages.dev` (las vistas previas de cada despliegue, `<id>.punkartuchera.pages.dev`, no se redirigen).

## Relé de partidas

El relé solo atiende a las webs de `ALLOWED_ORIGINS` en `relay/wrangler.jsonc`. Cada dirección nueva (la de `pages.dev`, el dominio propio) va ahí, separada por comas. Después:

```bash
cd relay
npm run types      # actualiza worker-configuration.d.ts
npx wrangler deploy
```

Con el secreto en el entorno `relay` y `CLOUDFLARE_ACCOUNT_ID` en el repositorio, el flujo `relay.yml` lo publica solo al hacer push a `main` con cambios en `relay/`.

## Mudanza

Las bandas, partidas, fotos y torneos viven en el navegador (IndexedDB y localStorage), y cada dirección tiene los suyos. Al cambiar de dirección no se mueven solos.

Con `SITE_URL` puesta, el componente `MovingNotice`:

- En `yametekds.github.io` enseña en todas las pantallas el aviso de mudanza con los dos pasos (hacer copia en Usuario, restaurarla en la nueva) y los enlaces a la copia y a la nueva dirección.
- En la dirección de `SITE_URL`, a quien no tiene ninguna banda le ofrece restaurar su copia y abrir la dirección antigua. Al pulsar *Entendido* no vuelve a salir en ese navegador.

`SITE_URL` debe ser la dirección definitiva: si se cambia otra vez (de `pages.dev` al dominio propio, por ejemplo), los datos tendrían que mudarse otra vez.

La app instalada en el móvil (PWA) también es por dirección: hay que instalarla de nuevo desde la dirección nueva.
