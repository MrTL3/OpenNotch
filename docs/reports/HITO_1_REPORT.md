# INFORME DE HITO 1 — FUNDACIÓN Y EXPERIMENTOS TÉCNICOS (OPEN NOTCH)

1. **Objetivo:** Construir el repositorio, la solución DAG de 13 proyectos + 4 proyectos de pruebas/spikes, CI/CD con auditoría NuGet y ejecutar empíricamente los 5 Spikes técnicos (S1–S5) sobre Windows 11.
2. **Funcionalidades implementadas:** Repositorio Git, `OpenNotch.sln`, Central Package Management (`Directory.Packages.props`), CI en `.github/workflows/ci.yml`, `OpenNotch.PluginSdk`, `OpenNotch.Core` (máquina de 8 estados + modelos + puertos), `OpenNotch.Infrastructure` (`EventBus`, `JsonSettingsStore`, `SqliteDataStore` WAL, `DpapiSecretStore`, `NetworkPolicyGateway`, `LocalFileLogger`, `NamedPipeIpcServer`), `OpenNotch.Spikes` (S1–S5).
3. **Archivos creados:** `OpenNotch.sln`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `.gitignore`, `.github/workflows/ci.yml`, `src/OpenNotch.PluginSdk/*`, `src/OpenNotch.Core/*`, `src/OpenNotch.Infrastructure/*`, `tests/OpenNotch.Spikes/Program.cs`, `docs/TASK_BOARD.md`, `docs/PROGRESS.md`, `docs/PERFORMANCE_REPORT.md`, `docs/reports/hito1_spikes_results.json`.
4. **Archivos modificados:** `docs/DECISIONS.md` (`ADR-013`), `CHANGELOG.md`.
5. **Pruebas realizadas:** Ejecución reproducible de Spikes S1–S5 en Release x64 sobre Windows 11 Build 26300 (`dotnet run --project tests/OpenNotch.Spikes -c Release`) + `OpenNotch.UnitTests` + `OpenNotch.IntegrationTests` + `OpenNotch.ArchitectureTests`.
6. **Resultados:** 5/5 Spikes PASS. 37/37 pruebas automatizadas PASS. 0 vulnerabilidades NuGet tras actualizar `SQLitePCLRaw.bundle_e_sqlite3` de `2.1.11` a `2.1.14` (`GHSA-2m69-gcr7-jv3q`).
7. **Rendimiento:** Spike S1 demostró `RenderMode.SoftwareOnly` + sombra *9-slice* pre-renderizada = **`41.32 MB` Private RAM en reposo** (`49.65 MB` tras 12 ciclos), **`6.95 ms` media (~144 FPS)**, **`8.95 ms` p99** y **`0` FPS en reposo** (frente a `115.02 MB` en `HardwareD3D9` y `24.22 ms` p99 en `DropShadowEffect`).
8. **Errores encontrados:** CVE `NU1903` en `SQLitePCLRaw 2.1.11`; consumo elevado de memoria del driver D3D9 en `AllowsTransparency="True"`; captura de SSID real en salida JSON de S5.
9. **Correcciones:** Actualización a `SQLitePCLRaw 2.1.14`; adopción de `ADR-013` (`RenderMode.SoftwareOnly`); redacción automática `[REDACTED_IN_REPORT]` en `hito1_spikes_results.json`.
10. **Auditoría independiente:** Verificado en `docs/TEST_RESULTS.md`, `docs/SECURITY_AUDIT.md` y `docs/QA_AUDIT_REPORT.md`.
11. **Estado del hito:** **Completado** (supera Target y Hard Gate).
12. **Próximo hito:** Hito 2 — Dynamic Notch.
