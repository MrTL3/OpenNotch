# OPEN NOTCH — Investigación Técnica y Evaluación de Plataforma Windows 11

**Proyecto:** Open Notch  
**Fase:** Hito 0 — Investigación Completa y Definición Técnica  
**Autor:** Agente 3 — Windows Engineering  
**Fecha:** Diciembre de 2026  
**Estado:** Documento Técnico de Referencia (Pre-Spike Hito 1)

---

## Convención de Etiquetado Epistémico

Para garantizar rigor ingenieril y separar hechos verificables de decisiones de diseño y supuestos por validar en el Hito 1, cada afirmación crítica se etiqueta como:
- **`[HECHO]`**: Dato técnico verificado en documentación oficial de Microsoft, especificaciones de plataforma, repositorios oficiales o issues públicos actualizados a 2025/2026 (con referencia en la sección de fuentes).
- **`[HIPÓTESIS]`**: Supuesto técnico cuantitativo o de comportamiento en hardware/drivers específicos que **debe validarse empíricamente** mediante pruebas de concepto (Spike/PoC) en el Hito 1.
- **`[PROPUESTA]`**: Decisión arquitectónica o recomendación técnica adoptada para Open Notch derivada de la evidencia disponible.

---

## 1. Resumen Ejecutivo

Open Notch es una utilidad permanente en segundo plano para **Windows 11** que renderiza un *Dynamic Notch* interactivo en el borde superior del monitor: sin barra de título ni bordes, con silueta orgánica de orejas cóncavas, fondo 100 % transparente fuera de la silueta, *click-through* exacto en áreas transparentes, `WS_EX_NOACTIVATE` para no robar foco durante HUDs transitorios, soporte nativo de arrastrar y soltar archivos (OLE Drag & Drop), animaciones fluidas a 60–144+ Hz y soporte futuro de plugins dinámicos en .NET.

Tras evaluar objetivamente el ecosistema Windows en diciembre de 2026 (**C# 14 / .NET 10 LTS**, **WinUI 3 / Windows App SDK 1.8 y 2.0**, **WPF en .NET 10 con Fluent Theme**, **Avalonia UI**, **WebView2/Electron** y **enfoques híbridos**):

- **`[PROPUESTA]` Runtime y Lenguaje:** **C# 14 sobre .NET 10 LTS** (`net10.0-windows10.0.22621.0` o superior, compilación **ReadyToRun (R2R)** sobre CoreCLR JIT, descartando NativeAOT en el host principal por incompatibilidad estructural con plugins dinámicos vía `AssemblyLoadContext`).
- **`[PROPUESTA]` Stack UI Recomendado (Enfoque Unificado Especializado en WPF .NET 10 + Interop Nativo):**
  - **Ventana Overlay del Notch:** **WPF (.NET 10)** con ventana estrictamente acotada al *bounding box* activo (`AllowsTransparency="True"`, `WindowStyle="None"`, `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), motor de animación de resortes sincronizado a DWM VSync vía `CompositionTarget.Rendering` (0 FPS en reposo), y *hit-testing* transparente por píxel nativo + OLE Drag & Drop fiable.
  - **Ventana de Configuración y Onboarding:** **WPF (.NET 10)** en modo acelerado estándar (`AllowsTransparency="False"`, `WindowChrome`, **WPF Fluent Theme nativo de .NET 10** `ThemeMode="System"`, y backdrop Mica real vía `DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE)`), instanciada bajo demanda y destruida al cerrar para mantener la RAM en reposo mínima.
  - **Capa de Integración del SO:** **`Microsoft.Windows.CsWin32`** (source-generated P/Invoke y COM) + **`CsWinRT`** (`Microsoft.Windows.SDK.NET.Ref`) para acceso directo a SMTC, Core Audio, Shell, DWM, Power, Bluetooth PnP y DDC/CI.
- **`[HECHO]` Motivo del descarte de WinUI 3 como host del overlay:** Incluso con Windows App SDK 2.0 (lanzado el 29 de abril de 2026), WinUI 3 **sigue careciendo de soporte oficial de primera clase para ventanas sin bordes con transparencia por píxel** (GitHub Issues `#1247`, `#7276` y `#11134`), presenta conflictos graves con `WS_EX_NOACTIVATE`, `WM_NCHITTEST` (`HTTRANSPARENT`) y Drag & Drop bajo `WinUIEx.TransparentTintBackdrop`, no soporta regiones *passthrough* cóncavas en `InputNonClientPointerSource` (solo `RectInt32[]`), y presenta una huella base de RAM significativamente mayor (~80–150+ MB frente a ~35–60 MB en WPF).
- **`[PROPUESTA]` Plan B de Contingencia (Avalonia UI / DirectComposition):** Si el Spike obligatorio del Hito 1 revelara degradación de *frame pacing* o bugs de drivers GPU con `AllowsTransparency="True"` (`UpdateLayeredWindow`) en monitores 4K 144/240 Hz con HDR, la arquitectura desacoplada (`INotchSurface`) permitirá sustituir únicamente el host visual del notch por **Avalonia UI** (compositor Skia + `WinUIComposition` con `WM_NCHITTEST` geométrico personalizado) o un host **DirectComposition/Win2D**, sin alterar el núcleo de dominio ni los proveedores de Windows.

---

## 2. Runtime y Lenguaje: C# 14 y .NET 10 LTS

### 2.1 Ciclo de Vida y Soporte
- **`[HECHO]`** **.NET 10** fue lanzado oficialmente el **11 de noviembre de 2025** como versión **Long-Term Support (LTS)** con 3 años de soporte gratuito de parches y actualizaciones de seguridad hasta el **14 de noviembre de 2028** (Fuentes [1], [2]).
- **`[HECHO]`** **C# 14** es la versión de lenguaje predeterminada para `net10.0`. Aporta mejoras directas para desarrollo de alto rendimiento y código UI/Interop más limpio: propiedades respaldadas por palabra clave `field` (reduce drásticamente el *boilerplate* en ViewModels MVVM), conversiones implícitas para `Span<T>`/`ReadOnlySpan<T>` (clave para manipulación de buffers de audio/metadatos sin asignaciones en heap), bloques de extensión (`extension` members incluyendo miembros estáticos), `nameof` sobre genéricos sin enlazar y asignación condicional nula (`?.=`) (Fuentes [1], [3]).

### 2.2 NativeAOT, Trimming, ReadyToRun y Plugins Dinámicos
- **`[HECHO]`** **NativeAOT es fundamentalmente incompatible con `AssemblyLoadContext` y carga dinámica de plugins gestionados (`.dll`):** al eliminar el JIT/CoreCLR del binario y asumir un mundo cerrado (*closed-world compilation*), cualquier intento de cargar ensamblados IL en tiempo de ejecución falla (`PlatformNotSupportedException`) (Fuente [28]).
- **`[HECHO]`** **WPF no cuenta con soporte oficial para NativeAOT en .NET 10**, debido a su dependencia profunda en reflexión en tiempo de ejecución, resolución dinámica de BAML/XAML y patrones de interoperabilidad COM clásicos (Fuente [28]).
- **`[HECHO]`** **Windows App SDK (WinUI 3)** añadió soporte para NativeAOT desde la versión 1.6 (con reducciones reportadas de hasta el 50 % en tiempo de arranque en apps cerradas) (Fuente [6]), pero aprovechar NativeAOT en WinUI 3 impediría igualmente la carga in-process de plugins gestionados vía `AssemblyLoadContext`, obligando a migrar a plugins *out-of-process* sobre IPC.
- **`[PROPUESTA]` Estrategia de compilación para Open Notch:**
  - Compilar en **.NET 10 LTS CoreCLR estándar con `PublishReadyToRun=true` (R2R)** + **Tiered PGO (Profile-Guided Optimization)** habilitado por defecto en .NET 10.
  - Esto ofrece: (a) arranque en frío muy rápido gracias al código nativo precompilado R2R, (b) compatibilidad total con `AssemblyLoadContext` (collectible) para el sistema de plugins futuro, y (c) compatibilidad plena con WPF, CsWinRT y CsWin32 sin fricciones de *trimming* agresivo.

### 2.3 Interoperabilidad Moderna: CsWin32 y CsWinRT
- **`[HECHO]`** **`Microsoft.Windows.CsWin32`** es el generador de código fuente oficial de Microsoft que emite firmas P/Invoke y COM basadas en los metadatos Win32 oficiales (`Windows.Win32.winmd`) a partir de `NativeMethods.txt`. Genera llamadas modernas con tipos seguros, `SafeHandle` y `Span<T>`, eliminando errores manuales de *marshaling* y punteros en arquitecturas x64 y ARM64 (Fuentes [20], [26]).
- **`[HECHO]`** **`CsWinRT`** (integrado mediante TFM `net10.0-windows10.0.22621.0` o `net10.0-windows10.0.26100.0`) proyecta de forma nativa las APIs WinRT de Windows 11 (`GlobalSystemMediaTransportControlsSessionManager`, `UserNotificationListener`, `PowerManager`, `PnpObject`, `NetworkInformation`) directamente a C# con bajo overhead y compatibilidad plena con .NET 10 (Fuentes [18], [19]).
- **`[PROPUESTA]`** Prohibir declaraciones `[DllImport]` escritas a mano salvo casos extremos documentados que no existan en `Windows.Win32.winmd` (p. ej. APIs indocumentadas que igualmente deben evitarse). Centralizar todo el interop Win32/WinRT exclusivamente en el proyecto `OpenNotch.Windows`.

---

## 3. Evaluación Crítica de Frameworks UI en Windows 11

Este es el punto técnico más determinante del proyecto. Un *Dynamic Notch* no es una ventana de aplicación empresarial convencional; es una **superficie de sistema flotante** que exige simultáneamente:
1. Ventana sin bordes ni barra de título con **transparencia real por píxel** fuera de una geometría compleja (orejas superiores cóncavas en curva Bézier, bordes inferiores redondeados y sombra exterior difuminada).
2. ***Click-through* exacto** en todos los píxeles transparentes, manteniendo interactividad instantánea (hover, clic, scroll, sliders) dentro de la silueta del notch.
3. Estilos de ventana `WS_EX_TOPMOST`, `WS_EX_TOOLWINDOW` (invisible en `Alt+Tab`, Taskbar y Win+Tab) y `WS_EX_NOACTIVATE` (nunca roba foco al usuario ni interrumpe escritura o videojuegos al mostrar HUDs de volumen/brillo/notificaciones).
4. **OLE Drag & Drop (`IDropTarget`)** fiable desde Windows Explorer hacia el notch sin activar el foco de forma disruptiva.
5. **Animaciones orgánicas con física de resortes a 60–144+ Hz**, cayendo a **0 FPS y < 1 % de CPU en reposo**.
6. **Huella de RAM contenida** (~35–65 MB objetivo en reposo) dado que permanece residente 24/7.

### 3.1 Análisis en Profundidad por Candidato

#### A. WinUI 3 (Windows App SDK 1.8 / 2.0.x)
- **`[HECHO]` Estado actual en 2025/2026:** Windows App SDK alcanzó la versión estable **1.7** (18 de marzo de 2025), **1.8** (9 de septiembre de 2025, con rama de mantenimiento activa durante 2026 hasta 1.8.12) y **2.0** (29 de abril de 2026, con iteraciones menores 2.x como 2.6/2.7 a finales de 2026) (Fuente [6]). Su motor de renderizado usa DirectX 12 y `Microsoft.UI.Composition` con animaciones físicas nativas (`SpringVector3NaturalMotionAnimation`) y materiales Mica/Acrylic nativos para ventanas rectangulares estándar.
- **`[HECHO]` Bloqueador crítico — Transparencia por píxel:** Incluso en 2026, WinUI 3 **no dispone de una propiedad nativa equivalente a `AllowsTransparency="True"`**. Los issues oficiales en `microsoft/microsoft-ui-xaml` —**#1247** (*"Proposal: Borderless transparent window background support in apps using WinUI"*), **#7276** (*"Make WinUI3 support creation of transparent windows"*) y **#11134** (*"Opt-in output transparency for DesktopWindowXamlSource / ContentIsland"*)— documentan que el compositor XAML impone un fondo opaco por defecto en la capa DirectComposition para evitar artefactos (Fuentes [7], [8], [9]).
- **`[HECHO]` Fragilidad de los workarounds (`WinUIEx.TransparentTintBackdrop` / `SwapChainPanel`):**
  - `WinUIEx.TransparentTintBackdrop` permite transparentar el fondo, pero choca con brushes de plantilla por defecto (bloques grises o bordes residuales) y presenta problemas documentados con `AllowDrop="True"` (cursor prohibido o eventos `DragOver`/`Drop` ignorados salvo hacks de opacidad `#01000000` y control estricto de UIPI) (Fuentes [10], [14]).
  - Combinar `WS_EX_NOACTIVATE` con la arquitectura desacoplada `Microsoft.UI.Content` (XAML Island input bridge) rompe eventos `Window.Deactivated`, impide hacer scroll con la rueda del ratón en `ScrollViewer` y provoca bloqueos o robos de foco inesperados en popups XAML (`ComboBox`, `MenuFlyout`) (Fuente [14]).
  - Interceptar `WM_NCHITTEST` devolviendo `HTTRANSPARENT` en WinUI 3 provoca zonas muertas de *hover* (`PointerEntered`/`PointerMoved` congelados) y excepciones `Access Denied` en herramientas de accesibilidad UI Automation (`UIA`) (Fuente [14]).
  - `InputNonClientPointerSource.SetRegionRects(NonClientRegionKind.Passthrough, ...)` solo acepta un arreglo de rectángulos (`RectInt32[]`), lo que impide describir curvas cóncavas exactas sin discretizarlas en decenas de rectángulos recalculados en cada fotograma de la animación (Fuente [11]).
- **`[HECHO]` Huella de memoria y fugas históricas:** Incluso una ventana WinUI 3 mínima suele consumir **80–150+ MB de RAM en reposo** por el runtime de Windows App SDK y los XAML Islands, con antecedentes de retención de memoria (30–50 MB) ligados a `{x:Bind}` al cerrar ventanas/flyouts secundarios (Fuente [12]).

#### B. WPF en .NET 10 LTS (con Fluent Theme Nativo + Interop Win32/DWM)
- **`[HECHO]` Estado actual en 2025/2026:** Microsoft incorporó soporte nativo para el **WPF Fluent Theme** (modos Claro/Oscuro y `ThemeMode`) en .NET 9 y lo amplió sustancialmente en **.NET 10**, cubriendo controles modernos (`TextBox`, `RichTextBox`, `DatePicker`, `Expander`, `GridView`, `Hyperlink`, correcciones RTL y HighContrast) sin requerir librerías de terceros (Fuentes [4], [5]).
- **`[HECHO]` Transparencia por píxel y *click-through* nativo:** Con `AllowsTransparency="True"`, `WindowStyle="None"` y `Background="Transparent"`, WPF permite dibujar cualquier geometría vectorial arbitraria (`Path` con curvas Bézier cóncavas, bordes redondeados y sombras externas). Todos los píxeles con alfa 0 fuera de la silueta son **automáticamente transparentes al ratón (*click-through*)** a nivel de sistema, sin romper `UIAutomation`, `ScrollViewer` ni eventos de puntero dentro de la silueta visible (Fuentes [13], [16]).
- **`[HECHO]` Interop maduro con `WS_EX_NOACTIVATE` y OLE Drag & Drop:** Aplicar `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST` vía `HwndSource` e interceptar `WM_MOUSEACTIVATE` devolviendo `MA_NOACTIVATE` está probado en producción durante más de una década. El soporte OLE Drag & Drop (`AllowDrop="True"` o `IDropTarget` personalizado vía `RegisterDragDrop` + `OleInitialize`) funciona de manera fiable siempre que el área receptora use un *brush* visible o `#01000000` (nunca `null`/`Transparent` puro) y el proceso corra con el mismo nivel de integridad UIPI que Windows Explorer (usuario estándar, sin elevación) (Fuente [15]).
- **`[HECHO]` Huella de RAM y rendimiento en reposo:** Una aplicación WPF en .NET 10 bien optimizada presenta una línea base de **~30–60 MB de RAM en reposo** (Fuentes [12], [16]). Además, WPF es *retained-mode* dirigido por eventos: cuando no hay animaciones activas, no existe bucle de renderizado continuo (0 FPS, ~0 % CPU).
- **`[HECHO]` Limitación técnica crítica que debe mitigarse:** Al activar `AllowsTransparency="True"`, WPF abandona el *swapchain* directo de HWND y utiliza una ventana estratificada (`WS_EX_LAYERED` vía `UpdateLayeredWindow`). Esto introduce una transferencia de superficie `GPU -> CPU -> GPU` (o *blitting* en memoria de sistema) antes de la composición final por DWM (Fuente [13]).
  - **`[HIPÓTESIS]` Mitigación por acotamiento de superficie y sombras ligeras:** El coste de `UpdateLayeredWindow` escala proporcionalmente al área en **píxeles físicos** del HWND. Mientras una ventana fullscreen 4K (8,3 MP) sufre tirones severos, la ventana del notch es muy compacta en reposo (**~164–248 × 28–32 dip**, ~0,008–0,03 MP según DPI). Sin embargo, en el **peor caso expandido** (`640 × 312 dip` con letras) **más el margen de sombra exterior**, el área alcanza ~`720 × 368 dip` (o ~`768 × 376 dip` con blur de `42 dip`), lo que en **4K @ 200 % DPI** equivale a **`1536 × 752 px ≈ 1,15 MP`** (~4,6 MB/frame; ~660 MB/s a 144 Hz en transferencia `GPU -> CPU -> GPU`), agravado si se usa `DropShadowEffect` en vivo en cada fotograma. Por ello, se mitigará mediante: (a) uso de **capas vectoriales/bitmap *9-slice* pre-renderizadas y congeladas (`Freeze()`)** (o sombra acotada/simplificada durante el morphing) en lugar de `DropShadowEffect` en vivo, y (b) redibujo limitado estrictamente a transiciones breves (~250–350 ms). Todo ello debe validarse empíricamente en el **Spike S1 del Hito 1** a 60, 120, 144 y 240 Hz (1080p y 4K HDR @ 200 % DPI).
  - **`[PROPUESTA]` Ventana de Configuración sin `AllowsTransparency`:** La ventana de Settings NO usa `AllowsTransparency="True"`; usa `AllowsTransparency="False"` + `WindowChrome` + `DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_MAINWINDOW)` + **WPF Fluent Theme de .NET 10**, logrando aceleración hardware DirectX completa, Mica real de Windows 11, *Aero Snap* nativo y bordes redondeados del SO (Fuente [13]).
- **`[HECHO]` Animaciones a 60–144+ Hz:** Los `Storyboard`/`Timeline` heredados de WPF limitan su tasa por defecto a 60 FPS salvo configurar `Timeline.DesiredFrameRateProperty`. Sin embargo, suscribirse a `CompositionTarget.Rendering` (sincronizado con el reloj de composición de DWM) únicamente durante las animaciones activas permite ejecutar un **integrador físico de resortes amortiguados (RK4 / Semi-implicit Euler)** a la frecuencia nativa del monitor (60/120/144/240 Hz) y desuscribirse automáticamente al alcanzar el equilibrio (`0 %` CPU en reposo).

#### C. Avalonia UI (11.x / 12.x en .NET 10) — Candidato de Contingencia (Plan B)
- **`[HECHO]`** Avalonia renderiza mediante **Skia** sobre GPU y en Windows 11 soporta composición moderna (`WinUIComposition` / `DirectComposition`) con `TransparencyLevelHint="Transparent"` evitando el *readback* de `UpdateLayeredWindow`, manteniendo una RAM base competitiva (**~40–60 MB**) (Fuente [16]).
- **`[HECHO]`** **Limitaciones para Open Notch:** Avalonia **no soporta *click-through* transparente por píxel nativo al estilo WPF**; una ventana con `Background="Transparent"` sigue capturando todos los clics del ratón a menos que se aplique `WS_EX_TRANSPARENT` (que bloquea los controles internos) o se implemente un *hit-testing* geométrico manual en `WM_NCHITTEST` (Fuente [16]). Adicionalmente, no incluye un tema Fluent 2 nativo de Windows 11 sin dependencias externas (`FluentAvalonia`) y requiere vigilancia de memoria no gestionada en caché de Skia durante animaciones continuas (Fuente [16]).
- **`[PROPUESTA]`** Mantener a **Avalonia UI** como **Plan B arquitectónico oficial** exclusivamente en caso de que el Spike de Hito 1 detecte problemas insalvables de rendimiento o drivers con WPF `AllowsTransparency="True"`.

#### D. Enfoque Híbrido (Win32/DirectComposition Puro + Settings WinUI 3 o WPF)
- **`[PROPUESTA]` Evaluación de dos variantes híbridas:**
  1. *Híbrido Win32/DirectComposition/Win2D para Overlay + WinUI 3 para Settings:* Aunque minimizaría la RAM del overlay (~15–25 MB) y evitaría `UpdateLayeredWindow`, obligaría a reimplementar desde cero un motor completo de layout, tipografía, enlaces de datos, controles interactivos (sliders de volumen/brillo, drag & drop de File Shelf), accesibilidad UIA y renderizado de widgets de terceros/plugins. El coste de mantenimiento y la barrera para creadores de plugins descartan esta variante para v1.
  2. *Híbrido WPF Overlay + WinUI 3 Settings (dos procesos):* Duplicaría stacks XAML, incrementaría el instalador en +60–100 MB (Windows App SDK) y rompería la compartición de recursos/componentes, aportando casi cero beneficio estético frente a **WPF .NET 10 Fluent Theme + Mica DWM** en la ventana de Configuración.

#### E. WebView2 / Electron / Tauri (Control Descartado)
- **`[HECHO]`** Electron y WebView2 introducen procesos Chromium dedicados (Renderer + GPU + Browser) con un consumo típico de **120–300+ MB de RAM** para una utilidad residente 24/7, latencia de arranque mayor y una capa de puente JS↔Win32 compleja para OLE Drag & Drop nativo, `WS_EX_NOACTIVATE` y plugins .NET. **Descartados** para Open Notch por violar el presupuesto de memoria y la filosofía de integración nativa Windows 11.

### 3.2 Matriz de Decisión Ponderada

Escala de 1 (deficiente/bloqueante) a 5 (excelente/nativo).

| Criterio Técnico | Peso | WPF (.NET 10) Especializado | WinUI 3 (WinAppSDK 1.8/2.0) | Avalonia UI (.NET 10) | Híbrido DirectComp + WinUI 3 | WebView2 / Electron |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Transparencia por píxel + silueta cóncava** | **20 %** | **5.0** (Nativo) | **1.5** (Hacks/Issues abiertos) | **4.0** (Skia + DComp) | **5.0** (Control total) | **3.0** (Costoso en GPU) |
| **Click-through exacto + `WS_EX_NOACTIVATE`** | **18 %** | **5.0** (Battle-tested) | **1.5** (Rompe scroll/UIA/flyouts) | **3.5** (Requiere `WM_NCHITTEST` manual) | **5.0** (Win32 nativo) | **2.5** (Frágil en Chromium) |
| **OLE Drag & Drop (`IDropTarget`) fiable** | **12 %** | **4.5** (Maduro con `#01` brush) | **2.0** (Bugs con `TransparentBackdrop`) | **3.5** (Limitado en overlays) | **4.5** (Manual COM) | **2.5** (Limitado a web APIs) |
| **Rendimiento 60–144+ Hz y bajo CPU en reposo** | **15 %** | **3.5*** (Validar `UpdateLayeredWindow` en Spike) | **4.0** (DX12 nativo, alto overhead inicial) | **4.5** (Skia GPU sin readback) | **5.0** (Óptimo) | **2.5** (Overhead Chromium) |
| **Consumo de RAM en reposo (< 65 MB)** | **12 %** | **4.5** (~35–60 MB) | **2.0** (~80–150+ MB) | **4.0** (~40–60 MB) | **4.5** (~20–30 MB en overlay) | **1.0** (~150–300+ MB) |
| **Estética Windows 11 Fluent (Notch + Settings)** | **8 %** | **4.5** (.NET 10 Fluent + Mica DWM) | **5.0** (Nativo OS) | **3.5** (Requiere 3rd party) | **4.5** (Doble stack) | **3.5** (CSS emulado) |
| **Ergonomía para Widgets/Plugins (`ALC`) y Mantenibilidad** | **15 %** | **5.0** (XAML maduro + JIT `ALC`) | **3.5** (Complejidad WinRT/XAML) | **4.5** (Moderno + `ALC`) | **1.5** (Sin motor UI para plugins) | **3.0** (Doble lenguaje JS/C#) |
| **PUNTUACIÓN TOTAL PONDERADA (sobre 5.0)** | **100 %** | **4.62 (`4.615` — RECOMENDADO)** | **2.58 (`2.575`)** | **3.96 (`3.960` — PLAN B)** | **4.32 (`4.315`)** | **2.58 (`2.575`)** |

> *Nota crítica sobre WPF (`3.5*` en rendimiento):* Es la única dimensión con riesgo técnico real debido a `UpdateLayeredWindow`. Por ello se designa un **Spike obligatorio de validación en el Hito 1** (ver Sección 5).

---

## 4. Investigación Detallada de APIs Nativas de Windows 11

### 4.1 Windows Shell, Gestión de Ventanas Overlay y Detección de Pantalla Completa

#### Estilos de Ventana y Z-Order
- **`[HECHO]`** Una ventana overlay del notch requiere combinar los siguientes estilos extendidos (`GWL_EXSTYLE`):
  - `WS_EX_TOPMOST` (`0x00000008`): mantiene el notch por encima de ventanas regulares.
  - `WS_EX_TOOLWINDOW` (`0x00000080`): excluye la ventana de `Alt+Tab`, Task View (`Win+Tab`) y la Barra de Tareas.
  - `WS_EX_NOACTIVATE` (`0x08000000`): evita que la ventana tome el foco al aparecer o al interactuar con controles internos; complementado con intercepción de `WM_MOUSEACTIVATE` retornando `MA_NOACTIVATE` (`3`) (Fuente [15]).
  - `WS_EX_TRANSPARENT` (`0x00000020`): aplicable dinámicamente solo en modo "Click-Through Total" (p. ej. modo fantasma/juego), o innecesario en regiones alfa=0 en WPF `AllowsTransparency="True"` donde el *hit-test* ya atraviesa los píxeles vacíos.
- **`[HECHO]` Z-Order frente a la Barra de Tareas y bandas ZBID de Windows 11:** En Windows 11, los elementos del Shell del sistema (Taskbar, Start Menu, Notification Center, Action Center) residen en bandas Z superiores (`ZBID_SYSTEM_TOOLS` / `ZBID_IMMERSIVE_NOTIFICATION`) accesibles solo mediante `CreateWindowInBand` (reservada a binarios firmados por Microsoft con `uiAccess=true`). Una app estándar en `ZBID_DESKTOP` con `WS_EX_TOPMOST` puede quedar momentáneamente detrás de la barra de tareas si el usuario la ubica arriba o abre un *flyout* del sistema.
- **`[PROPUESTA]`** No intentar abusar de `CreateWindowInBand` ni exigir privilegios `uiAccess` (que obligan a instalación en `Program Files` y firma EV estricta). En su lugar, reafirmar suavemente `SetWindowPos(hwnd, HWND_TOPMOST, ..., SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE)` al recibir eventos `EVENT_SYSTEM_FOREGROUND` relevantes y ante `TaskbarCreated` (reinicio de `explorer.exe`).

#### Detección de Pantalla Completa por Monitor (DirectX/Vulkan Exclusivo y Borderless)
- **`[HECHO]`** `SHQueryUserNotificationState()` devuelve estados globales del sistema (`QUNS_RUNNING_D3D_FULL_SCREEN`, `QUNS_BUSY`, `QUNS_PRESENTATION_MODE`), pero **no indica qué monitor está ocupado**, lo que la vuelve insuficiente en configuraciones multimonitor (Fuente [17]).
- **`[HECHO]`** Los videojuegos modernos DirectX 12 y Vulkan en Windows 11 utilizan mayoritariamente **Borderless Fullscreen** (ventanas `WS_POPUP` sin bordes ajustadas a `rcMonitor` presentadas por Flip Model/MPO de DWM) en lugar de modo exclusivo heredado (Fuente [17]).
- **`[PROPUESTA]` Algoritmo reactivo por monitor (cero polling agresivo):**
  1. Instalar `SetWinEventHook` (out-of-context, `WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS`) escuchando `EVENT_SYSTEM_FOREGROUND` y `EVENT_OBJECT_LOCATIONCHANGE` (solo sobre la ventana activa).
  2. Al dispararse el evento: obtener `hwnd = GetForegroundWindow()`, verificar `IsWindowVisible(hwnd)` y descartar ventanas del Shell (`GetClassNameW`: `"Progman"`, `"WorkerW"`, `"Shell_TrayWnd"`, `"Shell_SecondaryTrayWnd"`) así como ventanas minimizadas (`IsIconic`) o *cloaked* (`DwmGetWindowAttribute(DWMWA_CLOAKED)`) (Fuente [17]).
  3. Mapear al monitor con `hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONULL)` y obtener `MONITORINFO.rcMonitor`.
  4. Comparar `GetWindowRect(hwnd)` (o `DWMWA_EXTENDED_FRAME_BOUNDS`) contra `rcMonitor`: si cubre el 100 % de `rcMonitor` y carece de borde estándar (`!(style & WS_CAPTION)` o estilo maximizado sin barra de título) —combinado con `SHQueryUserNotificationState` como señal auxiliar para D3D exclusivo— marcar **ese `HMONITOR` concreto** como `FullscreenActive`, ocultando el notch solo en ese monitor (o pasando a modo oculto inteligente según preferencia del usuario).

---

### 4.2 Transparencia, Composición y Limitaciones de Acrylic en Siluetas Cóncavas
- **`[HECHO]`** `DwmSetWindowAttribute` con `DWMWA_SYSTEMBACKDROP_TYPE` (`DWMSBT_MAINWINDOW` = Mica, `DWMSBT_TRANSIENTWINDOW` = Acrylic, `DWMSBT_TABBEDWINDOW` = Mica Alt) y `DWMWA_WINDOW_CORNER_PREFERENCE` operan sobre el **rectángulo delimitador completo (`RECT`)** de la ventana y solo admiten esquinas convexas estándar. Aplicar `SetWindowRgn` sobre una ventana con `DWMWA_SYSTEMBACKDROP_TYPE` o `DesktopAcrylicController` provoca artefactos negros/blancos o desalineación de sombras en curvas cóncavas (Fuente [27]).
- **`[PROPUESTA]` Estrategia visual diferenciada:**
  - **En el Notch Overlay (silueta cóncava):** No usar `DWMWA_SYSTEMBACKDROP_TYPE`. Renderizar el cuerpo del notch como una geometría vectorial `Path` de alta precisión con estética **Obsidian Glass / Hardware Notch** (negro profundo opaco o translúcido `#F20A0A0C`, borde especular sutil `1px` de bajo contraste, sombra exterior controlada). Esto es fiel a la estética hardware de un Dynamic Notch, garantiza legibilidad perfecta sobre cualquier fondo (claro u oscuro) y evita los bugs de recorte de Acrylic de Windows 11.
  - **En la Ventana de Configuración (rectangular):** Utilizar `DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_MAINWINDOW` (Mica real) + `DWMWA_USE_IMMERSIVE_DARK_MODE` + `WPF Fluent Theme (.NET 10)`.

---

### 4.3 Windows Media Session API (SMTC)
- **`[HECHO]`** `Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync()` permite enumerar todas las sesiones multimedia activas (`GetSessions()`) —Spotify, Chrome, Edge, Firefox, Apple Music, VLC, Tidal, Foobar2000— sin privilegios especiales ni Package Identity.
- **`[HECHO]`** Eventos clave: `CurrentSessionChanged`, `SessionsChanged`, y por sesión: `MediaPropertiesChanged`, `PlaybackInfoChanged`, `TimelinePropertiesChanged`. Controles asíncronos: `TryTogglePlayPauseAsync()`, `TrySkipNextAsync()`, `TrySkipPreviousAsync()`, `TryChangePlaybackPositionAsync(long ticks)`. Portada vía `MediaProperties.Thumbnail` (`IRandomAccessStreamReference`).
- **`[HECHO]` Limitaciones conocidas de `TimelineProperties`:** Windows no emite pulsos cada segundo. `Spotify` (basado en CEF) solo actualiza `TimelineProperties` en pausa, *seek* o cambio de pista; `Chrome`/`Edge` (puente `navigator.mediaSession`) reportan en ocasiones `LastUpdatedTime` desactualizados o saltos momentáneos a `0` tras *scrubbing* o pausa/reanudación (Fuente [18]).
- **`[PROPUESTA]` Máquina de estados con interpolación defensiva local:**
  - Mantener un reloj local de alta precisión (`Stopwatch`) sincronizado en cada `TimelinePropertiesChanged` y congelado inmediatamente cuando `PlaybackStatus != Playing`.
  - Aplicar interpolación $\text{Pos}(t) = \text{clamp}(\text{Position} + (\text{Now} - \text{LastUpdatedTime}), 0, \text{EndTime})$ únicamente cuando $0 \le \Delta t < 10\text{ s}$ (o usando nuestro propio `Stopwatch` desde el instante de recepción del evento si `LastUpdatedTime` viene corrupto/en `DateTimeOffset.MinValue`), más un *debounce* de ~300 ms al hacer *scrubbing* desde el slider del notch para evitar rebotes visuales.
  - Re-leer `MediaProperties` con un breve *backoff* (~150 ms) si la portada llega nula en el primer evento de cambio de canción (comportamiento frecuente en Chromium/YouTube Music).

---

### 4.4 Notificaciones de Windows (`UserNotificationListener`) y el Requisito de Identidad de Paquete
- **`[HECHO]` Requisito bloqueante de Windows 11:** La API `Windows.UI.Notifications.Management.UserNotificationListener` **exige obligatoriamente Identidad de Paquete (Package Identity)** y la capacidad declarada `<Capability Name="userNotificationListener" />` en `AppxManifest.xml`, además del consentimiento explícito del usuario (`RequestAccessAsync()`, gestionable en *Configuración > Privacidad y seguridad > Notificaciones*) (Fuente [19]).
- **`[HECHO]`** Si una aplicación tradicional unpackaged (`.exe` puro sin identidad) invoca `UserNotificationListener.Current.RequestAccessAsync()`, la llamada falla por carecer de identidad de paquete (Fuente [19]).
- **`[HECHO]` Solución oficial sin perder instalador clásico — Sparse Package con Ubicación Externa:** Windows 11 soporta paquetes dispersos (**MSIX Sparse Package** con `<uap10:AllowExternalContent>true</uap10:AllowExternalContent>`) que actúan como un envoltorio ligero de identidad apuntando al directorio de instalación tradicional (p. ej. instalado por Inno Setup), registrado mediante `PackageManager.AddPackageByUriAsync` / `Add-AppxPackage -ExternalLocation` (Fuentes [19], [29]). Sin embargo, todo paquete MSIX/Sparse **debe estar firmado digitalmente** con un certificado de confianza (o instalado en *Trusted People* para sideloading local) (Fuentes [19], [29]).
- **`[PROPUESTA]` Diseño con degradación elegante obligatoria:**
  - Implementar `INotificationProvider` detrás de una comprobación de identidad en tiempo de ejecución (`GetCurrentPackageFullName` != `APPMODEL_ERROR_NO_PACKAGE`).
  - **Modo con Identidad (MSIX o Instalador + Sparse Package firmado):** Habilita espejo de notificaciones del sistema en tiempo real vía `UserNotificationListener` (opt-in explícito del usuario).
  - **Modo Unpackaged / Portable (sin identidad):** Desactiva limpiamente el espejo de notificaciones del SO informando en Settings el motivo y ofreciendo alternativas locales (alertas internas de Open Notch: Pomodoro, batería baja, conexión Bluetooth, temporizadores), sin crashear ni requerir hacks no soportados.

---

### 4.5 Audio, Volumen, Mezclador por Aplicación y Visualizador
- **`[HECHO]`** Las **Windows Core Audio APIs (WASAPI)** exponen:
  - `IMMDeviceEnumerator` + `IMMNotificationClient`: enumeración de dispositivos de salida y notificaciones push cuando cambia el dispositivo predeterminado (`OnDefaultDeviceChanged`) o se conecta/desconecta un auricular.
  - `IAudioEndpointVolume` + `IAudioEndpointVolumeCallback`: lectura/escritura del volumen maestro y estado *mute* con eventos push instantáneos (cero polling; ideal para disparar el HUD de volumen del notch al pulsar teclas multimedia!).
  - `IAudioSessionManager2` + `IAudioSessionEnumerator` + `ISimpleAudioVolume`: mezclador por aplicación (volumen individual, mute, icono y PID de cada proceso emitiendo audio).
  - `IAudioMeterInformation::GetPeakValue` / `GetChannelsPeakValues`: lectura ultra-ligera del nivel de pico de audio del dispositivo de salida sin necesidad de abrir un *loopback capture stream* costoso (opcionalmente ampliable con captura WASAPI Loopback + FFT solo si el usuario activa un visualizador multibanda en modo expandido).
- **`[HECHO]` CsWin32 vs NAudio (v3+):** NAudio v3 (2025/2026, basado en .NET 9/10 con `[LibraryImport]` y `[GeneratedComInterface]`) es excelente para streaming de audio, pero para control fino de callbacks `IAudioSessionManager2`, `IAudioSessionEvents`, `IMMNotificationClient` y `IAudioMeterInformation` sin dependencias de terceros ni capas intermedias, **`CsWin32`** otorga control directo 1:1 con los headers C++ oficiales y cero overhead adicional (Fuente [20]).
- **`[PROPUESTA]`** Utilizar **`CsWin32`** directamente dentro de `OpenNotch.Windows` para implementar el servicio Core Audio (envolviendo los punteros COM en un hilo dedicado MTA y gestionando `Marshal.ReleaseComObject` / `ComWrappers` deterministamente). Evaluar NAudio v3 únicamente si en un hito futuro se añade procesamiento DSP/FFT avanzado.

---

### 4.6 Brillo de Pantalla (Interno eDP y Externo DDC/CI)
- **`[HECHO]`** Windows 11 requiere dos mecanismos distintos (Fuente [21]):
  1. **Pantallas internas (portátiles/tablets eDP):** WMI en `root\wmi`: lectura en `WmiMonitorBrightness` (`CurrentBrightness`), escritura en `WmiMonitorBrightnessMethods.WmiSetBrightness`, y suscripción a eventos `WmiMonitorBrightnessEvent` (para disparar el HUD de brillo del notch automáticamente al pulsar las teclas Fn de brillo del portátil!).
  2. **Monitores externos (HDMI / DisplayPort / USB-C):** DDC/CI sobre bus I2C mediante `dxva2.dll`: `GetNumberOfPhysicalMonitorsFromHMONITOR`, `GetPhysicalMonitorsFromHMONITOR`, `GetMonitorBrightness`, `SetMonitorBrightness`, `DestroyPhysicalMonitors` (Fuente [21]).
- **`[HECHO]` Riesgos críticos de DDC/CI y HDR en Windows 11:**
  - Las llamadas `GetMonitorBrightness`/`SetMonitorBrightness` son síncronas por hardware y tardan **40–50 ms o más** (incluso varios segundos en firmware defectuoso o *docking stations* USB-C); ejecutarlas en el hilo UI congela la aplicación (Fuente [21]).
  - Muchos monitores bloquean o ignoran DDC/CI cuando **HDR** está activo en Windows 11 (el brillo SDR en modo HDR se controla mediante composición de DWM y no por retroiluminación DDC/CI) (Fuente [21]).
- **`[PROPUESTA]`** Ejecutar toda comunicación DDC/CI y WMI en un **worker asíncrono dedicado por monitor** con cola *latest-wins* (coalescencia + *debounce* de 60–80 ms al arrastrar el slider), *timeout* de seguridad, y detección automática de monitores sin soporte DDC/CI (deshabilitando el control para ese monitor sin reintentos continuos).

---

### 4.7 Energía, Batería y Ahorro de Energía
- **`[HECHO]`** APIs nativas:
  - `GetSystemPowerStatus` (Win32) y `Windows.Devices.Power.Battery.AggregateBattery` (WinRT) para porcentaje, estado de carga/AC, tiempo restante y capacidad.
  - `PowerRegisterSuspendResumeNotification` (`powrprof.dll`) + `WM_POWERBROADCAST` (`PBT_APMRESUMESUSPEND`, `PBT_APMPOWERSTATUSCHANGE`) para detectar conexión de cargador (disparar animación breve de carga en el notch) y recuperación tras suspensión/hibernación.
  - Detección de **Energy Saver**: `Windows.System.Power.PowerManager.EnergySaverStatus` (`EnergySaverStatusChanged`) junto con la suscripción Win32 `PowerSettingRegisterNotification` sobre `GUID_POWER_SAVING_STATUS` (`{E00958C0-C213-4ACE-AC77-FECCED2EEEA5}`), ya que en algunas compilaciones de Windows 11 `PowerManager.EnergySaverStatus` puede mostrar discrepancias cuando el ahorro de energía se activa manualmente por encima del 20 % (Fuente [22]).
- **`[PROPUESTA]`** Al detectar **Energy Saver = On** o modo batería configurado por el usuario, Open Notch reduce automáticamente la tasa máxima de animación a 30–60 FPS, pausa visualizadores de espectro de audio y espacia cualquier comprobación periódica no basada en eventos.

---

### 4.8 Wi-Fi y Conectividad (Restricción Crítica de Privacidad en Windows 11 24H2+)
- **`[HECHO]` Cambio crítico en Windows 11 24H2+:** Microsoft reclasificó el acceso a SSIDs y BSSIDs de redes Wi-Fi como **datos de ubicación**. Tanto la Native Wifi API (`wlanapi.dll`: `WlanQueryInterface`, `WlanGetNetworkBssList`) como `netsh wlan` y `Windows.Devices.WiFi` devuelven **`ERROR_ACCESS_DENIED` (Error 5)** si el usuario no ha habilitado *Servicios de ubicación* y *Permitir que las aplicaciones de escritorio accedan a la ubicación* —**ni siquiera ejecutar como Administrador evita esta restricción** (Fuente [23]).
- **`[HECHO]`** `Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()` permite conocer el estado de conectividad general (Conectado a Internet / Local / Desconectado, tipo Ethernet vs Wi-Fi, uso medido y `GetSignalBars()` en muchos escenarios) sin escanear redes circundantes, aunque el nombre SSID concreto puede quedar restringido según la configuración de ubicación de 24H2+ (Fuente [23]).
- **`[PROPUESTA]`**
  - Usar `NetworkInformation` (`NetworkStatusChanged`) como fuente primaria pasiva (cero polling, respetuosa con la privacidad) para mostrar estado de red y nivel de señal.
  - Si el usuario solicita ver el nombre SSID exacto y `wlanapi.dll` devuelve `ERROR_ACCESS_DENIED`, mostrar degradación elegante ("Wi-Fi conectado" + barras de señal) con un aviso opcional no intrusivo explicando el permiso de ubicación de Windows 11 24H2+, sin solicitar permisos innecesarios al instalar.

---

### 4.9 Bluetooth y Nivel de Batería de Auriculares/Periféricos
- **`[HECHO]`** En Windows 11, el nivel de batería (0–100 %) de auriculares Bluetooth HFP (Hands-Free Profile) y dispositivos BLE compatibles expuestos por Windows se almacena en la propiedad PnP **`{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`** (byte) y puede consultarse **sin privilegios de administrador** mediante WinRT `PnpObject.FindAllAsync` / `PnpObject.CreateWatcher` (`PnpObjectType.Device` o `DeviceContainer`) o `DeviceInformation.CreateWatcher` (asociando el dispositivo por `System.Devices.Aep.ContainerId` / `DEVPKEY_Bluetooth_DeviceAddress`) (Fuente [24]).
- **`[HECHO]`** Para periféricos Bluetooth Low Energy (BLE) que no exponen dicha propiedad PnP directamente, el servicio estándar GATT **Battery Service (`0x180F`)**, característica **Battery Level (`0x2A19`)**, es accesible vía `Windows.Devices.Bluetooth.BluetoothLEDevice` + `GattDeviceService` en espacio de usuario (Fuente [24]).
- **`[HECHO]` Limitación:** Algunos auriculares Bluetooth Classic antiguos o periféricos propietarios (como ciertos modelos AirPods sin perfil HFP estándar o ratones con receptor USB 2.4 GHz propietario) no publican su batería en la propiedad PnP del sistema (Fuente [24]).
- **`[PROPUESTA]`** Implementar un watcher reactivo sobre `PnpObject` (`CreateWatcher`) escuchando altas/actualizaciones de `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` + eventos de conexión de `DeviceInformation` para disparar una tarjeta animada tipo "Auriculares conectados — 85 %" en el notch, con respaldo BLE GATT `0x180F` opcional y sin requerir privilegios elevados.

---

### 4.10 Caps Lock, Num Lock y Atajos Globales (Análisis de Seguridad y Falsos Positivos AV/EDR)
- **`[HECHO]` Riesgo severo de falsos positivos con antivirus/EDR:** Tanto los hooks de teclado de bajo nivel (**`SetWindowsHookEx(WH_KEYBOARD_LL)`**) como **Raw Input en segundo plano (`RIDEV_INPUTSINK`)** son exactamente las APIs que los *keyloggers* utilizan para interceptar pulsaciones globales. Los motores heurísticos de AV/EDR (Microsoft Defender, CrowdStrike, SentinelOne) suelen marcar binarios sin firma EV o de baja reputación que registran `WH_KEYBOARD_LL` o `RIDEV_INPUTSINK` como potencial malware/spyware, **independientemente de que el código filtre solo `VK_CAPITAL`** (Fuente [25]).
- **`[HECHO]`** **`RegisterHotKey`** (Win32) permite registrar atajos globales explícitos (p. ej. `Win+Alt+N` para expandir el notch) de forma 100 % sancionada por Windows sin inspeccionar el flujo de teclado ni disparar heurísticas de keylogger.
- **`[PROPUESTA]` Estrategia segura para Caps Lock / Num Lock y Atajos:**
  1. **Atajos globales del usuario:** Usar exclusivamente **`RegisterHotKey`** (nunca `WH_KEYBOARD_LL`).
  2. **Indicador opcional de Caps Lock / Num Lock:**
     - **Por defecto (modo Zero-Hook / Privacidad máxima):** Usar `GetKeyState(VK_CAPITAL)` / `GetKeyState(VK_NUMLOCK)` consultado mediante un temporizador ligero solo cuando hay actividad reciente o activación opt-in (cada ~150–200 ms, latencia imperceptible para un indicador visual, **0 % riesgo de keylogger** y **0 falsos positivos AV/EDR**).
     - **Modo Instantáneo (opt-in avanzado en Configuración — fuera del alcance de v1.0 por defecto):** Solo si en un hito futuro existiera evidencia empírica de necesidad y la distribución estuviera firmada digitalmente (SignPath), evaluar una suscripción opt-in estrictamente filtrada a `VK_CAPITAL`/`VK_NUMLOCK`/`VK_SCROLL`, auditable y nunca activa por defecto.
  3. **Detección de cambio de idioma/distribución de teclado sin robar foco (`[HECHO]` / `[PROPUESTA]`):** En Windows, el mensaje `WM_INPUTLANGCHANGE` **solo se entrega a la ventana que posee el foco de entrada**, por lo que un overlay con `WS_EX_NOACTIVATE` **nunca lo recibe** al pulsar `Win+Space` o `Alt+Shift` en otra aplicación. En su lugar, `OpenNotch.Windows` consultará `GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _))` de forma reactiva ante `EVENT_SYSTEM_FOREGROUND` y mediante consulta pasiva ligera compartida con el detector de teclas de bloqueo (cero hooks globales).

---

### 4.11 File Shelf e Integración con Windows Explorer
- **`[HECHO]`** La extracción de miniaturas nativas de alta resolución (imágenes, vídeos, PDFs, documentos Office, carpetas) en Windows 11 se realiza mediante `SHCreateItemFromParsingName` + **`IShellItemImageFactory::GetImage`** (generable con `CsWin32`). Flags críticos: `SIIGBF_BIGGERSIZEOK` y estrategia en dos fases (`SIIGBF_INCACHEONLY` instantáneo seguido de carga asíncrona en segundo plano si no está en caché), liberando siempre el `HBITMAP` con `DeleteObject` y llamando a `BitmapSource.Freeze()` antes de entregarlo al hilo UI (Fuente [26]).
- **`[HECHO]`** Para arrastrar archivos **hacia** el notch se utiliza `IDropTarget` (o `AllowDrop` de WPF sobre el HWND con `OleInitialize`) aceptando `CF_HDROP` y texto/URLs; para arrastrar archivos **desde** el File Shelf hacia cualquier aplicación destino (Explorer, Slack, Discord, navegador, correo) se utiliza `DoDragDrop` con un `IDataObject` estándar de tipo `FileDrop` (`CF_HDROP`) + `Preferred DropEffect` (Copy por defecto, Move opcional).
- **`[PROPUESTA]` Estrategia de almacenamiento del File Shelf:**
  - **Por defecto (Referencia por ruta):** Almacenar únicamente la ruta canónica y metadatos en memoria/caché local, evitando duplicar archivos pesados (p. ej. vídeos de 4 GB). Si el archivo desaparece, marcar el elemento como no disponible y retirarlo limpiamente.
  - **Modo "Copia Temporal / Staging" (opcional para fragmentos de portapapeles, capturas o archivos efímeros):** Guardar copias temporales en `%LocalAppData%\OpenNotch\TempShelf\` con límite configurable de cuota y **política de limpieza automática** (TTL configurable, p. ej. 24 h o al cerrar sesión).

---

### 4.12 Inicio Automático, Empaquetado y Distribución (Sin Servidor Obligatorio)

| Mecanismo de Distribución | Identidad de Paquete (`UserNotificationListener`) | `StartupTask` Nativo | Actualizaciones Sin Servidor | Firma de Código | Veredicto |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **MSIX Completo** (Store / GitHub `.msix`) | Sí (Nativa) | Sí (`desktop:StartupTask`) | AppInstaller / GitHub Releases / Store | **Obligatoria** (Windows rechaza MSIX sin firma) | **Recomendado como canal principal firmado** (Microsoft Store + GitHub Releases) |
| **Inno Setup + Sparse Package** (`winapp` CLI) | Sí (vía `.identity.msix` externo) | Sí | GitHub Releases opt-in (comprobación JSON/Atom) | **Obligatoria** para el `.identity.msix`; recomendada para `.exe` (SmartScreen) | **Excelente para instalador clásico y WinGet** |
| **Inno Setup Unpackaged puro** (`.exe` + `winget`) | No (degradación elegante en notificaciones SO) | No (usa `HKCU\...\Run` o acceso directo en Startup) | GitHub Releases opt-in | Recomendada (evita SmartScreen) | **Canal universal sin fricción para builds comunitarias / dev** |
| **Portable (`.zip`)** | No | No (opcional `Run` manual) | Manual | Opcional | **Canal secundario para usuarios avanzados** |

- **`[HECHO]` Firma de código en proyectos Open Source (2025/2026):** Los paquetes MSIX y Sparse Packages **no pueden instalarse en producción sin firma digital confiable**. En 2025/2026, servicios de firma en la nube como **Azure Trusted Signing** (ahora *Azure Artifact Signing*) o programas gratuitos para open source como **SignPath Foundation** permiten firmar artefactos en pipelines de GitHub Actions sin tokens USB físicos (Fuente [29]).
- **`[PROPUESTA]` Estrategia dual de empaquetado para Open Notch:**
  1. **Canal principal (Producción / WinGet / Store):** **Inno Setup + Sparse Package** (o **MSIX completo** para Microsoft Store), ambos firmados en CI/CD, desbloqueando `UserNotificationListener` y `StartupTask` nativo (visible en *Configuración > Aplicaciones > Inicio*).
  2. **Canal Portable / Dev (`.zip` / unpackaged):** 100 % funcional sin identidad de paquete, con inicio automático opcional vía `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` y degradación elegante en notificaciones del SO.
  3. **Actualizaciones:** 100 % **opt-in** consultando únicamente la API pública de GitHub Releases cuando el usuario lo activa o pulsa "Buscar actualizaciones" (a través de `INetworkPolicyGateway`), sin telemetría ni servidor propietario.

---

### 4.13 Persistencia Local (SQLite), Smart OCR Offline y Monitor de Rendimiento (`asInvoker`)

#### A. Base de Datos Local SQLite (`data.db`)
- **`[HECHO]`** **`Microsoft.Data.Sqlite`** (licencia **MIT**) empaquetado con **`SQLitePCLRaw.bundle_e_sqlite3`** (licencia **Apache-2.0**, compilación nativa embebida de SQLite) es el proveedor estándar de Microsoft para `.NET 10` con soporte nativo para `net10.0`, transacciones ACID y modo **WAL (`PRAGMA journal_mode=WAL`)** para lecturas concurrentes sin bloqueos y baja huella (~2–4 MB RAM).
- **`[PROPUESTA]`** Asignar la gestión de `data.db` (`%LocalAppData%\OpenNotch\data.db`) exclusivamente a **`OpenNotch.Infrastructure`** con modo WAL, migraciones versionadas en código y cero secretos almacenados en SQLite (secretos exclusivamente en DPAPI/Credential Manager).

#### B. Smart OCR 100 % Offline
- **`[HECHO]`** `Windows.Media.Ocr.OcrEngine` (WinRT / `CsWinRT`, disponible en Windows 11 sin privilegios elevados ni red) realiza reconocimiento óptico de texto completamente en local sobre los idiomas instalados en Windows (`OcrEngine.TryCreateFromUserProfileLanguages()`), consumiendo `SoftwareBitmap` generado desde una captura de región DPI-aware (`CopyFromScreen` / GDI `BitBlt` sobre el rectángulo seleccionado por el usuario o `Windows.Graphics.Capture`).
- **`[PROPUESTA]`** Exponer el servicio detrás del puerto **`IOcrService`** implementado en `OpenNotch.Windows`, ejecutando la inferencia en hilo secundario y devolviendo texto limpio al portapapeles o UI sin ninguna llamada de red.

#### C. Monitor de Rendimiento e Información del Sistema bajo `asInvoker`
- **`[HECHO]`** Bajo usuario estándar (`asInvoker`, sin UAC ni drivers de kernel), Windows 11 permite leer con precisión y bajo coste:
  - **CPU:** `GetSystemTimes` (Win32 `CsWin32`) o contadores PDH (`\Processor Information(_Total)\% Processor Utility`).
  - **RAM:** `GlobalMemoryStatusEx` (Win32 `CsWin32`).
  - **GPU (uso y VRAM):** Contadores PDH de motor GPU (`\GPU Engine(*)\Utilization Percentage`) y DXGI (`IDXGIAdapter3::QueryVideoMemoryInfo`).
  - **Red (tasa RX/TX):** `GetIfTable2` (`iphlpapi.dll` vía `CsWin32`).
- **`[HECHO]` Exclusión deliberada de sensores de temperatura de CPU en el núcleo v1 (`asInvoker`):** En Windows 11, leer temperaturas de núcleo CPU/VRM (MSRs / SMBus / Super I/O) requiere **drivers de kernel privilegiados** (como `WinRing0` / `LibreHardwareMonitor` kernel driver), los cuales exigen elevación UAC, son frecuentemente bloqueados por **HVCI (Integridad de memoria)** y marcados como vulnerables por Microsoft Defender.
- **`[PROPUESTA]`** El módulo nativo **`ISystemMetricsProvider`** en `OpenNotch.Windows` cubrirá exclusivamente **CPU, RAM, GPU (uso/VRAM), Red e información de hardware/SO** en espacio de usuario `asInvoker` (muestreando cada 1 s solo cuando la pestaña Sistema o el modo monitor esté activo, 0 % CPU en reposo). Las temperaturas de CPU quedan **explícitamente excluidas del núcleo `asInvoker`** (solo viables como plugin externo opcional que lea un proveedor local autorizado por el usuario).

---

## 5. Riesgos Críticos y Spikes Obligatorios para el Hito 1

Antes de escribir funcionalidades de negocio en el Hito 1, deben ejecutarse **5 Spikes técnicos acotados** (con métricas de aceptación claras) para validar las `[HIPÓTESIS]` críticas:

1. **Spike S1 — Rendimiento de Overlay WPF `AllowsTransparency="True"` en Monitores Modernos (CRÍTICO):**
   - Medir FPS efectivos, *frame time p99*, consumo de CPU (proceso + `dwm.exe`) y GPU durante animaciones de expansión/contracción con resortes (`CompositionTarget.Rendering`) en: 1080p @ 60 Hz, 1440p @ 144/240 Hz y **4K @ 120 Hz con HDR activado y escalado mixto (100 % + 150 % / 200 % DPI)** hasta el área máxima real (`640×312 dip` + margen de sombra ≈ `1,15 MP` físicos en 4K @ 200 %).
   - Comparar explícitamente **`DropShadowEffect` en vivo vs sombra *9-slice* pre-renderizada congelada (`Freeze()`)**, y evaluar `DWMWCP_ROUND` + Acrylic DWM en modo `Floating Pill` (convexo).
   - *Criterio de aceptación (Go/No-Go):*
     - **Meta (`Target`):** `≤ 55 MB RAM` y `< 0.5 % CPU` en reposo (0 FPS).
     - **Umbral bloqueante (`Hard Gate PASS/FAIL`):** `≤ 65 MB RAM` y `< 1.0 % CPU` en reposo; `< 4.0 % CPU` combinado (`OpenNotch` + `dwm.exe`) durante la transición de 350 ms; ***frame time p99* dentro del presupuesto de tasa de refresco** (`≤ 16.6 ms` @ 60 Hz, `≤ 8.3 ms` @ 120 Hz, `≤ 6.9 ms` @ 144 Hz, `≤ 4.1 ms` @ 240 Hz); sin parpadeos ni inversión de canales de color. Si falla el Hard Gate, activar **Plan B (Avalonia / DirectComposition host tras `INotchSurface`)**.
2. **Spike S2 — Interacción `WS_EX_NOACTIVATE` + Click-Through Cóncavo + OLE Drag & Drop:**
   - Validar que arrastrar archivos desde Explorer al borde superior expande el notch y acepta el *drop* sin robar el foco ni mostrar cursor prohibido, y que hacer clic en controles internos (Play/Pause, slider de volumen) no minimiza videojuegos borderless ni saca de foco al editor activo.
3. **Spike S3 — Detección de Pantalla Completa por Monitor:**
   - Probar en configuraciones de 2+ monitores con videojuegos DirectX 12 / Vulkan (borderless y exclusivo), vídeo a pantalla completa en Chrome/Edge/VLC y fondos animados (`Wallpaper Engine` / `WorkerW`).
4. **Spike S4 — Sparse Package + `UserNotificationListener` + Degradación Elegante:**
   - Verificar registro con `winapp` CLI / `Add-AppxPackage -ExternalLocation` en Windows 11 24H2/25H2 y comprobar que el modo unpackaged degrada limpiamente sin excepciones.
5. **Spike S5 — SMTC Interpolation + DDC/CI en Monitores Externos + Bluetooth PnP Battery:**
   - Verificar interpolación de barra de progreso con Spotify Desktop, Chrome (YouTube Music) y Apple Music; validar que desconectar un monitor DDC/CI o activar HDR nunca bloquea el hilo UI; comprobar lectura de `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` sin elevación.

---

## 6. Fuentes Consultadas

1. **[Microsoft / Code Maze — .NET 10 LTS Release & Lifecycle]** (Noviembre 2025 – Noviembre 2028): Política oficial de soporte de .NET 10 LTS y novedades de lanzamiento.
2. **[Microsoft .NET Official Support Policy]** (`dotnet.microsoft.com/platform/support/policy/dotnet-core`): Fechas oficiales de lanzamiento (11 nov 2025) y fin de soporte LTS (14 nov 2028).
3. **[C# 14 Language Features / .NET 10 Overview]**: Palabra clave `field`, `Span<T>` implicit conversions, extension blocks y `?.=`.
4. **[Microsoft Learn — What's new in WPF for .NET 9 & .NET 10]**: Integración nativa de **WPF Fluent Theme**, soporte de `ThemeMode`, ampliación de controles estilizados en .NET 10 y correcciones de accesibilidad/HighContrast.
5. **[GitHub `dotnet/wpf` & Thomas Claudius Huber]**: Evolución del tema Fluent nativo en WPF .NET 9/10.
6. **[Microsoft Learn — Windows App SDK Release Notes (1.6, 1.7, 1.8, 2.0 / 2.x)]**: Historial de versiones estables (1.6 Native AOT, 1.7 mar 2025, 1.8 sep 2025 / mantenimiento 1.8.12 en 2026, 2.0 abr 2026 y actualizaciones 2.x en 2026).
7. **[GitHub `microsoft/microsoft-ui-xaml` Issue #1247]**: *"Proposal: Borderless transparent window background support in apps using WinUI"* — Issue maestro sobre ausencia de soporte nativo de transparencia por píxel en WinUI 3.
8. **[GitHub `microsoft/microsoft-ui-xaml` Issue #7276]**: *"Make WinUI3 support creation of transparent windows"*.
9. **[GitHub `microsoft/microsoft-ui-xaml` Issue #11134]**: *"Opt-in output transparency for DesktopWindowXamlSource / ContentIsland"*.
10. **[GitHub `dotMorten/WinUIEx` — `TransparentTintBackdrop` Documentation & Issues]**: Workaround comunitario para transparencia en WinUI 3 y sus limitaciones con fondos por defecto y `AllowDrop`.
11. **[Microsoft Learn & GitHub `castorix/WinUI3_SwapChainPanel_Layered` / `InputNonClientPointerSource`]**: Patrones de interop con `DwmExtendFrameIntoClientArea`, `WS_EX_LAYERED`, `SwapChainPanel` y `NonClientRegionKind.Passthrough`.
12. **[Análisis comparativo de RAM y rendimiento en utilidades Overlay — PowerToys / FluentFlyout / ModernFlyouts]**: Huella base de memoria WPF (~30–60 MB) vs WinUI 3 (~80–150+ MB) y problemas de retención `{x:Bind}` en flyouts WinUI 3.
13. **[Microsoft Learn — WPF Graphics Rendering Tiers & `AllowsTransparency` / `UpdateLayeredWindow` vs `WindowChrome`]**: Comportamiento de `milcore.dll`, coste `GPU -> CPU -> GPU` de ventanas estratificadas (`WS_EX_LAYERED`) y uso de `WindowChrome` para ventanas aceleradas.
14. **[Microsoft Q&A / GitHub — WinUI 3 `WS_EX_NOACTIVATE`, `WM_NCHITTEST` (`HTTRANSPARENT`) y `AllowDrop`]**: Conflictos documentados entre estilos Win32 clásicos y el puente de entrada `Microsoft.UI.Content` de WinUI 3.
15. **[Microsoft Learn — OLE Drag and Drop (`RegisterDragDrop`, `IDropTarget`, `OleInitialize`) & WPF `WM_MOUSEACTIVATE`]** (`MA_NOACTIVATE` y aislamiento UIPI en Windows 11).
16. **[Avalonia UI Documentation & GitHub Issues — Transparent Click-Through Windows on Windows 11]**: Composición Skia/`WinUIComposition`, memoria base (~40–60 MB) y necesidad de interop Win32 para *click-through*.
17. **[Microsoft Learn & Khronos / GPUOpen — Fullscreen Detection on Windows 11]**: `SHQueryUserNotificationState`, `MonitorFromWindow`, `GetMonitorInfo`, `WorkerW`/`Progman`, juegos borderless DX12 y `VK_EXT_full_screen_exclusive`.
18. **[Microsoft Learn — `GlobalSystemMediaTransportControlsSessionManager` & Chromium/Spotify `TimelineProperties` Quirks]**: Eventos SMTC e interpolación defensiva de posición temporal.
19. **[Microsoft Learn — `UserNotificationListener` & Grant Package Identity with External Location (Sparse Package)]**: Requisito estricto de Package Identity, `uap10:AllowExternalContent`, `Add-AppxPackage -ExternalLocation` y herramienta `winapp` CLI.
20. **[Microsoft Learn & Mark Heath — `Microsoft.Windows.CsWin32` vs `NAudio` v3 (.NET 9/10)]**: Core Audio (`IMMDeviceEnumerator`, `IAudioEndpointVolume`, `IAudioSessionManager2`, `IAudioMeterInformation`) y compatibilidad de generadores de fuente COM.
21. **[Microsoft Learn — `WmiMonitorBrightness` & Monitor Configuration API (`dxva2.dll` DDC/CI) + Windows 11 HDR]**: Latencia I2C (40–50+ ms) y bloqueo DDC/CI bajo HDR.
22. **[Microsoft Learn — `Windows.System.Power.PowerManager.EnergySaverStatus` & `winnt.h` `GUID_POWER_SAVING_STATUS` (`{E00958C0-C213-4ACE-AC77-FECCED2EEEA5}`)]**.
23. **[Microsoft Learn — Windows 11 24H2 Changes to Wi-Fi Location Privacy (`wlanapi.dll` / `ERROR_ACCESS_DENIED`)]**: Requisito de permiso de ubicación para acceder a SSID/BSSID en Windows 11 24H2+.
24. **[Microsoft Learn & GitHub — Bluetooth Device Battery PnP Property (`{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`) via `PnpObject` / `DeviceInformation`]** sin privilegios de administrador + GATT Battery Service `0x180F`.
25. **[Microsoft Security Intelligence / StackExchange — `WH_KEYBOARD_LL` & `RIDEV_INPUTSINK` AV/EDR False Positives]**: Detecciones heurísticas de keylogger y mitigaciones mediante `RegisterHotKey` y firma de código.
26. **[Microsoft Learn — `IShellItemImageFactory::GetImage` & `SIIGBF` Flags con `CsWin32`]**: Extracción segura de miniaturas del Shell con liberación de `HBITMAP`.
27. **[Microsoft Learn — Desktop Acrylic / `DWMWA_SYSTEMBACKDROP_TYPE` Limitations on Non-Rectangular / Concave Shapes]**: Comportamiento rectangular de DWM y alternativas.
28. **[GitHub `dotnet/runtime` — NativeAOT vs `AssemblyLoadContext` & WPF NativeAOT Status in .NET 10]**: Incompatibilidad estructural de NativeAOT con carga dinámica de ensamblados gestionados y estado sin soporte oficial para WPF.
29. **[Microsoft Learn — MSIX, Sparse Packages, `StartupTask`, WinGet (`winget-pkgs`), Inno Setup y Cloud Code Signing (2025/2026)]**.
