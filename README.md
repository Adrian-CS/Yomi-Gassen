# Yomi Gassen (読み合戦)

Juego web multijugador en tiempo real: aparece una palabra en kanji y gana quien antes escriba su lectura.
Todo en C#: ASP.NET Core, SignalR, Blazor WebAssembly y PostgreSQL.

**Estado: fase 1 de 4.** Está hecho el núcleo del juego, sin red ni interfaz, y el importador de palabras.

## Proyectos

| Proyecto | Contenido |
| --- | --- |
| `src/YomiGassen.Core` | Máquina de estados de la sala, puntuación, rōmaji→kana y bots. Sin E/S y con el reloj inyectado |
| `src/YomiGassen.Infrastructure` | Tabla `words`, migraciones de EF Core y carga en bloque con `COPY` |
| `src/YomiGassen.Importer` | Consola que lleva JMdict y KANJIDIC2 a PostgreSQL |
| `tests/YomiGassen.Core.Tests` | Tests unitarios y de propiedades |
| `tests/YomiGassen.Integration.Tests` | Importador contra un PostgreSQL real con Testcontainers |

## Compilar y probar

Hace falta el SDK de .NET 10 y, para los tests de integración, Docker en marcha.

```sh
dotnet test
```

## Importar las palabras

```sh
curl -O https://www.edrdg.org/pub/Nihongo/JMdict_e.gz
curl -O https://www.edrdg.org/kanjidic/kanjidic2.xml.gz

# Ver el resultado sin tocar ninguna base de datos
dotnet run --project src/YomiGassen.Importer -- --jmdict JMdict_e.gz --kanjidic kanjidic2.xml.gz --dry-run

# Importar: crea la tabla si no existe
export YOMI_DB="Host=localhost;Username=postgres;Password=...;Database=yomi"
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
[licencia](https://www.edrdg.org/edrdg/licence.html) del grupo (CC BY-SA 4.0).
