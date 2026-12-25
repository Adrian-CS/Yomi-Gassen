# Yomi Gassen (読み合戦)

Juego web multijugador en tiempo real: aparece una palabra en kanji y gana quien antes escriba su lectura.
Todo en C#: ASP.NET Core, SignalR, Blazor WebAssembly y PostgreSQL.

Se juega desde el ordenador (rōmaji) o el móvil (teclado flick), en español, inglés y japonés.

**Vídeo:** [español](docs/media/yomi-gassen-es.mp4) · [English](docs/media/yomi-gassen-en.mp4) · [日本語](docs/media/yomi-gassen-ja.mp4)

<p>
  <img src="docs/media/ronda-es.png" alt="Una ronda desde el ordenador" height="300">
  <img src="docs/media/movil-es.png" alt="La misma ronda desde el móvil, con el teclado flick" height="300">
  <img src="docs/media/repeticion-es.png" alt="Repetición de la partida" height="300">
</p>

- **Partida rápida** clasificatoria, contra gente de tu nivel.
- **Salas privadas** por código, con amigos o bots, en modo **carrera** o **supervivencia** (3 vidas, palabras
  cada vez más difíciles y menos tiempo).
- **Clasificación** por temporada, semana y amigos, y **perfil** con evolución, rachas, historial y las
  palabras que más se te resisten.
- **Repetición** de cualquier partida, con pausa, saltos entre rondas y varias velocidades.
- Tres categorías: palabras generales, **apellidos** y **estaciones** de tren.

## Jugar en local

Solo hace falta Docker:

```sh
docker compose up --build
```

Abre <http://localhost:8080>. La primera vez se carga una muestra de 900 palabras, 360 apellidos y 360 estaciones; para tenerlas todas,
mira [Importar las palabras](#importar-las-palabras).

## Cómo funciona

- **El servidor manda.** El cliente recibe la palabra, pero nunca su lectura hasta que acaba la ronda, y el
  tiempo que puntúa es el del servidor.
- **Un actor por sala.** Cada sala procesa sus mensajes, y los de su reloj, de uno en uno a través de un
  `Channel`. No hay bloqueos ni condiciones de carrera dentro de una sala.
- **La base de datos no frena el juego.** Las partidas viven en memoria y se guardan al terminar, en segundo
  plano, con todos sus eventos. De ellos salen las estadísticas y las repeticiones.
- **Glicko-2.** La puntuación de habilidad está implementada a partir del artículo de Glickman y probada con su
  ejemplo. Se muestra restando dos desviaciones, para que nadie lidere la tabla con tres partidas afortunadas.
- **Reconexión.** Quien pierde la conexión o recarga la página conserva su sitio 30 segundos.

## Prueba de carga

El objetivo era aguantar 500 conexiones con un p95 por debajo de 100 ms en un servidor pequeño. Cada sala tiene cinco
clientes SignalR reales que juegan una partida entera de cinco rondas; las salas se abren a lo largo de 10 segundos.

| Conexiones | Salas | Respuesta p50 / p95 / p99 | Difusión a los rivales p50 / p95 / p99 | CPU media / máx. | Memoria máx. |
| ---: | ---: | ---: | ---: | ---: | ---: |
| **500** | 100 | 0,9 / **1,7** / 6,3 ms | 1,0 / 1,8 / 6,3 ms | 23 / 97 % | 160 MiB |
| 2.000 | 400 | 0,5 / 1,1 / 9,3 ms | 0,6 / 1,1 / 9,4 ms | 22 / 83 % | 237 MiB |
| 5.000 | 1.000 | 0,7 / 3,6 / 30,4 ms | 0,7 / 3,5 / 31,2 ms | 35 / 80 % | 384 MiB |
| 8.000 | 1.600 | 0,9 / 29,1 / 477,9 ms | 1,0 / 29,7 / 495,7 ms | 53 / 108 % | 501 MiB |

- **Máquina:** contenedor del servidor limitado a 1 CPU y 512 MB, en una máquina virtual de 4 vCPU (Xeon a 2,3 GHz)
  y 16 GB que también ejecuta PostgreSQL y los clientes. No incluye, por tanto, la latencia de la red.
- **Cuello de botella:** la memoria. Con 8.000 conexiones se llega al límite de 512 MB y el p99 se dispara, mientras
  que la CPU va de media al 53 %. Todas las partidas de la tabla terminaron. Con 12.000, la máquina
  de los clientes se queda sin puertos antes de poder decir nada del servidor.
- **Lo primero que se rompió no fue el juego,** sino el proxy con el que Docker publica los puertos, que se cayó en la
  prueba de 2.000 conexiones. Por eso se mide contra la IP del contenedor (solo en Linux).

```sh
docker compose -f docker-compose.yml -f docker-compose.load.yml up --build -d
ip=$(docker inspect yomi-gassen-server-1 --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')
dotnet run -c Release --project tests/YomiGassen.LoadTests -- http://$ip:8080 100 400 1000 1600
```

## Rendimiento de las consultas

Con un millón de eventos y 20.000 partidas, para el jugador que más ha jugado (1.276 partidas):

| Consulta | Mediana | Máximo |
| --- | ---: | ---: |
| Clasificación de temporada, primera página | 0,1 ms | 0,3 ms |
| Clasificación de temporada, última página | 0,1 ms | 0,2 ms |
| Clasificación semanal | 16,9 ms | 23,8 ms |
| Clasificación entre amigos | 14,2 ms | 19,9 ms |
| Perfil con rachas | 5,8 ms | 8,8 ms |
| Evolución de la puntuación | 4,7 ms | 7,7 ms |
| Historial, primera página | 4,5 ms | 4,8 ms |
| Historial, página central | 3,6 ms | 4,1 ms |
| Palabras que más se fallan | 28,7 ms | 34,9 ms |
| Refrescar la clasificación (en segundo plano) | 56,4 ms | 78,6 ms |

El informe completo, con los planes de `EXPLAIN (ANALYZE, BUFFERS)`, está en [docs/consultas.md](docs/consultas.md).

## Proyectos

| Proyecto | Contenido |
| --- | --- |
| `src/YomiGassen.Core` | Máquina de estados de la sala, puntuación, rōmaji→kana y bots. Sin E/S y con el reloj inyectado |
| `src/YomiGassen.Contracts` | Mensajes de SignalR que comparten servidor y cliente |
| `src/YomiGassen.Server` | ASP.NET Core: `GameHub`, salas en memoria, identidad de invitados y guardado de partidas |
| `src/YomiGassen.Client` | Blazor WebAssembly |
| `src/YomiGassen.Infrastructure` | EF Core: tablas, migraciones y carga en bloque con `COPY` |
| `src/YomiGassen.Importer` | Consola que lleva JMdict, JMnedict y KANJIDIC2 a PostgreSQL |
| `tests/YomiGassen.Core.Tests` | Tests unitarios y de propiedades |
| `tests/YomiGassen.Client.Tests` | Componentes Blazor con bUnit, teclado flick y traducciones |
| `tests/YomiGassen.E2E.Tests` | Playwright: varios navegadores contra el juego completo |
| `tests/YomiGassen.Benchmarks` | Mide las consultas con un millón de eventos generados |
| `tests/YomiGassen.LoadTests` | Prueba de carga: miles de clientes SignalR jugando a la vez |
| `tests/YomiGassen.Integration.Tests` | Clientes SignalR reales contra el servidor y un PostgreSQL de Testcontainers |

## Desarrollo

Hace falta el SDK de .NET 10 y Docker en marcha.

```sh
dotnet test

docker compose up -d postgres importer
dotnet run --project src/YomiGassen.Server   # http://localhost:5080
dotnet run --project src/YomiGassen.Client   # http://localhost:5090
```

Los tests de extremo a extremo solo se ejecutan si se les dice dónde está el juego:

```sh
docker compose up --build -d
dotnet build tests/YomiGassen.E2E.Tests
pwsh tests/YomiGassen.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium
YOMI_E2E_URL=http://localhost:8080 dotnet test tests/YomiGassen.E2E.Tests
```

La API REST se describe en `/openapi/v1.json`.

## Configuración del servidor

| Variable | Uso |
| --- | --- |
| `ConnectionStrings__Yomi` | Conexión a PostgreSQL. Obligatoria |
| `Auth__SigningKey` | Clave que firma la identidad de los invitados, de 32 bytes o más. Sin ella se genera una en cada arranque. Con Docker Compose se pasa en `YOMI_SIGNING_KEY` |
| `BehindProxy` | `true` si hay un único proxy inverso delante, para leer la IP real de `X-Forwarded-For` |
| `Cors__Origins__0` | Origen del cliente, si se sirve desde otro dominio |
| `Game__MaxRooms`, `Game__MaxConnectionsPerIp`, `Game__MaxAnswersPerSecond` | Límites: 200, 20 y 5 por defecto |

## Importar las palabras

```sh
curl -O https://www.edrdg.org/pub/Nihongo/JMdict_e.gz
curl -O https://www.edrdg.org/kanjidic/kanjidic2.xml.gz
curl -O https://www.edrdg.org/pub/Nihongo/JMnedict.xml.gz # opcional: apellidos y estaciones

# Ver el resultado sin tocar ninguna base de datos
dotnet run --project src/YomiGassen.Importer -- --jmdict JMdict_e.gz --kanjidic kanjidic2.xml.gz --jmnedict JMnedict.xml.gz --dry-run

# Importar: crea la tabla si no existe
export YOMI_DB="Host=localhost;Username=postgres;Password=postgres;Database=yomi" # la de docker-compose.yml
dotnet run --project src/YomiGassen.Importer -- --jmdict JMdict_e.gz --kanjidic kanjidic2.xml.gz --jmnedict JMnedict.xml.gz
```

Se puede repetir: actualiza lo que haya cambiado, retira las palabras que ya no cumplen los criterios y no duplica nada.

JMnedict no dice qué nombres son conocidos. Un **apellido** entra si lo llevan al menos tres de las 50.000 personas
conocidas que trae el propio archivo, y su lectura principal es la más frecuente entre ellas (unos 3.000 de 100.000).
Las **estaciones** entran todas, sin el 駅 final. Los demás **topónimos** se quedan fuera: hay 180.000, casi todos aldeas,
y ningún dato para separar los conocidos.

Las palabras que no deben salir en el juego se añaden a `src/YomiGassen.Importer/excluded-words.txt`.

## Escribir en rōmaji

Se admiten Hepburn y Kunrei. づ y ぢ se escriben `du` y `di`, como en un IME: 続く es `tsuduku`.
Ante una vocal o una «y», `nn` abre sílaba (`konna` → こんな); para ん seguido de vocal se usa el apóstrofo
(`kin'en` → きんえん, `hon'ya` → ほんや).

## Datos y licencias

Este proyecto usa los archivos de diccionario [JMdict](https://www.edrdg.org/jmdict/j_jmdict.html),
[JMnedict](https://www.edrdg.org/enamdict/enamdict_doc.html) y
[KANJIDIC2](https://www.edrdg.org/wiki/index.php/KANJIDIC_Project), propiedad del
[Electronic Dictionary Research and Development Group](https://www.edrdg.org/) y usados conforme a la
[licencia](https://www.edrdg.org/edrdg/licence.html) del grupo (CC BY-SA 4.0). `data/words-sample.jsonl` es un extracto de esos archivos, con la misma licencia.

## Vídeo y capturas

Se generan solos con Playwright (y ffmpeg para el vídeo), con el juego en marcha:

```sh
node docs/media/capturas.js
node docs/media/video.js es   # en, ja
```
