# TEST STRATEGY — OPEN NOTCH

> **Versión:** 1.0 (Hito 0 — Consolidación PM)  
> **Fecha:** 2026-12-06  
> **Responsable:** Agente 0 — Project Manager  
> **Propósito:** Definir la pirámide de pruebas, validación arquitectónica, benchmarks de rendimiento, matriz multi-monitor/DPI y auditorías automatizadas y manuales de seguridad/privacidad desde el Hito 1 hasta v1.0.

---

## 1. Pirámide de Pruebas y Stack de Testing

1. **Pruebas Unitarias Headless (70 % — rápidas, sin STA ni WPF):**
   - **Framework propuesto:** `xUnit` (v3) + `NSubstitute` (mocks) + `AwesomeAssertions`/`Shouldly` (o `xunit` assertions nativas).
   - **Objetivo:** Cubrir el 100 % de los 8 proyectos Headless (`PluginSdk`, `Core`, `Infrastructure`, `Media` lógica/interpolación/LRC, `FileShelf`, `Productivity`, `Plugins` validación de manifiestos y *circuit breaker*).
   - **Focos críticos:**
     - Todas las transiciones válidas e inválidas de los 8 estados de `INotchStateMachine` (incluyendo prioridades HUD, fullscreen por monitor, pin/unpin y exit grace).
     - Integrador físico `SpringAnimator` (convergencia sin oscilación excesiva, independencia de $\Delta t$ a 60/120/144/240 Hz, parada exacta para volver a 0 FPS, degradación bajo *Reduced Motion*).
     - Interpolador defensivo SMTC (`TimelineProperties` corruptos, pausas, *scrubbing* debounce) y parser de archivos `.lrc`.
     - `INetworkPolicyGateway` (bloqueo total en `OfflineMode == true`, allowlist por capacidad, rechazo de redirecciones fuera de allowlist o degradación HTTPS→HTTP, sanitización de cabeceras y registro en *Network Transparency Log*).
     - Seguridad del File Shelf (rechazo de `..\`, symlinks/junctions `ReparsePoint`, bloqueo de rutas UNC `\\...`) y del Portapapeles (exclusión de formatos sensibles).
     - Serialización de `settings.json` (test de regresión que garantiza 0 campos de secretos en claro).

2. **Pruebas de Integridad Arquitectónica (Automatizadas en cada PR):**
   - **Herramienta:** `NetArchTest.Rules` o `ArchUnitNET`.
   - **Reglas bloqueantes en CI:**
     - `OpenNotch.Widgets` **NO** puede referenciar `OpenNotch.Notch` ni tipos Win32/HWND.
     - `OpenNotch.Notch` **NO** puede referenciar `OpenNotch.Widgets`.
     - Ninguno de los 8 proyectos Headless puede referenciar `PresentationFramework`, `PresentationCore` ni `WindowsBase`.
     - Ningún proyecto fuera de `OpenNotch.Windows` puede declarar `DllImport` / `LibraryImport` (salvo `CsWin32` dentro de `OpenNotch.Windows`).
     - Ningún proyecto fuera de `OpenNotch.Infrastructure` puede instanciar `HttpClient` o `SocketsHttpHandler` directamente (complementado con analizador Roslyn si procede).

3. **Pruebas de Integración de Plataforma Windows 11 (Hito 1+):**
   - Tests en runners `windows-latest` y entorno físico Windows 11 para:
     - `ISettingsStore` (escritura atómica, recuperación ante JSON corrupto, migraciones de versión).
     - `PluginLoadContext` (carga, aislamiento de versiones de dependencias, ejecución con *circuit breaker* ante plugin que lanza excepciones/timeout, y verificación mediante `WeakReference` + `GC.Collect` de que el ALC se descarga sin fugas).
     - Comprobación de identidad de paquete (`GetCurrentPackageFullName`) verificando degradación elegante en modo unpackaged.

4. **Pruebas UI, Accesibilidad y Regresión Visual:**
   - **Contraste WCAG:** Validación automatizada de los tokens de color en modo OLED, Translúcido Oscuro/Claro (sobre peor fondo `#FFFFFF` y `#000000`) y Alto Contraste exigiendo ≥ 4.5:1 (texto) y ≥ 3.0:1 (controles).
   - **Accesibilidad UIA:** Verificación con *Accessibility Insights for Windows* y *NVDA* / *Narrator*: navegación por teclado (`Tab`, `Ctrl+Tab`, `Escape`), doble anillo de foco, `AutomationProperties.Name` y `AutomationLiveSetting.Polite` sin saturar al lector de pantalla.

---

## 2. Benchmarks de Rendimiento y Pruebas de Estrés de Recursos

| Prueba | Metodología / Herramienta | Umbral de Aceptación (PASS) |
| :--- | :--- | :--- |
| **B-01: RAM en reposo y activa** | `dotnet-counters` + Process Explorer (*Private Working Set*) tras 10 min en reposo y tras abrir/cerrar Settings | **Target ≤ 55 MB** · **Hard Gate PASS/FAIL ≤ 65 MB** en reposo (Settings cerrado); **≤ 95 MB** activo; retorno al baseline tras cerrar Settings |
| **B-02: CPU y 0 FPS en reposo** | PerfView / Windows Performance Recorder (WPR) durante 5 min en `IdleDocked` | **Target < 0.5 % CPU** · **Hard Gate PASS/FAIL < 1.0 % CPU** sostenido y **0 llamadas/s** a `CompositionTarget.Rendering` |
| **B-03: Fluidez 60/120/144/240 Hz** | PresentMon + telemetría local de frametimes durante 50 ciclos expandir/colapsar (incluyendo 4K @ 200 % DPI + sombra) | **< 4.0 % CPU** combinado (`OpenNotch` + `dwm.exe`); ***frame time p99* bloqueante:** `≤ 16.6 ms` @ 60 Hz, `≤ 8.3 ms` @ 120 Hz, `≤ 6.9 ms` @ 144 Hz, `≤ 4.1 ms` @ 240 Hz |
| **B-04: Arranque en frío** | Medición desde `Main()` hasta primer frame visible en SSD NVMe (5 muestras) | Mediana **< 800 ms** con R2R |
| **B-05: Cero fugas de handles (Estrés)** | Script automatizado de 1000 ciclos expandir/colapsar + 500 cambios de carátula + 200 miniaturas File Shelf midiendo GDI, USER y Handles en Process Explorer | Delta neto de handles GDI/USER/COM **≈ 0** tras estabilización y `GC.Collect` |
| **B-06: Resiliencia del Shell** | Reinicio forzado de `explorer.exe`, cambio de DPI en vivo, bloqueo/desbloqueo (`Win+L`) y suspensión/reanudación | Reafirmación automática de `HWND_TOPMOST`, reescalado nítido y reconexión de watchers sin reiniciar Open Notch |

---

## 3. Matriz de Compatibilidad Multi-Resolución, DPI y Multi-Monitor

Toda release candidata debe pasar validación manual asistida en la siguiente matriz mínima:

| Escenario | Configuración de Prueba | Aspectos Validados |
| :--- | :--- | :--- |
| **M-01** | `1366×768 @ 100 %` (HD compacto) | Clamping proporcional, modo Minimal Pill, no oclusión de pestañas Chrome/Edge |
| **M-02** | `1920×1080 @ 100 % y 125 %` (FHD estándar) | Layout canónico 2 columnas, alineación a píxel físico en 125 % |
| **M-03** | `2560×1440 @ 144/240 Hz` + `4K @ 150–200 % HDR` | Fluidez `SpringAnimator`, hairline `0.5 dip`, DDC/CI bajo HDR sin bloqueo UI |
| **M-04** | Multi-monitor DPI mixto (`100 %` + `150 %`) | `PrimaryOnly`, `PinnedMonitor` (EDID), `FollowCursor` (histéresis 400 ms), `PerMonitorIndependent` y desconexión en caliente |
| **M-05** | Juegos DX12/Vulkan borderless y exclusivos + vídeo fullscreen + `Wallpaper Engine` | Ocultación estricta **solo** en el `HMONITOR` fullscreen, 0 minimizaciones accidentales, 0 robo de foco |
| **M-06** | Pantalla Vertical (`1080×1920`) y Ultrawide (`21:9` / `32:9`) | Reflow automático a 1 columna bajo `440 dip`; ancho máximo acotado en Ultrawide |
| **M-07** | Accesibilidad y Energía | `AnimationsEnabled == false` (*Reduced Motion*), *Transparency Effects OFF*, *High Contrast* y *Windows Battery Saver ON* |

---

## 4. Auditoría de Seguridad, Privacidad y Cadena de Suministro

1. **Pruebas Auditables de Privacidad `V-01` a `V-08`** (definidas en [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) §8):
   - `V-01`: 0 paquetes salientes TCP/UDP/DNS en instalación limpia (Wireshark / TCPView).
   - `V-02`: 0 escrituras fuera de `%LocalAppData%\OpenNotch\` (ProcMon).
   - `V-03`: 0 capturas de contraseñas marcadas en portapapeles (KeePassXC / Bitwarden / formatos Windows).
   - `V-04`: 0 secretos en claro en `settings.json`, `data.db` o `Logs\`.
   - `V-05`: `Medium IL`, `asInvoker`, 0 llamadas a `WH_KEYBOARD_LL` en núcleo por defecto.
   - `V-06`: Invisibilidad confirmada en OBS / Teams / Recortes con `WDA_EXCLUDEFROMCAPTURE`.
   - `V-07`: Coincidencia 100 % entre tráfico Wireshark y *Network Transparency Log* en funciones opt-in.
   - `V-08`: Rechazo de symlinks/junctions y 0 tráfico SMB/445 ante rutas UNC en File Shelf.
2. **Puertas Automatizadas de CI/CD en cada PR y Release:**
   - `dotnet restore --locked-mode` (`packages.lock.json`).
   - `dotnet list package --vulnerable --include-transitive` (fallo automático ante CVE moderado/alto/crítico).
   - `dotnet-project-licenses` (bloqueo de licencias no permitidas o `Ms-PL`, generación de `THIRD-PARTY-NOTICES.md`).
   - DCO 1.1 check (`Signed-off-by`) y escaneo estático de prohibición de `WH_KEYBOARD_LL`, `DangerousAcceptAnyServerCertificateValidator` y `HttpClient` no gestionado.
   - Generación de SBOM CycloneDX + `SHA256SUMS.txt` en cada release.
