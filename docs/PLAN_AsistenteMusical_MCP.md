# Plan de proyecto: Asistente Musical con MCP + LLM local (C# / .NET 10)

> **Documento de arranque para el agente de desarrollo (VS Code).**
> Contiene decisiones de arquitectura, estructura de la solución, comandos de inicialización, especificación de herramientas MCP, flujo del cliente, pruebas, evidencias y la guía (diferida) para migrar del catálogo simulado a la API real de Spotify o YouTube.

---

## 0. Reglas para el agente (léelas antes de escribir código)

1. **El catálogo de canciones se consulta en un JSON simulado (`mock-catalog.json`) hasta que el usuario indique lo contrario.** No implementes clientes reales de Spotify ni de YouTube. La sección 13 solo documenta cómo se hará la migración cuando se pida.
2. Todo acceso al catálogo pasa por la interfaz `ISongCatalogProvider`. El resto del sistema (herramientas MCP, biblioteca, cliente) **no debe saber** de dónde vienen los datos.
3. La interfaz de usuario es **consola** por ahora. La lógica de conversación va en una biblioteca de clases separada (`AsistenteMusical.ChatCore`) para poder reutilizarla después en una interfaz de chat web/escritorio sin reescribirla.
4. Las decisiones de **cuándo** y **con qué argumentos** llamar a una herramienta las toma el LLM. **Prohibido** usar `if/else`, regex o palabras clave sobre el texto del usuario para decidir llamadas.
5. Una búsqueda devuelve **como máximo 10 opciones**. El límite se hace cumplir en el **servidor** (validación), no solo en la presentación.
6. Textos visibles para el usuario, nombres de herramientas, mensajes de error y README: **en español**.
7. Sin secretos en el repositorio. Configuración de ejemplo en `*.example.json` / `.env.example`.
8. Al agregar paquetes NuGet usa la última versión **estable** disponible. Si una API del SDK de MCP no compila como aparece aquí, consulta la documentación oficial (https://csharp.sdk.modelcontextprotocol.io) y adapta; no degrades a versiones preview.
9. Trabaja por fases (sección 12). Al terminar cada fase, compila (`dotnet build`), corre pruebas (`dotnet test`) y verifica los criterios de aceptación antes de seguir.

---

## 1. Resumen de decisiones

| Tema | Decisión | Motivo |
| --- | --- | --- |
| Plataforma | **.NET 10 (LTS)**, C# 14 | LTS con soporte hasta noviembre de 2028. .NET 11 (STS) salió el 10-nov-2026, pero .NET 10 es la base estable y el objetivo explícito del SDK de MCP. |
| SDK MCP | `ModelContextProtocol.AspNetCore` (servidor) y `ModelContextProtocol.Core` (cliente), línea **2.x** estable | SDK oficial. En 2.x el transporte HTTP es *stateless* por defecto, así que el servidor no guarda estado de sesión: el estado vive en archivos. |
| Transporte | Streamable HTTP en `http://{host}:{puerto}/mcp` | Lo exige la práctica (HTTP, host y puerto configurables). |
| LLM local | **Ollama** + `qwen3.5:9b` (alternativas: `qwen3:8b`, `qwen2.5:7b`) | Llamadas a herramientas nativas y cabe en los 8 GB de VRAM de la RX 6600 (ver sección 3). |
| API del LLM | `POST /api/chat` de Ollama, `stream: false` | La sugiere la práctica y permite ver claramente el formato de `tool_calls`. |
| Catálogo | `MockSongCatalogProvider` sobre `data/mock-catalog.json` (forma parecida a la respuesta de Spotify) | Desarrollo sin credenciales; el cambio a la API real solo toca el proveedor. |
| Biblioteca del usuario | `data/biblioteca.json` con escritura atómica | Requisito del usuario (JSON). |
| UI | Consola (`AsistenteMusical.Chat.Console`) | UI web en el futuro, reutilizando `ChatCore`. |
| Pruebas | xUnit sobre validación, búsqueda y repositorio | Evidencia de validación y regresión. |

---

## 2. Requisitos previos

### 2.1 Hardware objetivo
- CPU Ryzen 5 5600X (6 núcleos/12 hilos), 16 GB DDR4-2666, **GPU Radeon RX 6600 (8 GB VRAM, RDNA2, gfx1032)**.

### 2.2 Software
| Herramienta | Verificación |
| --- | --- |
| .NET 10 SDK | `dotnet --list-sdks` → debe aparecer `10.0.x` |
| VS Code + extensión **C# Dev Kit** | — |
| Git | `git --version` |
| Ollama (versión reciente) | `ollama --version` |
| Controlador AMD Adrenalin actualizado (Windows) o Mesa/RADV (Linux) | — |
| *(Opcional)* Node.js LTS, para MCP Inspector | `node --version` |

> Si `dotnet --list-sdks` muestra solo el SDK 11, instala también el 10 o fija la versión con `global.json` (sección 6).

---

## 3. LLM local recomendado y configuración de Ollama en la RX 6600

### 3.1 Recomendación de modelo

| Prioridad | Modelo Ollama | Tamaño aprox. (Q4) | Cuándo usarlo |
| --- | --- | --- | --- |
| 1 (predeterminado) | `qwen3.5:9b` | ~6.6 GB | El mejor equilibrio para tool-calling con 8 GB de VRAM. |
| 2 | `qwen3:8b` | ~5.2 GB | Si `qwen3.5:9b` no cabe completo en la GPU o tarda demasiado. |
| 3 | `qwen2.5:7b` | ~4.7 GB | Es el modelo de ejemplo de la práctica; el más ligero y probado. |

Notas:
- La VRAM de 8 GB es justa para `qwen3.5:9b` + contexto. Usa `num_ctx = 8192` (configurable). Si `ollama ps` muestra un reparto CPU/GPU (por ejemplo `25%/75% CPU/GPU`), baja `num_ctx` a 4096 o cambia al modelo 2 o 3. Con la RAM DDR4-2666, la parte que corre en CPU es lenta.
- Los modelos Qwen3/3.5 pueden "pensar" antes de responder. Para un asistente de consola conviene `think: false` (configurable, sección 9.1). Si el modelo elegido no admite ese parámetro y Ollama devuelve error, deja `Think` en `null` para no enviarlo.
- **El modelo es configuración, no código.** Incluye en la fase 4 una prueba rápida con los tres modelos (sección 10.3) y deja el que mejor se comporte.

### 3.2 GPU AMD RX 6600 con Ollama
- **Windows (recomendado para este equipo):** la RX 6600 **no** está en la lista de GPUs ROCm de Ollama para Windows, pero Ollama incluye backend **Vulkan**, activo por defecto, y los controladores Adrenalin ya traen Vulkan. Instala Ollama con el instalador oficial y no hace falta configurar nada más.
- **Linux:** dos opciones: (a) Vulkan con Mesa/RADV, o (b) ROCm forzando el destino compatible con `HSA_OVERRIDE_GFX_VERSION=10.3.0` en el servicio de Ollama.
- **Verificación obligatoria:**
  ```bash
  ollama pull qwen3.5:9b
  ollama run qwen3.5:9b "Di hola en una frase"
  ollama ps          # Columna PROCESSOR: debe decir "100% GPU"
  ```

### 3.3 Prueba de tool-calling directa (antes de escribir código)
```bash
curl http://localhost:11434/api/chat -d '{
  "model": "qwen3.5:9b",
  "stream": false,
  "think": false,
  "messages": [{"role":"user","content":"Busca la canción hello"}],
  "tools": [{
    "type":"function",
    "function":{
      "name":"buscar_canciones",
      "description":"Busca canciones por nombre en el catálogo",
      "parameters":{"type":"object","properties":{"consulta":{"type":"string"}},"required":["consulta"]}
    }
  }]
}'
```
Se espera `message.tool_calls[0].function.name == "buscar_canciones"`. Si Ollama responde `does not support tools`, el modelo no sirve para la práctica.

---

## 4. Arquitectura

### 4.1 Componentes

```
┌──────────────────────────────┐        POST /api/chat        ┌──────────────────┐
│ AsistenteMusical.Chat.Console│ ───────────────────────────▶ │  Ollama (local)  │
│  (UI de consola)             │ ◀─────────────────────────── │  qwen3.5:9b      │
│        │ usa                 │      message / tool_calls    └──────────────────┘
│        ▼                     │
│ AsistenteMusical.ChatCore    │   MCP (Streamable HTTP)      ┌──────────────────────────────┐
│  - ChatOrchestrator (ciclo)  │ ───────────────────────────▶ │ AsistenteMusical.McpServer   │
│  - OllamaChatClient          │   ListTools / CallTool       │  - MusicTools (6 herramientas)│
│  - McpToolAdapter            │ ◀─────────────────────────── │  - ISongCatalogProvider      │
│  - IChatObserver (eventos)   │                              │      └ MockSongCatalogProvider│
└──────────────────────────────┘                              │  - ISongLibraryRepository    │
                                                              │      └ JsonSongLibraryRepo.  │
                                                              │  - SearchResultCache         │
                                                              └───────┬──────────────┬───────┘
                                                                      ▼              ▼
                                                        data/mock-catalog.json  data/biblioteca.json
```

### 4.2 Flujo de una consulta (obligatorio por la práctica)

```mermaid
sequenceDiagram
    participant U as Usuario
    participant C as Cliente (ChatCore)
    participant L as Ollama
    participant M as Servidor MCP
    C->>M: ListToolsAsync() (al iniciar)
    U->>C: "Busca la canción hello"
    C->>L: POST /api/chat (historial + tools)
    L-->>C: tool_calls: buscar_canciones{consulta:"hello"}
    C->>M: CallToolAsync("buscar_canciones", args)
    M-->>C: {ok:true, resultados:[...≤10]}
    C->>C: Muestra nombre, args y resultado; agrega mensaje role=tool
    C->>L: POST /api/chat (segunda llamada con historial actualizado)
    L-->>C: "Encontré 4 opciones: 1) Hello - Adele ... ¿Cuál es?"
    U->>C: "La 1, guárdala"
    C->>L: POST /api/chat
    L-->>C: tool_calls: guardar_cancion_encontrada{id:"trk-0001"}
    C->>M: CallToolAsync(...)
    M-->>C: {ok:true, guardada:{...}}
    C->>L: POST /api/chat
    L-->>C: "Listo, guardé Hello de Adele (Pop)."
```

### 4.3 Decisiones clave
- **Selección de la opción:** el resultado de `buscar_canciones` incluye `opcion` (1..N) e `id`. Ese resultado queda en el historial como mensaje `tool`, así que cuando el usuario dice "la 3", el LLM toma el `id` correspondiente y llama a `guardar_cancion_encontrada`. No hay estado de selección en el cliente.
- **`SearchResultCache` en el servidor:** guarda en memoria (30 min) las canciones devueltas por búsquedas recientes, indexadas por `id`. Para guardar no hace falta volver a consultar el proveedor, y con la API real eso ahorra llamadas.
- **Stateless:** el SDK 2.x no mantiene sesión MCP por defecto; nada depende de ella.
- **Preparado para UI futura:** `ChatOrchestrator` emite eventos a través de `IChatObserver`. La consola los imprime; una UI web los mostraría en pantalla.

---

## 5. Estructura de la solución

```
AsistenteMusical/
├─ global.json
├─ AsistenteMusical.slnx
├─ .gitignore
├─ .env.example
├─ README.md
├─ .vscode/
│  ├─ launch.json            # servidor, cliente y compuesto "Servidor + Chat"
│  └─ tasks.json
├─ docs/
│  ├─ PLAN_AsistenteMusical_MCP.md   # este documento
│  └─ evidencias/                    # transcripciones y capturas (sección 11)
├─ src/
│  ├─ AsistenteMusical.McpServer/
│  │  ├─ Program.cs
│  │  ├─ appsettings.json
│  │  ├─ appsettings.example.json
│  │  ├─ Configuration/ (ServerOptions.cs, CatalogOptions.cs, LibraryOptions.cs)
│  │  ├─ Models/        (CatalogSong.cs, SavedSong.cs, LibraryDocument.cs, ToolResponse.cs)
│  │  ├─ Catalog/       (ISongCatalogProvider.cs, MockSongCatalogProvider.cs, SearchResultCache.cs)
│  │  ├─ Library/       (ISongLibraryRepository.cs, JsonSongLibraryRepository.cs)
│  │  ├─ Validation/    (ToolValidator.cs, ErrorCodes.cs)
│  │  ├─ Text/          (TextNormalizer.cs, SimilarityScorer.cs)
│  │  ├─ Tools/         (MusicTools.cs)
│  │  └─ data/
│  │     ├─ mock-catalog.json
│  │     └─ biblioteca.seed.json     # datos iniciales para la demo
│  ├─ AsistenteMusical.ChatCore/
│  │  ├─ Configuration/ (AppConfig.cs: McpOptions, LlmOptions, ChatOptions)
│  │  ├─ Ollama/        (OllamaChatClient.cs, OllamaModels.cs)
│  │  ├─ Mcp/           (McpConnection.cs, McpToolAdapter.cs)
│  │  ├─ ChatOrchestrator.cs
│  │  ├─ IChatObserver.cs
│  │  └─ SystemPrompt.cs
│  └─ AsistenteMusical.Chat.Console/
│     ├─ Program.cs
│     ├─ ConsoleChatObserver.cs
│     ├─ ToolResultRenderer.cs
│     ├─ appsettings.json
│     └─ appsettings.example.json
└─ tests/
   └─ AsistenteMusical.Tests/
      ├─ ToolValidatorTests.cs
      ├─ MockCatalogSearchTests.cs
      ├─ JsonSongLibraryRepositoryTests.cs
      └─ McpToolAdapterTests.cs
```

---

## 6. Inicialización (comandos)

Ejecutar desde la carpeta donde vivirá el repositorio (PowerShell o bash):

```bash
mkdir AsistenteMusical && cd AsistenteMusical
git init
dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature
dotnet new gitignore
dotnet new sln -n AsistenteMusical            # en .NET 10 genera AsistenteMusical.slnx

dotnet new web     -n AsistenteMusical.McpServer       -o src/AsistenteMusical.McpServer      -f net10.0
dotnet new classlib -n AsistenteMusical.ChatCore       -o src/AsistenteMusical.ChatCore       -f net10.0
dotnet new console -n AsistenteMusical.Chat.Console    -o src/AsistenteMusical.Chat.Console   -f net10.0
dotnet new xunit   -n AsistenteMusical.Tests           -o tests/AsistenteMusical.Tests        -f net10.0

dotnet sln add src/AsistenteMusical.McpServer src/AsistenteMusical.ChatCore src/AsistenteMusical.Chat.Console tests/AsistenteMusical.Tests

# Referencias entre proyectos
dotnet add src/AsistenteMusical.Chat.Console reference src/AsistenteMusical.ChatCore
dotnet add tests/AsistenteMusical.Tests reference src/AsistenteMusical.McpServer src/AsistenteMusical.ChatCore

# Paquetes
dotnet add src/AsistenteMusical.McpServer package ModelContextProtocol.AspNetCore
dotnet add src/AsistenteMusical.ChatCore  package ModelContextProtocol.Core
dotnet add src/AsistenteMusical.ChatCore  package Microsoft.Extensions.Configuration.Binder
dotnet add src/AsistenteMusical.Chat.Console package Microsoft.Extensions.Configuration.Json
dotnet add src/AsistenteMusical.Chat.Console package Microsoft.Extensions.Configuration.EnvironmentVariables
dotnet add src/AsistenteMusical.Chat.Console package Microsoft.Extensions.Configuration.CommandLine
dotnet add src/AsistenteMusical.Chat.Console package Microsoft.Extensions.Configuration.Binder
# (Opcional) tablas bonitas en consola:
# dotnet add src/AsistenteMusical.Chat.Console package Spectre.Console

dotnet build
```

Ajustes posteriores:
- En `.csproj` del servidor y del cliente: los `appsettings.json` y la carpeta `data/` con `CopyToOutputDirectory=PreserveNewest`. Aun así, resuelve las rutas de `data/` contra `ContentRootPath` (servidor) o `AppContext.BaseDirectory` (cliente).
- `.gitignore`: agrega `**/data/biblioteca.json` (archivo de ejecución), `.env`, `appsettings.Local.json`. **Sí** se versionan `mock-catalog.json` y `biblioteca.seed.json`.
- `.vscode/launch.json`: el cliente necesita `"console": "integratedTerminal"` para que `Console.ReadLine()` funcione. Crea una configuración compuesta que arranque primero el servidor y luego el chat.

---

## 7. Servidor MCP

### 7.1 Configuración (`appsettings.example.json`)
```json
{
  "Server": { "Host": "localhost", "Port": 5000, "Path": "/mcp" },
  "Catalog": {
    "Provider": "Mock",
    "MockFile": "data/mock-catalog.json",
    "MaxResults": 10,
    "SearchCacheMinutes": 30
  },
  "Library": {
    "File": "data/biblioteca.json",
    "SeedFile": "data/biblioteca.seed.json"
  },
  "Spotify": { "ClientId": "", "ClientSecret": "", "Market": "MX" },
  "YouTube": { "ApiKey": "", "RegionCode": "MX" },
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } }
}
```
Se puede sobrescribir por variables de entorno (`Server__Port=5050`) o argumentos (`--Server:Port=5050`). Para escuchar en red local usa `Host = 0.0.0.0`.

### 7.2 `Program.cs` (esqueleto)
```csharp
var builder = WebApplication.CreateBuilder(args);

var server = builder.Configuration.GetSection("Server").Get<ServerOptions>() ?? new();
builder.WebHost.UseUrls($"http://{server.Host}:{server.Port}");

builder.Services.Configure<CatalogOptions>(builder.Configuration.GetSection("Catalog"));
builder.Services.Configure<LibraryOptions>(builder.Configuration.GetSection("Library"));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SearchResultCache>();
builder.Services.AddSingleton<ISongLibraryRepository, JsonSongLibraryRepository>();

// Selección del proveedor de catálogo por configuración.
builder.Services.AddSingleton<ISongCatalogProvider>(sp =>
{
    var opts = sp.GetRequiredService<IOptions<CatalogOptions>>().Value;
    return opts.Provider switch
    {
        "Mock" => ActivatorUtilities.CreateInstance<MockSongCatalogProvider>(sp),
        // "Spotify" => ...  (NO implementar hasta que se indique, ver sección 13)
        // "YouTube" => ...
        _ => throw new InvalidOperationException(
                $"Proveedor de catálogo '{opts.Provider}' no implementado. Usa 'Mock'.")
    };
});

builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithTools<MusicTools>();

var app = builder.Build();

var mcpUrl = $"http://{server.Host}:{server.Port}{server.Path}";
app.MapGet("/", (IOptions<CatalogOptions> c) => Results.Ok(new
{
    servicio = "AsistenteMusical MCP",
    mcp = mcpUrl,
    proveedorCatalogo = c.Value.Provider,
    estado = "activo"
}));
app.MapMcp(server.Path);

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine("════════════════════════════════════════");
    Console.WriteLine(" Servidor MCP - Asistente Musical");
    Console.WriteLine($" URL MCP:        {mcpUrl}");
    Console.WriteLine($" Proveedor:      {app.Services.GetRequiredService<IOptions<CatalogOptions>>().Value.Provider}");
    Console.WriteLine($" Herramientas:   buscar_canciones, guardar_cancion_encontrada, guardar_cancion_manual,");
    Console.WriteLine( "                 listar_canciones_guardadas, canciones_guardadas_por_artista, canciones_guardadas_por_genero");
    Console.WriteLine("════════════════════════════════════════");
});

app.Run();
```
> La lista de herramientas impresa puede generarse por reflexión (métodos con `[McpServerTool]`) en vez de escribirse a mano.

### 7.3 Herramientas MCP

Convención: nombres en `snake_case` y en español, con `[McpServerTool(Name = "...")]` y `[Description]` en el método y en **cada** parámetro (esas descripciones forman el esquema que verá el LLM).

| # | Herramienta | Parámetros | Validaciones | Devuelve |
| --- | --- | --- | --- | --- |
| 1 | `buscar_canciones` (ReadOnly) | `consulta: string` (requerido), `limite: int = 10` | `consulta` sin vacíos, 2–100 caracteres. `limite` entre 1 y 10. | Hasta `limite` resultados ordenados por similitud: `opcion, id, nombre, artista, genero, album, anio`. |
| 2 | `guardar_cancion_encontrada` | `id: string` (requerido), `genero: string?` (opcional, sustituye o completa el género) | `id` existe en la caché de búsqueda o en el proveedor. Si la canción no trae género y no se envía `genero` → `GENERO_REQUERIDO`. No duplicada. | La canción guardada. |
| 3 | `guardar_cancion_manual` | `nombre: string` (requerido), `genero: string` (requerido), `artista: string?` (opcional) | `nombre` 1–150, `genero` 2–50, `artista` ≤100 si viene. No duplicada (`nombre` + `artista` normalizados). | La canción guardada (con `artista: null` si se omitió). |
| 4 | `listar_canciones_guardadas` (ReadOnly) | `agrupar_por: string = "ninguno"` | Valores permitidos: `ninguno`, `artista`, `genero`. | Lista plana o grupos `{ clave, total, canciones[] }`. Las canciones sin artista van al grupo **"Sin artista"**. |
| 5 | `canciones_guardadas_por_artista` (ReadOnly) | `artista: string` (requerido) | 1–100 caracteres. Comparación sin distinguir mayúsculas ni acentos; acepta coincidencia parcial. | Canciones de ese artista. Si no hay ninguna, `ok:true` con lista vacía y `mensaje`. |
| 6 | `canciones_guardadas_por_genero` (ReadOnly) | `genero: string` (requerido) | 2–50 caracteres, misma normalización. | Canciones de ese género. |

Descripciones sugeridas (importan mucho para modelos pequeños):
- `buscar_canciones`: *"Busca canciones en el catálogo musical por nombre, y opcionalmente por artista, por ejemplo 'hello adele'. Devuelve como máximo 10 opciones numeradas. Úsala cuando el usuario quiera encontrar una canción; después pregúntale cuál de las opciones es la que busca."*
- `guardar_cancion_encontrada`: *"Guarda en la biblioteca del usuario una canción que salió en una búsqueda previa. Requiere el 'id' exacto del resultado elegido por el usuario."*
- `guardar_cancion_manual`: *"Guarda una canción escrita por el usuario sin buscarla en el catálogo. 'nombre' y 'genero' son obligatorios; 'artista' es opcional y se puede omitir."*

### 7.4 Formato de respuesta y errores

Todas las herramientas devuelven el mismo sobre JSON (el SDK lo serializa a `TextContentBlock`):

```json
{ "ok": true,  "mensaje": "Se encontraron 4 canciones parecidas a 'hello'.", "datos": { ... } }
{ "ok": false, "error": { "codigo": "LIMITE_FUERA_DE_RANGO", "campo": "limite",
                          "mensaje": "El límite debe estar entre 1 y 10. Recibido: 25." } }
```

Códigos (`ErrorCodes.cs`): `CONSULTA_VACIA`, `CONSULTA_LONGITUD_INVALIDA`, `LIMITE_FUERA_DE_RANGO`, `ID_INVALIDO`, `CANCION_NO_ENCONTRADA`, `NOMBRE_REQUERIDO`, `GENERO_REQUERIDO`, `CAMPO_DEMASIADO_LARGO`, `CANCION_DUPLICADA`, `AGRUPACION_INVALIDA`, `ERROR_PROVEEDOR`, `ERROR_ALMACENAMIENTO`.

Reglas:
- Los errores de validación **no** lanzan excepción: devuelven `ok:false` con un mensaje claro que el LLM pueda explicar al usuario.
- Los errores inesperados (E/S, proveedor) se registran en el log del servidor y devuelven `ERROR_PROVEEDOR` o `ERROR_ALMACENAMIENTO` sin trazas internas.
- "Sin resultados" **no** es error: `ok:true`, `datos.total = 0` y un `mensaje`.

Ejemplo de `buscar_canciones("hello")`:
```json
{
  "ok": true,
  "mensaje": "Se encontraron 4 canciones parecidas a 'hello'.",
  "datos": {
    "consulta": "hello",
    "total": 4,
    "resultados": [
      { "opcion": 1, "id": "trk-0001", "nombre": "Hello", "artista": "Adele", "genero": "Pop", "album": "25", "anio": 2015 },
      { "opcion": 2, "id": "trk-0002", "nombre": "Hello", "artista": "Lionel Richie", "genero": "R&B/Soul", "album": "Can't Slow Down", "anio": 1983 },
      { "opcion": 3, "id": "trk-0003", "nombre": "Hello", "artista": "Evanescence", "genero": "Rock", "album": "Fallen", "anio": 2003 },
      { "opcion": 4, "id": "trk-0004", "nombre": "Hello", "artista": "Martin Solveig & Dragonette", "genero": "Electrónica", "album": "Smash", "anio": 2011 }
    ]
  }
}
```

### 7.5 Esqueleto de la clase de herramientas
```csharp
[McpServerToolType]
public sealed class MusicTools(
    ISongCatalogProvider catalog,
    ISongLibraryRepository library,
    SearchResultCache cache,
    ILogger<MusicTools> logger)
{
    [McpServerTool(Name = "buscar_canciones", ReadOnly = true)]
    [Description("Busca canciones en el catálogo musical por nombre ... máximo 10 opciones numeradas ...")]
    public async Task<ToolResponse> BuscarCanciones(
        [Description("Nombre de la canción, opcionalmente con el artista. Ej: 'hello adele'")] string consulta,
        [Description("Máximo de resultados, entre 1 y 10. Por defecto 10.")] int limite = 10,
        CancellationToken ct = default)
    {
        var error = ToolValidator.ValidarConsulta(consulta) ?? ToolValidator.ValidarLimite(limite);
        if (error is not null) return ToolResponse.Fail(error);

        try
        {
            var canciones = await catalog.SearchAsync(consulta.Trim(), limite, ct);
            cache.AddRange(canciones);
            var resultados = canciones.Select((c, i) => SearchResultDto.From(c, i + 1)).ToList();
            return ToolResponse.Ok(
                resultados.Count == 0
                    ? $"No se encontraron canciones parecidas a '{consulta}'."
                    : $"Se encontraron {resultados.Count} canciones parecidas a '{consulta}'.",
                new { consulta, total = resultados.Count, resultados });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error del proveedor de catálogo");
            return ToolResponse.Fail(ErrorCodes.ErrorProveedor, null,
                "No fue posible consultar el catálogo en este momento.");
        }
    }

    // ... resto de herramientas siguiendo la tabla 7.3
}
```

### 7.6 Catálogo: interfaz y proveedor simulado
```csharp
public sealed record CatalogSong(
    string Id, string Nombre, IReadOnlyList<string> Artistas, string? Genero,
    string? Album, int? Anio, string Proveedor);

public interface ISongCatalogProvider
{
    string Nombre { get; }                                  // "Mock", "Spotify", "YouTube"
    Task<IReadOnlyList<CatalogSong>> SearchAsync(string consulta, int limite, CancellationToken ct);
    Task<CatalogSong?> GetByIdAsync(string id, CancellationToken ct);
}
```

**Algoritmo de búsqueda "parecida" del mock** (en `SimilarityScorer`):
1. Normalizar consulta y campos: minúsculas, sin acentos (`NormalizationForm.FormD` y quitar `NonSpacingMark`), sin signos de puntuación y con espacios colapsados.
2. Puntuación por canción, sobre `nombre` y sobre `nombre + artistas`:
   - nombre igual a la consulta → 100
   - nombre empieza con la consulta → 85
   - nombre contiene la consulta → 70
   - todos los tokens de la consulta aparecen en `nombre + artistas` → 65
   - similitud por distancia de Levenshtein ≥ 0.75 (tolera errores como "despasito") → 50–60, proporcional
   - coincidencia parcial de tokens → 10 × fracción de tokens encontrados
3. Descartar puntuaciones < 30, ordenar de mayor a menor (desempate: año más reciente) y tomar `limite`.

### 7.7 Biblioteca (`JsonSongLibraryRepository`)
- Al arrancar: si no existe `biblioteca.json`, se copia `biblioteca.seed.json` (o se crea uno vacío).
- Lecturas y escrituras protegidas con `SemaphoreSlim(1,1)`.
- **Escritura atómica:** serializar a `biblioteca.json.tmp` y luego `File.Move(tmp, destino, overwrite: true)`.
- JSON con `WriteIndented = true` y `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` para que los acentos se lean bien.
- Métodos: `GetAllAsync`, `AddAsync` (comprueba duplicados), `GetByArtistAsync`, `GetByGenreAsync`.

---

## 8. Datos

### 8.1 `mock-catalog.json` (simula la respuesta de búsqueda de Spotify)
La forma imita `GET /v1/search?type=track` para que la migración sea un simple cambio de mapeo. **Diferencia intencional:** en Spotify real, los artistas dentro de un track **no** traen `genres`. En el mock se incluyen para simular el dato que después se obtendría con `GET /v1/artists/{id}`.

```json
{
  "tracks": {
    "items": [
      {
        "id": "trk-0001",
        "name": "Hello",
        "artists": [ { "id": "art-001", "name": "Adele", "genres": ["Pop"] } ],
        "album": { "name": "25", "release_date": "2015-11-20" },
        "duration_ms": 295502
      },
      {
        "id": "trk-0002",
        "name": "Hello",
        "artists": [ { "id": "art-002", "name": "Lionel Richie", "genres": ["R&B/Soul"] } ],
        "album": { "name": "Can't Slow Down", "release_date": "1983-10-11" },
        "duration_ms": 251000
      },
      {
        "id": "trk-0010",
        "name": "Bésame Mucho",
        "artists": [ { "id": "art-010", "name": "Andrea Bocelli", "genres": ["Clásica/Pop"] } ],
        "album": { "name": "Amore", "release_date": "2006-01-30" },
        "duration_ms": 247000
      },
      {
        "id": "trk-0011",
        "name": "Bésame Mucho",
        "artists": [ { "id": "art-011", "name": "The Beatles", "genres": ["Rock"] } ],
        "album": { "name": "Anthology 1", "release_date": "1995-11-21" },
        "duration_ms": 157000
      },
      {
        "id": "trk-0020",
        "name": "Yesterday",
        "artists": [ { "id": "art-011", "name": "The Beatles", "genres": ["Rock"] } ],
        "album": { "name": "Help!", "release_date": "1965-08-06" },
        "duration_ms": 125000
      },
      {
        "id": "trk-0021",
        "name": "Yesterday Once More",
        "artists": [ { "id": "art-020", "name": "Carpenters", "genres": ["Pop"] } ],
        "album": { "name": "Now & Then", "release_date": "1973-05-01" },
        "duration_ms": 239000
      },
      {
        "id": "trk-0099",
        "name": "Canción Sin Género Demo",
        "artists": [ { "id": "art-099", "name": "Artista Demo", "genres": [] } ],
        "album": { "name": "Demo", "release_date": "2024-01-01" },
        "duration_ms": 180000
      }
    ]
  }
}
```

**Tarea del agente:** completar el catálogo hasta **al menos 50 canciones** con datos reales y conocidos (nombre, artista, álbum, año) y géneros coherentes en español. Debe incluir:
- **Familias de nombres parecidos**, para que una búsqueda devuelva varias opciones: "Hello" (4), "Bésame Mucho" (3 o más), "Yesterday" (2 o más), "Despacito" y un título parecido, "Hurt" (Nine Inch Nails / Johnny Cash), "Halo" (Beyoncé / Depeche Mode), "Hallelujah" (Leonard Cohen / Jeff Buckley / Pentatonix), etc.
- **Al menos una familia de 11 o más coincidencias** (por ejemplo, títulos que contengan "Love"), para demostrar el tope de 10.
- Varios géneros (Pop, Rock, Reggaetón, Balada, Bolero, Regional Mexicano, Electrónica, Hip-Hop, R&B/Soul, Jazz), varias canciones del mismo artista (para agrupar) y canciones con acentos (para probar la normalización).
- Una canción con `genres: []` (como `trk-0099`) para demostrar `GENERO_REQUERIDO` en `guardar_cancion_encontrada`.

### 8.2 `biblioteca.json` / `biblioteca.seed.json`
```json
{
  "version": 1,
  "actualizado": "2026-11-22T00:00:00Z",
  "canciones": [
    {
      "id": "6f1c2a4e-...-guid",
      "nombre": "Yesterday",
      "artista": "The Beatles",
      "genero": "Rock",
      "album": "Help!",
      "anio": 1965,
      "origen": "catalogo",
      "proveedor": "Mock",
      "idExterno": "trk-0020",
      "guardadaEn": "2026-11-22T00:00:00Z"
    },
    {
      "id": "a93e...-guid",
      "nombre": "Canción del viaje",
      "artista": null,
      "genero": "Rock",
      "origen": "manual",
      "guardadaEn": "2026-11-22T00:00:00Z"
    }
  ]
}
```
El *seed* trae 3–5 canciones para que la demo de listar o agrupar funcione desde el primer arranque.

---

## 9. Cliente de chat

### 9.1 Configuración (`appsettings.example.json` del cliente)
```json
{
  "Mcp": { "Url": "http://localhost:5000/mcp" },
  "Llm": {
    "Provider": "ollama",
    "BaseUrl": "http://localhost:11434",
    "ChatPath": "/api/chat",
    "Model": "qwen3.5:9b",
    "Think": false,
    "Temperature": 0.2,
    "NumCtx": 8192,
    "TimeoutSeconds": 180
  },
  "Chat": { "MaxToolIterations": 6, "ShowRequestJson": false }
}
```
Orden de precedencia: `appsettings.json` → variables de entorno con prefijo `ASISTENTE_` (`ASISTENTE_Llm__Model=qwen3:8b`) → argumentos (`--Llm:Model=qwen3:8b`).

`.env.example` (documentación de las variables, sin secretos):
```
ASISTENTE_Mcp__Url=http://localhost:5000/mcp
ASISTENTE_Llm__BaseUrl=http://localhost:11434
ASISTENTE_Llm__Model=qwen3.5:9b
```

### 9.2 Salida al arrancar (evidencias 2 y 3)
```
Configuración efectiva
  Modelo local:  qwen3.5:9b   (think=false, num_ctx=8192)
  API del LLM:   http://localhost:11434/api/chat
  Servidor MCP:  http://localhost:5000/mcp

Conectando al servidor MCP... conectado.
Herramientas MCP descubiertas (6):
  - buscar_canciones: Busca canciones en el catálogo musical...
  - guardar_cancion_encontrada: ...
  ...
Escribe tu mensaje. Comandos: /ayuda /herramientas /config /nueva /debug /mcp /salir
```
Si el servidor MCP u Ollama no responden, muestra un error claro con la URL que se intentó y sugerencias (¿el servidor está iniciado? ¿`ollama serve`?), sin trazas de pila.

### 9.3 Comandos de consola
| Comando | Acción |
| --- | --- |
| `/ayuda` | Lista los comandos. |
| `/herramientas` | Vuelve a ejecutar `ListToolsAsync` y muestra las herramientas. |
| `/config` | Muestra la configuración efectiva. |
| `/nueva` | Reinicia el historial (conserva el *system prompt*). |
| `/debug` | Activa o desactiva la impresión del JSON enviado a `/api/chat` (sirve de evidencia del cuerpo enviado). |
| `/mcp <herramienta> <json>` | Llama una herramienta directamente, sin LLM (diagnóstico y evidencia de validación). |
| `/salir` | Termina. |

### 9.4 Modelos de Ollama (`OllamaModels.cs`)
```csharp
public sealed class OllamaChatRequest
{
    [JsonPropertyName("model")]    public required string Model { get; init; }
    [JsonPropertyName("messages")] public required List<OllamaMessage> Messages { get; init; }
    [JsonPropertyName("tools")]    public List<OllamaTool>? Tools { get; init; }
    [JsonPropertyName("stream")]   public bool Stream { get; init; } = false;
    [JsonPropertyName("think")]    public bool? Think { get; init; }
    [JsonPropertyName("options")]  public Dictionary<string, object>? Options { get; init; }
}

public sealed class OllamaMessage
{
    [JsonPropertyName("role")]       public required string Role { get; init; }   // system|user|assistant|tool
    [JsonPropertyName("content")]    public string Content { get; init; } = "";
    [JsonPropertyName("thinking")]   public string? Thinking { get; init; }
    [JsonPropertyName("tool_calls")] public List<OllamaToolCall>? ToolCalls { get; init; }
    [JsonPropertyName("tool_name")]  public string? ToolName { get; init; }         // en mensajes role=tool
}

public sealed class OllamaToolCall
{
    [JsonPropertyName("function")] public required OllamaFunctionCall Function { get; init; }
}

public sealed class OllamaFunctionCall
{
    [JsonPropertyName("name")]      public required string Name { get; init; }
    [JsonPropertyName("arguments")] public JsonElement Arguments { get; init; }   // objeto (a veces string)
}

public sealed class OllamaTool
{
    [JsonPropertyName("type")]     public string Type { get; init; } = "function";
    [JsonPropertyName("function")] public required OllamaToolFunction Function { get; init; }
}

public sealed class OllamaToolFunction
{
    [JsonPropertyName("name")]        public required string Name { get; init; }
    [JsonPropertyName("description")] public string? Description { get; init; }
    [JsonPropertyName("parameters")]  public JsonElement Parameters { get; init; }
}
```
Serializar con `DefaultIgnoreCondition = WhenWritingNull`. Si `Think` es `null`, no se envía.

### 9.5 Adaptador MCP → Ollama (`McpToolAdapter`)
```csharp
public static OllamaTool ToOllamaTool(McpClientTool tool) => new()
{
    Function = new OllamaToolFunction
    {
        Name = tool.Name,
        Description = tool.Description,
        Parameters = tool.ProtocolTool.InputSchema   // JsonElement con el JSON Schema del SDK
    }
};

// Argumentos del LLM → diccionario para CallToolAsync.
public static Dictionary<string, object?> ToArguments(JsonElement args)
{
    if (args.ValueKind == JsonValueKind.String)            // algunos modelos mandan un string JSON
        args = JsonDocument.Parse(args.GetString() ?? "{}").RootElement;
    if (args.ValueKind != JsonValueKind.Object) return new();
    return args.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
}

// Texto del resultado MCP.
public static string ResultToText(CallToolResult r) =>
    string.Join("\n", r.Content.OfType<TextContentBlock>().Select(t => t.Text)) is { Length: > 0 } s
        ? s : "Sin resultado.";
```
> Nota: el apéndice de la práctica usa `Content.FirstOrDefault()?.ToString()`, que imprime el nombre del tipo y no el texto. Usa `TextContentBlock.Text`.

### 9.6 Ciclo del orquestador (`ChatOrchestrator`)
```text
historial = [system(SystemPrompt)]
herramientasOllama = mcpTools.Select(ToOllamaTool)

AL RECIBIR mensajeUsuario:
  historial.Add(user(mensajeUsuario))
  PARA iteración = 1..MaxToolIterations:
      observer.OnLlmRequest(iteración, historial, herramientas)      // "[LLM] Llamada #n a /api/chat..."
      respuesta = POST /api/chat {model, messages: historial, tools, stream:false, think, options}
      msg = respuesta.message
      historial.Add(msg)                                             // conservar el assistant CON tool_calls
      SI msg.tool_calls vacío:
          observer.OnFinalAnswer(msg.content); TERMINAR
      PARA CADA call EN msg.tool_calls:
          observer.OnToolRequested(call.name, call.arguments)        // "El modelo solicita: X"
          SI call.name no está en las herramientas descubiertas:
              resultado = {"ok":false,"error":{"codigo":"HERRAMIENTA_DESCONOCIDA",...}}
          SI NO:
              r = await mcp.CallToolAsync(call.name, ToArguments(call.arguments))
              resultado = ResultToText(r)  (+ marca IsError si aplica)
          observer.OnToolResult(call.name, resultado)                // "Resultado MCP: ..."
          historial.Add(tool(content: resultado, tool_name: call.name))
  SI se alcanzó el máximo: observer.OnWarning("Se alcanzó el máximo de llamadas a herramientas...")
```
Detalles:
- `options`: `{ "temperature": Temperature, "num_ctx": NumCtx }`.
- Si la conexión MCP se cae a mitad de conversación, reintenta una vez reconectando (`McpClient.CreateAsync`). Si vuelve a fallar, informa al usuario.
- Errores HTTP de Ollama: mostrar el código y el cuerpo (por ejemplo, `model not found` → sugerir `ollama pull <modelo>`).
- `CancellationToken` ligado a Ctrl+C para cancelar una llamada larga sin cerrar la app.

### 9.7 *System prompt* (`SystemPrompt.cs`)
```text
Eres un asistente musical que responde en español. Tienes herramientas para buscar canciones en un
catálogo y para administrar la biblioteca personal del usuario (archivo local).

Reglas:
- Nunca inventes canciones, artistas, géneros ni ids: usa las herramientas para obtener datos.
- Cuando el usuario quiera encontrar una canción, usa buscar_canciones. Muestra las opciones numeradas
  (nombre, artista y género) y pregunta cuál es la que busca.
- Para guardar una opción elegida usa guardar_cancion_encontrada con el "id" exacto de esa opción.
- Si el usuario quiere guardar una canción escribiéndola él mismo, usa guardar_cancion_manual.
  El nombre y el género son obligatorios y el artista es opcional. Si falta el género, pídeselo
  antes de llamar a la herramienta.
- Para mostrar la biblioteca usa listar_canciones_guardadas (puedes agrupar por artista o género),
  canciones_guardadas_por_artista o canciones_guardadas_por_genero.
- Si una herramienta devuelve ok=false, explica el problema al usuario con palabras sencillas y
  dile cómo corregirlo.
- Para saludos o preguntas generales, responde sin usar herramientas.
```
Esto **no** viola la regla de "no if/else": son instrucciones al modelo, que es quien decide.

### 9.8 Presentación en consola (`ConsoleChatObserver` y `ToolResultRenderer`)
Formato mínimo (coincide con el apéndice B de la práctica):
```
Tú: busca la canción hello
[LLM] Llamada #1 a POST /api/chat (2 mensajes, 6 herramientas)
[LLM] El modelo solicita: buscar_canciones
      Argumentos: {"consulta":"hello","limite":10}
[MCP] Llamando al servidor MCP...
[MCP] Resultado (ok): 4 canciones
      #  Nombre   Artista                       Género       Año
      1  Hello    Adele                         Pop          2015
      2  Hello    Lionel Richie                 R&B/Soul     1983
      ...
[HIST] Resultado agregado al historial como mensaje 'tool'
[LLM] Llamada #2 a POST /api/chat (4 mensajes)
Asistente: Encontré 4 canciones llamadas "Hello"... ¿Cuál de ellas buscas?
```
- `ToolResultRenderer` muestra los resultados con `resultados` o `canciones` como tabla (como máximo 10 filas para búsquedas) y el resto como JSON con sangría. Es solo presentación; la decisión sigue siendo del LLM.
- Colores: LLM en cian, MCP en amarillo, errores en rojo, asistente en verde.

---

## 10. Pruebas

### 10.1 Unitarias (xUnit)
- `ToolValidatorTests`: consulta vacía, de 1 carácter o de 101; límites 0, 1, 10 y 11; `agrupar_por` inválido; género vacío; artista `null` aceptado.
- `MockCatalogSearchTests`: "hello" devuelve las 4 versiones; "despasito" encuentra "Despacito"; "bésame" = "besame"; "love" devuelve exactamente 10; una consulta sin coincidencias devuelve 0.
- `JsonSongLibraryRepositoryTests` (con directorio temporal): crear desde el seed, agregar, rechazar duplicados, agrupar con "Sin artista", filtrar sin distinguir acentos y escritura atómica (el archivo sigue siendo JSON válido).
- `McpToolAdapterTests`: argumentos como objeto y como string, y conversión del esquema.

### 10.2 Prueba de integración del servidor (opcional y recomendada)
```bash
npx @modelcontextprotocol/inspector
# Transport: Streamable HTTP, URL: http://localhost:5000/mcp → List Tools → Call buscar_canciones
```

### 10.3 Guion de demo manual (base para las evidencias)
1. `Hola, ¿qué puedes hacer?` → responde **sin** herramientas.
2. `Busca la canción hello` → `buscar_canciones` → opciones → pregunta cuál.
3. `La de Adele, guárdala` → `guardar_cancion_encontrada{id:"trk-0001"}` → confirmación.
4. `Busca canciones con love` → exactamente 10 opciones.
5. `Guarda la canción "Mi canción del viaje", género rock, no sé el artista` → `guardar_cancion_manual` con artista omitido.
6. `Muéstrame mis canciones agrupadas por género` → `listar_canciones_guardadas{agrupar_por:"genero"}`.
7. `¿Qué canciones tengo de The Beatles?` → `canciones_guardadas_por_artista`.
8. **Error controlado:** `Guarda otra vez Hello de Adele` → `CANCION_DUPLICADA`, y el LLM lo explica.
9. **Error controlado 2:** buscar "Canción Sin Género Demo" y guardarla → `GENERO_REQUERIDO` → el LLM pide el género → el usuario lo da → se guarda.
10. **Validación directa:** `/mcp buscar_canciones {"consulta":"hello","limite":25}` → `LIMITE_FUERA_DE_RANGO`.
11. `/nueva` y una consulta adicional (demuestra varias conversaciones).

Haz la prueba de los pasos 2, 3 y 5 con los tres modelos de la sección 3.1. Anota en el README qué modelo quedó y por qué.

---

## 11. README y evidencias

El `README.md` debe incluir:
1. Descripción y diagrama (reutilizar la sección 4).
2. Requisitos e instalación (.NET 10, Ollama, modelo, notas de la RX 6600).
3. Configuración: tabla de claves, variables de entorno y argumentos, y archivos `*.example.json`.
4. Ejecución:
   ```bash
   # Terminal 1
   dotnet run --project src/AsistenteMusical.McpServer
   # Terminal 2
   dotnet run --project src/AsistenteMusical.Chat.Console
   # Con otro modelo o puerto:
   dotnet run --project src/AsistenteMusical.Chat.Console -- --Llm:Model=qwen3:8b --Mcp:Url=http://localhost:5050/mcp
   ```
5. Documentación de cada herramienta (tabla 7.3 + códigos de error).
6. Evidencias, guardadas en `docs/evidencias/` y enlazadas desde el README:

| # | Evidencia exigida | Cómo obtenerla | Archivo |
| --- | --- | --- | --- |
| 1 | Servidor MCP iniciado y accesible | Consola del servidor + `curl http://localhost:5000/` | `01-servidor.txt` / `.png` |
| 2 | Cliente mostrando modelo, URL del LLM y URL de MCP | Arranque del cliente | `02-config-cliente.txt` |
| 3 | Descubrimiento de herramientas | Arranque del cliente o `/herramientas` | `03-herramientas.txt` |
| 4 | Conversación completa con llamada MCP y respuesta final | Pasos 2–3 del guion, con `/debug` activado | `04-conversacion.txt` |
| 5 | Validación o error controlado | Pasos 8, 9 y 10 del guion | `05-error-controlado.txt` |

Para capturar transcripciones: PowerShell `Start-Transcript -Path docs/evidencias/04-conversacion.txt` … `Stop-Transcript`; en bash, `script` o `| tee`.

### Correspondencia con la rúbrica
| Criterio (pts) | Dónde se cumple |
| --- | --- |
| Herramienta propia y útil (25) | 6 herramientas de búsqueda y biblioteca musical (7.3) |
| HTTP + validación (20) | Streamable HTTP configurable (7.1–7.2), validaciones y códigos (7.3–7.4) |
| Cliente con llamadas reales (25) | `ChatOrchestrator` (9.6), salida visible (9.8) |
| Configuración externa (15) | `appsettings` + env + args (9.1, 7.1), impresión al arrancar (9.2) |
| Documentación y evidencias (15) | README + `docs/evidencias` (11) |

---

## 12. Plan de trabajo por fases

| Fase | Entregable | Criterios de aceptación |
| --- | --- | --- |
| **0. Entorno** | Ollama con el modelo en GPU y .NET 10 | `ollama ps` = 100% GPU; el `curl` de la sección 3.3 devuelve `tool_calls`. |
| **1. Andamiaje** | Solución y proyectos (sección 6), `.gitignore`, `.vscode` | `dotnet build` sin errores; primer commit. |
| **2. Dominio del servidor** | Modelos, `TextNormalizer`, `SimilarityScorer`, `MockSongCatalogProvider`, `JsonSongLibraryRepository`, `ToolValidator` y catálogo de 50+ canciones | Pruebas de 10.1 (excepto el adaptador) en verde. |
| **3. Servidor MCP** | `MusicTools` (6 herramientas), `Program.cs`, `GET /` | El servidor imprime su URL; MCP Inspector lista y ejecuta las 6 herramientas; los errores devuelven `ok:false`. |
| **4. ChatCore** | Configuración, `McpConnection`, `McpToolAdapter`, `OllamaChatClient`, `ChatOrchestrator`, `SystemPrompt` | Pruebas del adaptador en verde; el ciclo maneja varias `tool_calls` y el tope de iteraciones. |
| **5. Consola** | `Program.cs`, observer, renderer, comandos | Guion 10.3 completo con el modelo predeterminado; comparación de los 3 modelos documentada. |
| **6. Documentación** | README, `*.example.json`, `.env.example`, evidencias | Las 5 evidencias en `docs/evidencias/`; instrucciones probadas desde un clon limpio. |
| **7. (Diferida)** | Proveedor real de catálogo | **Solo cuando el usuario lo indique.** Ver sección 13. |
| **8. (Futura)** | UI de chat | Nuevo proyecto (por ejemplo, Blazor Server) que reutiliza `ChatCore` y otro `IChatObserver`. |

---

## 13. Migración futura a una API real (NO implementar hasta indicación)

### 13.1 Qué cambia y qué no
- **Cambia:** se agrega `SpotifySongCatalogProvider` o `YouTubeSongCatalogProvider` que implementa `ISongCatalogProvider`, más su registro en el `switch` de `Program.cs` y su sección de configuración.
- **No cambia:** `MusicTools`, validaciones, biblioteca, caché, cliente de chat y *system prompt*.
- El cambio se hace con `Catalog:Provider = "Spotify"`. El mock se conserva para pruebas y demos sin red.

### 13.2 Spotify Web API (opción recomendada)
**Condiciones vigentes (verificar antes de empezar, porque cambian con frecuencia):**
- Desde febrero/marzo de 2026, las apps en *Development Mode* requieren que el dueño tenga **Spotify Premium**, admiten **un Client ID por desarrollador** y como máximo **5 usuarios autorizados**.
- `GET /search`: **`limit` máximo 10** (antes 50) y valor por defecto 5. Coincide con nuestro tope de 10, así que envía siempre `limit=10`.
- Se eliminaron `Get Several Artists` y `Get Several Tracks`. También se quitó el campo `popularity` de tracks, artistas y álbumes. `GET /artists/{id}` sigue disponible.
- Guías: https://developer.spotify.com/documentation/web-api/tutorials/february-2026-migration-guide y el *changelog* más reciente.

**Pasos:**
1. Crear la app en https://developer.spotify.com/dashboard y obtener `Client ID` y `Client Secret`.
2. Guardar los secretos **fuera del repositorio**:
   ```bash
   cd src/AsistenteMusical.McpServer
   dotnet user-secrets init
   dotnet user-secrets set "Spotify:ClientId" "<id>"
   dotnet user-secrets set "Spotify:ClientSecret" "<secreto>"
   ```
   (O variables de entorno `Spotify__ClientId` / `Spotify__ClientSecret`.)
3. **Token (Client Credentials Flow)**, sin usuario, suficiente para búsqueda de metadatos:
   ```
   POST https://accounts.spotify.com/api/token
   Authorization: Basic base64(ClientId:ClientSecret)
   Content-Type: application/x-www-form-urlencoded
   grant_type=client_credentials
   → { "access_token": "...", "token_type": "Bearer", "expires_in": 3600 }
   ```
   Implementar `SpotifyTokenProvider` (singleton) que guarda el token en caché y lo renueva unos 60 s antes de que expire o al recibir `401`.
4. **Búsqueda:**
   ```
   GET https://api.spotify.com/v1/search?q={consulta}&type=track&limit=10&market=MX
   Authorization: Bearer {token}
   ```
   Mapeo hacia `CatalogSong`: `id → Id`, `name → Nombre`, `artists[].name → Artistas`, `album.name → Album`, `album.release_date[..4] → Anio`, `Proveedor = "Spotify"`, `Genero = null` (los tracks no traen género).
5. **Género (al guardar, no al buscar):** en `guardar_cancion_encontrada`, si la canción no trae género y el usuario no lo envió, consultar `GET /v1/artists/{artists[0].id}` y tomar `genres[0]`. Si `genres` viene vacío (pasa con frecuencia), responder `GENERO_REQUERIDO` y el LLM se lo pedirá al usuario. Esta lógica ya existe por el caso `trk-0099` del mock.
6. `GetByIdAsync`: primero `SearchResultCache`; si no está, `GET /v1/tracks/{id}`.
7. Resiliencia: `HttpClient` tipado con `AddHttpClient<SpotifySongCatalogProvider>()`, timeout de 10 s, manejo de `429` respetando `Retry-After` (como máximo 1 reintento) y de `401` (renovar el token y reintentar una vez). Cualquier otro error → `ERROR_PROVEEDOR`.
8. Pruebas: `HttpMessageHandler` falso con respuestas JSON grabadas. **No** llamar a la API real en las pruebas automáticas.

### 13.3 YouTube Data API v3 (alternativa)
1. En Google Cloud Console: crear proyecto → habilitar **YouTube Data API v3** → crear **API key** (restringida a esa API). Guardarla como `YouTube:ApiKey` en *user-secrets*.
2. **Búsqueda:**
   ```
   GET https://www.googleapis.com/youtube/v3/search
       ?part=snippet&type=video&videoCategoryId=10&maxResults=10
       &regionCode=MX&q={consulta}&key={ApiKey}
   ```
   `videoCategoryId=10` = Música. Cada búsqueda consume **100 unidades** de la cuota diaria (10 000 por defecto, unas 100 búsquedas al día): conviene usar `SearchResultCache` siempre.
3. **Mapeo (menos preciso que Spotify):** `id.videoId → Id`; `snippet.title → Nombre` (limpiar sufijos como "(Official Video)", "[Lyrics]", y si el título tiene la forma "Artista - Canción", separarlo); `snippet.channelTitle → Artista` (quitar el sufijo " - Topic"); `snippet.publishedAt[..4] → Anio`; `Genero = null` (YouTube no da género), así que al guardar siempre se pedirá el género, salvo que el usuario lo dé.
4. `GetByIdAsync`: caché primero; si no está, `GET /youtube/v3/videos?part=snippet&id={id}&key=...` (1 unidad).
5. Decodificar entidades HTML en los títulos (`WebUtility.HtmlDecode`).

### 13.4 Checklist de la migración
- [ ] Nuevo proveedor + registro en DI + sección de configuración en `appsettings.example.json` (claves vacías).
- [ ] Secretos solo en *user-secrets* o variables de entorno; `GET /` y los logs **nunca** muestran secretos.
- [ ] Pruebas con `HttpMessageHandler` falso.
- [ ] README: sección "Usar Spotify/YouTube" y nota sobre las limitaciones (Premium, cuotas y géneros).
- [ ] El guion 10.3 se repite con el proveedor real y los resultados se anotan.

---

## 14. Riesgos y mitigaciones

| Riesgo | Mitigación |
| --- | --- |
| El modelo no cabe completo en 8 GB de VRAM y responde lento | `num_ctx` 4096–8192; cambiar a `qwen3:8b` o `qwen2.5:7b`; revisar `ollama ps`. |
| El modelo no llama herramientas o inventa datos | Descripciones claras, *system prompt* explícito, `temperature` 0.2, comparación de modelos (10.3). |
| El modelo manda argumentos como string o con nombres incorrectos | `ToArguments` tolera string; el servidor valida y responde con un error explicativo para que el modelo se corrija. |
| Bucle infinito de llamadas | `MaxToolIterations` (6) y aviso al usuario. |
| Archivo de biblioteca corrupto | Escritura atómica y semáforo; si el JSON es inválido al cargar, renombrar a `.corrupto-{fecha}` y arrancar vacío con advertencia. |
| Cambios de API en el SDK MCP 2.x | Fijar versiones en `.csproj` y consultar la documentación oficial si algo no compila. |
| Cambios en las condiciones de Spotify/YouTube | La migración está aislada en un proveedor; revisar los changelogs antes de la fase 7. |
