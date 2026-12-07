# INFORME DE HITOS 2 Y 3 — DYNAMIC NOTCH, MOTOR DE WIDGETS Y CONFIGURACIÓN (OPEN NOTCH)

1. **Objetivo:** Implementar el componente visual principal del Dynamic Notch (modos Docked/Floating/Minimal, 8 estados, `SpringAnimator`, Tab-Safe, Multi-Monitor), el motor desacoplado de widgets (`IWidgetViewRegistry`, `DeclarativePluginRenderer`) y la ventana de Configuración Fluent + Mica (8 secciones) + Onboarding.
2. **Funcionalidades implementadas:**
   - **Hito 2:** `NotchGeometryBuilder` (orejas cóncavas $G^2$, esquinas superelípticas, hairline 1 px físico, clamping proporcional), `PreBakedShadowVisual` (*9-slice* congelado), `SpringAnimator` analítico sobre `CompositionTarget.Rendering` (0 FPS en reposo, *Reduced Motion* y *Energy Saver*), `NotchWindow` (`WS_EX_NOACTIVATE`, dwell `240 ms`, filtro `> 600 dip/s`, exit grace `350–380 ms`, OLE Drag & Drop `0 ms`, Status Ring, compañero vectorial original *Lumen*), `NotchHost` (4 estrategias multimonitor, recuperación `TaskbarCreated` y `WM_DPICHANGED`, defensas *Tab-Safe*).
   - **Hito 3:** `WidgetViewRegistry`, `DeclarativePluginRenderer`, `CompactStatusWidget` (`LeftPill`/`RightPill`), `SettingsWindow` (8 secciones sobre Windows 11 Mica sin `NavigationView`, perfiles JSON exportar/importar/restaurar) y `OnboardingWindow` (4 pasos).
3. **Archivos creados:** `src/OpenNotch.UI/*` (6 archivos), `src/OpenNotch.Notch/*` (4 archivos), `src/OpenNotch.Settings/*` (7 archivos), `src/OpenNotch.Widgets/CompactStatusWidget.cs`, `BuiltInWidgetCatalog.cs`.
4. **Archivos modificados:** `src/OpenNotch.App/App.xaml.cs` (ensamblado DI y carga lazy de `SettingsWindow`).
5. **Pruebas realizadas:** `ArchitectureRulesTests` (desacoplamiento estricto `Notch ↔ Widgets` y `Settings`), pruebas WCAG AA/AAA de `NotchDesignTokens` (`≥ 13.5:1` / `≥ 7.0:1` / `≥ 4.5:1`), pruebas de `NotchStateMachine` (8 estados) y `OpenNotch.exe --smoke-test` en vivo (`Surfaces = 1`).
6. **Resultados:** 100 % compilación Release x64 sin errores (`0` warnings en `UI`, `Notch`, `Settings`, `Widgets`) y 100 % pruebas PASS.
7. **Rendimiento:** `OpenNotch.exe --smoke-test` completo con todos los módulos activos midió **`52.6 MB` Private RAM** (bajo la meta *Target* `≤ 55 MB`) y **0 FPS en reposo**.
8. **Errores encontrados:** Colisión de atajos `Win+Alt+*` con Windows 11 Shell/Game Bar en `HotKeyService` y lectura de `GetLastWin32Error` en hilo incorrecto.
9. **Correcciones:** Cambio de atajos por defecto a `Ctrl+Alt+N/M/F/P/T/Space` y captura de `Marshal.GetLastWin32Error()` dentro del hilo propietario de `HiddenMessageWindow`.
10. **Auditoría independiente:** Revisado por Agente 10 (`QA_AUDIT_REPORT.md` §7).
11. **Estado del hito:** **Completado**.
12. **Próximo hito:** Hitos 4 y 5 — Multimedia SMTC, Notificaciones, Integración Windows, File Shelf y Portapapeles.
