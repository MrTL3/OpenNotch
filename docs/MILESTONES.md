# MILESTONES & ROADMAP — OPEN NOTCH

> **Versión:** 1.0 (Hito 0 — Consolidación PM)  
> **Fecha:** 2026-12-06  
> **Responsable:** Agente 0 — Project Manager  
> **Regla de ejecución:** Ningún hito comienza automáticamente sin cierre validado del hito anterior y autorización expresa del propietario del proyecto.

---

## 1. Visión General de Hitos (Hito 0 → Hito 6)

```mermaid
flowchart LR
    H0["Hito 0\nInvestigación y\nDefinición Técnica"] --> H1["Hito 1\nSpikes S1-S5 +\nFundación y Notch Core"]
    H1 --> H2["Hito 2\nMedia, File Shelf,\nHUDs Core y Settings"]
    H2 --> H3["Hito 3\nLetras, Productividad,\nPortapapeles y Notif."]
    H3 --> H4["Hito 4\nUtilidades Pro-Parity\ny Ampliaciones Sistema"]
    H4 --> H5["Hito 5\nPlugins Fase 1, Firma,\nEmpaquetado y v1.0"]
    H5 --> H6["Hito 6\nPlugins Out-of-Process\n(Fase 2) y v2.0"]
```

| Hito | Nombre | Objetivo Principal | Criterio Clave de Salida |
| :--- | :--- | :--- | :--- |
| **Hito 0** | Investigación completa y definición técnica | Documentación completa (15 archivos), decisiones justificadas, matriz funcional, riesgos, privacidad y auditoría QA | 0 hallazgos QA CRÍTICOS, informe ejecutivo aprobado por propietario |
| **Hito 1** | Spikes S1–S5, Esqueleto Arquitectónico y Prototipo Notch Core | Validar empíricamente WPF `AllowsTransparency` (o activar Plan B), crear solución DAG de 13 proyectos, CI/CD, máquina de estados y notch interactivo base | Spikes S1–S5 aprobados, 0 fugas, Target ≤ 55 MB / Hard Gate ≤ 65 MB RAM y Target < 0.5 % / Hard Gate < 1.0 % CPU en reposo, tests arquitectónicos verdes |
| **Hito 2** | Core MVP: Multimedia SMTC, File Shelf, HUDs Esenciales y Settings | Reproductor SMTC + seek + multi-reproductor, File Shelf completo con miniaturas/drag-out, HUDs volumen/brillo/batería/Caps Lock, Settings Fluent+Mica y Multi-Monitor | Uso diario estable sin red (`V-01` = 0 paquetes), pruebas de interacción y multi-monitor aprobadas |
| **Hito 3** | Productividad, Letras, Portapapeles Privado y Notificaciones | Letras opt-in LRCLIB, Pomodoro personalizable, hidratación, tareas/Hoy, notas, temporizadores múltiples, portapapeles ilimitado privado, Wi-Fi/Bluetooth battery, `UserNotificationListener` + Accesos Rápidos | Pruebas `V-01` a `V-08` 100 % PASS, paridad funcional base con utilidades comerciales de notch verificada |
| **Hito 4** | Paridad utilidades comerciales de notch + Ampliaciones Power-User | Smart OCR offline, Quick Math/divisas, Clima opt-in Open-Meteo, Prayer Times opcional, IA/Traductor local Ollama/BYOK, Monitor de rendimiento CPU/RAM/GPU/Red, Mezclador por app y CLI/Named Pipes | 100 % paridad con utilidades comerciales de notch + ampliaciones Core sin degradar presupuesto RAM/CPU |
| **Hito 5** | Sistema de Plugins (Fase 1), Empaquetado Firmado y Release v1.0 | `OpenNotch.PluginSdk` v1.0, cargador `AssemblyLoadContext` + *circuit breaker*, firma SignPath Foundation, MSIX/Inno+Sparse/WinGet/Portable, auditoría completa | Release público v1.0 reproducible con SBOM, `SHA256SUMS.txt` y 0 vulnerabilidades NuGet |
| **Hito 6** | Plugins Aislados Out-of-Process (Fase 2) y Evolución v2.0 | `OpenNotch.PluginHost.exe` sobre IPC + Windows Job Objects / Low IL, mejoras avanzadas (ej. blur GPU en cóncavo si aplica, espejo cámara opcional) | Sandbox real OS-level verificado para plugins de terceros |

---

## 2. Plan Detallado de Ejecución del HITO 1 (Listo para Autorización)

> **IMPORTANTE:** El Hito 1 **NO se iniciará** hasta que el propietario apruebe el Hito 0 y confirme la licencia definitiva (`ADR-011`).

### Fase 1.1 — Repositorio, Gobernanza y CI/CD Base (Sin lógica de negocio todavía)
1. Inicializar repositorio Git con `LICENSE` (según confirmación de `ADR-011`), `LICENSE-SDK` (`Apache-2.0`), `CONTRIBUTING.md` (reglas *Clean-Room* + DCO 1.1), `SECURITY.md`, `.editorconfig` y `Directory.Build.props` (`net10.0-windows10.0.22621.0`, `Deterministic=true`, `RestorePackagesWithLockFile=true`, `NuGetAuditMode=all`, `DOTNET_CLI_TELEMETRY_OPTOUT=1`).
2. Configurar pipeline de GitHub Actions (`windows-latest`): compilación, `dotnet restore --locked-mode`, `dotnet test`, chequeo DCO, auditoría de licencias (`dotnet-project-licenses`) y vulnerabilidades (`dotnet list package --vulnerable`).

### Fase 1.2 — Los 5 Spikes Técnicos Obligatorios (Gate de Riesgo `RISK-001`..`RISK-009`)
Antes de escribir el código de producción de los widgets, se ejecutan y miden 5 prototipos acotados:
1. **Spike S1 (CRÍTICO — Go/No-Go de `ADR-003`):**
   - Ventana WPF `AllowsTransparency="True"` con geometría cóncava superelipse $G^2$ + `SpringAnimator` en `CompositionTarget.Rendering`, midiendo FPS, *frame time p99*, CPU (`OpenNotch` + `dwm.exe`) y RAM en 1080p@60Hz, 1440p@144/240Hz y 4K@120Hz HDR + DPI mixto (100 % / 150 % / 200 %, hasta área máxima expandida + sombra ≈ `1.15 MP` físicos).
   - Comparar explícitamente `DropShadowEffect` en vivo vs sombra *9-slice* pre-renderizada congelada (`Freeze()`) y evaluar `DWMWCP_ROUND` + Acrylic DWM en modo `Floating Pill`.
   - **Regla Go/No-Go:** **Meta (`Target`):** `≤ 55 MB RAM` y `< 0.5 % CPU` en reposo; **Umbral bloqueante (`Hard Gate PASS/FAIL`):** `≤ 65 MB RAM` y `< 1.0 % CPU` en reposo, `< 4.0 % CPU` combinado en transición y ***frame time p99* dentro del presupuesto de refresco** (`≤ 16.6 ms` @ 60 Hz, `≤ 8.3 ms` @ 120 Hz, `≤ 6.9 ms` @ 144 Hz, `≤ 4.1 ms` @ 240 Hz). Si cumple el Hard Gate → **ratificar WPF Dual Mode**. Si falla → **activar Plan B (Avalonia / DirectComposition tras `INotchSurface`)** antes de continuar.
2. **Spike S2 — `WS_EX_NOACTIVATE` + Click-Through Cóncavo + OLE Drag & Drop:**
   - Validar hit-testing exacto alfa=0, `WM_MOUSEACTIVATE -> MA_NOACTIVATE` y arrastre `CF_HDROP` desde Explorer sin cursor prohibido ni robo de foco en editor/juego borderless.
3. **Spike S3 — Detección de Pantalla Completa por `HMONITOR`:**
   - Validar `SetWinEventHook` + `MonitorFromWindow` + `rcMonitor` + exclusión `Progman`/`WorkerW`/`DWMWA_CLOAKED` con juegos DX12/Vulkan borderless, vídeo fullscreen y 2+ monitores.
4. **Spike S4 — Sparse Package (`winapp` CLI) + `UserNotificationListener` + Degradación Unpackaged:**
   - Validar detección de Package Identity en tiempo de ejecución y degradación limpia sin excepciones en modo portable.
5. **Spike S5 — SMTC Interpolation + DDC/CI + Bluetooth PnP Battery:**
   - Validar interpolación local de progreso (Spotify + Chrome), worker asíncrono DDC/CI bajo HDR y lectura de `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` sin elevación UAC.

### Fase 1.3 — Esqueleto Arquitectónico de 13 Proyectos y Núcleo del Notch
1. Crear la solución `OpenNotch.sln` con los **13 proyectos** del DAG (`ADR-005`) y tests de arquitectura (`NetArchTest`/`ArchUnitNET`) que impidan cualquier dependencia prohibida (`Notch ↔ Widgets`, WPF en proyectos Headless, `HttpClient` fuera de `Infrastructure`).
2. Implementar `OpenNotch.PluginSdk` (contratos iniciales), `OpenNotch.Core` (máquina de estados de 8 estados `INotchStateMachine` con tests unitarios al 100 %), `OpenNotch.Infrastructure` (`IEventBus`, `ISettingsStore` atómico JSON, `INetworkPolicyGateway` en modo offline estricto).
3. Implementar `OpenNotch.UI` (tokens visuales Fluent/OLED, `SpringAnimator` con soporte *Reduced Motion* y *Energy Saver*) y `OpenNotch.Notch` (`INotchSurface` con modos Docked/Floating/Minimal, defensas *Tab-Safe*, hover dwell + filtro de velocidad y recuperación ante `TaskbarCreated` / `WM_DPICHANGED` / suspensión).
4. Implementar `OpenNotch.App` (Composition Root, instancia única Mutex, Tray Icon básico y diagnóstico local sanitizado).

### Criterios de Salida del Hito 1
- Informe de resultados de los 5 Spikes S1–S5 documentado y `ADR-003` ratificado (o Plan B activado).
- Los 13 proyectos compilan en verde con pruebas arquitectónicas + unitarias de máquina de estados y `INetworkPolicyGateway`.
- Prototipo ejecutable en Windows 11 con notch fluido (Docked/Floating/Minimal), ocultación por monitor en pantalla completa, cero robo de foco, **0 peticiones de red (`V-01`)**, **Target ≤ 55 MB / Hard Gate ≤ 65 MB RAM** y **Target < 0.5 % / Hard Gate < 1.0 % CPU en reposo**.

---

## 3. Recursos Necesarios para el Proyecto

### Entorno de Desarrollo y Software (Coste $0)
- **Sistema operativo:** Windows 11 24H2/25H2 (x64; recomendable acceso adicional a equipo/VM ARM64 antes de v1.0).
- **SDK y herramientas:** .NET 10 LTS SDK, Visual Studio 2022/2026 Community o VS Code + C# Dev Kit, Windows 11 SDK (`10.0.22621.0` / `10.0.26100.0`), Git, Inno Setup, `winapp` CLI / MSIX Packaging Tool.
- **Herramientas de diagnóstico y auditoría (gratuitas):** Wireshark, Sysinternals Suite (`Process Monitor`, `Process Explorer`, `TCPView`, `RAMMap`), PresentMon / PerfView / `dotnet-counters` / `dotnet-trace`, NVDA / Accessibility Insights for Windows.

### Hardware Recomendado para Pruebas de Campo (Hito 1+)
- Equipo portátil Windows 11 con pantalla interna eDP + batería (para pruebas de WMI brightness, Battery/Energy Saver y DPI 125–150 %).
- Monitor externo conectado por HDMI/DisplayPort/USB-C con soporte DDC/CI, idealmente ≥ 120–144 Hz y HDR (para Spike S1, S3, S5 y pruebas multi-monitor con DPI mixto).
- Auriculares Bluetooth HFP/BLE (para pruebas de batería PnP/GATT en Spike S5 y Hito 3).

### Infraestructura Comunitaria y Firma (Coste $0)
- Repositorio público en **GitHub** (Issues, Discussions, Releases, GitHub Actions con runners `windows-latest` gratuitos para repos públicos).
- Solicitud gratuita a **SignPath Foundation** para firma de código Authenticode/MSIX en v1.0 (coste $0 para proyectos OSI).
- Manifiestos gratuitos en **WinGet (`microsoft/winget-pkgs`)**.
- *(Opcional futuro)* Cuenta de desarrollador Microsoft Store si el propietario decide publicar también allí (~$19 USD pago único individual, no obligatorio).
