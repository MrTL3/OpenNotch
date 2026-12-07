# MASTER PLAN — OPEN NOTCH

> **Estado Global del Proyecto:** **HITO 0 COMPLETADO Y AUDITADO POR QA** (Veredicto QA Pasada 2: `APROBADO CON OBSERVACIONES` — `0 CRÍTICO`, `0 ALTO`, `0 MEDIO` — **DETENIDO EN STOP GATE** esperando autorización expresa del propietario para iniciar Hito 1 y confirmación de `ADR-011`)  
> **Fecha de creación:** 2026-12-06  
> **Última actualización:** 2026-12-06  
> **Coordinador:** Agente 0 — Project Manager

---

## 1. Objetivo del Proyecto

Desarrollar **OPEN NOTCH**, una aplicación de escritorio independiente, gratuita y de código abierto exclusiva para **Windows 11**, diseñada como alternativa completa a **una utilidad comercial de notch**. Open Notch reproducirá fielmente la experiencia visual, fluidez, animaciones y catálogo funcional verificado de utilidades comerciales de notch mediante ingeniería y activos 100 % originales (*clean-room*), incorporando además un ecosistema modular de widgets, ampliaciones de alto valor para usuarios avanzados y garantías verificables de privacidad *offline-by-default*.

---

## 2. Decisiones Aprobadas y Propuestas (Trazabilidad Completa en [DECISIONS.md](DECISIONS.md))

### Decisiones Inamovibles (Aprobadas por el Propietario)
| ID | Decisión | Estado |
| :--- | :--- | :--- |
| `IMM-01` | Plataforma exclusiva: **Windows 11** | Aprobada (Inamovible) |
| `IMM-02` | Experiencia visual fiel a una utilidad comercial de notch con recursos 100 % originales (*clean-room*) | Aprobada (Inamovible) |
| `IMM-03` | Paridad funcional con utilidades comerciales de notch + ampliaciones diferenciadas | Aprobada (Inamovible) |
| `IMM-04` | Todas las funciones 100 % gratuitas, sin suscripciones ni licencias prémium | Aprobada (Inamovible) |
| `IMM-05` | Código abierto bajo licencia OSI verificada | Aprobada (Inamovible) |
| `IMM-06` | Cero telemetría, cero analítica, cero seguimiento | Aprobada (Inamovible) |
| `IMM-07` | Sin cuentas obligatorias ni servidores propios obligatorios | Aprobada (Inamovible) |
| `IMM-08` | Procesamiento y almacenamiento local por defecto | Aprobada (Inamovible) |

### Decisiones Técnicas y Estratégicas Consolidadas en Hito 0
- **`ADR-002` Runtime:** **C# 14 sobre .NET 10 LTS** (`net10.0-windows10.0.22621.0`, soporte hasta nov 2028) con **ReadyToRun (R2R) + Tiered PGO** + `CsWin32` + `CsWinRT` (sin NativeAOT en host por compatibilidad con plugins `AssemblyLoadContext` y WPF).
- **`ADR-003` Stack UI:** **WPF (.NET 10) en Modo Dual Especializado** (`AllowsTransparency="True"` en ventana overlay estrictamente acotada + `WindowChrome` / **WPF Fluent Theme .NET 10** + Mica real en Settings bajo demanda), descartando WinUI 3 por falta de soporte oficial de transparencia por píxel (`#1247`/`#7276`/`#11134`) y alta huella de RAM. **Plan B desacoplado:** Avalonia UI / DirectComposition tras `INotchSurface`, sujeto a validación empírica en **Spike S1 (Hito 1)**.
- **`ADR-004` Materiales:** OLED Negro Sólido (`#0A0A0C`) por defecto + vidrio translúcido vectorial limpio en `Docked Notch` cóncavo (evitando artefactos de `DWMWA_SYSTEMBACKDROP_TYPE`), Mica real en Settings y evaluación de Acrylic DWM en `Floating Pill` (convexo) en Spike S1.
- **`ADR-005` Arquitectura:** Solución modular DAG acíclico de **13 proyectos** (añadiendo **`OpenNotch.PluginSdk`**), con **8 proyectos 100 % Headless (sin WPF)** y desacoplamiento total `OpenNotch.Notch` ↔ `OpenNotch.Widgets` verificado en CI.
- **`ADR-006` UX / Estados:** Máquina canónica de **8 estados** por monitor y `SpringAnimator` analítico/RK4 en `CompositionTarget.Rendering` (60–240 Hz, 0 FPS en reposo, soporte obligatorio *Reduced Motion* y *Energy Saver*).
- **`ADR-007` Privacidad:** **Offline by Default** (0 paquetes salientes), puerta de enlace única `INetworkPolicyGateway` y *Network Transparency Log* local.
- **`ADR-008` Teclado:** Política **Zero-Hook por defecto** (`RegisterHotKey` + consulta pasiva opt-in `GetKeyState` para Caps/Num Lock) eliminando falsos positivos AV/EDR.
- **`ADR-009` Empaquetado:** Estrategia dual (MSIX / Inno Setup + Sparse Package firmado con **SignPath Foundation** para habilitar `UserNotificationListener` y `StartupTask`, más build unpackaged/portable `.zip` con degradación elegante).
- **`ADR-011` Licencia (Pendiente de confirmación del propietario):** Recomendación primaria **`MPL-2.0`** (núcleo) + **`Apache-2.0`** (`OpenNotch.PluginSdk`) + gobernanza **DCO 1.1** (alternativas documentadas: `GPL-3.0-or-later` o `Apache-2.0`).

---

## 3. Estado de Hitos

| Hito | Nombre | Estado | Criterio de Salida |
| :--- | :--- | :---: | :--- |
| **Hito 0** | Investigación completa y definición técnica | **COMPLETADO (Pendiente de aprobación del propietario)** | 15 documentos obligatorios auditados por Agente 5 (`0 CRÍTICO`, `0 ALTO`, `0 MEDIO`) + informe ejecutivo entregado |
| **Hito 1** | Spikes S1–S5, Esqueleto Arquitectónico y Notch Core | **BLOQUEADO** (espera cierre y aprobación de Hito 0) | Spikes S1–S5 aprobados, solución DAG de 13 proyectos, prototipo fluido Windows 11 con 0 tráfico de red, Target ≤ 55 MB / Hard Gate ≤ 65 MB RAM y Target < 0.5 % / Hard Gate < 1.0 % CPU en reposo |
| **Hito 2–6** | Roadmap completo (ver [MILESTONES.md](MILESTONES.md)) | Pendiente | Definido por hito en `MILESTONES.md` |

---

## 4. Inventario de los 15 Documentos Obligatorios del Hito 0

| # | Documento | Propietario | Estado |
| :-: | :--- | :--- | :---: |
| 1 | [MASTER_PLAN.md](MASTER_PLAN.md) | Agente 0 (PM) | **Cerrado (Hito 0)** |
| 2 | [PROJECT_RULES.md](PROJECT_RULES.md) | Agente 0 (PM) | Completo |
| 3 | [REQUIREMENTS.md](REQUIREMENTS.md) | Agente 0 (PM) | Completo |
| 4 | [FEATURE_MATRIX.md](FEATURE_MATRIX.md) | Agente 0 (PM) | Completo |
| 5 | [NOTCH_FUNCTIONAL_RESEARCH.md](NOTCH_FUNCTIONAL_RESEARCH.md) | Agente 1 (Dynamic Notch UX Research) | Completo y reconciliado |
| 6 | [COMPETITOR_ANALYSIS.md](COMPETITOR_ANALYSIS.md) | Agente 1 (Dynamic Notch UX Research) | Completo y reconciliado |
| 7 | [UI_UX_SPECIFICATION.md](UI_UX_SPECIFICATION.md) | Agente 2 (UI/UX Research) | Completo y reconciliado |
| 8 | [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) | Agente 3 (Windows Engineering) | Completo y reconciliado |
| 9 | [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) | Agente 3 (Windows Engineering) | Completo y reconciliado |
| 10 | [SECURITY_AND_PRIVACY.md](SECURITY_AND_PRIVACY.md) | Agente 4 (Security & Privacy) | Completo y reconciliado |
| 11 | [RISK_REGISTER.md](RISK_REGISTER.md) | Agente 0 (PM) | Completo |
| 12 | [MILESTONES.md](MILESTONES.md) | Agente 0 (PM) | Completo |
| 13 | [DECISIONS.md](DECISIONS.md) | Agente 0 (PM) | Completo |
| 14 | [TEST_STRATEGY.md](TEST_STRATEGY.md) | Agente 0 (PM) | Completo |
| 15 | [OPEN_SOURCE_LICENSE.md](OPEN_SOURCE_LICENSE.md) | Agente 4 (Security & Privacy) | Completo |

*(Entregable adicional de control de calidad: `QA_AUDIT_REPORT.md`, a generar por el Agente 5 — QA Auditor en Fase 4).*

---

## 5. Estado de Tareas del Hito 0

| Fase | Responsable | Estado |
| :--- | :--- | :---: |
| Fase 1: Preparación y Gobierno (`PROJECT_RULES.md`, `MASTER_PLAN.md`) | Agente 0 | **Completada** |
| Fase 2: Investigación Especializada Paralela (Agentes 1, 2, 3 y 4) | Agentes 1–4 | **Completada** |
| Fase 3: Reconciliación Cruzada y Consolidación de los 15 Documentos | Agente 0 | **Completada** |
| Fase 4: Auditoría Independiente de Calidad (QA — Pasada 1) | Agente 5 | **Completada** (1 CRÍTICO, 5 ALTO, 5 MEDIO, 1 BAJO) |
| Fase 5: Resolución de Hallazgos QA-001..QA-012 y Revalidación QA (Pasada 2) | Agente 0 + Agente 5 | **Completada y Aprobada** (`0 CRÍTICO`, `0 ALTO`, `0 MEDIO`) |
| Fase 6: Cierre de Hito 0, Informe Ejecutivo de 8 Puntos y Stop Gate | Agente 0 | **Completada — Esperando autorización del propietario** |

---

## 6. Problemas Encontrados y Resueltos Durante la Consolidación y Remediación QA

1. **ID alfanumérico de Microsoft Store de utilidades comerciales de notch (Resuelto):** Se eliminaron dos IDs no verificables (`9p82d029zd0w` y `9P303C7D6LZC`) y se marcó explícitamente como `[NO VERIFICADO]`.
2. **Alineación de plataforma exclusiva Windows 11 (`IMM-01`) (Resuelto):** Se corrigieron menciones residuales a Windows 10 para Open Notch.
3. **Remediación `QA-001` (CRÍTICO) — Alineación integral UI Stack ↔ UX (Resuelto):** Se eliminaron todas las referencias normativas residuales de WinUI 3 en `UI_UX_SPECIFICATION.md` (`WM_NCHITTEST`/`InputNonClientPointerSource`, `NavigationView`, claves XAML WinUI, `TintLuminosityOpacity`/blur obligatorio en tabla), sustituyéndolas por especificaciones puras WPF `.NET 10` (`ADR-003`/`ADR-004`) y añadiendo las pestañas obligatorias **`Privacidad y Red`** (*Network Transparency Log*) y **`Plugins`** en Configuración.
4. **Remediación `QA-002` (ALTO) — Recálculo matemático de matriz `ADR-003` (Resuelto):** Corregidos los 5 totales ponderados en `TECHNICAL_RESEARCH.md` y `DECISIONS.md` (`WPF 4.62`, `Híbrido 4.32`, `Avalonia 3.96`, `WinUI 3 2.58`, `Electron 2.58`).
5. **Remediación `QA-003` (ALTO) — Fronteras `CsWinRT`, puertos y UI declarativa de plugins (Resuelto):** Aclarada frontera `CsWin32`/`CsWinRT`, añadido `UI, Widgets` a dependencias prohibidas de `Plugins`, incorporados `IWindowInteropService` + 5 puertos faltantes y mapeo completo de funciones en §2.2, y definido `WidgetPresentationModel` declarativo serializable en `OpenNotch.PluginSdk` (compatible con Fase 1 Headless, Plan B y Fase 2 JSON-RPC).
6. **Remediación `QA-004` (ALTO) — Unificación de presupuestos RAM/CPU (Resuelto):** Estandarizado en los 7 documentos: **Target (`≤ 55 MB RAM`, `< 0.5 % CPU`)** vs **Hard Gate PASS/FAIL (`≤ 65 MB RAM`, `< 1.0 % CPU`)**.
7. **Remediación `QA-005` (ALTO) — Teclado sin foco, SQLite, Smart OCR y métricas `asInvoker` (Resuelto):** Corregido `REQ-FUNC-E06` a `GetForegroundWindow` + `GetKeyboardLayout` (en lugar de `WM_INPUTLANGCHANGE`), añadido §4.13 en `TECHNICAL_RESEARCH.md` (SQLite `Microsoft.Data.Sqlite` WAL, `Windows.Media.Ocr`, métricas CPU/RAM/GPU/Red `asInvoker`) y aclarada la exclusión de temperaturas de núcleo por conflicto `asInvoker`/HVCI.
8. **Remediación `QA-006` (ALTO) — Área 4K @ 200 % DPI + sombra y p99 frametime en Spike S1 (Resuelto):** Incorporado cálculo real `~1.15 MP`, evaluación *9-slice* pre-renderizada vs `DropShadowEffect` y umbrales p99 explícitos (`≤ 16.6 / 8.3 / 6.9 / 4.1 ms`).
9. **Remediación `QA-007`..`QA-012` (MEDIO y BAJO — Resueltos):** Unificados esquema canónico `plugin.json` (SHA-256 externo), `IOpenNotchPluginContext`, TTL HUD `1600 ms`, Mezclador en Hito 4, frontera Paridad vs Ampliaciones (`REQ-EXT-008/009`), política TLS 1.3/1.2 + loopback Ollama, portapapeles RAM por defecto, enlaces relativos en `ARCHITECTURE_PROPOSAL.md` y consistencias editoriales.

---

## 7. Próximos Pasos (Detenido en Stop Gate de Hito 0)

1. **Esperar autorización expresa del propietario del proyecto** sobre el cierre del Hito 0 y la luz verde para comenzar el Hito 1.
2. **Confirmar la licencia Open Source definitiva (`ADR-011`)**: `MPL-2.0` (núcleo) + `Apache-2.0` (`OpenNotch.PluginSdk`) como recomendación primaria, o alternativa `GPL-3.0-or-later` / `Apache-2.0`.
3. Una vez autorizado, iniciar el **Hito 1** según [MILESTONES.md](MILESTONES.md) (Fase 1.1 Gobernanza/CI → Fase 1.2 Spikes S1–S5 → Fase 1.3 Esqueleto DAG de 13 proyectos y prototipo Notch Core).
