# INFORME DE RESULTADOS DE PRUEBAS — OPEN NOTCH v1.0

> **Proyecto:** Open Notch (Windows 11 — Auditoría Independiente Hitos 8, 9 y 10)  
> **Auditor:** Agente 10 — QA / Independent Auditor (Independencia Total)  
> **Fecha de ejecución:** 2026-12-06  
> **Entorno real verificado:** Windows 11 Build `26300.0` (x64), `.NET 10.0.14` (`SDK 10.0.402`), 16 núcleos lógicos, `1920×1080 @ 120 % DPI`  
> **Política de integridad:** Todos los resultados provienen de compilaciones, ejecuciones `dotnet test` y pruebas en vivo reales ejecutadas en disco. Se reportan tanto los éxitos como las lagunas reales de cobertura.

---

## 1. Resumen Ejecutivo de Ejecución (`Release x64`)

| Suite / Verificación | Ejecutados | Aprobados | Fallidos | Omitidos | Duración | Estado |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **`OpenNotch.UnitTests`** | 18 | 18 | 0 | 0 | `1.0418 s` | **PASS** |
| **`OpenNotch.ArchitectureTests`** | 13 | 13 | 0 | 0 | `1.0401 s` | **PASS** |
| **`OpenNotch.IntegrationTests`** | 6 | 6 | 0 | 0 | `1.1135 s` | **PASS** |
| **TOTAL AUTOMATIZADO (`dotnet test`)** | **37** | **37** | **0** | **0** | **`3.41 s`** (`40.53 s` con build Release) | **PASS (100 %)** |
| **Live Smoke Test (`OpenNotch.exe --smoke-test` x64)** | 1 | 1 | 0 | 0 | `4.29 s` (`2.89 s` en `bin\Release`) | **PASS** |
| **Auditoría NuGet (`--vulnerable --include-transitive`)** | 17 proyectos | 17 | 0 | 0 | — | **PASS (0 CVEs)** |

- **Errores de compilación (`Release x64`):** `0`
- **Advertencias de compilación/analizador (`Release x64`):** **`20` advertencias** (`CA1873` en `OpenNotch.Media` y `OpenNotch.App`, `WFO0003` en `app.manifest`, `CA1001` en `App`, `CA1305` en `OpenNotch.IntegrationTests`). Ninguna impide la compilación, pero deben sanearse antes de activar `TreatWarningsAsErrors=true`.

---

## 2. Detalle Exacto de Pruebas Ejecutadas

Comando ejecutado:
```powershell
dotnet test OpenNotch.sln -c Release --verbosity normal
```
(Re-ejecutado además con `--no-build --verbosity normal` para tiempos puros de ejecución por ensamblado.)

### 2.1 `OpenNotch.UnitTests` (18/18 PASS — `1.0418 s`)

| Clase | Prueba | Duración | Resultado |
| :--- | :--- | :---: | :---: |
| `NotchStateMachineTests` | `InitialState_IsIdleDocked_AndSwitchesToActiveCompactWithActivity` | `15 ms` | PASS |
| `NotchStateMachineTests` | `Fullscreen_OverridesAndUnpins_AndRestoresActiveCompactOnExit` | `1 ms` | PASS |
| `NotchStateMachineTests` | `HudPriorityArbitration_AndExpiration_WorkDeterministically` | `5 ms` | PASS |
| `NotchStateMachineTests` | `DragDropTarget_IgnoresLowPriorityHud` | `< 1 ms` | PASS |
| `NetworkPolicyGatewayTests` | `StrictOfflineMode_Default_BlocksAllOutboundRequests_V01` | `108 ms` | PASS |
| `NetworkPolicyGatewayTests` | `AllowlistAndProtocolEnforcement_AllowsOnlyConfiguredHostAndHttps` | `4 ms` | PASS |
| `NetworkPolicyGatewayTests` | `RedirectOutOfAllowlist_IsBlocked` | `6 ms` | PASS |
| `FileShelfSecurityTests` | `ValidateSafePath_RejectsUncAndTraversalAndRelative_V08` (`\\attacker-server\share\secret.txt`) | `1 ms` | PASS |
| `FileShelfSecurityTests` | `ValidateSafePath_RejectsUncAndTraversalAndRelative_V08` (`//attacker-server/share/secret.txt`) | `2 ms` | PASS |
| `FileShelfSecurityTests` | `ValidateSafePath_RejectsUncAndTraversalAndRelative_V08` (`\\?\UNC\attacker\share\file.txt`) | `112 ms` | PASS |
| `FileShelfSecurityTests` | `ValidateSafePath_RejectsUncAndTraversalAndRelative_V08` (`C:\Users\..\Windows\System32\cmd.exe`) | `2 ms` | PASS |
| `FileShelfSecurityTests` | `ValidateSafePath_RejectsUncAndTraversalAndRelative_V08` (`relative\path\file.txt`) | `2 ms` | PASS |
| `FileShelfSecurityTests` | `RemoveAndClear_NeverDeletesUsersOriginalFile` | `116 ms` | PASS |
| `ProductivityMediaAndUiTests` | `LrcParser_ParsesMultiTimestampAndFindsActiveLine` | `20 ms` | PASS |
| `ProductivityMediaAndUiTests` | `QuickMathService_EvaluatesMathAndUnitConversionsOffline` | `116 ms` | PASS |
| `ProductivityMediaAndUiTests` | `PrayerTimesService_CalculatesChronologicalSolarTimesOffline` | `5 ms` | PASS |
| `ProductivityMediaAndUiTests` | `TaskCalendarService_ExportsAndImportsRfc5545Ics` | `38 ms` | PASS |
| `ProductivityMediaAndUiTests` | `DesignTokens_MeetWcagAaAndAaaContrastRequirements` | `57 ms` | PASS |

### 2.2 `OpenNotch.ArchitectureTests` (13/13 PASS — `1.0401 s`)

| Prueba | Alcance verificado | Duración | Resultado |
| :--- | :--- | :---: | :---: |
| `HeadlessCoreProjects_MustHaveZeroWpfDependencies` (8 casos `Theory`) | `PluginSdk`, `Core`, `Infrastructure`, `Windows`, `Media`, `FileShelf`, `Productivity`, `Plugins` sin `PresentationFramework`/`PresentationCore`/`WindowsBase` | `2–6 ms` c/u | PASS (8/8) |
| `PluginSdk_MustNotDependOnAnyInternalOpenNotchAssembly` | Aislamiento estricto del SDK público | `2 ms` | PASS |
| `Notch_And_Widgets_MustBeStrictlyDecoupled` | Cero dependencias cruzadas `Notch ↔ Widgets` ni a `Windows`/`Infrastructure`/`Settings`/`App` | `33 ms` | PASS |
| `Settings_MustNotDependOnNotchWidgetsWindowsOrApp` | Desacoplamiento de `OpenNotch.Settings` | `91 ms` | PASS |
| `DirectHttpClientInstantiation_AllowedOnlyInInfrastructure` | Cero `new HttpClient()` fuera de `OpenNotch.Infrastructure` | `87 ms` | PASS |
| `SourceCode_MustNeverContainForbiddenPrivacyOrSecurityPatterns` | Cero `WH_KEYBOARD_LL`, `RIDEV_INPUTSINK`, `DangerousAcceptAnyServerCertificateValidator`, `ApplicationInsights`, `SentrySdk` | `63 ms` | PASS |

### 2.3 `OpenNotch.IntegrationTests` (6/6 PASS — `1.1135 s`)

| Prueba | Alcance verificado | Duración | Resultado |
| :--- | :--- | :---: | :---: |
| `JsonSettingsStore_AtomicWriteAndCorruptRecovery_ContainsZeroSecrets_V04` | Escritura atómica, recuperación `.corrupt.*.bak`, 0 secretos en `settings.json` | `71 ms` | PASS |
| `SqliteDataStore_InitializesWalModeAndAllTables` | Inicialización de `data.db` en modo `WAL` y las 10 tablas de esquema | `88 ms` | PASS |
| `DpapiSecretStore_EncryptsOnDiskAndDecryptsRoundtrip_V04` | Cifrado DPAPI (`CurrentUser`), sin texto claro en `secrets.dpapi`, round-trip y borrado | `39 ms` | PASS |
| `EventBus_IsolatesFaultingSubscriber` | Aislamiento de excepciones entre suscriptores del bus | `1 ms` | PASS |
| `NamedPipeIpcServer_ReceivesLocalNotifyCommandOverCurrentUserPipe` | IPC local `PipeOptions.CurrentUserOnly` (`ping` + `notify`) | `54 ms` | PASS |
| `PluginManager_VerifiesSha256ChecksumsAccurately` | Verificación SHA-256 en tiempo constante (`CryptographicOperations.FixedTimeEquals`) | `47 ms` | PASS |

---

## 3. Prueba en Vivo de la Aplicación Compilada (`--smoke-test`)

Se ejecutaron ambos binarios Release generados en disco bajo monitorización continua (cada `50 ms`) de `Get-NetTCPConnection -OwningProcess <PID>`:

| Binario Ejecutado | `ExitCode` | `OutboundRequests` | Conexiones TCP activas (`V-01`) | `PrivateRamMb` | Presupuesto RAM (`Target ≤ 55` / `Hard Gate ≤ 65`) | `Surfaces` | Duración |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| `src\OpenNotch.App\bin\x64\Release\net10.0-windows10.0.22621.0\OpenNotch.exe --smoke-test` | **`0`** | **`0`** | **`0`** | **`52.40 MB`** | **PASS Target y Hard Gate** | **`1`** | `4.29 s` |
| `src\OpenNotch.App\bin\Release\net10.0-windows10.0.22621.0\OpenNotch.exe --smoke-test` | **`0`** | **`0`** | **`0`** | **`52.38 MB`** | **PASS Target y Hard Gate** | **`1`** | `2.89 s` |

Evidencia directa del log real de ejecución (`opennotch.log`):
```text
[2026-12-06T22:22:22.0669063+00:00] [INF] [OpenNotch.App.App] Open Notch starting (v1.0.0, SmokeTest=True)
[2026-12-06T22:22:22.3496161+00:00] [INF] [OpenNotch.Infrastructure.SqliteDataStore] Initialized SQLite data store in WAL mode at ...\OpenNotch_SmokeTest_...\data.db.
[2026-12-06T22:22:22.8167751+00:00] [WRN] [OpenNotch.Windows.HotKeyService] RegisterHotKey failed for action 'media' (Ctrl+Alt+M), Win32 error 1409.
[2026-12-06T22:22:23.1957366+00:00] [INF] [OpenNotch.App.App] SMOKE_TEST_PASS | PrivateRamMb=52.4 | OutboundRequests=0 | Surfaces=1
```

**Observaciones reales del smoke test:**
1. La colisión del atajo `Ctrl+Alt+M` (`Win32 error 1409 = ERROR_HOTKEY_ALREADY_REGISTERED` en el equipo anfitrión) fue absorbida limpiamente con un log `WRN` sin impedir el arranque ni lanzar excepciones.
2. El directorio temporal `OpenNotch_SmokeTest_<guid>` en `%TEMP%` contenía exclusivamente `data.db`, `settings.json` y `Logs\opennotch.log` (verificación parcial de contención `V-02`). Observación menor: `--smoke-test` no elimina su directorio temporal al salir.
3. En `docs/PERFORMANCE_REPORT.md` / `docs/reports/hito1_spikes_results.json` (Spike S1), el modo `RenderMode.SoftwareOnly` + sombra *9-slice* pre-horneada alcanzó `41.32 MB` en reposo, `49.65 MB` tras 12 ciclos de animación, `p99 = 8.95 ms` y `0 FPS` en reposo en `1920×1080 @ 120 % DPI`. **Limitación honesta:** el escenario de **4K @ 120–240 Hz HDR** exigido en `TEST_STRATEGY.md` aún no se ha medido en hardware físico 4K HDR.

---

## 4. Evaluación Honesta de Lagunas de Cobertura de Pruebas (`QA-106`)

Aunque el **100 % de las 37 pruebas existentes pasan**, una auditoría independiente debe señalar que la cobertura automatizada es **aún estrecha** frente al tamaño real del producto (13 proyectos, >65 archivos fuente):

1. **Sin prueba automatizada de `ClipboardService` (`V-03`):** La protección contra `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`, `CanIncludeInClipboardHistory=0`, `CanUploadToCloudClipboard=0` y procesos excluidos está verificada por inspección de código, pero carece de prueba unitaria/integración automatizada.
2. **Sin prueba automatizada de symlink / junction (`ReparsePoint`) real (`V-08`):** `FileShelfSecurityTests` cubre rutas UNC, `..` y relativas, y verifica no borrar archivos originales, pero no crea un symlink/directory junction real para probar `HasReparsePointInPath`.
3. **Sin pruebas automatizadas del ciclo de vida de `PluginManager` ni `PluginStaticScanner`:** Solo se prueba `VerifyPackageChecksumAsync`; no se prueban descubrimiento de `plugin.json`, escaneo estático (`MetadataReader`), carga/descarga de `PluginLoadContext`, *circuit breaker* (3 fallos/60 s), ni `ScopedPluginNetworkClient` (motivo por el cual el bug `QA-102` pasó desapercibido).
4. **Sin pruebas automatizadas de sanitización de logs (`LocalFileLoggerProvider.SanitizeMessage`) ni de redacción de rutas locales en `LrclibLyricsProvider.IsPrivateOrLocalPath` ni de redondeo de coordenadas en `WeatherService`.**
5. **Sin pruebas automatizadas de `PomodoroService`, `HydrationService`, `TimerAlarmService`, `QuickNotesService`, `SpringAnimator`, `NotchGeometryBuilder` ni tests UI WPF / DPI mixto.**
6. **Pruebas manuales de campo pendientes para GA:** Prueba de 15 minutos con Wireshark + ProcMon (`V-01`/`V-02`), confirmación visual en OBS/Snipping Tool (`V-06`), y benchmark en monitor físico 4K 120–240 Hz HDR.
