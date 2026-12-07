# ARCHITECTURE & PROJECT DECISIONS LOG (ADRs) — OPEN NOTCH

> **Versión:** 1.0 (Hito 0 — Consolidación PM)  
> **Fecha:** 2026-12-06  
> **Responsable:** Agente 0 — Project Manager  
> **Propósito:** Registro centralizado, auditable e inmutable de todas las decisiones estratégicas, técnicas, arquitectónicas, visuales, de privacidad y de licenciamiento del proyecto Open Notch.

---

## Índice de Decisiones

| ID | Título | Estado | Impacto |
| :--- | :--- | :---: | :--- |
| `ADR-001` | Principios fundacionales inamovibles (Windows 11, Open Source, Gratuito, Zero Telemetry) | **Aprobada (Inamovible)** | Estratégico |
| `ADR-002` | Runtime y lenguaje: C# 14 sobre .NET 10 LTS con ReadyToRun (CoreCLR JIT) | **Propuesta (Hito 0)** | Tecnológico |
| `ADR-003` | Framework UI: WPF (.NET 10) en Modo Dual Especializado + Plan B desacoplado | **Propuesta (sujeta a Spike S1)** | Crítico / UI |
| `ADR-004` | Estrategia de materiales: OLED/Vidrio vectorial en Notch cóncavo + Mica real en Settings | **Propuesta (Hito 0)** | Visual / DWM |
| `ADR-005` | Arquitectura modular DAG de 13 proyectos con `OpenNotch.PluginSdk` y núcleo Headless | **Propuesta (Hito 0)** | Arquitectónico |
| `ADR-006` | Máquina de estados canónica de 8 estados y motor físico `SpringAnimator` | **Propuesta (Hito 0)** | UX / Interacción |
| `ADR-007` | Privacidad Offline-by-Default y puerta de enlace única `INetworkPolicyGateway` | **Propuesta (Hito 0)** | Seguridad / Privacidad |
| `ADR-008` | Política de teclado Zero-Hook por defecto (`RegisterHotKey` + consulta pasiva Caps Lock) | **Propuesta (Hito 0)** | Seguridad / AV-EDR |
| `ADR-009` | Estrategia dual de empaquetado (MSIX/Sparse firmado + Unpackaged/Portable) y `UserNotificationListener` | **Propuesta (Hito 0)** | Distribución / Windows |
| `ADR-010` | Proveedores externos opt-in por defecto (`LRCLIB`, `Open-Meteo`, Ollama/BYOK) | **Propuesta (Hito 0)** | Privacidad / Funcional |
| `ADR-011` | Licencia Open Source (`MPL-2.0` núcleo + `Apache-2.0` Plugin SDK) y gobernanza DCO 1.1 | **Pendiente de confirmación del propietario** | Legal / Gobernanza |
| `ADR-012` | Modelo de seguridad honesto por fases para plugins (Fase 1 in-process + Fase 2 out-of-process) | **Propuesta (Hito 0)** | Seguridad / Extensibilidad |
| `ADR-013` | `RenderMode.SoftwareOnly` + sombras *9-slice* pre-renderizadas para `AllowsTransparency="True"` (ratificado por Spike S1) | **Aprobada (Empírica Hito 1)** | Crítico / Rendimiento |

---

## Detalle de Decisiones

### `ADR-001` — Principios Fundacionales Inamovibles
- **Estado:** Aprobada por el propietario del proyecto (inamovible).
- **Decisión:** Windows 11 exclusivo; fidelidad visual y funcional con utilidades comerciales de notch usando ingeniería y recursos 100 % originales (*clean-room*); funcionalidades adicionales diferenciadas; 100 % gratuito sin suscripciones ni licencias prémium; código abierto; cero telemetría/analítica/seguimiento; sin cuentas ni servidores propios obligatorios; almacenamiento y procesamiento local por defecto.
- **Consecuencia:** Ninguna PR, dependencia NuGet ni decisión técnica posterior puede contradecir estas restricciones.

### `ADR-002` — Runtime y Lenguaje: C# 14 sobre .NET 10 LTS (CoreCLR R2R + Tiered PGO)
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Contexto:** Se requiere soporte a largo plazo, interoperabilidad nativa moderna con Win32/WinRT y soporte futuro para plugins dinámicos gestionados.
- **Opciones evaluadas:** (1) C# 14 / .NET 10 LTS CoreCLR + R2R, (2) .NET 10 NativeAOT, (3) C++/WinRT puro, (4) Rust + Direct2D, (5) Electron/Tauri.
- **Decisión:** **C# 14 sobre .NET 10 LTS** (`net10.0-windows10.0.22621.0`, soporte hasta noviembre de 2028) compilado con **ReadyToRun (R2R) + Tiered PGO**, junto con **`CsWin32`** y **`CsWinRT`**.
- **Justificación:** NativeAOT es estructuralmente incompatible con `AssemblyLoadContext` para plugins dinámicos y carece de soporte oficial en WPF. C++/Rust incrementan significativamente el coste de desarrollo de UI/widgets y la barrera para contribuidores/plugins. Electron/WebView2 exceden el presupuesto de RAM (< 65 MB).
- **Evidencia:** [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §2.

### `ADR-003` — Framework UI: WPF (.NET 10) en Modo Dual Especializado + Plan B Avalonia/DirectComposition
- **Estado:** Propuesta (ratificación empírica obligatoria mediante **Spike S1** en Hito 1).
- **Contexto:** Un Dynamic Notch exige transparencia por píxel sobre siluetas cóncavas, *click-through* exacto, `WS_EX_NOACTIVATE`, OLE Drag & Drop fiable, animaciones a 60–240 Hz y presupuesto en reposo `Target ≤ 55 MB RAM / < 0.5 % CPU` (`Hard Gate ≤ 65 MB RAM / < 1.0 % CPU`).
- **Opciones evaluadas:** WPF (.NET 10) Especializado (`4.62/5`), Híbrido DirectComposition+WinUI 3 (`4.32/5`), Avalonia UI (`3.96/5`), WinUI 3 / Windows App SDK 1.8–2.0 (`2.58/5`), WebView2/Electron (`2.58/5`).
- **Decisión:**
  1. **Notch Overlay:** WPF `.NET 10` con `AllowsTransparency="True"` en ventana estrictamente acotada al *bounding box* activo + `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` + `WM_MOUSEACTIVATE -> MA_NOACTIVATE`.
  2. **Settings Window:** WPF `.NET 10` con `AllowsTransparency="False"` + `WindowChrome` + **WPF Fluent Theme nativo (.NET 10)** + Mica real DWM, cargada bajo demanda y destruida al cerrar.
  3. **Plan B arquitectónico:** Mantener la capa de presentación tras `INotchSurface` para poder migrar solo el host overlay a **Avalonia UI** o **DirectComposition/Win2D** si el Spike S1 detectara *stuttering* o regresiones de `UpdateLayeredWindow` en 4K 144/240 Hz HDR.
- **Justificación:** WinUI 3 (incluso en Windows App SDK 2.0 en 2026) carece de transparencia por píxel nativa (`microsoft-ui-xaml` `#1247`, `#7276`, `#11134`), presenta conflictos graves con `WS_EX_NOACTIVATE`, `WM_NCHITTEST` y `AllowDrop`, no soporta passthrough cóncavo y consume 80–150+ MB RAM. Además, los referentes más ligeros de Windows (QNotch ~42 MB / 0.08 % CPU, GhostyNav ~27 MB, Atoll) validan en producción WPF sobre .NET 10.
- **Evidencia:** [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §3 y [COMPETITOR_ANALYSIS.md](COMPETITOR_ANALYSIS.md) §1–2.

### `ADR-004` — Estrategia Honesta de Materiales (Obsidian/Vidrio Vectorial en Notch Cóncavo + Mica en Settings)
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Contexto:** `DWMWA_SYSTEMBACKDROP_TYPE` (Acrylic/Mica de Windows 11) opera sobre el rectángulo completo de la ventana y produce artefactos visuales al aplicarse sobre siluetas con orejas cóncavas.
- **Decisión:**
  - En **Docked Notch** (cóncavo): superficie **OLED Negro Sólido (`#0A0A0C`)** por defecto y modo **Frosted Glass / Translúcido** basado en composición vectorial limpia (tinte semitransparente calibrado para WCAG AA/AAA, gradiente especular, ruido 1.5 % y hairline 1 px físico). El blur Gaussiano real de fondo sobre curvas cóncavas queda diferido a validación GPU/DirectComposition (Hito 2+ o Plan B).
  - En **Floating Pill** (convexo): evaluar en Spike S1 Acrylic DWM con `DWMWCP_ROUND`.
  - En **Ventana de Configuración**: **Mica real** de Windows 11.
- **Evidencia:** [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §4.2 y [UI_UX_SPECIFICATION.md](UI_UX_SPECIFICATION.md) §3.1.

### `ADR-005` — Arquitectura Modular de 13 Proyectos (DAG Acíclico con `OpenNotch.PluginSdk` y Núcleo Headless)
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Contexto:** La estructura orientativa inicial proponía 12 proyectos. El análisis de dependencias reveló 4 riesgos: acoplamiento de plugins a modelos internos de `Core`, riesgo de ciclo `Notch ↔ Widgets`, contaminación WPF en servicios de dominio/SO y mezcla de persistencia con UI en `Settings`.
- **Decisión:** Refinar la solución a **13 proyectos** en DAG acíclico estricto (añadiendo **`OpenNotch.PluginSdk`**), con **8 proyectos 100 % Headless (sin WPF)** y **5 proyectos UI**, haciendo que `OpenNotch.Notch` y `OpenNotch.Widgets` sean ramas paralelas sin referencia mutua ensambladas vía `IWidgetViewRegistry` en `OpenNotch.App`, y verificado en CI mediante pruebas arquitectónicas (`NetArchTest`/`ArchUnitNET`).
- **Evidencia:** [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) §2.

### `ADR-006` — Máquina de Estados Canónica de 8 Estados y Motor Físico `SpringAnimator`
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Decisión:** Estandarizar en `OpenNotch.Core` la máquina de estados determinista por monitor con 8 estados (`HiddenFullscreen`, `IdleDocked`, `IdleActiveCompact`, `HudOverlay`, `HoverPreview`, `DragDropTarget`, `ExpandedPanel`, `PinnedExpanded`) y ejecutar las animaciones geométricas mediante un integrador físico de muelles amortiguados (`SpringAnimator`) sobre `CompositionTarget.Rendering` (0 FPS en reposo, respeto estricto a `UISettings.AnimationsEnabled` y `Energy Saver`).
- **Evidencia:** [UI_UX_SPECIFICATION.md](UI_UX_SPECIFICATION.md) §4–5 y [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) §3.1.

### `ADR-007` — Privacidad Offline-by-Default y Puerta de Enlace Única `INetworkPolicyGateway`
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Decisión:** Modo Offline Estricto activado por defecto (0 paquetes salientes en instalación limpia). Prohibir la instanciación directa de `HttpClient`/sockets fuera de `OpenNotch.Infrastructure` (controlado en CI). Todo tráfico opt-in pasa por `INetworkPolicyGateway` (allowlist por módulo, TLS 1.3/1.2 estricto, sin cookies ni IDs) y se registra localmente en el **Network Transparency Log**.
- **Evidencia:** [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §1, §3 y [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) §1.4.

### `ADR-008` — Política de Teclado Zero-Hook por Defecto (Prevención de Falsos Positivos AV/EDR)
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Contexto:** una utilidad comercial de notch confirma falsos positivos de antivirus en su `.exe` debido al uso de hooks de teclado de bajo nivel (`WH_KEYBOARD_LL`).
- **Decisión:**
  - Atajos globales implementados **exclusivamente** con `RegisterHotKey` (`WM_HOTKEY`).
  - Indicador de Caps Lock / Num Lock implementado por defecto mediante consulta pasiva opt-in (`GetKeyState` únicamente sobre `VK_CAPITAL`/`VK_NUMLOCK`, sin registrar ni inspeccionar teclas alfanuméricas).
  - Cero uso de `WH_KEYBOARD_LL` o `RIDEV_INPUTSINK` en el núcleo por defecto de v1.0.
- **Evidencia:** [NOTCH_FUNCTIONAL_RESEARCH.md](NOTCH_FUNCTIONAL_RESEARCH.md) §5, [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §4.10 y [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §5.2.

### `ADR-009` — Empaquetado Dual (MSIX / Sparse Package Firmado + Unpackaged/Portable) y `UserNotificationListener`
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Contexto:** `UserNotificationListener` y `StartupTask` requieren Identidad de Paquete (MSIX o Sparse Package firmado), mientras que la comunidad open source también demanda instaladores clásicos (WinGet/Inno) y builds portables `.zip`.
- **Decisión:** Soportar empaquetado dual: (1) Canal firmado principal (**Inno Setup + Sparse Package** y/o **MSIX completo** para Store/WinGet, usando firma gratuita **SignPath Foundation** en v1.0) que habilita `UserNotificationListener` y `StartupTask`, y (2) Canal unpackaged/portable `.zip` con inicio vía `HKCU\...\Run` y **degradación elegante** documentada en notificaciones del SO.
- **Evidencia:** [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §4.4, §4.12 y [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §5.3, §7.3.

### `ADR-010` — Proveedores Externos Opt-In por Defecto (Sin Servidores Propios)
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Decisión:** Cuando el usuario habilite explícitamente funciones con red:
  - **Letras sincronizadas:** `LRCLIB` (`lrclib.net`, con soporte de URL self-hosted y caché SQLite).
  - **Clima:** `Open-Meteo` (`api.open-meteo.com`, sin API key, ciudad manual, coordenadas redondeadas a 2 decimales, atribución CC-BY 4.0) con `MET Norway` como alternativa documentada sin clave.
  - **Divisas:** API pública sin registro (ej. Frankfurter / BCE) con caché local 24 h.
  - **Actualizaciones:** Comprobación manual opt-in contra GitHub Releases API (sin descarga/ejecución silenciosa).
  - **IA opcional:** Prioridad a inferencia 100 % local (`http://127.0.0.1` — Ollama/LM Studio) + soporte BYOK en DPAPI.
- **Evidencia:** [NOTCH_FUNCTIONAL_RESEARCH.md](NOTCH_FUNCTIONAL_RESEARCH.md) §2 y [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §3.2.

### `ADR-011` — Licencia Open Source Recomendada (`MPL-2.0` Núcleo + `Apache-2.0` SDK) y Gobernanza DCO 1.1
- **Estado:** **Pendiente de confirmación expresa del propietario del proyecto.**
- **Opciones evaluadas:** `MPL-2.0` (+ `Apache-2.0` SDK), `GPL-3.0-or-later` (+ `Apache-2.0` SDK + excepción Sec. 7), `Apache-2.0`, `MIT`.
- **Recomendación primaria:** **`MPL-2.0`** para el núcleo de Open Notch + **`Apache-2.0`** para `OpenNotch.PluginSdk`, con gobernanza de contribuciones **DCO 1.1** (`Signed-off-by`) y auditoría automática `dotnet-project-licenses`.
- **Justificación:** Equilibra protección copyleft real sobre los archivos del núcleo (impidiendo apropiación silenciosa de mejoras del core), concesión defensiva de patentes, elegibilidad para SignPath Foundation, compatibilidad limpia con Microsoft Store y libertad total para desarrolladores de plugins (MIT/Apache/MPL/GPL). Si el propietario prioriza bloqueo absoluto incluso contra archivos adicionales cerrados en un fork, la alternativa lista para adoptar es `GPL-3.0-or-later` (viable técnicamente al usar WPF/.NET 100 % MIT).
- **Evidencia:** [OPEN_SOURCE_LICENSE.md](OPEN_SOURCE_LICENSE.md) §2–4.

### `ADR-012` — Modelo Honesto de Seguridad para Plugins en Dos Fases
- **Estado:** Propuesta para aprobación al cierre de Hito 0.
- **Contexto:** En .NET moderno, `AssemblyLoadContext` proporciona aislamiento de dependencias y descarga en memoria, pero NO constituye un sandbox de seguridad.
- **Decisión:**
  - **Modelo de UI Declarativa Independiente del Framework (desde Fase 1):** Los plugins de terceros **NO** referencian WPF ni devuelven `UIElement` nativos; consumen únicamente `OpenNotch.PluginSdk` (Headless `net10.0`) y emiten árboles declarativos de presentación tipados/serializables (`WidgetPresentationModel` / `PluginCardNode`: texto, métricas tabulares, iconos Fluent por nombre, barras de progreso, sparklines, botones con acciones por ID). `OpenNotch.UI` / `OpenNotch.Notch` renderiza estos nodos de forma nativa. Esto garantiza simultáneamente: (a) coherencia visual Fluent automática, (b) portabilidad 100 % al Plan B (`INotchSurface`), y (c) compatibilidad sin ruptura al migrar de Fase 1 a Fase 2 sobre JSON-RPC.
  - **Fase 1 (Hito 5 / v1.x):** Carga in-process vía `AssemblyLoadContext` (*collectible*) + manifiesto canónico `plugin.json` + *circuit breaker* + advertencia honesta al usuario + verificación SHA-256 contra índice externo/flujo de instalación.
  - **Fase 2 (Hito 6+ / v2.x):** Host de plugins aislado **out-of-process** (`OpenNotch.PluginHost.exe`) vía Named Pipes/JSON-RPC + Windows Job Objects + Low IL / AppContainer, reutilizando el mismo `WidgetPresentationModel` serializable.
- **Evidencia:** [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) §4 y [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §6.

### `ADR-013` — `RenderMode.SoftwareOnly` + Sombras *9-Slice* Pre-Renderizadas para el Overlay Transparente
- **Estado:** Aprobada con evidencia empírica reproducible (Hito 1 — Spike S1 en Windows 11 Build 26300, `.NET 10.0.14`).
- **Contexto:** Al ejecutar el Spike S1 (`tests/OpenNotch.Spikes`), una ventana WPF `AllowsTransparency="True"` en modo `HardwareD3D9` consumió `115.0 MB` de Private RAM en reposo (`194.1 MB` tras 12 ciclos expandir/colapsar) por el heap del driver Direct3D9 y el *readback* `GPU → CPU → UpdateLayeredWindow`, mientras que `DropShadowEffect` en vivo degradó el *frametime p99* a `24.22 ms` (fallando 60 Hz).
- **Decisión:** Configurar `RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly` en `OpenNotch.App` junto con sombras *9-slice* pre-renderizadas congeladas (`PreBakedShadowVisual`, prohibiendo `DropShadowEffect` en vivo sobre el overlay).
- **Resultados empíricos medidos (Spike S1):**
  - **RAM privada en reposo:** bajó de `115.0 MB` → **`41.3 MB`** (`49.6 MB` tras 12 ciclos — supera incluso la meta *Target* `≤ 55 MB` y el *Hard Gate* `≤ 65 MB`).
  - **Frametime 9-slice:** **`6.95 ms` media (~144 FPS)** y **`8.95 ms` p99** (más rápido que `HardwareD3D9` `7.05 / 11.64 ms` y casi 3× mejor en p99 que `DropShadowEffect` `24.22 ms`).
  - **Consecuencia:** Ratifica **`ADR-003`** (WPF `.NET 10`) sin necesidad de activar el Plan B Avalonia/DirectComposition; mantiene 0 FPS y ~0 % CPU en reposo.
- **Evidencia:** [PERFORMANCE_REPORT.md](PERFORMANCE_REPORT.md) y `docs/reports/hito1_spikes_results.json`.
