# Asistente Musical (MCP + LLM local)

Asistente de consola en **C# / .NET 10** que conversa en español con un **LLM local (Ollama)**. El modelo decide cuándo usar
las herramientas de un **servidor MCP propio** (Streamable HTTP) para buscar canciones en un catálogo y administrar la
biblioteca personal del usuario, que se guarda en un archivo JSON.

- El catálogo es **simulado** (`mock-catalog.json`, 57 canciones con la forma de la respuesta de búsqueda de Spotify) y está
  aislado detrás de `ISongCatalogProvider`, así que más adelante se puede cambiar por Spotify o YouTube sin tocar el resto.
- El código del cliente **no decide** qué herramienta usar (no hay `if`/regex sobre el texto del usuario): lo decide el LLM con
  `tool_calls`.
- Una búsqueda devuelve **como máximo 10 opciones** y el servidor hace cumplir ese límite.

Plan completo de diseño: [docs/PLAN_AsistenteMusical_MCP.md](docs/PLAN_AsistenteMusical_MCP.md).

---

## 1. Arquitectura

```
┌──────────────────────────────┐        POST /api/chat        ┌──────────────────┐
│ AsistenteMusical.Chat.Console│ ───────────────────────────▶ │  Ollama (local)  │
│  (UI de consola)             │ ◀─────────────────────────── │  qwen3.5:9b      │
│        │ usa                 │      message / tool_calls    └──────────────────┘
│        ▼                     │
│ AsistenteMusical.ChatCore    │   MCP (Streamable HTTP)      ┌───────────────────────────────┐
│  - ChatOrchestrator (ciclo)  │ ───────────────────────────▶ │ AsistenteMusical.McpServer    │
│  - OllamaChatClient          │   tools/list · tools/call    │  - MusicTools (6 herramientas)│
│  - McpConnection / Adapter   │ ◀─────────────────────────── │  - ISongCatalogProvider (Mock)│
│  - IChatObserver (eventos)   │                              │  - JsonSongLibraryRepository  │
└──────────────────────────────┘                              │  - SearchResultCache          │
                                                              └───────┬──────────────┬────────┘
                                                                      ▼              ▼
                                                        data/mock-catalog.json  data/biblioteca.json
```

```mermaid
sequenceDiagram
    participant U as Usuario
    participant C as Cliente (ChatCore)
    participant L as Ollama
    participant M as Servidor MCP
    C->>M: tools/list (al iniciar)
    U->>C: "Busca la canción hello"
    C->>L: POST /api/chat (historial + tools)
    L-->>C: tool_calls: buscar_canciones{consulta:"hello"}
    C->>M: tools/call buscar_canciones
    M-->>C: {ok:true, resultados:[...≤10]}
    C->>L: POST /api/chat (historial + mensaje role=tool)
    L-->>C: "Encontré 4 opciones... ¿Cuál es?"
    U->>C: "La de Adele, guárdala"
    C->>L: POST /api/chat
    L-->>C: tool_calls: guardar_cancion_encontrada{id:"trk-0001"}
    C->>M: tools/call
    M-->>C: {ok:true, guardada:{...}}
    C->>L: POST /api/chat
    L-->>C: "Listo, guardé Hello de Adele (Pop)."
```

Cuando el usuario dice "la 3", el LLM toma el `id` de esa opción del resultado anterior, que sigue en el historial como
mensaje `tool`. El cliente no guarda ningún estado de selección. El servidor es *stateless* (`Stateless = true`): el
estado vive en `biblioteca.json`.

| Proyecto | Contenido |
| --- | --- |
| `src/AsistenteMusical.McpServer` | Servidor MCP (ASP.NET Core + `ModelContextProtocol.AspNetCore` 2.4.0). |
| `src/AsistenteMusical.ChatCore` | Lógica de conversación reutilizable (servirá para una futura UI web). |
| `src/AsistenteMusical.Chat.Console` | UI de consola. |
| `tests/AsistenteMusical.Tests` | Pruebas xUnit (validación, búsqueda, biblioteca, adaptador y ciclo del orquestador). |

---

## 2. Requisitos e instalación

| Herramienta | Verificación |
| --- | --- |
| .NET 10 SDK | `dotnet --list-sdks` → `10.0.x` (lo fija `global.json`) |
| Ollama | `ollama --version` |
| Modelo | `ollama pull qwen3.5:9b` |
| *(Opcional)* Node.js, para MCP Inspector | `node --version` |

```powershell
git clone <url-del-repo> AsistenteMusical
cd AsistenteMusical
dotnet build
dotnet test
ollama pull qwen3.5:9b
```

### Notas para GPU AMD Radeon RX 6600 (8 GB)
- **Windows:** la RX 6600 no está en la lista de GPUs ROCm de Ollama, pero Ollama usa **Vulkan** automáticamente con los
  controladores Adrenalin. No hace falta configurar nada.
- **Linux:** Vulkan (Mesa/RADV), o ROCm con `HSA_OVERRIDE_GFX_VERSION=10.3.0`.
- Verifica con `ollama ps`: la columna PROCESSOR debe decir **100% GPU**. Si aparece un reparto CPU/GPU, baja `Llm:NumCtx` a
  4096 o usa un modelo más ligero.

---

## 3. Ejecución

```powershell
# Terminal 1: servidor MCP
dotnet run --project src/AsistenteMusical.McpServer

# Terminal 2: chat
dotnet run --project src/AsistenteMusical.Chat.Console

# Con otro modelo o puerto:
dotnet run --project src/AsistenteMusical.McpServer -- --Server:Port=5050
dotnet run --project src/AsistenteMusical.Chat.Console -- --Llm:Model=qwen2.5:7b --Mcp:Url=http://localhost:5050/mcp
```

En VS Code, la configuración de depuración **"Servidor + Chat"** arranca los dos (el chat se abre en la terminal integrada).

### Comandos del chat
| Comando | Acción |
| --- | --- |
| `/ayuda` | Lista los comandos. |
| `/herramientas` | Vuelve a consultar las herramientas del servidor MCP. |
| `/config` | Muestra la configuración efectiva. |
| `/nueva` | Reinicia la conversación (conserva el *system prompt*). |
| `/debug` | Activa o desactiva la impresión del JSON enviado a `/api/chat`. |
| `/mcp <herramienta> <json>` | Llama una herramienta directamente, sin LLM. Ej.: `/mcp buscar_canciones {"consulta":"hello","limite":25}` |
| `/salir` | Termina. |
| Ctrl+C | Cancela la llamada en curso sin cerrar la app. |

### Prueba del servidor con MCP Inspector
```powershell
npx @modelcontextprotocol/inspector
# Transport: Streamable HTTP · URL: http://localhost:5000/mcp → Connect → List Tools → buscar_canciones
```

---

## 4. Configuración

Cada proyecto lee su `appsettings.json` (hay una copia de referencia en `appsettings.example.json`). Los valores se pueden
sobrescribir sin tocar archivos. No hay secretos en el repositorio.

| | Servidor MCP | Cliente de chat |
| --- | --- | --- |
| Archivo | `src/AsistenteMusical.McpServer/appsettings.json` | `src/AsistenteMusical.Chat.Console/appsettings.json` (+ `appsettings.Local.json`, ignorado por git) |
| Variables de entorno | `Server__Port=5050` | Prefijo `ASISTENTE_`: `ASISTENTE_Llm__Model=qwen2.5:7b` |
| Argumentos | `--Server:Port=5050` | `--Llm:Model=qwen2.5:7b` |

Orden de precedencia: archivo → variables de entorno → argumentos. [.env.example](.env.example) documenta las variables; en
PowerShell se definen con `$env:ASISTENTE_Llm__Model = "qwen2.5:7b"`.

### Servidor
| Clave | Por defecto | Descripción |
| --- | --- | --- |
| `Server:Host` | `localhost` | Usa `0.0.0.0` para escuchar en la red local. |
| `Server:Port` | `5000` | Puerto HTTP. |
| `Server:Path` | `/mcp` | Ruta del endpoint MCP. |
| `Catalog:Provider` | `Mock` | Proveedor de catálogo (por ahora solo `Mock`). |
| `Catalog:MockFile` | `data/mock-catalog.json` | Catálogo simulado. |
| `Catalog:SearchCacheMinutes` | `30` | Tiempo que se recuerdan los resultados de búsqueda. |
| `Library:File` | `data/biblioteca.json` | Biblioteca del usuario (se crea al arrancar; no se versiona). |
| `Library:SeedFile` | `data/biblioteca.seed.json` | Datos iniciales si la biblioteca no existe. |

Las rutas relativas se resuelven contra la carpeta del proyecto del servidor. Para reiniciar la demo, borra
`data/biblioteca.json` con el servidor detenido.

### Cliente
| Clave | Por defecto | Descripción |
| --- | --- | --- |
| `Mcp:Url` | `http://localhost:5000/mcp` | URL del servidor MCP. |
| `Llm:BaseUrl` / `Llm:ChatPath` | `http://localhost:11434` / `/api/chat` | API de Ollama. |
| `Llm:Model` | `qwen3.5:9b` | Modelo local. |
| `Llm:Think` | `false` | Desactiva el "pensamiento" de Qwen3.x. Ponlo en `null` si el modelo no admite el parámetro. |
| `Llm:Temperature` | `0.2` | |
| `Llm:NumCtx` | `8192` | Tamaño de contexto (bájalo a 4096 si no cabe en la GPU). |
| `Llm:TimeoutSeconds` | `180` | Tiempo máximo por llamada a Ollama. |
| `Chat:MaxToolIterations` | `6` | Máximo de llamadas al LLM por mensaje (evita bucles). |
| `Chat:ShowRequestJson` | `false` | Igual que `/debug`. |

---

## 5. Herramientas MCP

Todas devuelven el mismo sobre JSON:

```json
{ "ok": true,  "mensaje": "Se encontraron 4 canciones parecidas a 'hello'.", "datos": { "consulta": "hello", "total": 4, "resultados": [ ... ] } }
{ "ok": false, "error": { "codigo": "LIMITE_FUERA_DE_RANGO", "campo": "limite", "mensaje": "El límite debe estar entre 1 y 10. Recibido: 25." } }
```

| Herramienta | Parámetros | Validaciones | Devuelve |
| --- | --- | --- | --- |
| `buscar_canciones` (solo lectura) | `consulta` (requerido), `limite` = 10 | `consulta` de 2 a 100 caracteres; `limite` de 1 a 10. | Hasta 10 resultados ordenados por similitud: `opcion, id, nombre, artista, genero, album, anio`. |
| `guardar_cancion_encontrada` | `id` (requerido), `genero` (opcional) | El `id` debe existir. Si la canción no tiene género y no se envía → `GENERO_REQUERIDO`. Sin duplicados. | La canción guardada. |
| `guardar_cancion_manual` | `nombre`, `genero` (requeridos), `artista` (opcional) | `nombre` 1–150, `genero` 2–50, `artista` ≤ 100. `None`/`desconocido` cuentan como omitido. Sin duplicados (nombre + artista). | La canción guardada (`artista: null` si se omitió). |
| `listar_canciones_guardadas` (solo lectura) | `agrupar_por` = `ninguno` | `ninguno`, `artista` o `genero`. | Lista o grupos `{ clave, total, canciones }`. Las canciones sin artista van a **"Sin artista"**. |
| `canciones_guardadas_por_artista` (solo lectura) | `artista` (requerido) | 1–100 caracteres. Sin distinguir mayúsculas ni acentos; acepta coincidencia parcial. | Canciones del artista (lista vacía con `mensaje` si no hay). |
| `canciones_guardadas_por_genero` (solo lectura) | `genero` (requerido) | 2–50 caracteres, misma normalización. | Canciones del género. |

**Búsqueda "parecida":** ignora mayúsculas, acentos y puntuación, y tolera errores de escritura ("despasito" encuentra
"Despacito"). Asigna 100 si el nombre es igual, 85 si empieza igual, 70 si lo contiene, 65 si todas las palabras aparecen
en el nombre + artista, y entre 50 y 60 por distancia de Levenshtein. Descarta lo que queda por debajo de 30.

**Códigos de error:** `CONSULTA_VACIA`, `CONSULTA_LONGITUD_INVALIDA`, `LIMITE_FUERA_DE_RANGO`, `ID_INVALIDO`,
`CANCION_NO_ENCONTRADA`, `NOMBRE_REQUERIDO`, `GENERO_REQUERIDO`, `ARTISTA_REQUERIDO`, `CAMPO_DEMASIADO_CORTO`,
`CAMPO_DEMASIADO_LARGO`, `CANCION_DUPLICADA`, `AGRUPACION_INVALIDA`, `ERROR_PROVEEDOR`, `ERROR_ALMACENAMIENTO`. El cliente
agrega `HERRAMIENTA_DESCONOCIDA` (el modelo pidió una herramienta inexistente) y `ERROR_MCP` (el servidor no respondió).

Los errores de validación no lanzan excepciones: devuelven `ok:false` con un mensaje que el LLM le explica al usuario.
"Sin resultados" no es error (`ok:true`, `total: 0`).

---

## 6. Modelo elegido

Se ejecutó el guion completo de demo (plan, sección 10.3) con cada modelo disponible, en una RX 6600 con 100% GPU:

| Modelo | Tiempo del guion | Resultado |
| --- | --- | --- |
| **`qwen3.5:9b`** (elegido) | ~70 s | Hace bien los 11 pasos: elige la herramienta y los argumentos correctos, omite el artista desconocido, pide el género cuando falta y explica los errores. |
| `qwen2.5:7b` | ~86 s | Falla 3 pasos: no guardó la canción manual (pidió un nombre que ya tenía), no buscó la canción sin género y luego la guardó con la herramienta manual en lugar del catálogo. |
| `qwen3:8b` | — | No se probó (no estaba descargado). |

Transcripciones: [comparacion-qwen3.5-9b.txt](docs/evidencias/comparacion-qwen3.5-9b.txt) y
[comparacion-qwen2.5-7b.txt](docs/evidencias/comparacion-qwen2.5-7b.txt).

---

## 7. Evidencias

| # | Evidencia | Archivo |
| --- | --- | --- |
| 1 | Servidor MCP iniciado y accesible (consola + `curl http://localhost:5000/`) | [01-servidor.txt](docs/evidencias/01-servidor.txt) |
| 2 | Cliente mostrando el modelo, la URL del LLM y la URL de MCP | [02-config-cliente.txt](docs/evidencias/02-config-cliente.txt) |
| 3 | Descubrimiento de herramientas | [03-herramientas.txt](docs/evidencias/03-herramientas.txt) |
| 4 | Conversación completa con llamadas MCP y respuesta final (con `/debug`: JSON enviado a `/api/chat`) | [04-conversacion.txt](docs/evidencias/04-conversacion.txt) |
| 5 | Validaciones y errores controlados (`CANCION_DUPLICADA`, `GENERO_REQUERIDO`, `LIMITE_FUERA_DE_RANGO`, ...) | [05-error-controlado.txt](docs/evidencias/05-error-controlado.txt) |

Para generar transcripciones nuevas en PowerShell: `Start-Transcript -Path docs/evidencias/04-conversacion.txt`, usar el chat
y luego `Stop-Transcript`.

### Correspondencia con la rúbrica
| Criterio | Dónde se cumple |
| --- | --- |
| Herramienta propia y útil (25) | 6 herramientas de búsqueda y biblioteca musical (sección 5). |
| HTTP + validación (20) | Streamable HTTP con host, puerto y ruta configurables; validaciones y códigos de error (secciones 4 y 5). |
| Cliente con llamadas reales (25) | `ChatOrchestrator` + Ollama `/api/chat` con `tool_calls` (evidencia 4). |
| Configuración externa (15) | `appsettings` + variables de entorno + argumentos; se imprime al arrancar (sección 4, evidencia 2). |
| Documentación y evidencias (15) | Este README y `docs/evidencias/`. |

---

## 8. Pruebas

```powershell
dotnet test
```

54 pruebas: validaciones (`ToolValidatorTests`), búsqueda del catálogo (`MockCatalogSearchTests`: "hello" → 4,
"despasito" → Despacito, "bésame" = "besame", "love" → exactamente 10), biblioteca con directorio temporal
(`JsonSongLibraryRepositoryTests`: seed, duplicados, "Sin artista", escritura atómica, archivo corrupto), adaptador MCP → Ollama
(`McpToolAdapterTests`) y ciclo del orquestador con Ollama y MCP falsos (`ChatOrchestratorTests`: varias `tool_calls`,
tope de iteraciones, herramienta desconocida).

---

## 9. Trabajo futuro

- **Catálogo real (Spotify o YouTube):** se agrega un proveedor que implemente `ISongCatalogProvider` y se selecciona con
  `Catalog:Provider`. Los pasos y las limitaciones (Premium, `limit` máximo 10, cuotas, géneros) están en la sección 13 del
  [plan](docs/PLAN_AsistenteMusical_MCP.md).
- **UI de chat web:** un proyecto nuevo (por ejemplo, Blazor) que reutilice `ChatCore` con otro `IChatObserver`.
