# PERFORMANCE REPORT — OPEN NOTCH

> **Última actualización:** 2026-12-06 (Hito 1 — Spikes S1–S5 ejecutados en modo Release x64)  
> **Entorno de medición:** Windows 11 Build `26300.0` (64-bit), `.NET 10.0.14` (`SDK 10.0.402`), 16 núcleos lógicos, `1920×1080 @ 120 % DPI`.  
> **Datos crudos reproducibles:** `docs/reports/hito1_spikes_results.json` (generado por `dotnet run --project tests/OpenNotch.Spikes/OpenNotch.Spikes.csproj -c Release`).

---

## 1. Resultados Empíricos del Spike S1 — Rendimiento Visual y Memoria

| Configuración Evaluada | Idle Private RAM | Post-Anim (12 ciclos) Private RAM | Avg Frame Time | p99 Frame Time | Idle FPS | Cumple Target (≤ 55 MB) / Hard Gate (≤ 65 MB, p99 ≤ 16.67 ms) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| WPF `HardwareD3D9` + *9-Slice* | `115.02 MB` | `194.13 MB` | `7.05 ms` | `11.64 ms` | `0` | **FAIL RAM** (heap driver D3D9) |
| WPF `HardwareD3D9` + `DropShadowEffect` | `> 260 MB` | `> 260 MB` | `13.37 ms` | `24.22 ms` | `0` | **FAIL RAM & p99** |
| **WPF `RenderMode.SoftwareOnly` + *9-Slice* (`ADR-013`)** | **`41.32 MB`** | **`49.65 MB`** | **`6.95 ms`** | **`8.95 ms`** | **`0`** | **PASS TARGET & HARD GATE** |

### Conclusiones Técnicas
1. **Validación empírica de `ADR-003` + `ADR-013`:** Eliminar el viaje redundante `GPU D3D9 → CPU readback → GDI UpdateLayeredWindow` mediante `RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly` redujo la memoria privada en reposo en un **64 %** (`115.0 MB → 41.3 MB`) y mejoró el *frametime p99* de `11.64 ms` a **`8.95 ms`** (margen sobrado para 60 Hz `16.67 ms` y casi dentro de 120 Hz `8.33 ms`).
2. **Validación de `QA-006`:** Las sombras *9-slice* pre-horneadas y congeladas (`PreBakedShadowVisual`) son **2.7× más rápidas en p99** que `DropShadowEffect` en vivo (`8.95 ms` vs `24.22 ms`).
3. **Cero actividad en reposo:** `SpringAnimator` se desuscribe de `CompositionTarget.Rendering` al converger al equilibrio (`|x - target| < 0.05 && |v| < 0.05`), logrando **0 FPS en reposo**.

---

## 2. Resumen de Verificación Empírica Spikes S2–S5

| Spike | Resultado | Métricas / Evidencia Verificada en Vivo |
| :--- | :---: | :--- |
| **S2 — Interacción** | **PASS** | `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` preservó foco (`didNotStealFocus=True`), `AllowDrop=True`, `WDA_EXCLUDEFROMCAPTURE` OK. |
| **S3 — Pantalla completa** | **PASS** | Enumeración DPI-aware (`1920×1080 @ 120%`), detección `IsMonitorFullscreen` e `IsForegroundWindowMaximizedBrowser` sin falsos positivos. |
| **S4 — Notificaciones** | **PASS** | `HasPackageIdentity=False` detectado limpiamente (`APPMODEL_ERROR_NO_PACKAGE`), degradación elegante con mensaje honesto y 0 excepciones. |
| **S5 — Integraciones Windows** | **PASS** | SMTC (1 sesión real), WASAPI (Vol 48 %, 12 dispositivos, 7 sesiones de app), Brillo WMI (`90 %`), Batería (`100 %`, AC), Wi-Fi (`4 barras`), Bluetooth PnP (`2 dispositivos` bajo `asInvoker`), SystemMetrics `asInvoker` (CPU, RAM, GPU `10.1 %`, VRAM `3.87 GB`, 368 procesos). |
