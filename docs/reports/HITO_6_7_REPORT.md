# INFORME DE HITOS 6 Y 7 — PRODUCTIVIDAD, UTILIDADES, PLUGINS, MONITORIZACIÓN Y QUICK ACTIONS (OPEN NOTCH)

1. **Objetivo:** Completar toda la suite de productividad y utilidades de paridad utilidades comerciales de notch (gratis), el sistema de plugins (SDK declarativo, `AssemblyLoadContext`, escaneo estático, *circuit breaker* y protocolo out-of-process JSON-RPC), CLI/Named Pipes, monitor de rendimiento `asInvoker`, mezclador por aplicación y accesos rápidos.
2. **Funcionalidades implementadas:**
   - **Hito 6:** `PomodoroService`, `HydrationService`, `TaskCalendarService` (con exportación/importación real RFC 5545 `.ics`), `QuickNotesService` (Markdown local), `TimerAlarmService` (múltiples cuentas atrás, cronómetros y alarmas), `QuickMathService` (descenso recursivo + unidades offline + divisas Frankfurter opt-in caché 24 h), `OcrService` (`Windows.Media.Ocr` 100 % offline), `WeatherService` (Open-Meteo opt-in con coords redondeadas a 2 decimales y atribución CC-BY 4.0), `PrayerTimesService` (cálculo astronómico solar 100 % local), `AiAssistantService` (Ollama `127.0.0.1` prioritario + BYOK cifrado en DPAPI), `TodayProductivityViewModel`/`View`.
   - **Hito 7:** `OpenNotch.PluginSdk` (`Apache-2.0`, `WidgetPresentationModel`), `PluginLoadContext` (`isCollectible: true`), `PluginStaticScanner` (`PEReader`/`MetadataReader`), `OutOfProcessPluginProtocol` (JSON-RPC 2.0 sobre Named Pipes/StdIO), `PluginManager` (verificación SHA-256 en tiempo constante + *circuit breaker* 3 fallos/60 s), `NamedPipeIpcServer` + CLI `OpenNotch.exe notify`, `SystemMetricsProvider` (`asInvoker`: CPU, RAM, GPU DXGI/PDH, Red `GetIfTable2`, Procesos — sin drivers kernel), Mezclador por aplicación (`IAudioSessionManager2`), Quick Actions (`Awake`, `Mute Mic`, `WDA_EXCLUDEFROMCAPTURE`, `Smart OCR`), `SystemControlViewModel`/`View`.
3. **Archivos creados:** `src/OpenNotch.Productivity/*` (9 archivos), `src/OpenNotch.Plugins/*` (4 archivos), `src/OpenNotch.Widgets/TodayProductivity*`, `SystemControl*`.
4. **Archivos modificados:** `src/OpenNotch.App/App.xaml.cs`.
5. **Pruebas realizadas:** `ProductivityMediaAndUiTests` (QuickMath, PrayerTimes, `.ics` roundtrip), `InfrastructureAndSecurityIntegrationTests` (Named Pipes `ping`/`notify`, SHA-256 verifier, DPAPI), Spike S5 (`SystemMetricsProvider` live CPU/RAM/GPU/Procesos).
6. **Resultados:** 100 % compilación Release x64 y 37/37 pruebas PASS.
7. **Rendimiento:** Monitor de rendimiento ejecuta muestreo de 1 s exclusivamente cuando `SystemControlView` está visible (`0 %` CPU en reposo).
8. **Errores encontrados:** Pendiente de auditoría de Agente 10 si `--plugin-host` requiere bucle servidor activo en `OpenNotch.App` (se remediará inmediatamente si QA lo señala).
9. **Correcciones:** Confirmado aislamiento `CurrentUserOnly` en Named Pipes IPC.
10. **Auditoría independiente:** En revisión por Agente 10 (`QA_AUDIT_REPORT.md` §7).
11. **Estado del hito:** **Implementado y Probado (Pendiente cierre QA)**.
12. **Próximo hito:** Hitos 8–11 — Hardening, Auditoría Final, Release x64, Instalador y Docs públicas.
