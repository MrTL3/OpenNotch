# REQUIREMENTS — OPEN NOTCH

> **Versión:** 1.0 (Hito 0 — Consolidación PM)  
> **Fecha:** 2026-12-06  
> **Responsable:** Agente 0 — Project Manager  
> **Trazabilidad:** Consolidado desde [PROJECT_RULES.md](PROJECT_RULES.md), [NOTCH_FUNCTIONAL_RESEARCH.md](NOTCH_FUNCTIONAL_RESEARCH.md), [UI_UX_SPECIFICATION.md](UI_UX_SPECIFICATION.md), [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md), [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) y [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md).

---

## 1. Requisitos de Plataforma y Gobernanza (Inamovibles)

| ID | Requisito | Prioridad | Verificación |
| :--- | :--- | :---: | :--- |
| `REQ-PLAT-001` | La aplicación se diseñará y compilará **exclusivamente para Windows 11** (`net10.0-windows10.0.22621.0` o superior, x64 y preparación ARM64). | Obligatorio (`IMM-01`) | Configuración de solución y TFM |
| `REQ-PLAT-002` | El 100 % de las funcionalidades de Open Notch serán **gratuitas** sin suscripciones, licencias prémium ni muros de pago. | Obligatorio (`IMM-04`) | Revisión de código y UI |
| `REQ-PLAT-003` | El proyecto será íntegramente **código abierto** bajo licencia OSI aprobada (ver `OPEN_SOURCE_LICENSE.md` / `ADR-011`) y bajo ingeniería *clean-room* (cero código o assets propietarios de utilidades comerciales de notch/terceros). | Obligatorio (`IMM-02`, `IMM-05`) | Auditoría `dotnet-project-licenses` + revisión clean-room |
| `REQ-PLAT-004` | La aplicación funcionará sin cuentas obligatorias, sin servidores propios obligatorios y con almacenamiento/procesamiento local por defecto en `%LocalAppData%\OpenNotch\`. | Obligatorio (`IMM-07`, `IMM-08`) | Pruebas `V-01`, `V-02` |

---

## 2. Requisitos Funcionales — Paridad con utilidades comerciales de notch y Base Core

### A. Dynamic Notch (`REQ-FUNC-A*`)
- **`REQ-FUNC-A01`**: Renderizar un notch interactivo en el borde superior central del monitor con soporte para 3 modos geométricos: **Docked Notch** (con orejas cóncavas), **Floating Pill** (`6–10 dip` de margen superior) y **Minimal Pill**.
- **`REQ-FUNC-A02`**: Implementar la máquina de estados determinista de 8 estados (`HiddenFullscreen`, `IdleDocked`, `IdleActiveCompact`, `HudOverlay`, `HoverPreview`, `DragDropTarget`, `ExpandedPanel`, `PinnedExpanded`).
- **`REQ-FUNC-A03`**: Expansión automática ante eventos contextuales (reproducción multimedia activa, Pomodoro, HUD de volumen/brillo/Caps Lock/batería/Bluetooth, notificaciones opt-in, arrastre de archivo al corredor superior).
- **`REQ-FUNC-A04`**: Expansión mediante ratón (hover con dwell configurable por defecto `240 ms` + filtro de velocidad horizontal `> 600 dip/s`, o clic izquierdo) y contracción automática con periodo de gracia (`350–400 ms`), clic fuera o `Escape`.
- **`REQ-FUNC-A05`**: Soporte para fijado manual (`PinnedExpanded`), paneles secundarios planos por pestañas (**Media**, **Shelf**, **Hoy**, **Sistema**), **Status Ring** perimetral configurable y compañero vectorial original opcional (**Lumen**, desactivado por defecto).
- **`REQ-FUNC-A06`**: Ocultación automática inteligente en pantalla completa evaluada **por `HMONITOR`** (juegos DX12/Vulkan exclusivos y borderless, vídeo fullscreen y presentaciones), con excepciones configurables.

### B. Multimedia (`REQ-FUNC-B*`)
- **`REQ-FUNC-B01`**: Integración nativa con **Windows Media Session API (SMTC)** (`GlobalSystemMediaTransportControlsSessionManager`) para Spotify, Apple Music, navegadores (YouTube/YouTube Music), VLC y cualquier reproductor compatible con SMTC.
- **`REQ-FUNC-B02`**: Mostrar canción actual, artista, álbum y portada con transición suave y extracción opcional de color de acento OKLCH acotado.
- **`REQ-FUNC-B03`**: Controles de reproducción (Play/Pause, Anterior, Siguiente), control de volumen maestro/por sesión y **barra de progreso interactiva (*seek*)** con interpolación defensiva local (`Stopwatch`) para corregir desfases de Spotify/Chromium.
- **`REQ-FUNC-B04`**: Gestión de múltiples reproductores activos (enumeración de sesiones SMTC y cambio rápido desde la portada o selector).
- **`REQ-FUNC-B05`**: **Letras sincronizadas estilo karaoke** (animación línea a línea) obtenidas de forma **opt-in** vía `LRCLIB` (o instancia self-hosted) a través de `INetworkPolicyGateway`, con caché local SQLite y sin enviar jamás rutas locales de archivos.

### C. Productividad (`REQ-FUNC-C*`)
- **`REQ-FUNC-C01`**: **Pomodoro** con anillo visual, proyección al modo compacto y Status Ring, y **duraciones 100 % personalizables gratis** (enfoque, pausa corta, pausa larga, ciclos).
- **`REQ-FUNC-C02`**: **Recordatorio de hidratación** (*Water Reminder*) con objetivo diario configurable, botón `+1` rápido y registro persistido localmente.
- **`REQ-FUNC-C03`**: **Lista de tareas diaria** y **vista calendario / página Hoy** con persistencia local (SQLite `data.db` modo WAL) y soporte opcional de calendario local `.ics` (y sincronización externa CalDAV/Google Calendar exclusivamente como módulo opt-in posterior con credenciales en Credential Manager/DPAPI).
- **`REQ-FUNC-C04`**: **Utilidades rápidas (paridad con utilidades comerciales de notch — todas gratuitas en Open Notch)**:
  - **Smart OCR 100 % offline** mediante Windows Native OCR (`Windows.Media.Ocr.OcrEngine`) con selección de región de pantalla DPI-aware.
  - **Calculadora rápida (Quick Math)** 100 % offline y **conversor de unidades/divisas** (tasas diarias opt-in vía `INetworkPolicyGateway` con caché offline 24 h).
  - **Clima opt-in** vía `Open-Meteo` (respaldo documentado: `MET Norway`), sin geolocalización automática por defecto y redondeando coordenadas a 2 decimales (~1.1 km).
  - **Módulo opcional de horarios de oración** (*Prayer Times* con cálculo astronómico solar 100 % local y pausa opcional de música, desactivado por defecto).
  - **Asistente IA y Traductor opcionales (desactivados por defecto)**: soporte prioritario para inferencia **100 % local (Ollama / LM Studio en `localhost`)** y soporte **BYOK** (API key propia en DPAPI) sin envío automático en segundo plano.

*(Nota de frontera funcional: Temporizadores múltiples/alarmas y Notas rápidas locales son ampliaciones propias de Open Notch —no confirmadas en una utilidad comercial de notch— y se especifican en `REQ-EXT-005` y `REQ-EXT-008` en la Sección 3).*

### D. File Shelf (`REQ-FUNC-D*`)
- **`REQ-FUNC-D01`**: Arrastrar y soltar archivos (`CF_HDROP`), imágenes o fragmentos de texto hacia el borde superior con expansión inmediata (`0 ms` delay) sin robar el foco.
- **`REQ-FUNC-D02`**: Modo **Referencia por ruta** por defecto (sin duplicar archivos grandes) y modo opcional **Copia temporal / Staging** en `%LocalAppData%\OpenNotch\TempShelf\` con cuota y limpieza automática TTL.
- **`REQ-FUNC-D03`**: Recuperación mediante **drag-out nativo** (`DoDragDrop`), multiselección (`Ctrl`/`Shift`), conservación segura de ítems si se cancela el arrastre, y acciones con Explorador (*Abrir*, *Mostrar en Explorador*, *Copiar ruta*, *Quitar*).
- **`REQ-FUNC-D04`**: Previsualizaciones nativas de alta resolución mediante `IShellItemImageFactory::GetImage` en dos fases (`SIIGBF_INCACHEONLY` + carga asíncrona), bloqueando resolución automática en rutas UNC (`\\...`) y `ReparsePoint`.

### E. Integración con Windows 11 (`REQ-FUNC-E*`)
- **`REQ-FUNC-E01`**: **HUD de volumen** en tiempo real por eventos WASAPI (`IAudioEndpointVolumeCallback`) + mezclador por aplicación (`IAudioSessionManager2`) y selector de dispositivo de salida (`IMMDeviceEnumerator`).
- **`REQ-FUNC-E02`**: **HUD y control de brillo** híbrido: WMI (`root\wmi`) para paneles internos eDP y `dxva2.dll` DDC/CI en worker asíncrono por monitor con debounce (60–80 ms) y detección segura de HDR para monitores externos.
- **`REQ-FUNC-E03`**: **Batería y energía**: estado de carga/porcentaje en HUD y Status Ring (`AggregateBattery` / `GetSystemPowerStatus`), notificación de conexión de cargador y adaptación automática ante **Energy Saver** (`GUID_POWER_SAVING_STATUS`).
- **`REQ-FUNC-E04`**: **Wi-Fi y conectividad (`[AMPLIACIÓN OPEN NOTCH]` — `[NO VERIFICADO]` en una utilidad comercial de notch)**: estado de red y barras de señal mediante `NetworkInformation` pasivo; degradación elegante en Windows 11 24H2+ si `wlanapi.dll` retorna `ERROR_ACCESS_DENIED` por permiso de ubicación.
- **`REQ-FUNC-E05`**: **Bluetooth y auriculares (`[AMPLIACIÓN OPEN NOTCH]` — `[NO VERIFICADO]` en una utilidad comercial de notch)**: detección de conexión y lectura del nivel de batería **sin privilegios de administrador** vía propiedad PnP `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` y respaldo BLE GATT `0x180F`.
- **`REQ-FUNC-E06`**: **Caps Lock / Num Lock / Idioma de teclado**: HUD discreto sin `WH_KEYBOARD_LL` por defecto —consulta pasiva opt-in sobre `VK_CAPITAL`/`VK_NUMLOCK`, y detección de idioma/distribución de teclado sin foco mediante `GetForegroundWindow()` + `GetWindowThreadProcessId` + `GetKeyboardLayout(threadId)` (dado que `WM_INPUTLANGCHANGE` no llega a overlays `WS_EX_NOACTIVATE`)— evitando falsos positivos AV/EDR.
- **`REQ-FUNC-E07`**: **Notificaciones de Windows**: espejo en píldora breve vía `UserNotificationListener` cuando exista Identidad de Paquete (MSIX / Sparse Package firmado) + consentimiento explícito del usuario, y **degradación elegante** documentada en modo unpackaged/portable.
- **`REQ-FUNC-E08`**: **Inicio automático**: `StartupTask` nativo en distribución con identidad de paquete y `HKCU\...\Run` opcional en distribución unpackaged/portable.

### F. Personalización (`REQ-FUNC-F*`)
- **`REQ-FUNC-F01`**: Temas visuales (OLED Negro Sólido por defecto, Frosted Glass / Vidrio Translúcido Oscuro y Claro, Adaptativo Windows 11, Acento Dinámico), colores, transparencia, tamaño (`0.9× / 1.0× / 1.1×`), posición/offset y animaciones (con respeto obligatorio a *Reduced Motion*).
- **`REQ-FUNC-F02`**: Configuración modular de widgets visibles, orden de pestañas y asignación de slots compactos.
- **`REQ-FUNC-F03`**: Atajos globales configurables vía `RegisterHotKey` (`Win+Alt+N/M/F/P` por defecto sin colisión con atajos nativos de Windows 11).
- **`REQ-FUNC-F04`**: Perfiles exportables/importables en JSON legible (sin secretos) y **configuración por monitor** identificada por EDID/DevicePath con 4 estrategias multi-monitor (`PrimaryOnly`, `PinnedMonitor`, `FollowCursor`, `PerMonitorIndependent`).
- **`REQ-FUNC-F05`**: Ventana independiente de Configuración en **WPF .NET 10 Fluent Theme + Mica DWM** cargada bajo demanda y destruida al cerrar.

---

## 3. Requisitos de Funcionalidades Adicionales (Ampliaciones Open Notch — `REQ-EXT-*`)

> **Clarificación obligatoria:** Las siguientes funcionalidades se identifican explícitamente como **ampliaciones propias de Open Notch** y NO se confunden con paridad básica de utilidades comerciales de notch (donde no existen o están restringidas tras paywall):

| ID | Ampliación Open Notch | Valor Diferencial frente a una utilidad comercial de notch |
| :--- | :--- | :--- |
| `REQ-EXT-001` | **Portapapeles avanzado ilimitado y gratuito** | Sin límite de 5 ítems: búsqueda instantánea, fijado (*pin*), categorías (texto, código, enlaces, imágenes, colores `#HEX`), RAM por defecto (persistencia SQLite opt-in), exclusión automática de gestores de contraseñas y Modo Incógnito. |
| `REQ-EXT-002` | **Monitor de rendimiento e información del sistema (`asInvoker`)** | Tarjetas ligeras CPU (sparkline 30 s), RAM, GPU (uso/VRAM) y tráfico de red en espacio de usuario `asInvoker` (muestreo activo solo con panel abierto o modo monitor configurado para mantener 0 % overhead en reposo) + ficha de información de hardware/SO. *(Excluye deliberadamente temperaturas de CPU en núcleo v1 para no requerir drivers de kernel bloqueados por HVCI/Defender).* |
| `REQ-EXT-003` | **Control de aplicaciones** | Mezclador de volumen por aplicación (`IAudioSessionManager2`), mute rápido por app, cambio rápido/enfoque de ventanas activas. |
| `REQ-EXT-004` | **Panel de accesos rápidos (Quick Actions)** | Toggles de 1 clic: *No Molestar*, *Awake* (mantener pantalla encendida), *Mute global de micrófono*, *Ocultar en pantalla compartida*, *Selector de salida de audio* y *Captura rápida*. |
| `REQ-EXT-005` | **Temporizador avanzado y alarmas múltiples** | Múltiples cuentas atrás simultáneas (≥ 5), cronómetro de precisión y alarmas recurrentes locales más allá de un único Pomodoro. |
| `REQ-EXT-006` | **Integraciones externas opcionales (API local / CLI / Webhooks)** | Interfaz local opt-in (`Named Pipes` / CLI `OpenNotch.exe notify`) inspirada en buenas prácticas de QNotch para notificaciones programables desde scripts, compilaciones CI o agentes de desarrollo, 100 % local (sin abrir puertos públicos). |
| `REQ-EXT-007` | **Sistema de plugins extensible y auditable** | SDK Headless semántico `OpenNotch.PluginSdk` (`Apache-2.0`) con modelo de UI declarativa serializable (`WidgetPresentationModel`), carga aislada vía `AssemblyLoadContext` (*collectible*) + manifiesto `plugin.json` + *circuit breaker* en Fase 1, y aislamiento *out-of-process* (IPC + Job Objects / Low IL) en Fase 2. |
| `REQ-EXT-008` | **Notas rápidas locales (Markdown)** | Bloque de notas rápidas con persistencia local SQLite (`data.db`) y búsqueda instantánea offline (sin robar foco salvo clic explícito). |
| `REQ-EXT-009` | **Espejo rápido de cámara local *(Futuro Opcional — Hito 5+)*** | Módulo opcional desactivado por defecto (inspirado en NotchNook, 100 % offline); abre la cámara exclusivamente al pulsar el botón del espejo y libera el stream inmediatamente (< 200 ms) al colapsar el notch para apagar el LED físico. |

---

## 4. Requisitos No Funcionales (`REQ-NFR-*`)

| ID | Categoría | Requisito Cuantificable |
| :--- | :--- | :--- |
| `REQ-NFR-001` | **RAM en reposo** | Working Set privado en reposo (Settings cerrado): **Meta (`Target`) ≤ 55 MB** · **Umbral bloqueante (`Hard Gate PASS/FAIL`) ≤ 65 MB**; **≤ 95 MB** en uso activo con portadas/miniaturas y Settings abierto. |
| `REQ-NFR-002` | **CPU y FPS en reposo** | En reposo sin animaciones: **Meta (`Target`) < 0.5 % CPU** · **Umbral bloqueante (`Hard Gate PASS/FAIL`) < 1.0 % CPU** y **0 FPS** de renderizado; **< 4.0 % CPU** combinado (`OpenNotch` + `dwm.exe`) durante transiciones de ~350 ms. |
| `REQ-NFR-003` | **Fluidez y refresco** | Animaciones de resortes independientes del framerate en monitores de **60, 120, 144 y 240 Hz**, con degradación limpia bajo *Reduced Motion* y *Energy Saver*. |
| `REQ-NFR-004` | **Arranque en frío** | Tiempo hasta primer frame visible **< 800 ms** en SSD NVMe mediante ReadyToRun (R2R) + inicialización diferida. |
| `REQ-NFR-005` | **Cero fugas nativas** | **0 fugas** sostenidas de handles GDI, USER, COM o HWND tras 24 h de ejecución y 1000 ciclos expandir/colapsar. |
| `REQ-NFR-006` | **Resiliencia del Shell** | Recuperación automática ante reinicio de `explorer.exe` (`TaskbarCreated`), cambio de DPI (`WM_DPICHANGED`), hot-plug de monitores (`WM_DISPLAYCHANGE`), suspensión/reanudación y bloqueo de sesión. |
| `REQ-NFR-007` | **Accesibilidad** | Contraste mínimo **WCAG 2.1/2.2 AA** (AAA en modo OLED), soporte de teclado, foco visible de doble anillo, propiedades **UI Automation (UIA)** y dígitos tabulares `tnum`. |
| `REQ-NFR-008` | **Multi-resolución y Tab-Safe** | Declaración obligatoria **Per-Monitor DPI Awareness v2**, clamping proporcional desde `1366×768` hasta `4K` / `32:9` / vertical, y defensas *Tab-Safe* + respeto a Windows 11 Snap Layouts. |

---

## 5. Requisitos de Privacidad, Seguridad y Arquitectura (`REQ-PRIV-*`, `REQ-ARCH-*`)

- **`REQ-PRIV-001`**: **0 peticiones de red salientes** en instalación limpia y operación normal offline (verificable con Wireshark/TCPView — Prueba `V-01`).
- **`REQ-PRIV-002`**: Todo tráfico opt-in debe pasar obligatoriamente por **`INetworkPolicyGateway`** (allowlist por capacidad, TLS 1.3/1.2 estricto, sin cookies ni IDs persistentes) y quedar registrado en el **Network Transparency Log** local.
- **`REQ-PRIV-003`**: Respeto estricto a `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory == 0`, `CanUploadToCloudClipboard == 0`, `Clipboard Viewer Ignore` y lista negra de gestores de contraseñas (Prueba `V-03`).
- **`REQ-PRIV-004`**: Cero secretos en texto plano en `settings.json`, `data.db` o logs; uso exclusivo de Windows DPAPI (`CurrentUser`) o Windows Credential Manager (Prueba `V-04`).
- **`REQ-PRIV-005`**: Ejecución estricta en `asInvoker` (usuario estándar, sin UAC), protección `DefaultDllImportSearchPaths(System32)`, defensa contra symlinks/path traversal/UNC en File Shelf (`V-08`), y soporte `WDA_EXCLUDEFROMCAPTURE` para pantalla compartida (`V-06`).
- **`REQ-PRIV-006`**: Cadena de suministro auditada: `packages.lock.json` (`--locked-mode`), `NuGetAuditMode=all`, `DOTNET_CLI_TELEMETRY_OPTOUT=1`, SBOM CycloneDX, builds deterministas y plan de firma de código SignPath Foundation.
- **`REQ-ARCH-001`**: Desacoplamiento estricto verificado por tests de arquitectura en CI: **ningún widget (`OpenNotch.Widgets` ni plugins) puede referenciar `OpenNotch.Notch` ni APIs Win32/HWND**.
- **`REQ-ARCH-002`**: Separación **Headless vs UI**: los 8 proyectos de dominio/infraestructura/SO (`PluginSdk`, `Core`, `Infrastructure`, `Windows`, `Media`, `FileShelf`, `Productivity`, `Plugins`) compilan sin dependencia de WPF, preservando la capacidad de activar el Plan B tras `INotchSurface`.
