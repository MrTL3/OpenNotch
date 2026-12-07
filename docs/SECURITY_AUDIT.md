# AUDITORÍA INDEPENDIENTE DE SEGURIDAD Y PRIVACIDAD — OPEN NOTCH v1.0

> **Proyecto:** Open Notch (Windows 11 — Auditoría Independiente Hitos 8, 9 y 10)  
> **Auditor:** Agente 10 — QA / Independent Auditor (Independencia Total)  
> **Fecha de auditoría:** 2026-12-06  
> **Alcance:** Auditoría estática de todo `src\**\*.cs` y `app.manifest`, auditoría de dependencias NuGet directas y transitivas, verificación de invariantes `V-01` a `V-08` (`SECURITY_AND_PRIVACY.md` §8), y revisión de superficie de ataque real (IPC, DPAPI, File Shelf, Portapapeles, Plugins y Perfiles).

---

## 1. Resumen de Postura de Seguridad y Veredicto de Seguridad

- **Hallazgos de seguridad `CRÍTICO`:** **`0`**
- **Vulnerabilidades NuGet conocidas (directas o transitivas):** **`0`** (17/17 proyectos limpios)
- **Telemetría / analítica / hooks keylogger / elevación UAC:** **`0`**
- **Comportamiento de red por defecto:** **Strict Offline-by-Default confirmado (`0` peticiones en `NetworkPolicyGateway` y `0` sockets TCP en vivo)**
- **Riesgos reales identificados que requieren atención antes de GA v1.0:**
  - **`QA-101` (`ALTO` — Honestidad de frontera de aislamiento):** El flag `--plugin-host` es un stub (`Shutdown(0)`) y `PluginManager` etiqueta `"uiMode": "out-of-process"` como `OutOfProcessIpc` aunque ejecuta el ensamblado **in-process** en `AssemblyLoadContext`.
  - **`QA-103` (`ALTO` — Higiene de borrado de datos locales):** La acción *"Borrar todos los datos locales"* limpia `data.db` (SQLite), `FileShelf` y RAM del portapapeles, pero **no elimina `tasks.json`, `notes.json`, `alarms.json`, `hydration.json` ni `lyrics_cache\*.json`**.
  - **`QA-108` (`MEDIO` — Importación de perfiles JSON):** `JsonSettingsStore.ImportProfileAsync` acepta `ApprovedPluginIds` y cambios de `Privacy` (`StrictOfflineMode=false`, `RemoteAiEndpoint`) desde un JSON externo sin desactivar/confirmar esos campos sensibles.

---

## 2. Auditoría de Dependencias y Cadena de Suministro (NuGet)

Comando ejecutado en vivo:
```powershell
dotnet list OpenNotch.sln package --vulnerable --include-transitive
```

- **Fuente consultada:** `https://api.nuget.org/v3/index.json`
- **Resultado:** **`0` paquetes vulnerables** (directos ni transitivos) en los 17 proyectos de `OpenNotch.sln`:
  `OpenNotch.App`, `OpenNotch.PluginSdk`, `OpenNotch.Core`, `OpenNotch.Infrastructure`, `OpenNotch.Windows`, `OpenNotch.Media`, `OpenNotch.FileShelf`, `OpenNotch.Productivity`, `OpenNotch.Plugins`, `OpenNotch.UI`, `OpenNotch.Notch`, `OpenNotch.Widgets`, `OpenNotch.Settings`, `OpenNotch.ArchitectureTests`, `OpenNotch.IntegrationTests`, `OpenNotch.Spikes`, `OpenNotch.UnitTests`.
- **Controles de cadena de suministro verificados en `Directory.Build.props` y `.github/workflows/ci.yml`:**
  - `<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>` + `packages.lock.json` presente en todos los proyectos + `dotnet restore --locked-mode` en CI.
  - `<NuGetAudit>true</NuGetAudit>`, `<NuGetAuditMode>all</NuGetAuditMode>`, `<NuGetAuditLevel>moderate</NuGetAuditLevel>`.
  - `<Deterministic>true</Deterministic>` y `<ContinuousIntegrationBuild Condition="'$(CI)' == 'true'">true</ContinuousIntegrationBuild>`.
  - `DOTNET_CLI_TELEMETRY_OPTOUT: 1` configurado en CI.
- **Brecha documental/release pendiente (Hito 11):** Aún no existe generación automática de SBOM (CycloneDX/SPDX) ni `SHA256SUMS.txt` ni firma de código SignPath en `.github/workflows/ci.yml` (programado para Hito 11).

---

## 3. Escaneo Estático Completo de Código Fuente (`src\**\*.cs` y `app.manifest`)

| Patrón / Control Auditado | Ocurrencias en `src\` | Resultado | Evidencia Exacta |
| :--- | :---: | :---: | :--- |
| `WH_KEYBOARD_LL` | `0` | **PASS** | Cero ocurrencias en todo `src\`. |
| `RIDEV_INPUTSINK` | `0` | **PASS** | Cero ocurrencias en todo `src\`. |
| `SetWindowsHookEx` | `0` | **PASS** | Cero ocurrencias en todo `src\` (solo `SetWinEventHook` out-of-context en `ShellLifecycleMonitor.cs` para fullscreen). |
| `DangerousAcceptAnyServerCertificateValidator` / `ServerCertificateCustomValidationCallback` | `0` | **PASS** | Cero bypasses TLS; `NetworkPolicyGateway.cs:546-550` fuerza `Tls13 \| Tls12`, `UseCookies = false`, `AllowAutoRedirect = false`, `CheckCertificateRevocationList = true`. |
| `ApplicationInsights` / `Sentry` | `0` | **PASS** | Cero SDKs de telemetría o crash-reporting remoto. |
| `new HttpClient` fuera de `OpenNotch.Infrastructure` | `0` | **PASS** | Única instanciación en `NetworkPolicyGateway.cs:66` (y `new HttpClientHandler` en L544). |
| `DllImport` / `LibraryImport` | `0` declaraciones | **PASS** | Únicas 2 menciones son cadenas de detección en `PluginStaticScanner.cs:103-104`. Toda la interoperabilidad nativa usa `CsWin32` en `OpenNotch.Windows`. |
| `http://` en texto plano | 5 menciones benignas | **PASS** | Exclusivamente default loopback Ollama (`http://127.0.0.1:11434` en `SettingsModels.cs:31`, `AiAssistantService.cs:13,20`, `SettingsViewModel.cs:1000`) y clasificador de texto URL en `ClipboardService.cs:686`. |
| `requireAdministrator` / `uiAccess="true"` en `app.manifest` | `0` | **PASS** | `src\OpenNotch.App\app.manifest` declara `<requestedExecutionLevel level="asInvoker" uiAccess="false" />`. *(Obs. menor: `assemblyIdentity version="0.1.0.0"` desfasado frente a `1.0.0.0`).* |
| `Process.Start` | 3 sitios | **PASS CON OBS.** | `SettingsViewModel.cs:1499` (abrir carpeta `Plugins\`), `ShelfClipboardViewModel.cs:357,378` (abrir elemento / revelar en `explorer.exe` tras validación `ValidateSafePath` en `FileShelfService`). Recomendable revalidar `ValidateSafePath` justo antes de `Process.Start` (defensa TOCTOU). |

---

## 4. Verificación de Matriz de Privacidad (`V-01` – `V-08`)

| ID | Criterio (`SECURITY_AND_PRIVACY.md` §8) | Método de Verificación Ejecutado | Estado | Evidencia Real y Salvedades Honestas |
| :-: | :--- | :--- | :---: | :--- |
| **`V-01`** | Cero tráfico en instalación limpia y reposo | Prueba unitaria + ejecución en vivo `OpenNotch.exe --smoke-test` con `Get-NetTCPConnection -OwningProcess` | **PASS (Smoke/Unit)** *(Pendiente 15 min Wireshark pre-GA)* | `StrictOfflineMode = true` por defecto (`SettingsModels.cs:21`); `OutboundRequests = 0` y **`0` conexiones TCP** observadas en vivo. Todos los módulos opt-in (`Lyrics`, `Weather`, `Currency`, `UpdateCheck`, `LocalAi`, `RemoteAiByok`) están `false` por defecto. |
| **`V-02`** | Contención estricta en sistema de archivos | Inspección de `AppPaths.cs` + `FileShelfService.cs` + inspección del árbol creado por `--smoke-test` | **PASS CON OBS. (`QA-103`)** *(Pendiente ProcMon 15 min pre-GA)* | Todas las escrituras se resuelven bajo `AppPaths.BaseDirectory` (`%LocalAppData%\OpenNotch\`). Sin lecturas a perfiles de navegador. **Salvedad (`QA-103`):** los datos de dominio se persisten en JSON dispersos fuera de `data.db` y `onClearAllData` no borra `tasks.json`, `notes.json`, `alarms.json`, `hydration.json` ni `lyrics_cache\`. |
| **`V-03`** | Exclusión de contraseñas en portapapeles antes de leer payload | Inspección línea por línea de `src\OpenNotch.Windows\ClipboardService.cs` | **PASS (Código)** *(Sin test automatizado: `QA-106`)* | Registra los 4 formatos (L85–88): `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`, `CanIncludeInClipboardHistory`, `CanUploadToCloudClipboard`. Comprueba los 2 primeros **antes de `OpenClipboard`** (L234–238), comprueba propietario excluido (`KeePass`, `KeePassXC`, `Bitwarden`, `1Password`, `Enpass`, `ProtonPass`) **antes de `OpenClipboard`** (L240–244), y comprueba `DWORD == 0` para los 2 flags de historial/nube **antes de leer `CF_HDROP`/`CF_UNICODETEXT`/`CF_DIB`** (L255–260). RAM volátil por defecto. |
| **`V-04`** | Ausencia de secretos en texto plano | Inspección de `DpapiSecretStore.cs`, `JsonSettingsStore.cs`, `LocalFileLogger.cs` + 2 tests de integración PASS | **PASS** | `DpapiSecretStore` usa `ProtectedData.Protect(..., AppEntropy, DataProtectionScope.CurrentUser)` y `CryptographicOperations.ZeroMemory` en `finally` (L148, L167). `settings.json` jamás serializa claves API. `LocalFileLoggerProvider.SanitizeMessage` redacta `Bearer`, `Authorization`, `X-API-Key`, `api_key`, `token`, `secret`, `password`. |
| **`V-05`** | Mínimo privilegio (`asInvoker`) y 0 `WH_KEYBOARD_LL` | Inspección `app.manifest` + `HotKeyService.cs` + `SystemMetricsProvider.cs` + escaneo estático + `ArchitectureTests` | **PASS** | `asInvoker`, `uiAccess="false"`, 0 drivers kernel, 0 `WH_KEYBOARD_LL`, 0 `RIDEV_INPUTSINK`. `HotKeyService` usa únicamente `RegisterHotKey` + consulta pasiva `GetKeyState` + `GetForegroundWindow`/`GetKeyboardLayout`. |
| **`V-06`** | Exclusión en pantalla compartida (`WDA_EXCLUDEFROMCAPTURE`) | Inspección `WindowInteropService.cs` + `NotchWindow.xaml.cs` + Spike S2 (`hito1_spikes_results.json`) | **PASS (Código/API)** *(Pendiente verificación visual OBS/Snipping Tool)* | `WindowInteropService.cs:90–109` llama `PInvoke.SetWindowDisplayAffinity(h, WDA_EXCLUDEFROMCAPTURE)` cuando `excludeFromCapture=true`; `NotchWindow.xaml.cs` lo aplica en `OnSourceInitialized` (L159), `ApplySettings` (L270) y `SetCaptureExclusion` (L443). Spike S2 confirmó `captureExclusionApiSucceeded = true`. |
| **`V-07`** | Fidelidad del *Network Transparency Log* y privacidad de payloads | Inspección `NetworkPolicyGateway.cs`, `WeatherService.cs`, `LrclibLyricsProvider.cs`, `SettingsWindow.xaml` + unit tests | **PASS** | Todo tráfico pasa por `NetworkPolicyGateway` (ring buffer de 500 entradas, `SanitizePath` elimina query strings y fragmentos). `WeatherService.cs:65–66` redondea coordenadas a 2 decimales (`F2`). `LrclibLyricsProvider.cs:71,194–227` bloquea rutas de archivo locales/UNC y extensiones de vídeo/audio. Redirecciones fuera de allowlist y downgrades HTTPS→HTTP bloqueados y auditados. |
| **`V-08`** | Defensa File Shelf (UNC, `..`, `ReparsePoint`) | Inspección `FileShelfService.cs` + `FileShelfSecurityTests` (6/6 PASS) | **PASS (Código + Unit UNC/..)** *(Sin test symlink real: `QA-106`)* | `FileShelfService.ValidateSafePath` (L402–492) bloquea `\0`, `\\`, `//`, `\UNC\`, `file:`, rutas relativas, ADS (`:`), segmentos `..`/`.`, rutas no canónicas y `FileAttributes.ReparsePoint` en objetivo y todos sus directorios ancestros (`HasReparsePointInPath` L670–713, *fail-closed* ante excepciones). `TryDeleteTempFileStrict` (L619–646) garantiza que nunca borra fuera de `TempShelf` ni ficheros `ReferenceOnly`. |

---

## 5. Revisión Específica de Superficies Adicionales

1. **Named Pipes IPC (`NamedPipeIpcServer.cs`):**
   - Usa `PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous` tanto en servidor (L184) como en cliente (L138), línea acotada a `65_536` chars (`ReadBoundedLineAsync`), sin puertos TCP/UDP abiertos, y **desactivado por defecto** (`EnableLocalIpcOptIn = false`). **Conforme.**
2. **Subsistemas de Plugins (`OpenNotch.Plugins`):**
   - **Fortalezas reales:** Nunca auto-ejecuta plugins sin aprobación explícita en `ApprovedPluginIds`; escanea metadatos IL/PE con `MetadataReader` (`PluginStaticScanner.cs`) ANTES de cargar el ensamblado en el `PluginLoadContext` coleccionable; verifica SHA-256 en tiempo constante (`CryptographicOperations.FixedTimeEquals`); confina almacenamiento en `Plugins\<id>\data\` con defensa contra traversal y `ReparsePoint`; impone *circuit breaker* de 3 fallos en 60 s con timeout de 5 s; `SettingsViewModel.cs:306` muestra advertencia honesta de frontera `AssemblyLoadContext`.
   - **Hallazgos reales de seguridad/diseño:**
     - `QA-101` (`ALTO`): `--plugin-host` en `App.xaml.cs:59-63` es un stub (`Shutdown(0)`), y `PluginManager.cs:321-323` reporta `ExecutionMode = "OutOfProcessIpc"` aunque siempre carga el plugin in-process en `PluginLoadContext`. Un usuario podría creer falsamente que un plugin corre aislado en otro proceso.
     - `QA-102` (`ALTO`, *fail-closed*): `PluginManager` nunca registra los hosts permitidos en `NetworkPolicyGateway.RegisterPluginAllowedHosts`, por lo que `NetworkPolicyGateway` rechaza todo tráfico de plugins. No hay fuga de seguridad, pero impide usar plugins con red declarada.
3. **Importación de Perfiles (`JsonSettingsStore.ImportProfileAsync`):**
   - `QA-108` (`MEDIO`): Importar un perfil JSON compartido por terceros puede incluir `approvedPluginIds` o desactivar `strictOfflineMode` sin filtro ni confirmación explícita al usuario. Se recomienda sanitizar `ApprovedPluginIds` (vaciar al importar) y exigir confirmación si el perfil importado desactiva `StrictOfflineMode` o configura `RemoteAiEndpoint`.
