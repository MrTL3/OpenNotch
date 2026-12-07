# OPEN NOTCH — Propuesta de Arquitectura Modular y Contratos del Sistema

**Proyecto:** Open Notch  
**Fase:** Hito 0 — Validación, Crítica y Refinamiento Arquitectónico  
**Autor:** Agente 3 — Windows Engineering  
**Fecha:** Diciembre de 2026  
**Dependencia técnica:** [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md)

---

## Convención de Etiquetado Epistémico

- **`[HECHO]`**: Principio técnico verificado del runtime .NET 10, WPF, `AssemblyLoadContext` o del sistema operativo Windows 11.
- **`[HIPÓTESIS]`**: Presupuesto cuantitativo de rendimiento o comportamiento en escenarios extremos que se verificará con benchmarks y Spikes en el Hito 1.
- **`[PROPUESTA]`**: Decisión de arquitectura, frontera modular o contrato de interfaz propuesto para Open Notch.

---

## 1. Principios Arquitectónicos Rectores

### 1.1 Desacoplamiento Estricto de Presentación y Widgets
- **`[PROPUESTA]` Regla de Oro:** **Ningún widget (nativo o plugin de terceros) puede depender directa ni transitivamente de la implementación visual del notch (`OpenNotch.Notch`) ni de APIs Win32/HWND.**
- Los widgets declaran *capacidades* y *regiones lógicas* (`LeftPill`, `RightPill`, `ExpandedPanel`, `HudTransient`) mediante ViewModels observables y metadatos declarativos. Es el motor del notch (`INotchHost` + `IWidgetViewRegistry`) quien decide la geometría, las animaciones de resortes, la prioridad de visualización y el presupuesto de espacio en cada monitor.
- **Separación Headless vs. UI:** Toda la lógica de dominio, medios, archivos, productividad, configuración persistente, plugins e integraciones Windows compila **sin dependencia del framework gráfico** (sin `<UseWPF>true</UseWPF>`). Únicamente la capa superior de presentación (`UI`, `Notch`, `Widgets`, `Settings`, `App`) referencia WPF. Esto mantiene abierto el **Plan B** documentado en [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) (sustituir el host visual detrás de `INotchSurface`) sin reescribir lógica de negocio.

### 1.2 Inversión de Dependencias (Arquitectura Hexagonal / Clean para Desktop)
- **`[PROPUESTA]`** El núcleo de contratos (`OpenNotch.PluginSdk` y `OpenNotch.Core`) define todas las interfaces de puerto (*ports*): `IMediaSessionProvider`, `ISystemIntegrationProvider`, `IFileShelfService`, `ISettingsStore`, `IEventBus`, `INetworkPolicyGateway`.
- Los adaptadores concretos (`OpenNotch.Windows`, `OpenNotch.Media`, `OpenNotch.FileShelf`, `OpenNotch.Infrastructure`) implementan esos puertos y se inyectan exclusivamente desde el **Composition Root** (`OpenNotch.App`) utilizando `Microsoft.Extensions.DependencyInjection` y `Microsoft.Extensions.Hosting`.
- **Control automatizado:** Las reglas del grafo de dependencias deben verificarse automáticamente en CI mediante pruebas arquitectónicas (p. ej. `NetArchTest` / `ArchUnitNET`) que fallen la compilación si aparece una referencia prohibida.

### 1.3 Presupuesto de Recursos Objetivo (Performance Budget)
Dado que Open Notch permanece activo durante toda la sesión de Windows 11, el rendimiento es un requisito funcional de primera clase:

| Métrica | Objetivo en Reposo (`Target` / `Hard Gate PASS/FAIL`) | Objetivo en Interacción Activa | Mecanismo Arquitectónico de Control |
| :--- | :---: | :---: | :--- |
| **Memoria RAM (Working Set privado)** | **Target: ≤ 55 MB** · **Hard Gate: ≤ 65 MB** (Settings cerrado) | **≤ 95 MB** (con portadas/miniaturas y Settings abierto) | Ventana Settings *lazy-loaded* y descargada al cerrar; caché LRU estricta para bitmaps congelados (`Freeze()`); reciclaje de flujos. |
| **CPU en reposo** | **Target: < 0.5 %** · **Hard Gate: < 1.0 %** (0 FPS) | **< 4.0 %** combinado durante transición de 350 ms | Arquitectura 100 % reactiva por eventos (SMTC, Core Audio, `SetWinEventHook`, `PnpObject`); desuscripción total de `CompositionTarget.Rendering` al alcanzar reposo. |
| **Arranque en frío (hasta primer frame)** | **< 800 ms** (SSD NVMe) | — | Compilación ReadyToRun (R2R) + inicialización diferida de servicios no críticos (Bluetooth, DDC/CI, File Shelf cache, Plugins). |
| **Fugas nativas (GDI / USER / COM / HWND)** | **0 fugas** sostenidas en 24 h | **0 fugas** tras 1000 ciclos expandir/colapsar | Uso obligatorio de `SafeHandle` (`CsWin32`), `DeleteObject` en bloques `finally`, liberación determinista de COM y pruebas de estrés de handles. |

### 1.4 Privacidad por Diseño y Aislamiento de Red
- **`[PROPUESTA]` Política *Offline-First / Default-Deny*:** Ningún módulo puede instanciar `HttpClient`, `WebClient` ni `SocketsHttpHandler` directamente (prohibido mediante analizador Roslyn/test de arquitectura).
- Todo tráfico saliente pasa obligatoriamente por una única puerta de enlace controlada por política: **`INetworkPolicyGateway`** (implementada en `OpenNotch.Infrastructure`), que:
  1. Bloquea toda conexión por defecto si `OfflineMode == true` o si el módulo solicitante no cuenta con un *opt-in* explícito del usuario (p. ej. letras sincronizadas vía LRCLIB o comprobación manual de GitHub Releases).
  2. Valida una **lista blanca estricta de dominios por capacidad** (*allowlist*) y aplica **TLS 1.3 preferente (mínimo TLS 1.2)** con validación estricta de certificados, con la única excepción explícita de direcciones loopback (`http://127.0.0.1`, `http://[::1]`, `http://localhost`) para inferencia de IA local (Ollama / LM Studio), alineado con [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §3.4.
  3. Registra auditoría local opcional (en memoria/log local) sin enviar jamás telemetría, identificadores de máquina ni analíticas a terceros.

---

## 2. Validación, Crítica y Refinamiento de la Estructura de Solución

### 2.1 Crítica Constructiva de la Propuesta Inicial de 12 Proyectos

La estructura inicial propuesta (`App`, `Core`, `UI`, `Notch`, `Widgets`, `Media`, `Windows`, `FileShelf`, `Productivity`, `Settings`, `Plugins`, `Infrastructure`) tiene una descomposición de dominio sólida, pero presenta **4 riesgos arquitectónicos reales** que conviene corregir desde el Hito 0:

1. **Riesgo de acoplamiento de plugins de terceros al dominio interno (`Core`):**
   - *Problema:* Si un plugin externo referencia `OpenNotch.Core`, cualquier cambio en modelos internos de la aplicación rompe la compatibilidad binaria del plugin. Además, `[HECHO]` en .NET `AssemblyLoadContext`, los tipos compartidos entre el host y el plugin deben vivir en un ensamblado de contratos ligero cargado únicamente en el contexto predeterminado (*Default ALC*) para evitar errores de identidad de tipos (`InvalidCastException` entre dos copias del mismo ensamblado).
   - **`[PROPUESTA]` Solución:** Introducir un proyecto ligero y versionado semánticamente: **`OpenNotch.PluginSdk`** (0 dependencias pesadas, puro `net10.0`). `OpenNotch.Core` referencia a `OpenNotch.PluginSdk` y extiende el dominio interno; los plugins solo referencian `OpenNotch.PluginSdk`.
2. **Riesgo de dependencia circular entre `UI`, `Notch` y `Widgets`:**
   - *Problema:* Si `Notch` referencia a `Widgets` para renderizar los widgets integrados, y `Widgets` necesita conocer el estado del notch o estilos comunes, se produce acoplamiento rígido o ciclos.
   - **`[PROPUESTA]` Solución:** `OpenNotch.Notch` **nunca** referencia a `OpenNotch.Widgets`. Ambos referencian únicamente `OpenNotch.Core` + `OpenNotch.UI` (tokens visuales, estilos Fluent y controles atómicos compartidos). Cada widget registra su pareja `(IWidgetDescriptor, ViewFactory/DataTemplate)` en un `IWidgetViewRegistry` ensamblado en el Composition Root (`OpenNotch.App`).
3. **Contaminación de WPF en proyectos de servicios:**
   - *Problema:* Si `OpenNotch.Media`, `OpenNotch.FileShelf` o `OpenNotch.Windows` devuelven `System.Windows.Media.ImageSource` o `BitmapSource`, quedan acoplados a WPF.
   - **`[PROPUESTA]` Solución:** Los servicios headless intercambian DTOs puros (`RawImageBuffer` / `EncodedImageBytes` con píxeles BGRA32 o PNG/JPEG inmutables) y la capa `OpenNotch.UI` los materializa en `BitmapSource` congelado (`Freeze()`). Así, `Core`, `Media`, `FileShelf`, `Productivity`, `Windows`, `Plugins` e `Infrastructure` permanecen **100 % libres de dependencias WPF** y altamente testeables con `dotnet test` sin hilos STA.
4. **Clarificación de `OpenNotch.Settings`:**
   - *Problema:* Mezclar persistencia de configuración (`settings.json`, migraciones de esquema) con las pantallas de Configuración provocaría que todos los servicios dependieran de un proyecto WPF.
   - **`[PROPUESTA]` Solución:** Los contratos `ISettingsStore` y los modelos tipados (`AppSettings`, `NotchAppearanceSettings`) viven en `OpenNotch.Core`; la persistencia atómica JSON en `OpenNotch.Infrastructure`; y **`OpenNotch.Settings`** es exclusivamente el módulo UI de la ventana de Configuración (WPF .NET 10 Fluent Theme + Mica, *lazy-loaded* bajo demanda).

### 2.2 Estructura Refinada de la Solución (13 Proyectos)

| # | Proyecto | Tipo / TFM | Capa | Responsabilidad Exacta | Dependencias Permitidas | Dependencias Prohibidas |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | **`OpenNotch.PluginSdk`** | `net10.0` (Headless) | Contratos Públicos | Contratos estables y versionados (SemVer, `Apache-2.0`) para widgets/plugins, regiones, modelo de UI declarativa serializable (`WidgetPresentationModel` / `PluginCardNode` — compatible con Fase 1 y Fase 2 IPC), `IOpenNotchPluginContext`, permisos, `IEventBus`, `INetworkPolicyGateway` y DTOs inmutables. | Ninguna interna (solo BCL / `Microsoft.Extensions.Logging.Abstractions`). | Cualquier proyecto `OpenNotch.*`, WPF, Win32. |
| 2 | **`OpenNotch.Core`** | `net10.0` (Headless) | Dominio | Modelos de dominio internos, máquina de estados canónica de 8 estados (`INotchStateMachine`), puertos del sistema (`INotchHost`, `INotchSurface`, `IWindowInteropService`, `IMediaSessionProvider`, `ISystemIntegrationProvider`, `IClipboardService`, `INotificationProvider`, `IHotKeyService`, `IOcrService`, `ISystemMetricsProvider`, `IFileShelfService`, `ISettingsStore`, `ISecretStore`) y arbitraje de prioridades HUD. | `PluginSdk` | Cualquier capa de infraestructura, `Windows` o UI/WPF. |
| 3 | **`OpenNotch.Infrastructure`** | `net10.0` (Headless) | Infraestructura | Implementación de `IEventBus` (pub/sub asíncrono), `ISettingsStore` (escritura atómica `settings.json` + migraciones + hot-reload), almacén **SQLite local (`data.db` vía `Microsoft.Data.Sqlite` + `SQLitePCLRaw` modo WAL)**, `ISecretStore` (DPAPI / Credential Manager), `INetworkPolicyGateway` (allowlist/offline-first + *Network Transparency Log*), servidor IPC local opt-in (**CLI / Named Pipes**), caché LRU, logging local sanitizado y comprobador manual de GitHub Releases. | `PluginSdk`, `Core` | `UI`, `Notch`, `Widgets`, `Settings`, `App`. |
| 4 | **`OpenNotch.Windows`** | `net10.0-windows10.0.22621.0` (Headless) | Adaptador SO | **Único hogar de `CsWin32` (Win32/COM)** y adaptador principal de `CsWinRT`: `IWindowInteropService` (`WS_EX_*`, `WDA_EXCLUDEFROMCAPTURE`, `DWMWA_SYSTEMBACKDROP_TYPE`, `TaskbarCreated`, topología multi-monitor), detección fullscreen por monitor, Core Audio WASAPI + **mezclador por aplicación (`IAudioSessionManager2`)**, WMI/DDC-CI brillo, Energía/Energy Saver (`GUID_POWER_SAVING_STATUS`), Wi-Fi (`NetworkInformation`/`wlanapi`), Bluetooth PnP batería, `UserNotificationListener` (con degradación unpackaged), `IClipboardService` (`AddClipboardFormatListener` + filtros de gestores de contraseñas), `IHotKeyService` (`RegisterHotKey` + detección pasiva Caps/Num Lock e idioma vía `GetForegroundWindow`+`GetKeyboardLayout`), `IOcrService` (**Smart OCR offline** vía `Windows.Media.Ocr`), `ISystemMetricsProvider` (**Monitor de rendimiento `asInvoker`**: CPU/RAM/GPU/Red, sin drivers kernel), **Quick Actions** (No Molestar/Awake/Mic Mute) e `IShellItemImageFactory`. | `PluginSdk`, `Core` | `UI`, `Notch`, `Widgets`, `Settings`, `App`, `Media`, `FileShelf`. |
| 5 | **`OpenNotch.Media`** | `net10.0-windows10.0.22621.0` (Headless) | Dominio / Servicio | Adaptador dedicado `CsWinRT` para SMTC (`GlobalSystemMediaTransportControlsSessionManager` — única excepción documentada de `CsWinRT` fuera de `Windows`, prohibiendo `CsWin32`/P/Invoke), interpolación defensiva de `TimelineProperties`, selección inteligente de sesión activa, extracción/caché de portadas y proveedor opt-in de letras sincronizadas (`LRCLIB` / self-hosted) vía `INetworkPolicyGateway`. | `PluginSdk`, `Core` | `UI`, `Notch`, `Widgets`, `Settings`, `App`. |
| 6 | **`OpenNotch.FileShelf`** | `net10.0` (Headless) | Dominio / Servicio | Gestión de elementos fijados en el estante temporal (modo `ReferenceOnly` por defecto + `TempCopy` opt-in en `TempShelf\`), defensa contra *path traversal*/`ReparsePoint`/UNC, cuotas, TTL y limpieza automática, orquestación de solicitudes de miniaturas al adaptador del SO. | `PluginSdk`, `Core` | `UI`, `Notch`, `Widgets`, `Settings`, `App`. |
| 7 | **`OpenNotch.Productivity`** | `net10.0` (Headless) | Dominio / Servicio | Pomodoro con duraciones personalizables, recordatorios de hidratación, lista de tareas y vista calendario/Hoy (`.ics` local + CalDAV/Google opt-in posterior), temporizadores múltiples/alarmas, notas rápidas Markdown, **Quick Math** offline, **conversor de divisas** (opt-in vía `INetworkPolicyGateway`), **Clima** (`Open-Meteo` opt-in), **Prayer Times** (cálculo solar local opcional) y puente **IA/Traductor** (Ollama local prioritario / BYOK opt-in). | `PluginSdk`, `Core` | `UI`, `Notch`, `Widgets`, `Settings`, `App`. |
| 8 | **`OpenNotch.Plugins`** | `net10.0` (Headless) | Extensibilidad | Descubrimiento en `%LocalAppData%\OpenNotch\Plugins\`, validación del manifiesto canónico `plugin.json`, carga aislada mediante `AssemblyLoadContext` (*collectible*), escaneo estático de APIs no declaradas, proxies acotados (`IOpenNotchPluginContext`), *circuit breaker* y adaptador futuro Fase 2 IPC (`OpenNotch.PluginHost.exe`). | `PluginSdk`, `Core` | `UI`, `Notch`, `Widgets`, `Settings`, `App`. |
| 9 | **`OpenNotch.UI`** | `net10.0-windows10.0.22621.0` (`UseWPF`) | Design System | Tokens de diseño (tipografía Segoe UI Variable, paleta OLED/Translúcido/Fluent, radios concéntricos), estilos compartidos, controles atómicos, renderizador nativo de `WidgetPresentationModel` (para plugins declarativos), convertidores de `RawImageBuffer` a `BitmapSource.Freeze()` y motor físico `SpringAnimator` (`CompositionTarget.Rendering`). | `PluginSdk`, `Core` | `Notch`, `Widgets`, `Settings`, `App`, `Windows`, `Infrastructure`. |
| 10 | **`OpenNotch.Notch`** | `net10.0-windows10.0.22621.0` (`UseWPF`) | Shell Visual | Implementación de `INotchSurface` y `INotchHost`: ventana overlay transparente acotada por monitor (invocando a `IWindowInteropService` sin P/Invoke propio), geometría vectorial cóncava dinámica, composición de slots (`LeftPill`, `RightPill`, `ExpandedPanel`, `HudTransient`), manejador de *hover*/Tab-Safe y puente OLE Drag & Drop visual. | `PluginSdk`, `Core`, `UI` | **`Widgets`**, `Settings`, `App`, `Windows`, `Media`, `FileShelf`, `Productivity`, `Infrastructure`. |
| 11 | **`OpenNotch.Widgets`** | `net10.0-windows10.0.22621.0` (`UseWPF`) | Presentación Widgets | Catálogo de widgets integrados (Media + Letras, Audio/Mezclador/Brillo/Batería/Wi-Fi/Bluetooth/Caps HUDs, File Shelf + Portapapeles privado, Pomodoro/Hoy/Notas/Timers/Utilidades, Monitor de Rendimiento, Quick Actions, Notification Mirror) implementados como `IWidgetDescriptor` + ViewModels + DataTemplates. | `PluginSdk`, `Core`, `UI` | **`Notch`**, `Settings`, `App`, `Windows`, `Infrastructure`. |
| 12 | **`OpenNotch.Settings`** | `net10.0-windows10.0.22621.0` (`UseWPF`) | Presentación Config | Ventana de Configuración (8 secciones: General, Apariencia, Comportamiento y Monitores, Widgets, Atajos, Privacidad y Red + *Network Transparency Log*, Plugins, Acerca de) en **WPF Fluent Theme (.NET 10)** + `WindowChrome` + Mica vía `IWindowInteropService` (`AllowsTransparency="False"`), instanciada bajo demanda y destruida al cerrar. | `PluginSdk`, `Core`, `UI` | **`Notch`**, `Widgets`, `App`, `Windows`. |
| 13 | **`OpenNotch.App`** | `net10.0-windows10.0.22621.0` (`UseWPF`, Exe) | Composition Root | Punto de entrada (`Main`), instancia única (Mutex + activación IPC), registro del contenedor DI, registro de vistas (`IWidgetViewRegistry`), ciclo de vida del icono de bandeja (Tray Icon), arranque diferido y manejo global de excepciones/crashes. | Todos los módulos necesarios para ensamblado DI. | Ningún proyecto puede referenciar a `App`. |

### 2.3 Grafo Acíclico de Dependencias (DAG)

```mermaid
flowchart TD
    SDK["OpenNotch.PluginSdk\n(Contratos SemVer / Headless)"]
    CORE["OpenNotch.Core\n(Dominio, Puertos, StateMachine / Headless)"]

    INFRA["OpenNotch.Infrastructure\n(EventBus, SettingsStore, NetworkPolicyGateway)"]
    WIN["OpenNotch.Windows\n(CsWin32, CsWinRT, Shell, Audio, DDC/CI, BT)"]
    MEDIA["OpenNotch.Media\n(SMTC, Timeline Interp., Lyrics)"]
    SHELF["OpenNotch.FileShelf\n(Staging, TTL, Rutas)"]
    PROD["OpenNotch.Productivity\n(Pomodoro, Notas, Timers)"]
    PLUG["OpenNotch.Plugins\n(ALC Loader, Permisos, Fault Isolation)"]

    UI["OpenNotch.UI\n(Design Tokens, Spring Engine / WPF)"]
    NOTCH["OpenNotch.Notch\n(INotchSurface, Overlay Window / WPF)"]
    WIDGETS["OpenNotch.Widgets\n(Built-in Widgets & Templates / WPF)"]
    SETTINGS["OpenNotch.Settings\n(Fluent .NET 10 + Mica / WPF Lazy)"]

    APP["OpenNotch.App\n(Composition Root, DI, Tray, Lifecycle)"]

    CORE --> SDK

    INFRA --> CORE
    WIN --> CORE
    MEDIA --> CORE
    SHELF --> CORE
    PROD --> CORE
    PLUG --> CORE

    UI --> CORE
    NOTCH --> UI
    NOTCH --> CORE
    WIDGETS --> UI
    WIDGETS --> CORE
    SETTINGS --> UI
    SETTINGS --> CORE

    APP --> INFRA
    APP --> WIN
    APP --> MEDIA
    APP --> SHELF
    APP --> PROD
    APP --> PLUG
    APP --> NOTCH
    APP --> WIDGETS
    APP --> SETTINGS
```

> **Invariante clave del DAG:** Obsérvese que **`OpenNotch.Notch`** y **`OpenNotch.Widgets`** son ramas completamente paralelas e incomunicadas entre sí en tiempo de compilación. Toda colaboración ocurre exclusivamente mediante contratos en `OpenNotch.Core`/`OpenNotch.PluginSdk` y eventos en `IEventBus`.

---

## 3. Contratos y Abstracciones Clave

*(Las siguientes son especificaciones conceptuales de contratos e interfaces para el Hito 0; no constituyen código fuente en producción.)*

### 3.1 Contratos del Motor del Notch (`OpenNotch.Core`)

```csharp
// Estados visuales canónicos de la máquina de estados del notch (alineados 1:1 con UI_UX_SPECIFICATION.md)
public enum NotchVisualState
{
    HiddenFullscreen,   // Oculto por app/juego/vídeo fullscreen en ese monitor (click-through total)
    IdleDocked,         // Píldora/notch mínimo en reposo sin actividad de fondo (0 FPS)
    IdleActiveCompact,  // Píldora activa compacta con LeftPill + RightPill (ej. música, Pomodoro, Status Ring)
    HudOverlay,         // Expansión transitoria no activante (volumen, brillo, Caps Lock, batería, Bluetooth)
    HoverPreview,       // Vista previa interactiva intermedia al hacer hover intencional (dwell 240 ms)
    DragDropTarget,     // Expansión magnética inmediata (0 ms) al arrastrar archivos hacia borde superior
    ExpandedPanel,      // Panel desplegado interactivo completo multipestaña (Media, Shelf, Hoy, Sistema)
    PinnedExpanded      // Panel desplegado fijado manualmente (no colapsa al retirar el cursor)
}

public interface INotchStateMachine
{
    NotchVisualState CurrentState { get; }
    event EventHandler<NotchStateTransitionEventArgs> StateChanged;

    ValueTask RequestStateAsync(NotchStateRequest request, CancellationToken ct = default);
    ValueTask PushTransientHudAsync(HudPresentationRequest hudRequest, CancellationToken ct = default);
    void NotifyMonitorFullscreenChanged(MonitorId monitorId, bool isFullscreen);
}

// Abstracción pura de la superficie visual (permite sustituir WPF por Plan B sin tocar Core)
public interface INotchSurface : IAsyncDisposable
{
    MonitorId MonitorId { get; }
    void ApplyGeometry(NotchGeometrySnapshot geometry); // Ancho, alto, radios cóncavos, opacidad
    void SetInteractionMode(NotchInteractionMode mode); // ClickThrough, InteractiveNoActivate, DragTarget
    void BindRegions(IWidgetRegionBindings bindings);
    void ReassertZOrder();
}

// Coordinador multi-monitor que conecta la StateMachine con cada INotchSurface y los Widgets
public interface INotchHost : IAsyncDisposable
{
    ValueTask StartAsync(CancellationToken ct = default);
    ValueTask RebuildSurfacesForTopologyAsync(IReadOnlyList<MonitorDescriptor> monitors, CancellationToken ct = default);
}
```

### 3.2 Contratos de Widgets y Resolución Desacoplada de Vistas (`OpenNotch.PluginSdk`)

```csharp
public enum WidgetRegion
{
    LeftPill,        // Lado izquierdo de la píldora compacta (ej. portada mini / icono)
    RightPill,       // Lado derecho de la píldora compacta (ej. onda de audio / timer)
    ExpandedPanel,   // Pestaña o tarjeta dentro del panel expandido
    HudTransient     // Tarjeta efímera (ej. volumen, brillo, auriculares BT, Caps Lock)
}

public interface IWidgetDescriptor
{
    string WidgetId { get; }                // ej. "opennotch.media.player"
    string DisplayName { get; }
    Version ContractVersion { get; }
    IReadOnlySet<WidgetRegion> SupportedRegions { get; }
    int DefaultPriority { get; }            // Para arbitraje cuando varios widgets compiten por un slot
    IReadOnlySet<PluginPermission> RequiredPermissions { get; }
}

public interface IWidgetViewModel : INotifyPropertyChanged
{
    string WidgetId { get; }
    WidgetRegion ActiveRegion { get; }
    bool IsActive { get; }                  // False permite al notch colapsar si ningún widget está activo
}

public interface IWidgetInstance : IAsyncDisposable
{
    IWidgetDescriptor Descriptor { get; }
    IWidgetViewModel CreateViewModel(WidgetRegion region);
    ValueTask ActivateAsync(IOpenNotchPluginContext context, CancellationToken ct = default);
    ValueTask DeactivateAsync(CancellationToken ct = default);
}

// Modelo declarativo serializable para plugins de terceros (Headless en Fase 1 y 100 % compatible con JSON-RPC en Fase 2)
public interface IDeclarativePluginWidget : IWidgetInstance
{
    WidgetPresentationModel BuildPresentation(WidgetRegion region);
    ValueTask InvokeActionAsync(string actionId, IReadOnlyDictionary<string, string>? args, CancellationToken ct = default);
}

// Registro desacoplado: OpenNotch.Notch pide una vista para un ViewModel (integrado) o un WidgetPresentationModel (plugin) sin conocer tipos concretos
public interface IWidgetViewRegistry
{
    void RegisterTemplate<TViewModel>(WidgetRegion region, Func<TViewModel, object> viewFactory)
        where TViewModel : IWidgetViewModel;

    object? ResolveView(IWidgetViewModel viewModel, WidgetRegion region);
    object ResolveDeclarativeView(WidgetPresentationModel model, WidgetRegion region);
}
```

### 3.3 Contratos de Servicios del Sistema, Red y Mensajería

```csharp
public interface IEventBus
{
    ValueTask PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default) where TEvent : notnull;
    IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler) where TEvent : notnull;
}

public interface IMediaSessionProvider : IAsyncDisposable
{
    MediaPlaybackSnapshot? Current { get; }
    IReadOnlyList<MediaSessionSummary> ActiveSessions { get; }
    event EventHandler<MediaPlaybackSnapshot?> CurrentChanged;

    ValueTask TogglePlayPauseAsync(CancellationToken ct = default);
    ValueTask SkipNextAsync(CancellationToken ct = default);
    ValueTask SkipPreviousAsync(CancellationToken ct = default);
    ValueTask SeekAsync(TimeSpan position, CancellationToken ct = default);
    ValueTask SelectSessionAsync(string sessionId, CancellationToken ct = default);
}

public interface IWindowInteropService
{
    void ConfigureOverlayWindow(nint hwnd, OverlayWindowFlags flags); // WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
    void SetCaptureExclusion(nint hwnd, bool excludeFromCapture);     // WDA_EXCLUDEFROMCAPTURE
    void ApplySystemBackdrop(nint hwnd, SystemBackdropKind backdrop); // DWMWA_SYSTEMBACKDROP_TYPE (Mica en Settings / opcional Floating)
    void ReassertTopMostNoActivate(nint hwnd);
    IReadOnlyList<MonitorDescriptor> EnumerateMonitors();
}

public interface ISystemIntegrationProvider : IAsyncDisposable
{
    // Audio, mezclador por app, brillo, batería, red, Bluetooth y estado de pantalla completa por monitor
    ValueTask<float> GetMasterVolumeAsync(CancellationToken ct = default);
    ValueTask SetMasterVolumeAsync(float scalarVolume, CancellationToken ct = default);
    ValueTask SetMonitorBrightnessAsync(MonitorId monitorId, byte percentage, CancellationToken ct = default);
    ValueTask<RawImageBuffer?> ExtractShellThumbnailAsync(string filePath, int targetPx, CancellationToken ct = default);
    bool HasPackageIdentity { get; }
}

// Puertos de dominio adicionales implementados por OpenNotch.Windows / Infrastructure (cero dependencia directa desde UI)
public interface IClipboardService : IAsyncDisposable { /* AddClipboardFormatListener + filtros de exclusión sensibles */ }
public interface INotificationProvider : IAsyncDisposable { /* UserNotificationListener con degradación unpackaged */ }
public interface IHotKeyService : IAsyncDisposable { /* RegisterHotKey + consulta pasiva Caps/Num Lock y GetKeyboardLayout */ }
public interface IOcrService { ValueTask<string?> RecognizeRegionAsync(ScreenRectDip region, CancellationToken ct = default); }
public interface ISystemMetricsProvider : IAsyncDisposable { /* CPU/RAM/GPU/Red en espacio de usuario asInvoker */ }

public interface IFileShelfService
{
    IReadOnlyList<ShelfItem> Items { get; }
    ValueTask<ShelfItem> AddPathsAsync(IEnumerable<string> paths, ShelfStorageMode mode, CancellationToken ct = default);
    ValueTask RemoveAsync(Guid itemId, CancellationToken ct = default);
    ValueTask CleanupExpiredAsync(CancellationToken ct = default);
}

public interface ISettingsStore
{
    AppSettings Current { get; }
    event EventHandler<AppSettings> Changed;
    ValueTask UpdateAsync(Func<AppSettings, AppSettings> mutator, CancellationToken ct = default);
}

// Único punto de acceso a red de toda la aplicación (Privacy by Design)
public interface INetworkPolicyGateway
{
    bool IsCapabilityAllowed(NetworkCapability capability); // ej. LyricsLookup, ReleaseUpdateCheck
    ValueTask<HttpResponseMessage> SendAsync(
        NetworkCapability capability,
        HttpRequestMessage request,
        CancellationToken ct = default);
}
```

### 3.4 Flujos de Datos Críticos (Diagramas de Secuencia)

#### Escenario 1: Cambio de Canción + Letras Sincronizadas (con Política de Privacidad)

```mermaid
sequenceDiagram
    autonumber
    participant SMTC as Windows SMTC (WinRT)
    participant Media as OpenNotch.Media
    participant Net as INetworkPolicyGateway (Infra)
    participant Bus as IEventBus
    participant Widget as MediaWidgetVM (Widgets)
    participant Notch as INotchHost / Surface (Notch)

    SMTC->>Media: MediaPropertiesChanged + TimelinePropertiesChanged
    Media->>Media: Extrae metadatos, portada (BGRA32) e inicia interpolación Stopwatch
    Media->>Bus: PublishAsync(MediaTrackChangedEvent)
    Bus->>Widget: Actualiza título, artista, portada y estado IsActive=true
    Widget->>Notch: Solicita IdleActiveCompact (LeftPill=Portada, RightPill=Onda)
    Notch->>Notch: SpringAnimator (60-144Hz) -> reposo 0 FPS

    alt Usuario habilitó opt-in de letras sincronizadas
        Media->>Net: SendAsync(LyricsLookup, GET lrclib.net/api/get?...)
        Net->>Net: Verifica OfflineMode==false && Allowlist("lrclib.net")
        Net-->>Media: LRC sincronizado (HTTP 200)
        Media->>Media: Parsea timestamps LRC y cachea en disco local
        Media->>Bus: PublishAsync(LyricsUpdatedEvent)
        Bus->>Widget: Muestra línea sincronizada con reloj local interpolado
    else Modo Offline o opt-in desactivado
        Media->>Net: IsCapabilityAllowed(LyricsLookup) == false
        Note over Media,Widget: Cero tráfico de red; muestra solo metadatos locales
    end
```

#### Escenario 2: Usuario Pulsa Tecla Física de Volumen → HUD Sin Robar Foco

```mermaid
sequenceDiagram
    autonumber
    participant OS as Windows Core Audio (WASAPI)
    participant Win as OpenNotch.Windows (MTA Worker)
    participant Bus as IEventBus
    participant SM as INotchStateMachine (Core)
    participant Surface as INotchSurface (WPF Overlay)

    OS->>Win: IAudioEndpointVolumeCallback.OnNotify(volume, muted)
    Win->>Bus: PublishAsync(VolumeChangedEvent)
    Bus->>SM: PushTransientHudAsync(VolumeHud, TTL=1600ms)
    SM->>SM: Comprueba si monitor activo está en Fullscreen bloqueado
    SM->>Surface: Transición a HudOverlay (WS_EX_NOACTIVATE | WS_EX_TOPMOST)
    Surface->>Surface: Dispatcher anima barra volumen (sin robar foco al juego/editor)
    Note over Surface: WM_MOUSEACTIVATE retorna MA_NOACTIVATE si el usuario ajusta el slider
    SM-->>Surface: Al vencer TTL (1600ms), retorna a estado previo (IdleDocked/IdleActiveCompact)
```

#### Escenario 3: Usuario Arrastra un Archivo al Borde Superior → File Shelf

```mermaid
sequenceDiagram
    autonumber
    participant Exp as Windows Explorer (OLE Drag)
    participant Surface as INotchSurface (IDropTarget / WPF)
    participant SM as INotchStateMachine
    participant Shelf as OpenNotch.FileShelf
    participant Win as OpenNotch.Windows (Shell Worker)
    participant Widget as FileShelfWidgetVM

    Exp->>Surface: DragEnter (CF_HDROP) en zona receptora borde superior (#01000000)
    Surface->>SM: RequestStateAsync(DragDropTarget)
    SM->>Surface: Expande silueta magnética del File Shelf (sin activar foco)
    Exp->>Surface: Drop(filePaths[])
    Surface->>Shelf: AddPathsAsync(filePaths, ReferenceMode)
    Shelf->>Widget: Añade tarjeta inmediata con icono placeholder
    Shelf->>Win: ExtractShellThumbnailAsync(path, 128px, SIIGBF_INCACHEONLY -> fallback async)
    Win->>Win: IShellItemImageFactory::GetImage + DeleteObject(HBITMAP)
    Win-->>Shelf: RawImageBuffer (inmutable)
    Shelf->>Widget: UI convierte a BitmapSource.Freeze() y actualiza miniatura
```

---

## 4. Arquitectura del Sistema de Plugins (Extensibilidad Futura)

### 4.1 Descubrimiento y Manifiesto Declarativo
- **`[PROPUESTA]`** Los plugins de terceros se instalan en `%LocalAppData%\OpenNotch\Plugins\<plugin-id>\` (nunca requieren privilegios de administrador).
- Cada carpeta contiene un archivo **`plugin.json`** (esquema canónico único compartido con [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §6.2; la integridad **`sha256`** se valida **externamente** mediante el índice curado o archivo `.sha256` fuera del paquete, nunca auto-declarada dentro del propio manifiesto):

```json
{
  "schemaVersion": 1,
  "id": "community.weather.compact",
  "name": "Compact Weather",
  "version": "1.2.0",
  "author": "Community Contributor",
  "sourceUrl": "https://github.com/example/opennotch-weather",
  "license": "MIT",
  "sdkVersion": ">=1.0.0 <2.0.0",
  "entryAssembly": "Community.Weather.dll",
  "entryType": "Community.Weather.WeatherPlugin",
  "uiMode": "declarative",
  "permissions": [
    "ui.widget",
    "network.hosts:api.open-meteo.com",
    "storage.pluginLocal"
  ]
}
```

### 4.2 Aislamiento con `AssemblyLoadContext` (Collectible)
- **`[HECHO]`** `.NET 10` CoreCLR (JIT) permite cargar cada plugin en un **`PluginLoadContext : AssemblyLoadContext(isCollectible: true)`** respaldado por `AssemblyDependencyResolver`, lo que aísla las dependencias NuGet privadas de cada plugin (evitando conflictos de versiones tipo *DLL Hell*) y permite descargar/actualizar plugins sin reiniciar Open Notch siempre que no queden referencias vivas en el host.
- **`[HECHO]` Regla de resolución compartida:** El `PluginLoadContext` devuelve `null` (delegando al contexto `Default`) para `OpenNotch.PluginSdk` y las abstracciones compartidas de Microsoft (`Microsoft.Extensions.Logging.Abstractions`), garantizando identidad de tipos única entre host y plugin.
- **`[HECHO]` Frontera de seguridad real (alineado con [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §6):** `AssemblyLoadContext` proporciona **aislamiento de dependencias y descarga en memoria**, **NO un sandbox de seguridad hermético** (en .NET moderno no existe CAS; un plugin in-process comparte espacio de memoria y privilegios del usuario). Por ello, la Fase 1 aplica consentimiento informado explícito, manifiesto auditable y catálogo verificado por SHA-256, mientras que la Fase 2 planifica aislamiento real **out-of-process** (`OpenNotch.PluginHost.exe` sobre IPC + Windows Job Objects / Low IL).

### 4.3 Permisos, Seguridad y Aislamiento de Fallos (*Fault Isolation*)
- **`[PROPUESTA]` Permisos explícitos del usuario:** Un plugin **nunca** recibe acceso sin filtro a la red ni a APIs privadas de `OpenNotch.Windows`. Al activar un plugin por primera vez en `OpenNotch.Settings`, se muestran los permisos solicitados en `plugin.json`; `OpenNotch.Plugins` inyecta proxies acotados (p. ej. un `IPluginNetworkClient` restringido únicamente a los dominios aprobados y bloqueado si `OfflineMode == true`).
- **`[PROPUESTA]` Aislamiento de fallos (*Circuit Breaker*):**
  - Toda invocación al ciclo de vida de un plugin (`ActivateAsync`, manejadores de `IEventBus`, fábrica de vistas) se envuelve en un *guard* con *timeout* y captura aislada de excepciones.
  - Si un plugin lanza $N$ excepciones consecutivas (p. ej. 3 fallos en 60 segundos) o provoca error de renderizado en su vista, el **Circuit Breaker** deshabilita automáticamente solo ese widget, reemplaza su slot sin afectar al resto del notch, notifica de forma no intrusiva en Settings y registra la traza en el log local. Un plugin roto jamás debe colgar ni cerrar el proceso del notch.

---

## 5. Gestión de Ciclo de Vida, Concurrencia y Resiliencia en Windows 11

### 5.1 Modelo de Hilos y Concurrencia
- **`[HECHO]`** WPF exige que toda mutación del árbol visual y el despacho de `HWND` ocurran en el **hilo UI STA (`Dispatcher`)**.
- **`[PROPUESTA]` Política estricta "UI Thread solo pinta":**
  - **Hilo UI (STA):** Únicamente `INotchSurface`, `SpringAnimator` (`CompositionTarget.Rendering`), *binding* de ViewModels y creación/congelación rápida de recursos visuales. Prohibido ejecutar E/S de disco, WMI, DDC/CI, llamadas síncronas COM lentas o HTTP en el hilo UI.
  - **Worker Dedicado COM MTA (`CoreAudioWorker`):** Mantiene `IMMDeviceEnumerator`, `IAudioEndpointVolume` y sesiones WASAPI; reenvía cambios coalescidos vía `Channel<T>` acotado (*DropOldest*) hacia `IEventBus`.
  - **Worker Asíncrono DDC/CI & WMI (`DisplayBrightnessWorker`):** Una cola *latest-wins* por cada `HMONITOR` con *debounce* de 60–80 ms y *timeout* duro para evitar que un monitor lento bloquee a otros monitores o al UI.
  - **Pool de Miniaturas Shell (`ShellThumbnailWorker`):** Ejecuta `SHCreateItemFromParsingName` + `IShellItemImageFactory::GetImage` en segundo plano (hilo STA dedicado de Shell o hilo COM inicializado correctamente), copia los píxeles a un buffer gestionado inmutable y libera `HBITMAP` (`DeleteObject`) de inmediato.
  - **Control de Energía (`EnergySaver`):** Cuando `PowerManager.EnergySaverStatus == On` o `GUID_POWER_SAVING_STATUS` indica ahorro activo, el motor de animaciones reduce su cadencia objetivo a 30–60 FPS y pausa cualquier visualizador reactivo de audio.

### 5.2 Resiliencia y Autorrecuperación ante Eventos del Sistema Operativo

| Evento del SO Windows 11 | Mecanismo de Detección (`OpenNotch.Windows`) | Acción de Recuperación Automática |
| :--- | :--- | :--- |
| **Reinicio o caída de `explorer.exe`** | Mensaje registrado `RegisterWindowMessage("TaskbarCreated")` en ventana oculta de mensajes (`HWND_MESSAGE` o ventana principal). | Re-registrar el icono de bandeja (Tray Icon), re-evaluar topología de monitores y reafirmar `HWND_TOPMOST` en cada `INotchSurface`. |
| **Cambio de resolución, DPI o escala por monitor** | `WM_DPICHANGED`, `WM_DISPLAYCHANGE`, `SystemEvents.DisplaySettingsChanged`. | Recalcular rectángulos físicos/DIPs por `HMONITOR`, recrear/reubicar superficies del notch centradas en el borde superior del nuevo `rcMonitor` y revalidar caché DDC/CI. |
| **Conexión / desconexión en caliente de monitores (dock USB-C)** | `WM_DISPLAYCHANGE` + `EnumDisplayMonitors`. | Invocar `INotchHost.RebuildSurfacesForTopologyAsync`, destruyendo limpiamente HWNDs huérfanos y creando nuevas superficies en monitores habilitados sin perder estado de widgets. |
| **Suspensión / Hibernación / Reanudación** | `PowerRegisterSuspendResumeNotification` + `WM_POWERBROADCAST` (`PBT_APMSUSPEND` / `PBT_APMRESUMESUSPEND`). | Pausar interpoladores/timers al suspender; al reanudar (tras *grace delay* de ~1.5 s), re-inicializar handles DDC/CI, re-consultar dispositivo de audio predeterminado, re-sincronizar SMTC y nivel de batería Bluetooth. |
| **Cambio de dispositivo de audio predeterminado** | `IMMNotificationClient.OnDefaultDeviceChanged`. | Liberar `IAudioEndpointVolume` anterior deterministamente, enlazar el nuevo endpoint y emitir actualización de estado al HUD/Mixer. |
| **Bloqueo de sesión (`Win+L`) / Cambio de usuario** | `WTSRegisterSessionNotification` (`WM_WTSSESSION_CHANGE`: `WTS_SESSION_LOCK` / `WTS_SESSION_UNLOCK`). | Pausar animaciones y ocultar contenido sensible (notificaciones, File Shelf, notas) mientras la sesión está bloqueada; restaurar al desbloquear. |

---

## 6. Fuentes y Referencias Arquitectónicas

1. **[Microsoft Learn — .NET Application Architecture & Dependency Injection (`Microsoft.Extensions.Hosting`)]**: Composition Root, ciclo de vida de `BackgroundService` y gestión de scopes en aplicaciones desktop .NET 10.
2. **[Microsoft Learn — Create a .NET Application with Plugins (`AssemblyLoadContext` & `AssemblyDependencyResolver`)]**: Patrón oficial de carga aislada, identidad de tipos compartidos en contratos SDK y `isCollectible: true`.
3. **[Microsoft Learn — Threading Model in WPF & `Freezable` Objects (`BitmapSource.Freeze()`)]**: Reglas de afinidad de hilo STA y transferencia segura sin bloqueos entre hilos worker y el hilo UI.
4. **[Microsoft Learn — Handling `TaskbarCreated` Message & Tray Icon Recovery]**: Recuperación estándar tras reinicios de `explorer.exe`.
5. **[Microsoft Learn — High DPI Desktop Application Development on Windows (`PerMonitorV2`, `WM_DPICHANGED`)]**: Posicionamiento exacto de overlays en configuraciones multimonitor con escalado mixto.
6. **[Microsoft Learn — Power Management & `WTSRegisterSessionNotification`]**: Suspensión/reanudación (`PowerRegisterSuspendResumeNotification`) y eventos de bloqueo de sesión de Windows.
7. **[Investigación Técnica Base — Open Notch]**: [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) (justificación de .NET 10 LTS + WPF especializado + `CsWin32`/`CsWinRT` + Plan B detrás de `INotchSurface`).
