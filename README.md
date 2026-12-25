# Yomi Gassen (読み合戦)

Juego web multijugador en tiempo real: aparece una palabra en kanji y gana quien antes escriba su lectura.
Todo en C#: ASP.NET Core, SignalR, Blazor WebAssembly y PostgreSQL.

**Estado: fase 3 de 4.** Se juega desde el ordenador (rōmaji) o el móvil (teclado flick), en español, inglés
y japonés. Faltan las repeticiones y la prueba de carga.

- **Partida rápida** clasificatoria, contra gente de tu nivel.
- **Salas privadas** por código, con amigos o bots, en modo **carrera** o **supervivencia** (3 vidas, palabras
  cada vez más difíciles y menos tiempo).
- **Clasificación** por temporada, semana y amigos, y **perfil** con evolución, rachas, historial y las
  palabras que más se te resisten.

## Jugar en local

Solo hace falta Docker:

```sh
docker compose up --build
```

Abre <http://localhost:8080>. La primera vez se carga una muestra de 900 palabras; para tenerlas todas,
mira [Importar las palabras](#importar-las-palabras).

## Cómo funciona

- **El servidor manda.** El cliente recibe la palabra, pero nunca su lectura hasta que acaba la ronda, y el
  tiempo que puntúa es el del servidor.
- **Un actor por sala.** Cada sala procesa sus mensajes, y los de su reloj, de uno en uno a través de un
  `Channel`. No hay bloqueos ni condiciones de carrera dentro de una sala.
- **La base de datos no frena el juego.** Las partidas viven en memoria y se guardan al terminar, en segundo
  plano, con todos sus eventos.
- **Glicko-2.** La puntuación de habilidad está implementada a partir del artículo de Glickman y probada con su
  ejemplo. Se muestra restando dos desviaciones, para que nadie lidere la tabla con tres partidas afortunadas.
- **Reconexión.** Quien pierde la conexión o recarga la página conserva su sitio 30 segundos.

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
| `src/YomiGassen.Importer` | Consola que lleva JMdict y KANJIDIC2 a PostgreSQL |
| `tests/YomiGassen.Core.Tests` | Tests unitarios y de propiedades |
| `tests/YomiGassen.Client.Tests` | Componentes Blazor con bUnit, teclado flick y traducciones |
| `tests/YomiGassen.E2E.Tests` | Playwright: varios navegadores contra el juego completo |
| `tests/YomiGassen.Benchmarks` | Mide las consultas con un millón de eventos generados |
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

# Ver el resultado sin tocar ninguna base de datos
dotnet run --project src/YomiGassen.Importer -- --jmdict JMdict_e.gz --kanjidic kanjidic2.xml.gz --dry-run

# Importar: crea la tabla si no existe
export YOMI_DB="Host=localhost;Username=postgres;Password=postgres;Database=yomi" # la de docker-compose.yml
dotnet run --project src/YomiGassen.Importer -- --jmdict JMdict_e.gz --kanjidic kanjidic2.xml.gz
```

Se puede repetir: actualiza lo que haya cambiado, retira las palabras que ya no cumplen los criterios y no duplica nada.

Las palabras que no deben salir en el juego se añaden a `src/YomiGassen.Importer/excluded-words.txt`.

## Escribir en rōmaji

Se admiten Hepburn y Kunrei. づ y ぢ se escriben `du` y `di`, como en un IME: 続く es `tsuduku`.
Ante una vocal o una «y», `nn` abre sílaba (`konna` → こんな); para ん seguido de vocal se usa el apóstrofo
(`kin'en` → きんえん, `hon'ya` → ほんや).

## Datos y licencias

Este proyecto usa los archivos de diccionario [JMdict](https://www.edrdg.org/jmdict/j_jmdict.html) y
[KANJIDIC2](https://www.edrdg.org/wiki/index.php/KANJIDIC_Project), propiedad del
[Electronic Dictionary Research and Development Group](https://www.edrdg.org/) y usados conforme a la
[licencia](https://www.edrdg.org/edrdg/licence.html) del grupo (CC BY-SA 4.0). `data/words-sample.jsonl` es un extracto de esos archivos, con la misma licencia.
