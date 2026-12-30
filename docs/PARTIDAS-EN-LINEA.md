# Partidas en línea

Dos jugadores, cada uno con su móvil, llevan la misma partida: uno la crea, le pasa el código de seis caracteres al otro y, al entrar, cada móvil recibe la banda del rival con sus fotos (sin balas). A partir de ahí cada uno marca a los suyos (ha actuado, baja), los dos comparten la misión y la ronda pasa cuando los dos están listos.

La app sigue siendo estática. Lo único que vive en la nube es un **relé**: no sabe nada del juego, solo deja que dos móviles con el mismo código se pasen mensajes. Es un Worker de Cloudflare con un Durable Object por partida.

## Piezas

```
Móvil A ──HTTP (crear, entrar, salir)──>  Worker  ──>  Durable Object de la partida K7Q2XM
        <════════════ WebSocket ═════════════════════════════╡  (llaves, caducidad, conexiones)
Móvil B <════════════ WebSocket ═════════════════════════════╛
```

| Carpeta o proyecto | Contenido |
| --- | --- |
| `relay` | El relé en TypeScript. `src/index.ts` (rutas, CORS y límites por IP), `src/room.ts` (el Durable Object de cada partida), `src/protocol.ts` (códigos, tipos de mensaje y límites), `wrangler.jsonc` (configuración de Cloudflare). |
| `src/Punkartuchera.Relay.Contracts` | Lo que usa la app del protocolo: `MatchCode` (generar y normalizar códigos), `RelayTicket`, rutas, límites y códigos de cierre. Los mismos valores que `relay/src/protocol.ts`. |
| `src/Punkartuchera.Core/Matches` | `MatchService` (la partida, local o en línea; la parte en línea va en `MatchService.Online.cs`), `MatchSync` (cómo se ponen de acuerdo los dos móviles en ronda, misión y rival), `MatchMessage` (protocolo entre móviles) e `IMatchRelay`. |
| `src/Punkartuchera.UI` | `WebSocketMatchRelay` (cliente HTTP + WebSocket), `IndexedDbActiveMatchStore` y la página `/partida`. |
| `.github/workflows/relay.yml` | Publica el relé desde GitHub (opcional). |

## Cómo funciona

1. **Crear** (`POST api/partidas`): el Worker genera un código con un generador criptográfico y se lo pasa al Durable Object de ese código, que crea una llave de 256 bits para el anfitrión y guarda la partida con la *huella* SHA-256 de la llave, nunca la llave. La partida espera 30 minutos.
2. **Entrar** (`POST api/partidas/{código}/entrar`): si la partida existe, no ha caducado y no tiene rival, se crea la llave del rival. Cloudflare garantiza que cada Durable Object atiende las peticiones de una en una: si dos entran a la vez, solo uno lo consigue. A partir de aquí la partida dura 12 horas.
3. **Conectar** (`GET api/partidas/{código}/conexion`, WebSocket): el navegador no deja poner cabeceras al abrir un WebSocket, así que la llave va como segundo subprotocolo (`punkartuchera, <llave>`). Si vale, el relé contesta `{"type":"ready"}`; si no, acepta y cierra con el código 4401, para que la app distinga "partida cerrada" de "sin red". Cada jugador tiene una sola conexión: una nueva cierra la anterior con 4409.
4. **Mandar**: por el mismo WebSocket. El relé comprueba que sea JSON de como mucho 32 KB, de un tipo permitido (`hello`, `status`, `round`, `photo`, `mission`, `ready`) y con 8 niveles como mucho, y se lo pasa al rival. Lo que no cumpla se descarta.
5. **Latido**: la app manda `ping` cada 25 segundos y Cloudflare contesta `pong` sin despertar al Durable Object. Si en 70 segundos no llega nada, la app da la conexión por muerta y reconecta (enseguida, a los 2, 5 y 10 segundos y luego cada 30, hasta rendirse a los 10 minutos).
6. **Salir** (`POST api/partidas/{código}/salir`, con `Authorization: Bearer <llave>`): avisa al rival con `bye`, cierra las dos conexiones con 4410 y borra la partida.

Al caducar, una alarma del Durable Object borra la partida y cierra las conexiones con 4410. No hace falta ninguna tarea de limpieza aparte.

Cada móvil se queda con su copia de la partida. Para seguirla, uno pulsa **Reabrir sala** (crea una partida nueva en el relé y pasa a ser el anfitrión) y el otro mete el código nuevo en **Entrar con código nuevo** de su copia guardada, o en **Entrar con código** normal eligiendo la misma banda si ya no la tiene. Al saludarse, cada móvil manda en sus miniaturas, puntos y contadores, y la ronda y la misión se quedan con el reloj más alto. Si llega una banda distinta de la que ya se conocía, la app sale de la sala y avisa de que no es esa partida. El relé no cambia: para él es una partida nueva.

### Mensajes entre móviles

- `hello`: la banda en el formato del QR, la ronda, el estado de cada miembro, la misión y si está listo para cambiar de ronda. Se manda al conectar o reconectar, así lo que se perdiera sin cobertura se pone al día solo. Con `reply: true` el otro contesta con el suyo. `pics` lista los miembros que tienen foto oficial o propia.
- `status`: el estado de los miembros propios, en el orden en que se mandó la banda.
- `photo`: con `need`, pide las fotos que faltan (índices de la banda enviada); con `i`, trae la de un miembro: la dirección de la oficial (`url`) o la propia reducida a 256 px en JPEG y base64 (`img`, `mime`). Se mandan de una en una, con 300 ms de pausa, y solo las que el otro pide: al reconectar no se repiten. Quien las recibe comprueba que la oficial sea una de las que conoce la app y que la propia sea de verdad una imagen.
- `round`: cambio de ronda, con un reloj de Lamport (`stamp`, de 0 a 100.000). Si los dos cambian la ronda a la vez, gana el reloj más alto y, si empatan, la ronda más alta: los dos móviles acaban igual.
- `ready`: la ronda a la que quiere pasar el jugador (siguiente o anterior), o nada si cancela, con el reloj de la ronda que tenía al pedirlo. La ronda solo cambia cuando los dos piden la misma: quien completa el acuerdo la cambia y manda `round`. Un `ready` con otro reloj ya no vale. Cerrar la última ronda y reabrirla no necesitan acuerdo.
- `mission`: la misión (o nada si se quita) con su propio reloj (`ms`). Gana el reloj más alto y, si empatan, la del anfitrión. La que elige el rival al entrar va con reloj 0: solo cuenta si el anfitrión no eligió ninguna. Una misión que la app no conoce se ignora.

La app valida todo lo que llega (`MatchMessage.TryParse`) y no deja que el rival cambie de banda a mitad de partida.

## Torneos

El mismo relé lleva torneos, con otra clase de Durable Object (`TournamentRoom`, en `relay/src/tournament.ts`) y las rutas `api/torneos` (crear, `{código}/entrar`, `{código}/conexion`, `{código}/salir`). Un torneo tiene un organizador y hasta 128 jugadores.

- El organizador crea la sala al abrir la inscripción. Cada jugador entra con el código y recibe su propia llave.
- Lo que manda el organizador (`state`: el torneo entero, sin llaves ni bandas, hasta 256 KB) llega a todos los jugadores y el relé guarda el último, para dárselo a quien se conecte aunque el organizador esté sin red.
- Lo que manda un jugador (`join`: su banda en formato QR y su nickname; `report`: el resultado de su mesa) llega solo al organizador, con `from` puesto por el relé: nadie puede hacerse pasar por otro.
- Si un jugador sale, el relé avisa al organizador con `left`. Si el organizador cierra, todos reciben `bye`.
- El código deja de valer al cerrarlo o tras 24 horas sin actividad.

En la app (`OnlineTournamentService`):

- El organizador apunta a cada jugador que entra antes del sorteo. Después solo vuelve a entrar quien ya estaba (la misma banda, por ejemplo desde otro móvil).
- Cada vez que el organizador guarda el torneo, manda el estado. Los jugadores tienen una copia de solo lectura.
- El jugador marca el resultado de su mesa; se guarda en su móvil y se manda (y se vuelve a mandar al reconectar) hasta que el organizador lo recibe. Si los dos de la mesa marcan lo mismo, se apunta solo. Si no, el organizador ve las dos versiones y elige cuál vale o lo apunta a mano.
- Sin red, el organizador sigue llevando el torneo en su móvil (con el QR de resultado de cada mesa) y al reconectar manda el estado entero.

Límites propios por minuto, más altos porque a un torneo entran muchos móviles desde la misma wifi: 60 intentos de entrar y 120 conexiones por IP, y 600 conexiones por torneo.

## Seguridad

- **Llaves**: 32 bytes aleatorios; el relé solo guarda su SHA-256 y compara en tiempo constante. El código solo sirve para entrar una vez: después hace falta la llave.
- **Códigos**: 29 caracteres posibles en 6 posiciones (unos 600 millones). Una partida acepta un solo rival y caduca a los 30 minutos si nadie entra.
- **Límites por minuto**: 6 creaciones, 12 intentos de entrar, 12 de cerrar y 20 conexiones por IP; 120 creaciones sumando todas las IP; 20 conexiones por partida; 90 mensajes por conexión. Cloudflare los cuenta en cada centro de datos, así que son aproximados. El tope común frena a quien reparte la creación entre muchas IP para gastar el cupo diario del plan gratis.
- **Mensajes**: tamaño máximo, JSON válido, profundidad máxima 8 y solo los tipos permitidos. `bye` solo lo puede mandar el relé.
- **Origen**: el relé solo atiende a las webs de `ALLOWED_ORIGINS` (`wrangler.jsonc`). Una petición desde otra web responde 403, también al abrir el WebSocket.
- **Sin claves en el código**: el relé no necesita ningún secreto. El token de Cloudflare para publicar desde GitHub vive solo en el entorno `relay` del repositorio.
- **En el móvil**: la llave se guarda en IndexedDB con la partida. Quien tenga el móvil desbloqueado podría usarla hasta que la partida termine.

## Coste

Con el plan gratis de Workers (límites a noviembre de 2026):

- 100.000 peticiones al día al Worker y otras 100.000 a Durable Objects. Cada mensaje que llega por WebSocket cuenta como 1/20 de petición, y el latido no cuenta.
- Las conexiones en reposo no gastan tiempo de cálculo: el Durable Object hiberna mientras nadie manda nada.
- Una partida típica (crear, entrar, unas diez conexiones y trescientos mensajes) gasta unas 30 peticiones de Durable Object, así que caben unas 3.000 partidas al día. No hay tope de partidas a la vez.

Si algún día no llega, el plan Workers Paid cuesta 5 $ al mes e incluye millones de peticiones.

## Desplegar

Necesitas una cuenta gratis de [Cloudflare](https://dash.cloudflare.com/sign-up) y Node.js 22 o más nuevo. Desde la carpeta del repositorio:

```bash
cd relay
npm ci
npx wrangler login     # abre el navegador para entrar en Cloudflare
npx wrangler deploy
```

La primera vez Cloudflare te pide elegir un subdominio de `workers.dev`. Al acabar, `wrangler deploy` muestra la dirección del relé, del estilo `https://punkartuchera-relay.<subdominio>.workers.dev`. Apúntala.

1. En GitHub: *Settings → Secrets and variables → Actions → Variables* → **New repository variable** `RELAY_URL` con esa dirección.
2. Lanza otra vez *Publicar la web* (pestaña *Actions*). La sección Partida ya ofrece crear y entrar con código.

Si la web se publica en otra dirección (un dominio propio, por ejemplo), añádela a `ALLOWED_ORIGINS` en `wrangler.jsonc`, separada por comas, y vuelve a publicar el relé. Después ejecuta `npm run types` para actualizar `worker-configuration.d.ts`.

Comprobación rápida (debe responder 201 con un código):

```bash
curl -i -X POST -H "Origin: https://yametekds.github.io" https://punkartuchera-relay.<subdominio>.workers.dev/api/partidas
```

### Publicar el relé desde GitHub (opcional)

`.github/workflows/relay.yml` publica el relé en cada cambio de la carpeta `relay` en `main`:

1. En Cloudflare: *Mi perfil → API Tokens → Create Token* con la plantilla **Edit Cloudflare Workers**, limitada a tu cuenta.
2. En GitHub, crea el entorno `relay` (*Settings → Environments*), limita sus ramas a `main` (*Deployment branches*) y añade:
   - el secreto `CLOUDFLARE_API_TOKEN` con el token;
   - la variable `CLOUDFLARE_ACCOUNT_ID` con el identificador de la cuenta (sale en la portada de *Workers & Pages*).
3. Opcional: la variable `RELAY_ALLOWED_ORIGINS` sustituye a `ALLOWED_ORIGINS` sin tocar `wrangler.jsonc`.

## Probar en local

```bash
cd relay
npm ci
npm test                                                  # tests del relé, en el runtime de Workers
npx wrangler dev --var ALLOWED_ORIGINS:http://localhost:5080
```

`wrangler dev` levanta el relé en http://localhost:8787 con un Durable Object local. En `src/Punkartuchera.Web/wwwroot/appsettings.json` pon `"BaseUrl": "http://localhost:8787/"` (no subas ese cambio), arranca la app con `dotnet run --project src/Punkartuchera.Web` y abre dos ventanas, una de ellas en modo incógnito, para jugar contra ti mismo.

Si cambias `wrangler.jsonc`, ejecuta `npm run types` para regenerar `worker-configuration.d.ts`.
