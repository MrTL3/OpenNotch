# INFORME DE AUDITORÍA INDEPENDIENTE DE CALIDAD (QA) — OPEN NOTCH (HITO 0)

> **Proyecto:** Open Notch (Windows 11 — Hito 0: Investigación completa y definición técnica)  
> **Auditor:** Agente 5 — QA Auditor (Independencia Total)  
> **Fecha de auditoría:** 2026-12-06  
> **Alcance:** Auditoría integral de estructura del workspace, los 15 documentos obligatorios del Hito 0, consistencia interdocumental, cumplimiento de reglas inamovibles, viabilidad técnica/arquitectónica y verificación muestral externa independiente.  
> **Principio de auditoría:** Ninguno de los 15 documentos ha sido modificado durante esta auditoría. Todo hallazgo incluye evidencia exacta por archivo y sección/línea.

---

## 1. Veredicto Independiente de Auditoría

> ### VEREDICTO FINAL VIGENTE (PASADA 2 — 2026-12-06): **APROBADO CON OBSERVACIONES (DESBLOQUEADO PARA CIERRE DE HITO 0)**
>
> *Histórico Pasada 1:* `NO APROBADO — BLOQUEADO` (1 `CRÍTICO`, 5 `ALTO`, 5 `MEDIO`, 1 `BAJO`).  
> *Estado tras Revalidación Pasada 2 (ver Sección 6):* **`0 CRÍTICO`**, **`0 ALTO`**, **`0 MEDIO`** abiertos; únicamente **2 observaciones editoriales `BAJO` opcionales y no bloqueantes** (deep-links en bibliografía y 3 etiquetas cosméticas `(Acrylic)` en `UI_UX_SPECIFICATION.md` §3.2). **Todos los bloqueantes de Hito 0 y Hito 1 han sido verificados y cerrados directamente en disco.**

### Registro Histórico del Veredicto de Pasada 1 (Antes de Remediación)
> **VEREDICTO PASADA 1:** **NO APROBADO — BLOQUEADO (Cierre de Hito 0 retenido)**

**Justificación objetiva del veredicto:**
La base investigativa, el cumplimiento de las decisiones inamovibles (`IMM-01`..`IMM-08`), la higiene *clean-room*, el rigor de privacidad/seguridad y la veracidad de las fuentes externas verificadas presentan un **nivel de calidad técnica alto**. Sin embargo, de conformidad con `PROJECT_RULES.md` §4 (*"El Agente 0 no puede declarar cerrado el Hito 0 mientras exista cualquier hallazgo `CRÍTICO` abierto"*), **se bloquea el cierre del Hito 0** por los siguientes motivos concretos:

1. **1 Hallazgo `CRÍTICO` (`QA-001`):** Pese a que `MASTER_PLAN.md` §6 declara *"Resuelto"* el alineamiento UI Stack ↔ UX, `UI_UX_SPECIFICATION.md` conserva **contradicciones normativas directas con el stack aprobado WPF `.NET 10` (`ADR-003` / `ADR-004`)** —prescribiendo `InputNonClientPointerSource`, `WM_NCHITTEST -> HTTRANSPARENT`, el control `NavigationView` (inexistente de forma nativa en WPF `.NET 10`), estilos XAML de WinUI 3 y `TintLuminosityOpacity` / `Blur Gaussiano` en tabla normativa—, además de **omitir las pestañas obligatorias `Privacidad y Red` (*Network Transparency Log*) y `Plugins`** en la especificación de la ventana de Configuración.
2. **5 Hallazgos `ALTO` (`QA-002` a `QA-006`):** Requieren resolución obligatoria antes de pasar al Hito 1 (errores aritméticos en el 100 % de los totales de la matriz de decisión de `ADR-003`, contradicción interna sobre `CsWinRT` y vacío de renderizado UI para plugins out-of-process en `ARCHITECTURE_PROPOSAL.md`, umbrales contradictorios de RAM/CPU para el gate Go/No-Go, lagunas técnicas + fallo Win32 en `WM_INPUTLANGCHANGE`, y subestimación de carga de píxeles en 4K @ 200 % DPI + sombra para Spike S1).
3. **5 Hallazgos `MEDIO` (`QA-007` a `QA-011`)** y **1 Hallazgo `BAJO` (`QA-012`)** documentados para saneamiento y planificación.

**Condición exacta de desbloqueo (Fase 5 — Revalidación QA):** Resolver íntegramente `QA-001` (`CRÍTICO`) y `QA-002`..`QA-006` (`ALTO`) —recomendándose sanear simultáneamente `QA-007`..`QA-011` (`MEDIO`)— y someter los documentos corregidos a una segunda pasada de verificación por el Agente 5.

---

## 2. Resumen de Cumplimiento

### 2.1 Verificación de Reglas de Ejecución y Cero Código Fuente

| Control Obligatorio | Resultado | Evidencia Verificada |
| :--- | :---: | :--- |
| Existencia exacta de los 15 documentos obligatorios en `docs/` | **PASS** | Verificado vía inspección recursiva del directorio `./`: exactamente 15 archivos `.md` en `docs/`. |
| Cero código fuente de aplicación (`.cs`, `.csproj`, `.sln`, `src/`, etc.) | **PASS** | 0 archivos de código fuente ni proyectos creados; solo existen bloques conceptuales de contratos dentro de Markdown. |
| Respeto al 100 % de las Decisiones Inamovibles (`IMM-01`..`IMM-08`) | **PASS** | Plataforma exclusiva Windows 11 (`IMM-01`), diseño *clean-room* (`IMM-02`), paridad + ampliaciones (`IMM-03`), 100 % gratuito (`IMM-04`), licencia OSI (`IMM-05`), cero telemetría (`IMM-06`), sin cuentas/servidores (`IMM-07`), local-first (`IMM-08`) respetados en los 15 documentos. |
| Alineación de Máquina de 8 Estados | **PASS** | Nombres idénticos en `UI_UX_SPECIFICATION.md`, `ARCHITECTURE_PROPOSAL.md`, `REQUIREMENTS.md`, `FEATURE_MATRIX.md` y `DECISIONS.md` (`HiddenFullscreen`, `IdleDocked`, `IdleActiveCompact`, `HudOverlay`, `HoverPreview`, `DragDropTarget`, `ExpandedPanel`, `PinnedExpanded`). |
| Alineación de `INetworkPolicyGateway`, Política Zero-Hook Caps Lock y Licencia (`ADR-011`) | **PASS** | Consistentes en todos los documentos (con observación menor en `QA-010` sobre TLS 1.3 vs 1.2/loopback y en `QA-012` sobre redacción histórica). |
| Estructura de 8 columnas en `FEATURE_MATRIX.md` sin datos inventados | **PASS** | Las 7 categorías (`A`–`G`) usan exactamente las 8 columnas obligatorias y etiquetan `[NO VERIFICADO]` cuando falta evidencia pública (ver refinamiento menor en `QA-009`). |
| Cobertura de competidores en `COMPETITOR_ANALYSIS.md` | **PASS** | Cubre QNotch, V-Notch, dos repositorios "Dynamic Notch" desambiguados (`Aaravdalal/DynamicNotch`, `Venu`), DynamicWin, Atoll, Pillar, GhostyNav, Islet, Ripple, FluentFlyout, ModernFlyouts, Notchify, NotchPixel y contrastes macOS con los 8 campos obligatorios. |
| Desacoplamiento `Widgets` ↔ `Notch` en `ARCHITECTURE_PROPOSAL.md` | **PASS CON OBS.** | El DAG acíclico garantiza que `Widgets` y `Notch` no se referencian mutuamente, pero presenta contradicciones de frontera `CsWinRT`, puertos faltantes y vacío de UI para plugins out-of-process (`QA-003`). |

### 2.2 Estado Individual de los 15 Documentos Obligatorios

| # | Documento | Estado QA | Hallazgos Asociados |
| :-: | :--- | :---: | :--- |
| 1 | `MASTER_PLAN.md` | **OBSERVADO** | `QA-001` (declara resuelto alineamiento UX), `QA-004` (RAM ≤ 55 MB vs Spike S1 ≤ 65 MB) |
| 2 | `PROJECT_RULES.md` | **CONFORME** | Sin hallazgos |
| 3 | `REQUIREMENTS.md` | **OBSERVADO** | `QA-004`, `QA-005` (`WM_INPUTLANGCHANGE`), `QA-009` (duplicidad `C04`/`EXT-005`, falta cámara) |
| 4 | `FEATURE_MATRIX.md` | **OBSERVADO** | `QA-008` (Hito 3 vs Hito 4 mezclador), `QA-009` (etiquetado ampliaciones), `QA-010` |
| 5 | `NOTCH_FUNCTIONAL_RESEARCH.md` | **OBSERVADO** | `QA-005` (§6 menciona *temperaturas* sin advertir conflicto `asInvoker`/drivers kernel) |
| 6 | `COMPETITOR_ANALYSIS.md` | **OBSERVADO** | `QA-004` (§5 propone `< 50 MB RAM` / `< 0.5 % CPU` frente a 55–65 MB del resto) |
| 7 | `UI_UX_SPECIFICATION.md` | **BLOQUEADO (`CRÍTICO`)** | `QA-001` (**CRÍTICO**: residuos WinUI 3 + faltan pestañas Privacidad/Plugins), `QA-006`, `QA-012` |
| 8 | `TECHNICAL_RESEARCH.md` | **OBSERVADO (`ALTO`)** | `QA-002` (5/5 totales ponderados erróneos), `QA-004`, `QA-005` (lagunas técnicas), `QA-006` |
| 9 | `ARCHITECTURE_PROPOSAL.md` | **OBSERVADO (`ALTO`)** | `QA-003` (`CsWinRT`, puertos, plugins IPC), `QA-004`, `QA-007`, `QA-008` (TTL 1800 vs 1600), `QA-010`, `QA-011` (`file:///`), `QA-012` |
| 10 | `SECURITY_AND_PRIVACY.md` | **OBSERVADO** | `QA-007` (esquema `plugin.json` y `sha256` auto-declarado), `QA-009` (L16 espejo cámara), `QA-010`, `QA-012` |
| 11 | `RISK_REGISTER.md` | **OBSERVADO** | `QA-006` (cálculo `RISK-001` 4K/200% + sombra) |
| 12 | `MILESTONES.md` | **OBSERVADO** | `QA-004` (Spike S1 ≤ 65 MB vs salida Hito 1 ≤ 55 MB), `QA-008` (Hito 4 mezclador) |
| 13 | `DECISIONS.md` | **OBSERVADO (`ALTO`)** | `QA-002` (`ADR-003` repite puntuaciones erróneas), `QA-003` (`ADR-012` UI plugins Fase 2) |
| 14 | `TEST_STRATEGY.md` | **OBSERVADO** | `QA-004` (umbral ambiguo `≤ 55–65 MB`), `QA-006` (p99 frametime explícito) |
| 15 | `OPEN_SOURCE_LICENSE.md` | **CONFORME CON OBS. MENOR** | `QA-012` (redacción previa a `ADR-003` en §3.1 L69 y URLs raíz en §5) |

### 2.3 Verificación Muestral Independiente de Fuentes Externas

Se ejecutaron **6 consultas independientes de verificación externa** (`search_web`) sobre afirmaciones críticas:

| Afirmación Auditada | Documento Fuente | Resultado Verificación Externa |
| :--- | :--- | :---: |
| **.NET 10 LTS:** lanzado 11 nov 2025, fin de soporte 14 nov 2028 | `TECHNICAL_RESEARCH.md` §2.1 | **CONFIRMADO** |
| **Windows App SDK 1.8 / 2.0:** 1.8 lanzado 9 sep 2025; 2.0 lanzado 29 abr 2026 | `TECHNICAL_RESEARCH.md` §3.1 | **CONFIRMADO** |
| **WinUI 3 transparencia por píxel:** issues `#1247`, `#7276` y `#11134` en `microsoft-ui-xaml` sin `AllowsTransparency` nativo | `TECHNICAL_RESEARCH.md` §3.1 | **CONFIRMADO** |
| **Windows 11 24H2 Wi-Fi:** `wlanapi.dll` / `netsh wlan` devuelven `ERROR_ACCESS_DENIED` sin permiso de Ubicación (incluso como Admin) | `TECHNICAL_RESEARCH.md` §4.8 | **CONFIRMADO** |
| **Competidores:** `ModernFlyouts` archivado el 15 nov 2025; `Somafet/qnotch` lanzado el 10 nov 2026 en MS Store; `w0otdev/V-Notch` y `referencia-externa` (freemium propietario) existen con características descritas | `NOTCH_FUNCTIONAL_RESEARCH.md`, `COMPETITOR_ANALYSIS.md` | **CONFIRMADO** |
| **WPF .NET 10 Fluent Theme (`ThemeMode`):** existe nativamente en .NET 10, pero **NO incluye control nativo `NavigationView`** | `TECHNICAL_RESEARCH.md` §3.1 vs `UI_UX_SPECIFICATION.md` §6.1 | **CONFIRMADO** (refuta `NavigationView` en `UI_UX_SPECIFICATION.md` L393 → `QA-001`) |

*Conclusión epistémica:* **No se detectaron fuentes fabricadas ni alucinaciones fácticas.** Las afirmaciones verificadas externamente son reales y precisas.

---

## 3. Registro Detallado de Hallazgos (`QA-001` – `QA-012`)

### Resumen por Severidad

| Severidad | Cantidad | IDs | Efecto sobre Hito 0 / Hito 1 |
| :--- | :---: | :--- | :--- |
| **CRÍTICO** | **1** | `QA-001` | **Bloquea el cierre de Hito 0** |
| **ALTO** | **5** | `QA-002`, `QA-003`, `QA-004`, `QA-005`, `QA-006` | **Requiere solución obligatoria antes del Hito 1** |
| **MEDIO** | **5** | `QA-007`, `QA-008`, `QA-009`, `QA-010`, `QA-011` | **Debe planificarse / corregirse en consolidación** |
| **BAJO** | **1** | `QA-012` | **Mejora opcional / higiene editorial** |

---

### Hallazgos `CRÍTICO` (Bloquean Cierre de Hito 0)

#### `QA-001` — Contradicciones normativas residuales de WinUI 3 en `UI_UX_SPECIFICATION.md` frente al stack WPF `.NET 10` (`ADR-003`/`ADR-004`) y omisión de pestañas obligatorias en Configuración
- **Severidad:** **CRÍTICO**
- **Documentos afectados:**
  - `UI_UX_SPECIFICATION.md` (§1.3 L46, §2.3 L101, §3.1 L135–136, §3.2 L153, §4.2 L217, §4.4 L238, §5.2 L327, §6.1 L393, §6.2 L411–419)
  - `MASTER_PLAN.md` (§6 punto 3, L94)
  - Contrasta con `TECHNICAL_RESEARCH.md` (§3.1, §4.2), `DECISIONS.md` (`ADR-003`, `ADR-004`), `SECURITY_AND_PRIVACY.md` (§3.3 L104) y `ARCHITECTURE_PROPOSAL.md` (§2.2 L84)
- **Descripción exacta del problema:**
  Aunque `MASTER_PLAN.md` §6 punto 3 afirma que el alineamiento UI Stack ↔ UX está *"Resuelto"*, `UI_UX_SPECIFICATION.md` conserva **contradicciones directas y normativas con WPF `.NET 10`**:
  1. **Hit-testing contradictorio (§5.2 L327):** Especifica literalmente `WM_NCHITTEST devolviendo HTTRANSPARENT o InputNonClientPointerSource / regiones WinUI exactas`. `TECHNICAL_RESEARCH.md` §3.1 descartó WinUI 3 precisamente porque `HTTRANSPARENT` rompe hover/UIA y `InputNonClientPointerSource` solo acepta `RectInt32[]` (incapaz de modelar curvas cóncavas), mientras WPF `AllowsTransparency="True"` realiza click-through por alfa=0 de forma nativa.
  2. **Control inexistente en WPF + omisión de pantallas obligatorias de seguridad (§6.1 L393):** Prescribe `barra de navegación lateral NavigationView` (control de WinUI 3 **inexistente de forma nativa en WPF `.NET 10` Fluent Theme**) y enumera únicamente 6 pestañas (*General, Apariencia, Comportamiento y Monitores, Widgets, Atajos, Acerca de*), **omitiendo las dos secciones obligatorias exigidas por otros documentos del Hito 0**: **`Privacidad y Red`** (donde vive el *Network Transparency Log* en `SECURITY_AND_PRIVACY.md` §3.3 L104) y **`Plugins`** (gestión de permisos/carga en `ARCHITECTURE_PROPOSAL.md` §2.2 L84 y §4.3).
  3. **Recursos XAML de WinUI 3 (§6.2 L411–419):** La tabla normativa de tipografía se titula `Recurso WinUI / Estilo` y exige `CaptionTextBlockStyle`, `BodyTextBlockStyle`, `BodyLargeStrongTextBlockStyle` y `SubtitleTextBlockStyle`, claves que no existen en WPF `.NET 10` (cuyos estilos Fluent se definen vía `ThemeMode` y estilos propios en `OpenNotch.UI`).
  4. **Contradicción interna sobre Acrylic / Blur (§1.3 L46, §3.1 L135–136, §3.2 L153 vs L142 y `ADR-004`):** Las tablas y reglas prescriben `Acrylic esmerilado`, `Blur Gaussiano σ = 24 dip` y `TintLuminosityOpacity` (propiedad exclusiva de `AcrylicBrush` de WinUI 3) como norma general del notch, contradiciendo el bloque de alineación en L142 y `ADR-004` (que establecen vidrio translúcido vectorial sin blur real de fondo en `Docked Notch` cóncavo para v1).
  5. **Referencias residuales a WinUI Composition (§4.2 L217, §4.4 L238, §2.3 L101):** La columna de tabla se titula `WinUI Composition (ζ / T)` y L238 advierte sobre `Microsoft.UI.Composition` en lugar de advertir explícitamente sobre `SpringAnimator` / `CompositionTarget.Rendering` en WPF.
- **Acción correctiva exigida:**
  Reconciliar íntegramente `UI_UX_SPECIFICATION.md` con `ADR-003` y `ADR-004`: (a) reescribir §5.2 L327 hacia el modelo WPF `AllowsTransparency="True"` (click-through nativo en alfa=0) y hit-testing geométrico solo como referencia del Plan B; (b) sustituir `NavigationView` en §6.1 L393 por navegación lateral propia en WPF Fluent Theme `.NET 10` e incluir explícitamente las pestañas **`Privacidad y Red`** y **`Plugins`**; (c) migrar la tabla de tipografía §6.2 a tokens propios de `OpenNotch.UI` sobre WPF `.NET 10`; (d) alinear §1.3, §3.1 y §3.2 con `ADR-004` diferenciando claramente *Vidrio Translúcido Vectorial (v1 Docked)* vs *Acrylic DWM / Blur GPU (Floating / Plan B)* sin exigir propiedades WinUI 3; y (e) actualizar encabezados de §4.2 y nota de §4.4 a `SpringAnimator` WPF.

---

### Hallazgos `ALTO` (Requieren Solución Antes del Hito 1)

#### `QA-002` — Errores aritméticos en las 5 puntuaciones ponderadas de la Matriz de Decisión de Framework UI (`ADR-003`)
- **Severidad:** **ALTO**
- **Documentos afectados:** `TECHNICAL_RESEARCH.md` (§3.2 L106–116), `DECISIONS.md` (`ADR-003` L47)
- **Descripción exacta del problema:**
  Al recalcular las puntuaciones ponderadas con los pesos declarados (`20 %, 18 %, 12 %, 15 %, 12 %, 8 %, 15 %`, suma = `100 %`), **los 5 totales reportados son matemáticamente incorrectos**:

  | Candidato | Reportado en Doc | Cálculo Exacto Verificado | Desviación |
  | :--- | :---: | :---: | :---: |
  | **WPF (.NET 10) Especializado** | `4.58` | **`4.615`** (`4.62`) | `-0.035` |
  | **WinUI 3 (WinAppSDK 1.8/2.0)** | `2.51` | **`2.575`** (`2.58`) | `-0.065` |
  | **Avalonia UI (.NET 10)** | `3.95` | **`3.960`** (`3.96`) | `-0.010` |
  | **Híbrido DirectComp + WinUI 3** | `4.23` | **`4.315`** (`4.32`) | `-0.085` |
  | **WebView2 / Electron** | `2.46` | **`2.575`** (`2.58`) | `-0.115` |

  Aunque el orden de la decisión principal no se altera (`WPF 4.62 > Híbrido 4.32 > Avalonia 3.96 > WinUI 3 = Electron 2.58`), un registro auditable de decisiones técnicas (`ADR-003`) no puede basarse en una tabla con el 100 % de sus sumas mal calculadas.
- **Acción correctiva exigida:** Corregir los 5 totales ponderados en `TECHNICAL_RESEARCH.md` §3.2 y sincronizar las cifras en `DECISIONS.md` (`ADR-003` L47).

#### `QA-003` — Contradicción interna sobre `CsWinRT`, puertos faltantes y vacío de renderizado UI para Plugins Out-of-Process en `ARCHITECTURE_PROPOSAL.md`
- **Severidad:** **ALTO**
- **Documentos afectados:** `ARCHITECTURE_PROPOSAL.md` (§2.1 L58, §2.2 L73–84, §3.2 L225–231, §3.3 L256–264, §4), `DECISIONS.md` (`ADR-005`, `ADR-012`), `SECURITY_AND_PRIVACY.md` (§6.2 L224–229), `TEST_STRATEGY.md` (§1.2 L28–29)
- **Descripción exacta del problema:**
  1. **Contradicción directa en §2.2 L76 vs L77:** L76 declara que `OpenNotch.Windows` es el *"Único hogar de `CsWin32` y `CsWinRT`"*, pero L77 asigna a `OpenNotch.Media` el TFM `net10.0-windows10.0.22621.0` y acceso directo a `GlobalSystemMediaTransportControlsSessionManager` (WinRT / `CsWinRT`). Adicionalmente, `OpenNotch.Plugins` (L80) omite listar `UI` y `Widgets` en su columna de `Dependencias Prohibidas` pese a ser Headless.
  2. **Vacío arquitectónico de UI para Plugins (Headless SDK vs Fase 2 Out-of-Process):** `OpenNotch.PluginSdk` es `net10.0` (Headless, prohíbe WPF) y §2.1 afirma que los plugins *"solo referencian `OpenNotch.PluginSdk`"*. Sin embargo, `IWidgetViewRegistry.RegisterTemplate(..., Func<TViewModel, object> viewFactory)` (L227) devuelve `object` pensado para vistas WPF in-process. Esto genera dos incompatibilidades: (a) un plugin visual en Fase 1 necesitaría referenciar WPF (rompiendo el aislamiento Headless y el Plan B), y (b) **es técnicamente imposible serializar `UIElement`/vistas WPF a través de Named Pipes/JSON-RPC en la Fase 2 (`OpenNotch.PluginHost.exe`)**, sin que ni `ARCHITECTURE_PROPOSAL.md` ni `ADR-012` definan cómo renderizarán UI los plugins out-of-process.
  3. **Puertos de contrato y módulos faltantes:** Dado que `OpenNotch.Notch` y `OpenNotch.Settings` prohíben referenciar `OpenNotch.Windows` y declarar `DllImport`/`LibraryImport`, requieren un puerto explícito en `OpenNotch.Core` (ej. `IWindowInteropService` que opere sobre `nint hwnd` para `WS_EX_*`, `WDA_EXCLUDEFROMCAPTURE`, `DWMWA_SYSTEMBACKDROP_TYPE`, `SetWindowPos` y topología multi-monitor), hoy ausente de §3. Asimismo, la tabla de responsabilidades §2.2 omite asignar explícitamente a sus proyectos varios requisitos comprometidos en `REQUIREMENTS.md`: **Portapapeles**, **Smart OCR**, **Clima**, **Quick Math/Divisas**, **Prayer Times**, **IA/Traductor**, **Monitor de rendimiento**, **Quick Actions**, **Mezclador por app** y **CLI / Named Pipes IPC**.
- **Acción correctiva exigida:**
  (1) Rectificar §2.2 L76–77 (establecer `CsWin32` exclusivo en `OpenNotch.Windows`, y o bien confinar `CsWinRT` a `Windows`+`Media` explícitamente, o mover el adaptador WinRT SMTC a `OpenNotch.Windows`) y añadir `UI, Widgets` a las dependencias prohibidas de `OpenNotch.Plugins`. (2) Definir explícitamente en §4 y `ADR-012` el modelo de UI para plugins (recomendado: contratos declarativos de datos/plantillas de tarjeta en `PluginSdk` compatibles desde Fase 1 con Plan B y con IPC JSON-RPC en Fase 2; o documentar explícitamente la frontera SDK v1 WPF vs v2 declarativo). (3) Incorporar el puerto `IWindowInteropService` (y puertos faltantes de dominio) y mapear el 100 % de las funciones de `REQUIREMENTS.md` en la tabla de los 13 proyectos.

#### `QA-004` — Inconsistencia de presupuestos de RAM y CPU entre documentos (conflicto en Gate Go/No-Go del Hito 1)
- **Severidad:** **ALTO**
- **Documentos afectados:** `COMPETITOR_ANALYSIS.md` (§5 L186), `ARCHITECTURE_PROPOSAL.md` (§1.3 L36–37), `MASTER_PLAN.md` (§3 L48), `MILESTONES.md` (§1 L25, §2 L47 y L66), `TECHNICAL_RESEARCH.md` (§5 L266), `REQUIREMENTS.md` (§4 L96), `TEST_STRATEGY.md` (§2 L48)
- **Descripción exacta del problema:**
  El presupuesto de RAM en reposo carece de un umbral único verificable:
  - `COMPETITOR_ANALYSIS.md` §5 L186: **`< 50 MB RAM` y `< 0.5 % CPU`** (*"requisito de diseño crítico"*).
  - `MASTER_PLAN.md` L48, `ARCHITECTURE_PROPOSAL.md` L36, `MILESTONES.md` L25 y L66 (salida de Hito 1): **`≤ 55 MB RAM`**.
  - `REQUIREMENTS.md` L96 y `TEST_STRATEGY.md` L48 (`B-01`): **`≤ 55–65 MB`** (un rango ambiguo impide decidir PASS/FAIL de forma determinista).
  - `MILESTONES.md` L47 (Spike S1 Go/No-Go) y `TECHNICAL_RESEARCH.md` L266: **`≤ 65 MB RAM`** / **`< 65 MB RAM`**.
  En consecuencia, una medición empírica de `58 MB` aprobaría el Spike S1 (`≤ 65 MB`) pero **suspendería** el criterio de salida del Hito 1 (`≤ 55 MB`).
- **Acción correctiva exigida:**
  Estandarizar en los 7 documentos una regla uniforme de dos niveles sin ambigüedad: **Meta de diseño (`Target`: ≤ 55 MB RAM, < 0.5 % CPU en reposo)** y **Umbral bloqueante de aceptación (`Hard Gate PASS/FAIL`: ≤ 65 MB RAM, < 1.0 % CPU en reposo)**, reflejándolo de forma idéntica en `MILESTONES.md` (Spike S1 y salida de Hito 1), `REQUIREMENTS.md` y `TEST_STRATEGY.md`.

#### `QA-005` — Fallo técnico Win32 en detección de idioma de teclado (`WM_INPUTLANGCHANGE`), omisión de SQLite/OCR/System Monitor en `TECHNICAL_RESEARCH.md` y conflicto de "temperaturas" con `asInvoker`
- **Severidad:** **ALTO**
- **Documentos afectados:** `TECHNICAL_RESEARCH.md` (§4), `ARCHITECTURE_PROPOSAL.md` (§2.2 L75), `REQUIREMENTS.md` (`REQ-FUNC-C03/C05/C06`, `REQ-FUNC-E06`, `REQ-EXT-001/002`), `FEATURE_MATRIX.md` (§C, §E, §G), `NOTCH_FUNCTIONAL_RESEARCH.md` (§6 L184)
- **Descripción exacta del problema:**
  1. **API Win32 errónea para Idioma de Teclado (`REQUIREMENTS.md` `REQ-FUNC-E06` L63):** Especifica `WM_INPUTLANGCHANGE` para mostrar el HUD de cambio de idioma de teclado. En Windows, **`WM_INPUTLANGCHANGE` solo se envía a la ventana que posee actualmente el foco de entrada**, por lo que una ventana overlay con `WS_EX_NOACTIVATE` **nunca lo recibirá** cuando el usuario cambie de idioma en otra app (`Win+Space` / `Alt+Shift`). Para detectarlo sin hook global se requiere consultar `GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), ...))` (o integración TSF/polling ligero acoplado a `SetWinEventHook`), mecanismo que `TECHNICAL_RESEARCH.md` §4.10 omitió investigar.
  2. **Persistencia SQLite (`data.db`) ausente del diseño técnico:** `REQUIREMENTS.md`, `FEATURE_MATRIX.md` y `SECURITY_AND_PRIVACY.md` exigen `data.db` (SQLite), pero ni `TECHNICAL_RESEARCH.md` ni `ARCHITECTURE_PROPOSAL.md` (§2.2 `OpenNotch.Infrastructure`) evalúan o mencionan el proveedor SQLite (`Microsoft.Data.Sqlite` + `SQLitePCLRaw.bundle_e_sqlite3`), su licencia, WAL mode ni su impacto en huella binaria/RAM.
  3. **Brecha de investigación técnica y conflicto de temperaturas:** `TECHNICAL_RESEARCH.md` §4 no investiga las APIs ni permisos de **Smart OCR** (captura de región DPI-aware + `Windows.Media.Ocr.OcrEngine`) ni del **Monitor de rendimiento** (PDH / `NtQuerySystemInformation` / DXGI bajo `asInvoker`). Además, **`NOTCH_FUNCTIONAL_RESEARCH.md` §6 L184 incluye *"temperaturas"* (CPU/GPU)** como ampliación de Open Notch sin advertir que leer sensores de temperatura de CPU en Windows 11 suele requerir drivers de kernel elevados (tipo `WinRing0`, bloqueados por HVCI/Defender y prohibidos por `REQ-PRIV-005` `asInvoker`).
- **Acción correctiva exigida:**
  (1) Corregir `REQ-FUNC-E06` en `REQUIREMENTS.md` y documentar en `TECHNICAL_RESEARCH.md` §4.10 el mecanismo real sin foco (`GetForegroundWindow` + `GetKeyboardLayout`). (2) Añadir en `TECHNICAL_RESEARCH.md` y `ARCHITECTURE_PROPOSAL.md` (`OpenNotch.Infrastructure`) la decisión sobre **SQLite** (`Microsoft.Data.Sqlite` MIT + `SQLitePCLRaw` Apache-2.0, modo WAL), **Smart OCR** (`Windows.Media.Ocr` + captura de pantalla sin elevación) y **métricas de sistema** sin privilegios elevados. (3) Aclarar en `NOTCH_FUNCTIONAL_RESEARCH.md` §6 L184 que las temperaturas de CPU quedan excluidas del núcleo `asInvoker` (sin drivers kernel).

#### `QA-006` — Subestimación del área de píxeles en `UpdateLayeredWindow` con `DropShadowEffect` en 4K @ 200 % DPI dentro de `ADR-003` / Spike S1
- **Severidad:** **ALTO**
- **Documentos afectados:** `TECHNICAL_RESEARCH.md` (§3.1 L85, §5 L264–266), `UI_UX_SPECIFICATION.md` (§3.3 L170–176), `RISK_REGISTER.md` (`RISK-001` L14), `TEST_STRATEGY.md` (§2 L50)
- **Descripción exacta del problema:**
  `TECHNICAL_RESEARCH.md` §3.1 L85 defiende la viabilidad de WPF `AllowsTransparency="True"` estimando un área máxima de `~640 × 312 dip (~0.20 MP a 100 % DPI, más margen de sombra)`. Sin embargo, `UI_UX_SPECIFICATION.md` §3.3 L170–176 especifica una sombra compuesta con blur de `42 dip` y desplazamiento vertical `18 dip` (`DropShadowEffect`), lo que extiende la ventana real a ~`768 × 376 dip`. En el escenario exigido por el propio Spike S1 (**4K @ 200 % DPI**), eso equivale a **`1536 × 752 px ≈ 1.15 MP`** (~4.6 MB/frame; ~660 MB/s a 144 Hz en transferencia `GPU → CPU → GPU`), casi **6× superior** al cálculo citado, agravado por el coste de rasterización del `DropShadowEffect` legacy de WPF durante animaciones continuas. Además, el criterio de aceptación de Spike S1 y `B-03` dice *"0 dropped frames perceptibles"* sin fijar el presupuesto exacto de *frame time p99* por tasa de refresco.
- **Acción correctiva exigida:**
  Actualizar la estimación de área en `TECHNICAL_RESEARCH.md` §3.1 L85 con el caso real 4K @ 200 % DPI + margen de sombra; añadir en el diseño de **Spike S1** la comparación explícita de `DropShadowEffect` vs sombra vectorial/pre-renderizada congelada (o simplificada durante el morphing); y fijar umbrales objetivos de *frame time p99* (`≤ 16.6 ms` @ 60 Hz, `≤ 8.3 ms` @ 120 Hz, `≤ 6.9 ms` @ 144 Hz, `≤ 4.1 ms` @ 240 Hz) en `TECHNICAL_RESEARCH.md` §5, `MILESTONES.md` y `TEST_STRATEGY.md` `B-03`.

---

### Hallazgos `MEDIO` (Deben Planificarse / Sanearse en Consolidación)

#### `QA-007` — Esquema incompatible de `plugin.json`, nombres de contexto SDK divergentes y `sha256` auto-declarado sin valor criptográfico
- **Severidad:** **MEDIO**
- **Documentos afectados:** `ARCHITECTURE_PROPOSAL.md` (§3.2 L220, §4.1 L379–393, §4.3 L401), `SECURITY_AND_PRIVACY.md` (§6.2 L224)
- **Descripción exacta del problema:**
  - `ARCHITECTURE_PROPOSAL.md` define `plugin.json` con `schemaVersion`, `name`, `sdkVersion`, `entryAssembly`, `entryType` y permisos `"network:allowlist:..."` / `"storage:plugin-scoped"`; en cambio, `SECURITY_AND_PRIVACY.md` exige `author`, `sourceUrl`, `license`, `sha256` y permisos `"ui.widget"`, `"media.read"`, `"network.hosts:[...]"`, `"storage.pluginLocal"`.
  - La interfaz de contexto inyectada se nombra `WidgetContext` en `ARCHITECTURE_PROPOSAL.md` L220 y `IOpenNotchPluginContext` en `SECURITY_AND_PRIVACY.md` L224.
  - Declarar `"sha256"` dentro del propio `plugin.json` empaquetado junto al plugin no protege contra manipulación (un atacante modifica el DLL y su hash en el mismo manifiesto); la verificación SHA-256 solo es válida contra un índice externo curado o archivo `.sha256` provisto fuera del paquete.
- **Acción correctiva exigida:** Unificar un único esquema canónico de `plugin.json`, la sintaxis de permisos y el nombre de interfaz de contexto entre ambos documentos, y trasladar la validación `sha256` exclusivamente al catálogo/índice externo o flujo de instalación verificado.

#### `QA-008` — Contradicción interna de TTL de HUD (`1800 ms` vs `1600 ms`) y conflicto de hito para el Mezclador por Aplicación (`Hito 3` vs `Hito 4`)
- **Severidad:** **MEDIO**
- **Documentos afectados:** `ARCHITECTURE_PROPOSAL.md` (§3.4 Escenario 2 L339 vs L344), `FEATURE_MATRIX.md` (§G L99), `MILESTONES.md` (§1 L28)
- **Descripción exacta del problema:**
  1. En `ARCHITECTURE_PROPOSAL.md` §3.4 Escenario 2, L339 envía `PushTransientHudAsync(VolumeHud, TTL=1800ms)` mientras que 5 líneas más abajo L344 indica `Al vencer TTL (1600ms)` (siendo `1600 ms` el valor normativo de `UI_UX_SPECIFICATION.md` §4.2 L224 y §5.1 L274–275).
  2. `FEATURE_MATRIX.md` §G L99 ubica **Control de aplicaciones (mezclador por app)** en **`Hito 3`**, mientras `MILESTONES.md` §1 L28 lo programa en **`Hito 4`**.
- **Acción correctiva exigida:** Unificar el TTL del diagrama a `1600ms` en `ARCHITECTURE_PROPOSAL.md` L339 y armonizar el hito del mezclador por aplicación entre `FEATURE_MATRIX.md` y `MILESTONES.md`.

#### `QA-009` — Desalineación en frontera Paridad una utilidad comercial de notch vs Ampliaciones Open Notch y omisión del Espejo de Cámara en `REQUIREMENTS.md`
- **Severidad:** **MEDIO**
- **Documentos afectados:** `REQUIREMENTS.md` (`REQ-FUNC-C04/C05`, `REQ-FUNC-E04/E05`, `REQ-EXT-005`), `FEATURE_MATRIX.md` (§C L45–46, §E L72–73, §G L103), `NOTCH_FUNCTIONAL_RESEARCH.md` (§6 L182–184), `SECURITY_AND_PRIVACY.md` (§1 L16)
- **Descripción exacta del problema:**
  1. **Duplicidad:** *Temporizadores múltiples y alarmas* está duplicado en `REQUIREMENTS.md` tanto en paridad (`REQ-FUNC-C04`) como en ampliaciones (`REQ-EXT-005`).
  2. **Clasificación inconsistente:** *Notas rápidas locales* (`REQ-FUNC-C05`), *Wi-Fi* (`REQ-FUNC-E04`) y *Bluetooth / batería de auriculares* (`REQ-FUNC-E05`) están clasificados en `NOTCH_FUNCTIONAL_RESEARCH.md` §6 como ampliaciones propias de Open Notch (`[NO VERIFICADO]` en una utilidad comercial de notch), pero en `REQUIREMENTS.md` se listan bajo la sección de paridad base (y `Wi-Fi`/`Bluetooth` carecen de la etiqueta `[AMPLIACIÓN OPEN NOTCH]` en `FEATURE_MATRIX.md` §E).
  3. **Requisito huérfano:** *Espejo rápido de cámara local* aparece en `FEATURE_MATRIX.md` §G L103 (`Hito 5+`), `MILESTONES.md` Hito 6 L30 y `SECURITY_AND_PRIVACY.md` §1 L16 (donde se describe erróneamente como *"funcionalidad principal"*), pero **no existe ningún requisito en `REQUIREMENTS.md`**.
- **Acción correctiva exigida:** Eliminar la duplicidad `C04`/`EXT-005`, marcar consistentemente `Notas rápidas`, `Wi-Fi` y `Bluetooth Battery` como ampliaciones, añadir el requisito opcional futuro del espejo de cámara en `REQUIREMENTS.md` §3, y corregir `SECURITY_AND_PRIVACY.md` §1 L16 para no presentarlo como función principal v1.

#### `QA-010` — Divergencia en política TLS (`TLS 1.3` exclusivo vs `TLS 1.2` + `loopback`) y ambigüedad del estado inicial del Portapapeles
- **Severidad:** **MEDIO**
- **Documentos afectados:** `ARCHITECTURE_PROPOSAL.md` (§1.4 L45), `SECURITY_AND_PRIVACY.md` (§3.4 L111, §4.3 L155), `REQUIREMENTS.md` (`REQ-EXT-001` L82), `FEATURE_MATRIX.md` (§G L97)
- **Descripción exacta del problema:**
  1. `ARCHITECTURE_PROPOSAL.md` §1.4 L45 dice que `INetworkPolicyGateway` *"fuerza HTTPS/TLS 1.3"*, lo que rompería endpoints TLS 1.2 y la excepción explícita de `http://127.0.0.1` / `localhost` para Ollama definida en `SECURITY_AND_PRIVACY.md` §3.4 L111.
  2. `SECURITY_AND_PRIVACY.md` §4.3 L155 redacta *"Desactivado o en RAM por defecto"*, dejando indefinido el estado por defecto del historial de portapapeles frente a `REQUIREMENTS.md` y `FEATURE_MATRIX.md` (que asumen RAM volátil por defecto).
- **Acción correctiva exigida:** Alinear `ARCHITECTURE_PROPOSAL.md` §1.4 L45 con `TLS 1.3 preferente (mínimo TLS 1.2) + excepción loopback IA local`, y fijar un único estado inicial inequívoco para el monitor de portapapeles en todos los documentos.

#### `QA-011` — Enlaces locales absolutos `file:///C:/Users/...` en `ARCHITECTURE_PROPOSAL.md`
- **Severidad:** **MEDIO**
- **Documentos afectados:** `ARCHITECTURE_PROPOSAL.md` (L7, L24, L440)
- **Descripción exacta del problema:**
  Se utilizan rutas locales absolutas (`docs/TECHNICAL_RESEARCH.md`) en lugar de enlaces relativos (`TECHNICAL_RESEARCH.md`), lo que rompe la navegación en cualquier otro equipo o repositorio remoto GitHub y filtra un nombre de usuario local del entorno de desarrollo.
- **Acción correctiva exigida:** Sustituir las 3 ocurrencias por enlaces relativos `[TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md)`.

---

### Hallazgos `BAJO` (Mejoras Opcionales / Refinamiento)

#### `QA-012` — Inconsistencias editoriales menores en nombres de archivos/carpetas, API de Battery Saver y granularidad de URLs de fuentes
- **Severidad:** **BAJO**
- **Documentos afectados:** `UI_UX_SPECIFICATION.md` (§4.4 L247, §6.2 L419), `ARCHITECTURE_PROPOSAL.md` (§2.2 L80), `OPEN_SOURCE_LICENSE.md` (§3.1 L69, §5 L139–140), `SECURITY_AND_PRIVACY.md` (§9 L291–303)
- **Descripción exacta del problema:**
  1. `THIRD_PARTY_NOTICES.md` en `UI_UX_SPECIFICATION.md` L419 vs `THIRD-PARTY-NOTICES.md` en `OPEN_SOURCE_LICENSE.md`, `RISK_REGISTER.md` y `TEST_STRATEGY.md`.
  2. `%LocalAppData%\OpenNotch\plugins` (minúscula) en `ARCHITECTURE_PROPOSAL.md` L80 vs `Plugins\` en §4.1 y `SECURITY_AND_PRIVACY.md`.
  3. `UI_UX_SPECIFICATION.md` L247 referencia `SYSTEM_POWER_STATUS.SystemStatusFlag == 1` en vez del mecanismo por eventos `PowerManager.EnergySaverStatus` + `GUID_POWER_SAVING_STATUS` definido en `TECHNICAL_RESEARCH.md` §4.7.
  4. `OPEN_SOURCE_LICENSE.md` §3.1 L69 conserva la frase *"Tanto si el Hito 0 decide usar WPF como WinUI 3"*, anterior a la consolidación de `ADR-003`.
  5. Las citas de Microsoft Learn en `SECURITY_AND_PRIVACY.md` §9 y `OPEN_SOURCE_LICENSE.md` §5 enlazan el dominio genérico `https://learn.microsoft.com/` en lugar de deep-links específicos.
- **Acción correctiva exigida:** Normalizar nombres (`THIRD-PARTY-NOTICES.md`, `Plugins\`), unificar la referencia a `GUID_POWER_SAVING_STATUS`, actualizar L69 a `ADR-003` y sustituir URLs raíz por deep-links oficiales cuando se revisen esos documentos.

---

## 4. Evaluación Crítica de Decisiones Arquitectónicas y Viabilidad Técnica

### 4.1 Evaluación de `ADR-003` (WPF `.NET 10` en Modo Dual Especializado + Plan B)
- **¿Está técnicamente justificada la elección?** **Sí, sólidamente** en lo estratégico y empírico. La verificación independiente confirma que: (a) WinUI 3 sigue sin soporte oficial de transparencia por píxel (`#1247`, `#7276`, `#11134`) y sufre fricciones reales con `WS_EX_NOACTIVATE` y geometrías cóncavas; (b) los competidores Windows más ligeros en producción (QNotch ~42 MB / 0.08 % CPU, GhostyNav ~27 MB, Atoll) utilizan precisamente **C# / WPF sobre .NET 10**; y (c) el modo dual (overlay `AllowsTransparency="True"` + Settings `AllowsTransparency="False"` con WPF Fluent Theme `.NET 10` + Mica DWM cargado bajo demanda) evita duplicar runtimes.
- **¿Están adecuadamente acotados sus riesgos reales?** **Parcialmente (requiere ajustes de `QA-001`, `QA-002` y `QA-006`).**
  1. **`UpdateLayeredWindow` (`RISK-001`):** Acotar la ventana y desuscribir `CompositionTarget.Rendering` en reposo son decisiones correctas, y condicionar la ratificación al **Spike S1** en 4K 120–240 Hz HDR con Plan B tras `INotchSurface` es una gobernanza excelente. No obstante, debe corregirse la subestimación de píxeles en 4K @ 200 % DPI + `DropShadowEffect` (`QA-006`) y endurecer los criterios p99 de frametime.
  2. **Ausencia de blur Gaussiano real en `Docked Notch` cóncavo (`RISK-002` / `ADR-004`):** La estrategia honesta (OLED sólido por defecto + vidrio translúcido vectorial limpio en v1, sin hacks DWM defectuosos) es técnicamente sensata y evita artefactos visuales, pero `UI_UX_SPECIFICATION.md` debe dejar de prometer simultáneamente `Blur Gaussiano σ = 24 dip` / `TintLuminosityOpacity` (`QA-001`).
  3. **Plan B desacoplado (`INotchSurface`):** Para que el Plan B (Avalonia / DirectComposition) sea verdaderamente viable sin reescribir widgets, es indispensable resolver `QA-003` (no acoplar `OpenNotch.PluginSdk` ni `IWidgetViewRegistry` a `UIElement` de WPF si se busca independencia de host y migración a Fase 2 IPC).

### 4.2 Evaluación del Resto de Decisiones Clave (`ADR-002`, `ADR-005`–`ADR-012`)
- **`ADR-002` (.NET 10 LTS + R2R + CsWin32/CsWinRT):** Bien justificada (soporte hasta 14 nov 2028 verificado; descarte de NativeAOT por compatibilidad `AssemblyLoadContext` y WPF es correcto).
- **`ADR-007` y `ADR-008` (Offline-by-Default + `INetworkPolicyGateway` + Zero-Hook Caps Lock):** Excelentes decisiones de diseño que diferencian claramente a Open Notch frente a una utilidad comercial de notch y eliminan el principal vector de falsos positivos AV/EDR. Requieren únicamente corregir la API de idioma de teclado (`QA-005`) y la política TLS loopback (`QA-010`).
- **`ADR-009` (Empaquetado Dual + SignPath + Degradación Elegante):** Realista y madura; reconoce correctamente la barrera de Package Identity para `UserNotificationListener` y `StartupTask` sin sacrificar la versión portable.
- **`ADR-011` (`MPL-2.0` + `Apache-2.0` SDK + DCO 1.1):** Análisis legal equilibrado, honesto en sus trade-offs (MS Store, copyleft por archivo vs GPL-3.0, exclusión de `Ms-PL`), correctamente dejado pendiente de confirmación expresa del propietario.
- **`ADR-012` (Plugins en Dos Fases):** Muy acertado reconocer explícitamente que `AssemblyLoadContext` no es un sandbox en .NET moderno; debe cerrarse la brecha de renderizado UI en Fase 2 IPC (`QA-003`) y unificar `plugin.json` (`QA-007`).

---

## 5. Fuentes de Verificación Independiente del Auditor

Todas las verificaciones externas fueron ejecutadas de forma independiente por el Agente 5 el `2026-12-06`:

1. **Microsoft .NET Support Policy (`.NET 10 LTS`):** Confirmación de lanzamiento el `11 de noviembre de 2025` y fin de soporte LTS el `14 de noviembre de 2028`.
2. **Microsoft Windows App SDK Release Channels (`1.8` / `2.0`):** Confirmación de lanzamiento de `1.8` el `9 de septiembre de 2025` y `2.0` el `29 de abril de 2026` (adopción de SemVer).
3. **GitHub `microsoft/microsoft-ui-xaml` (`#1247`, `#7276`, `#11134`):** Confirmación de los issues oficiales sobre ausencia de transparencia por píxel nativa equivalente a `AllowsTransparency` en WinUI 3.
4. **Microsoft Learn — WPF Fluent Theme & `ThemeMode` en `.NET 9 / .NET 10`:** Confirmación de soporte nativo de `ThemeMode` y controles Fluent ampliados en `.NET 10`, así como de la **ausencia de un control nativo `NavigationView`** en WPF estándar.
5. **Microsoft / Documentación técnica Windows 11 24H2 (`wlanapi.h` / `ERROR_ACCESS_DENIED`):** Confirmación del bloqueo de SSIDs/BSSIDs tras el permiso de Servicios de Ubicación en Windows 11 24H2+, incluso bajo privilegios de Administrador.
6. **GitHub & Microsoft Store (`ModernFlyouts`, `Somafet/qnotch`, `w0otdev/V-Notch`, `referencia-externa`):** Confirmación del archivo oficial de `ModernFlyouts` el `15 de noviembre de 2025`, del lanzamiento de `QNotch` en Microsoft Store el `10 de noviembre de 2026`, de la existencia y stack de `V-Notch` y del modelo freemium propietario (no open source) de `una utilidad comercial de notch` (`referencia-externa`).

---

## 6. Revalidación Independiente (Pasada 2 — 2026-12-06)

Tras la remediación ejecutada por el Agente 0 en Fase 5, el Agente 5 realizó una **segunda auditoría independiente directa sobre los archivos en disco**, combinando inspección recursiva del workspace, barrido sistemático de patrones residuales (17 expresiones regulares sobre los 15 documentos) y lectura directa línea por línea de todas las secciones modificadas.

### 6.1 Verificación de Integridad del Workspace y Ausencia de Regresiones
- **Estructura obligatoria (`PASS`):** Exactamente los **15 documentos obligatorios** en `./docs\` (+ `QA_AUDIT_REPORT.md`). **0 archivos de código fuente** (`.cs`, `.csproj`, `.sln`, `src/`).
- **Barrido de patrones residuales (`PASS`):** `0` ocurrencias de `CaptionTextBlockStyle`, `BodyTextBlockStyle`, `file:///`, `THIRD_PARTY_NOTICES`, `1800ms`, `4.58`, `2.51`, `4.23`, `2.46`, `WidgetContext`, `SystemStatusFlag`, `55–65 MB` / `55-65 MB`. Las únicas menciones restantes de `NavigationView`, `InputNonClientPointerSource`, `TintLuminosityOpacity` y `WM_INPUTLANGCHANGE` corresponden estrictamente a **explicaciones explícitas de descarte** (por qué NO se usan en Open Notch) o a notas bibliográficas históricas.

### 6.2 Tabla de Cierre Verificado de Hallazgos (`QA-001` – `QA-012`)

| ID | Severidad Original | Estado Pasada 2 | Evidencia Verificada Directamente en Disco |
| :-: | :---: | :---: | :--- |
| **`QA-001`** | **CRÍTICO** | **CERRADO** | `UI_UX_SPECIFICATION.md` reconciliado íntegramente con WPF `.NET 10` (`ADR-003`/`ADR-004`): §1.3 L46, §2.3 L101, §3.1 L128–140 (vidrio vectorial v1 `alpha ≥ 0.84/0.90` vs Floating/Plan B GPU), §4.2 L211 (`SpringAnimator`), §4.4 L232/241 (`CompositionTarget.Rendering` y `GUID_POWER_SAVING_STATUS`), §5.2 L321 (click-through nativo alfa=0), §6.1 L387 (navegación lateral WPF propia + **8 secciones obligatorias incluyendo `Privacidad y Red` y `Plugins`**) y §6.2 L405–413 (tokens propios `OpenNotch.UI`). |
| **`QA-002`** | **ALTO** | **CERRADO** | Los 5 totales ponderados corregidos matemáticamente y sincronizados en `TECHNICAL_RESEARCH.md` §3.2 L115 y `DECISIONS.md` `ADR-003` L47 (`WPF 4.62 [4.615]`, `Híbrido 4.32 [4.315]`, `Avalonia 3.96 [3.960]`, `WinUI 3 2.58 [2.575]`, `Electron 2.58 [2.575]`). |
| **`QA-003`** | **ALTO** | **CERRADO** | `ARCHITECTURE_PROPOSAL.md` §2.2 L73–85, §3.2–3.3 y `DECISIONS.md` `ADR-012` L116–118: frontera `CsWin32` (exclusivo `Windows`) vs `CsWinRT` (`Windows` + excepción única SMTC en `Media`) aclarada; `UI, Widgets` añadidos a dependencias prohibidas de `Plugins` (L80) y `Windows` a prohibidas de `Notch` (L82); puertos `IWindowInteropService` + 5 puertos de dominio definidos (§3.3 L264–288) y 100 % de funciones mapeadas en §2.2; modelo de UI declarativa serializable **`WidgetPresentationModel` / `IDeclarativePluginWidget`** definido desde Fase 1 (compatible con Headless, Plan B y Fase 2 JSON-RPC). |
| **`QA-004`** | **ALTO** | **CERRADO** | Presupuesto uniforme de dos niveles verificado en los 7+ documentos (`MASTER_PLAN.md`, `COMPETITOR_ANALYSIS.md`, `ARCHITECTURE_PROPOSAL.md`, `MILESTONES.md`, `TECHNICAL_RESEARCH.md`, `REQUIREMENTS.md`, `TEST_STRATEGY.md`, `DECISIONS.md`, `FEATURE_MATRIX.md`): **Target (`≤ 55 MB RAM`, `< 0.5 % CPU`)** vs **Hard Gate PASS/FAIL (`≤ 65 MB RAM`, `< 1.0 % CPU`)**. |
| **`QA-005`** | **ALTO** | **CERRADO** | `REQUIREMENTS.md` `REQ-FUNC-E06` L63, `FEATURE_MATRIX.md` L74 y `TECHNICAL_RESEARCH.md` §4.10 L231 corregidos a `GetForegroundWindow()` + `GetWindowThreadProcessId` + `GetKeyboardLayout(threadId)`; añadido §4.13 en `TECHNICAL_RESEARCH.md` (SQLite `Microsoft.Data.Sqlite` MIT + `SQLitePCLRaw` Apache-2.0 WAL, `Windows.Media.Ocr`, métricas CPU/RAM/GPU/Red `asInvoker` excluyendo drivers kernel de temperaturas CPU) y actualizado `NOTCH_FUNCTIONAL_RESEARCH.md` §6 L184. |
| **`QA-006`** | **ALTO** | **CERRADO** | Cálculo real `~1.15 MP` (4K @ 200 % DPI + sombra) incorporado en `TECHNICAL_RESEARCH.md` §3.1 L85, §5 L287, `RISK_REGISTER.md` `RISK-001` L14 y `MILESTONES.md` L45; evaluación *9-slice* pre-renderizada congelada (`Freeze()`) vs `DropShadowEffect` añadida en `UI_UX_SPECIFICATION.md` §3.3 L164 y Spike S1; umbrales bloqueantes de *frame time p99* (`≤ 16.6 / 8.3 / 6.9 / 4.1 ms`) fijados en `TECHNICAL_RESEARCH.md` L291, `MILESTONES.md` L47 y `TEST_STRATEGY.md` `B-03` L50. |
| **`QA-007`** | **MEDIO** | **CERRADO** | Esquema canónico único `plugin.json` (`schemaVersion`, `id`, `name`, `version`, `author`, `sourceUrl`, `license`, `sdkVersion`, `entryAssembly`, `entryType`, `uiMode`, `permissions`), interfaz `IOpenNotchPluginContext` y verificación `sha256` externa unificados entre `ARCHITECTURE_PROPOSAL.md` §4.1 L401–422 y `SECURITY_AND_PRIVACY.md` §6.2 L224. |
| **`QA-008`** | **MEDIO** | **CERRADO** | `ARCHITECTURE_PROPOSAL.md` §3.4 L363 y L368 alineados en `TTL=1600ms`; `FEATURE_MATRIX.md` §G L99 y `MILESTONES.md` §1 L28 alineados en **Hito 4** para el Mezclador por Aplicación. |
| **`QA-009`** | **MEDIO** | **CERRADO** | Eliminada duplicidad en `REQUIREMENTS.md` (`REQ-FUNC-C04` ahora es Utilidades rápidas; ampliaciones en `REQ-EXT-005` temporizadores, `REQ-EXT-008` notas rápidas y `REQ-EXT-009` espejo de cámara futuro opcional); `Wi-Fi` y `Bluetooth Battery` etiquetados `[AMPLIACIÓN OPEN NOTCH]` en `REQUIREMENTS.md` y `FEATURE_MATRIX.md`; aclarado `SECURITY_AND_PRIVACY.md` §1 L16. |
| **`QA-010`** | **MEDIO** | **CERRADO** | `ARCHITECTURE_PROPOSAL.md` §1.4 L45 alineado con `SECURITY_AND_PRIVACY.md` §3.4 L111 (`TLS 1.3 preferente, mínimo TLS 1.2` + excepción `loopback` Ollama); `SECURITY_AND_PRIVACY.md` §4.3 L155 fijado inequívocamente en **RAM volátil por defecto** (SQLite opt-in). |
| **`QA-011`** | **MEDIO** | **CERRADO** | 0 ocurrencias de `file:///` en los 15 documentos; `ARCHITECTURE_PROPOSAL.md` L7, L24 y L469 usan enlaces relativos portables `[TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md)`. |
| **`QA-012`** | **BAJO** | **CERRADO PARCIAL (OBS. EDITORIAL NO BLOQUEANTE)** | Corregidos 4/5 subpuntos (`THIRD-PARTY-NOTICES.md`, `Plugins\`, `GUID_POWER_SAVING_STATUS`, `OPEN_SOURCE_LICENSE.md` §3.1 L69). Permanecen únicamente dos detalles cosméticos `BAJO` no bloqueantes (ver §6.3). |

### 6.3 Observaciones Residuales Menores (`BAJO` — No Bloqueantes)
1. **Granularidad de URLs en bibliografía (`QA-012` subpunto 5):** `SECURITY_AND_PRIVACY.md` §9 (L291–303) y `OPEN_SOURCE_LICENSE.md` §5 (L139–140) conservan enlaces al dominio raíz `https://learn.microsoft.com/` en lugar de deep-links específicos. *(Mejora editorial opcional).*
2. **Etiqueta cosmética en tabla de contraste:** `UI_UX_SPECIFICATION.md` §3.2 L152–154 conserva el paréntesis `(Acrylic)` en la columna *Contraste Mínimo Garantizado* (`≥ 11.2:1 (Acrylic)`), aunque los encabezados de columna ya se actualizaron a `Translúcido Oscuro` / `Translúcido Claro`. *(Cosmético, sin ambigüedad técnica).*

### 6.4 Conclusión de Auditoría y Autorización de Cierre de Hito 0
- **Veredicto Independiente Final:** **`APROBADO CON OBSERVACIONES`** (`0 CRÍTICO`, `0 ALTO`, `0 MEDIO`, únicamente 2 notas editoriales `BAJO` no bloqueantes).
- **Decisión de Gobernanza (`PROJECT_RULES.md` §4):** **Se levanta el bloqueo del Hito 0.** El conjunto de los 15 documentos cumple todos los requisitos de completitud, consistencia interdocumental, rigor epistémico, privacidad, seguridad, arquitectura modular y viabilidad técnica. El Agente 0 queda habilitado para avanzar a la **Fase 6** (actualizar `MASTER_PLAN.md` a estado cerrado de Hito 0, presentar el informe ejecutivo de 8 puntos al propietario y **detenerse en el Stop Gate** esperando autorización expresa y confirmación de licencia `ADR-011` antes de iniciar el Hito 1).

---

## 7. Auditoría Final de Producto v1.0 — Hitos 1–10 (Agente 10 — QA / Independent Auditor)

> **Fecha de auditoría:** 2026-12-06  
> **Auditor:** Agente 10 — QA / Independent Auditor (Independencia Total)  
> **Alcance:** Verificación empírica en disco y en vivo de la solución completa `OpenNotch.sln` (13 proyectos `src\` + 4 proyectos `tests\`), ejecución real de pruebas en `Release x64`, auditoría NuGet y estática, ejecución en vivo de `OpenNotch.exe --smoke-test` con monitorización TCP, y contraste honesto código real vs `FEATURE_MATRIX.md`.  
> **Informes complementarios generados:** [`TEST_RESULTS.md`](TEST_RESULTS.md) y [`SECURITY_AUDIT.md`](SECURITY_AUDIT.md).

### 7.1 Veredicto Independiente de Producto v1.0

> ### VEREDICTO INDEPENDIENTE v1.0 (HITOS 1–10): **APROBADO CON CONDICIONES (APTO PARA `v1.0.0-rc.1` — BLOQUEADO PARA GA `v1.0.0` HASTA RESOLVER O ACOTAR EXPLÍCITAMENTE `QA-101`, `QA-102` y `QA-103`)**
>
> - **Resumen de hallazgos reales:** **`0 CRÍTICO`**, **`3 ALTO`**, **`5 MEDIO`**, **`3 BAJO`**.
> - **Base sólida verificada empíricamente:** Compilación `Release x64` con `0` errores, **`37/37` pruebas automatizadas en verde**, **`0` vulnerabilidades NuGet** en los 17 proyectos, **`0` telemetría / `0` `WH_KEYBOARD_LL` / `asInvoker`**, y smoke test en vivo `OpenNotch.exe --smoke-test` con `ExitCode = 0`, `OutboundRequests = 0`, **`0` conexiones TCP**, `Surfaces = 1` y **`PrivateRamMb = 52.40 MB`** (cumple simultáneamente el **Target `≤ 55 MB`** y el **Hard Gate `≤ 65 MB`**).
> - **Por qué NO se aprueba incondicionalmente para GA `v1.0.0`:** La inspección directa del código fuente descubrió **3 brechas `ALTO`** reales que deben corregirse antes de etiquetar una release estable `v1.0.0`: (1) `--plugin-host` (Fase 2) es un stub `Shutdown(0)` y la UI/gestor etiqueta erróneamente plugins `out-of-process` como `OutOfProcessIpc` ejecutándolos in-process (`QA-101`); (2) `PluginManager` nunca registra hosts en `NetworkPolicyGateway.RegisterPluginAllowedHosts`, rompiendo el tráfico legítimo de plugins con `network.hosts:*` (`QA-102`); y (3) `SqliteDataStore` (`data.db`) no es consumido por los servicios de dominio (que escriben JSON separados), haciendo que *"Borrar todos los datos locales"* deje intactos en disco `tasks.json`, `notes.json`, `alarms.json`, `hydration.json` y `lyrics_cache\` (`QA-103`).

---

### 7.2 Matriz Honesta de Cobertura Funcional Real vs `FEATURE_MATRIX.md`

| Categoría | Funcionalidad | Estado Real en Código (`src\`) | Evidencia / Limitación Honesta |
| :--- | :--- | :---: | :--- |
| **A. Dynamic Notch** | Docked cóncavo, Minimal Pill, Floating Pill, máquina de 8 estados, `SpringAnimator`, 4 pestañas, Status Ring, mascota Lumen | **Implementado** | `NotchWindow.xaml.cs`, `NotchGeometryBuilder.cs`, `NotchStateMachine.cs`, `SpringAnimator.cs`, `PreBakedShadowVisual.cs`. 4 tests unitarios de estado; 0 FPS en reposo (Spike S1). |
| **B. Multimedia** | SMTC play/pausa/ant/sig, carátulas con backoff 150 ms, barra de progreso interpolada + seek debounce 300 ms, multi-reproductor, LRCLIB opt-in + parser LRC | **Implementado** | `SmtcMediaSessionProvider.cs`, `LrclibLyricsProvider.cs`, `LrcParser.cs`, `MediaLyricsView.xaml`. Caché de letras usa JSON en `lyrics_cache\` en vez de SQLite (`QA-103`). |
| **C. Productividad** | Pomodoro, Hidratación, Tareas + `.ics`, Multi-timer/Cronómetro/Alarmas, Notas Markdown, Prayer Times offline, Quick Math/Divisas, Clima Open-Meteo (2 decimales), IA Ollama/BYOK | **Implementado** | Servicios completos en `OpenNotch.Productivity` y `TodayProductivityView.xaml`. Persistencia de tareas/notas/alarmas/hidratación en JSON separados en vez de `data.db` (`QA-103`). |
| **C. Productividad** | Smart OCR offline (`Windows.Media.Ocr`) | **Parcial (`QA-104`)** | `OcrService.cs` funciona offline con `Windows.Media.Ocr`, pero **no existe selector interactivo de región** y los ViewModels pasan `SystemParameters.PrimaryScreenWidth/Height` (DIPs lógicos) a `BitBlt` físico (recorte en DPI > 100 %). |
| **D. File Shelf** | Drag & Drop al notch, `ReferenceOnly` + `TempCopy` con cuota/TTL, Drag-out (`DoDragDrop`), miniaturas Shell, defensa UNC/`..`/`ReparsePoint` | **Implementado** | `FileShelfService.cs`, `ShelfClipboardView.xaml.cs` (`DoDragDrop`), `SystemIntegrationProvider.cs` (`IShellItemImageFactory`). Falta test automatizado de symlink real (`QA-106`). |
| **E. Windows 11** | Volumen WASAPI, Brillo WMI + DDC/CI, Batería + Energy Saver, Wi-Fi degradable 24H2+, Bluetooth batería PnP, Caps/Num/Layout sin `WH_KEYBOARD_LL`, Fullscreen por monitor, Inicio automático | **Implementado** | `SystemIntegrationProvider.cs`, `HotKeyService.cs`, `WindowInteropService.cs`, `ShellLifecycleMonitor.cs`, `AutoStartService.cs` (`StartupTask` packaged / `HKCU\...\Run` portable). Obs.: `ShellLifecycleMonitor.RegisterOwnWindowHandle` no se invoca desde `NotchHost` (`QA-105`). |
| **E. Windows 11** | Notificaciones de Windows (`UserNotificationListener`) | **Implementado (requiere Package Identity)** | `NotificationProvider.cs` + `PackageIdentityService.cs`: chequea `HasPackageIdentity`, aplica enmascarado OTP/2FA y **degrada limpiamente sin excepciones en modo unpackaged/portable** (verificado en Spike S4). |
| **F. Personalización** | 4 modos visuales WCAG, Tab-Safe, exportación/importación JSON, 8 secciones en `SettingsWindow` (incl. `Privacidad y Red` y `Plugins`) + Onboarding | **Implementado con obs.** | `SettingsWindow.xaml`, `OnboardingWindow.xaml`, `JsonSettingsStore.cs`. **Brechas:** atajos globales y `EnableLocalIpcOptIn` solo se aplican al arrancar (no en caliente), `FollowCursor` no tiene disparador que llame a `NotifyCursorMonitorChanged` (`QA-105`), y `ImportProfileAsync` no filtra `ApprovedPluginIds` (`QA-108`). |
| **G. Ampliaciones** | Portapapeles avanzado + filtro contraseñas (`V-03`) | **Implementado con obs.** | `ClipboardService.cs` cumple `V-03` antes de leer payload. **Brechas:** `PersistToDiskOptIn` no está cableado a SQLite (`QA-103`) y `CopyEntryToClipboard` solo copia texto, no imágenes ni archivos (`QA-107`). |
| **G. Ampliaciones** | Monitor de rendimiento `asInvoker`, Mezclador por app (`IAudioSessionManager2`), Quick Actions (`WDA_EXCLUDEFROMCAPTURE`, Awake, Mute Mic) | **Implementado** | `SystemMetricsProvider.cs`, `SystemIntegrationProvider.cs`, `SystemControlView.xaml`. |
| **G. Ampliaciones** | CLI / Named Pipes (`OpenNotch.exe notify`) | **Implementado con obs.** | `NamedPipeIpcServer.cs` (`CurrentUserOnly`), `App.xaml.cs:48-56` y test de integración PASS. Toggle en Settings requiere reinicio (`QA-105`). |
| **G. Ampliaciones** | Sistema de Plugins (Fase 1 ALC / Fase 2 `--plugin-host`) | **Parcial (`QA-101`, `QA-102`)** | Fase 1 (`PluginLoadContext`, `PluginStaticScanner`, SHA-256, *circuit breaker*, almacenamiento confinado) implementada, pero **red de plugins rota por `RegisterPluginAllowedHosts` sin invocar (`QA-102`)** y **Fase 2 `--plugin-host` es un stub `Shutdown(0)` (`QA-101`)**. |
| **G. Opcional futuro** | Espejo rápido de cámara local (`REQ-EXT-009`) | **No implementado (diferido)** | Correctamente marcado como `Futuro (Hito 5+)` en `FEATURE_MATRIX.md` §G; 0 referencias a `MediaCapture`. |

---

### 7.3 Registro Detallado de Hallazgos de Auditoría v1.0 (`QA-101` – `QA-111`)

#### Hallazgos `ALTO` (Recomendados como Bloqueantes para GA `v1.0.0`)

1. **`QA-101` (`ALTO`) — `--plugin-host` (Fase 2 Out-of-Process) es un stub vacío y `ExecutionMode` induce a error:**
   - **Evidencia:** `src\OpenNotch.App\App.xaml.cs:58-63` ejecuta `Shutdown(0); return;` inmediatamente al recibir `--plugin-host`. `OutOfProcessPluginClient` y `OutOfProcessPluginWidgetProxy` (`src\OpenNotch.Plugins\OutOfProcessPluginProtocol.cs`) nunca son instanciados. Sin embargo, `PluginManager.cs:321-323` asigna `ExecutionMode = "OutOfProcessIpc"` cuando `manifest.UiMode == "out-of-process"`, mientras `LoadPluginLockedAsync` (L421–482) carga el ensamblado igualmente **dentro del proceso anfitrión** (`PluginLoadContext`).
   - **Acción correctiva:** Para v1.0, o bien implementar el loop real del worker `--plugin-host` + lanzamiento de proceso hijo, o bien rechazar/etiquetar honestamente `InProcessAlc (Fase 2 diferida a v1.1)` sin simular ejecución `OutOfProcessIpc`.

2. **`QA-102` (`ALTO`) — `NetworkPolicyGateway.RegisterPluginAllowedHosts` nunca se invoca desde `PluginManager`:**
   - **Evidencia:** `NetworkPolicyGateway.cs:76` define `RegisterPluginAllowedHosts` (no expuesto en `INetworkPolicyGateway`) y `IsPluginHostAllowed` (L466–485) valida contra `_pluginHostAllowlists`. `PluginManager.cs:589-597` crea `ScopedPluginNetworkClient` con los hosts del manifiesto, pero nunca los registra en el gateway.
   - **Impacto:** Aunque falla de forma segura (*fail-closed*), **100 % de las peticiones HTTP de plugins aprobados con `network.hosts:<host>` son bloqueadas con `BlockedHostNotAllowlisted`**.
   - **Acción correctiva:** Exponer el registro/desregistro de hosts permitidos en el puerto adecuado (o invocarlo al cargar/descargar el plugin) y añadir test de integración de `ScopedPluginNetworkClient` + `NetworkPolicyGateway`.

3. **`QA-103` (`ALTO`) — Persistencia fragmentada (SQLite `data.db` sin uso real) y borrado incompleto en *"Borrar todos los datos locales"*:**
   - **Evidencia:** `SqliteDataStore.cs` crea 10 tablas en `data.db`, pero `ISqliteDataStore` solo se referencia en `App.xaml.cs:107,421` (`InitializeAsync` y `ClearAllLocalDataAsync`). En la práctica, `TaskCalendarService` escribe `tasks.json`, `QuickNotesService` escribe `notes.json`, `TimerAlarmService` escribe `alarms.json`, `HydrationService` escribe `hydration.json`, `FileShelfService` escribe `file_shelf.json`, `LrclibLyricsProvider` escribe `lyrics_cache\*.json`, y `ClipboardService` ignora `ClipboardSettings.PersistToDiskOptIn`. Como consecuencia directa, `onClearAllData` (`App.xaml.cs:433-438`) **no elimina `tasks.json`, `notes.json`, `alarms.json`, `hydration.json` ni `lyrics_cache\`**.
   - **Acción correctiva:** Garantizar que `onClearAllData` elimine íntegramente todos los ficheros de datos/caché de `%LocalAppData%\OpenNotch\` (incluyendo los JSON y `lyrics_cache\`) y unificar progresivamente la persistencia sobre `ISqliteDataStore` (o eliminar tablas muertas y el toggle inoperativo `PersistToDiskOptIn`).

#### Hallazgos `MEDIO`

4. **`QA-104` (`MEDIO`) — Smart OCR sin selector interactivo de región y desajuste DIP vs píxeles físicos:** `SystemControlViewModel.cs:558-560` y `TodayProductivityViewModel.cs:925-928` invocan `RecognizeScreenRegionAsync(0, 0, width, height)` usando `SystemParameters.PrimaryScreenWidth/Height` (DIPs lógicos) en lugar de píxeles físicos y sin overlay de selección de área. En pantallas al 150–200 % DPI solo captura una fracción superior izquierda de la pantalla.
5. **`QA-105` (`MEDIO`) — Controles de configuración que no reaccionan en caliente y código huérfano:** Cambiar atajos en Settings no llama de nuevo a `HotKeyService.RegisterHotKey` (`App.xaml.cs:131` solo se ejecuta al iniciar); activar/desactivar `EnableLocalIpcOptIn` no arranca/detiene `NamedPipeIpcServer` en vivo (`App.xaml.cs:139`); `NotchHost.NotifyCursorMonitorChanged` (necesario para `MultiMonitorStrategy.FollowCursor`) y `ShellLifecycleMonitor.RegisterOwnWindowHandle` nunca se llaman; `EnableUpdateCheckOptIn` carece de servicio cliente que consulte `api.github.com`.
6. **`QA-106` (`MEDIO`) — Lagunas de cobertura de pruebas automatizadas:** Ver [`TEST_RESULTS.md`](TEST_RESULTS.md) §4 (sin tests automatizados para `ClipboardService` `V-03`, symlinks reales `ReparsePoint` `V-08`, ciclo de vida/circuit-breaker de `PluginManager`, `PluginStaticScanner`, `LocalFileLoggerProvider.SanitizeMessage` ni `LrclibLyricsProvider.IsPrivateOrLocalPath`).
7. **`QA-107` (`MEDIO`) — `ClipboardService.CopyEntryToClipboard` solo restaura texto:** `ClipboardService.cs:359` retorna sin actuar si `entry.FullText` es nulo/vacío, por lo que imágenes (`CfDib`) capturadas en el historial no pueden volverse a copiar al portapapeles.
8. **`QA-108` (`MEDIO`) — `JsonSettingsStore.ImportProfileAsync` sin saneamiento de campos sensibles de seguridad:** Importar un perfil `.json` externo (`JsonSettingsStore.cs:166-172`) sobrescribe `ApprovedPluginIds`, `Privacy.StrictOfflineMode` y `RemoteAiEndpoint` sin limpiar plugins aprobados ni pedir confirmación al usuario.

#### Hallazgos `BAJO`

9. **`QA-109` (`BAJO`) — Higiene de compilación y metadatos:** 20 warnings en build Release (`WFO0003`, `CA1873`, `CA1001`, `CA1305`), `app.manifest` con `version="0.1.0.0"` en lugar de `1.0.0.0`, directorios `OpenNotch_SmokeTest_*` no limpiados en `%TEMP%`, y `docs/PROGRESS.md` aún desactualizado en `0.1.0-alpha (Hito 1)`.
10. **`QA-110` (`BAJO`) — Limitación de plataforma Windows 11 para Package Identity:** `UserNotificationListener` y `StartupTask` requieren empaquetado MSIX/Sparse firmado; en modo unpackaged/portable el producto degrada limpiamente y con mensajes honestos (verificado en vivo).
11. **`QA-111` (`BAJO`) — Verificaciones manuales pre-release pendientes:** Prueba extendida de 15 minutos con Wireshark/ProcMon (`V-01`/`V-02`), verificación visual `WDA_EXCLUDEFROMCAPTURE` en OBS/Snipping Tool (`V-06`), y medición empírica del Spike S1 en hardware físico **4K @ 120–240 Hz HDR** (hasta ahora medido en `1920×1080 @ 120 % DPI`).

### 7.4 Conclusión y Criterio de Desbloqueo para GA `v1.0.0`

Open Notch demuestra una **arquitectura limpia y verificada**, una **postura de privacidad/seguridad excepcional en el núcleo** (`0` telemetría, `0` CVEs, `0` `WH_KEYBOARD_LL`, `0` tráfico TCP en vivo, `52.40 MB` de RAM privada dentro del Target `≤ 55 MB`) y una implementación funcional amplia. Para pasar de **`v1.0.0-rc.1`** a **GA `v1.0.0`**, el Agente 10 recomienda como **condición de cierre**:
1. Resolver **`QA-103`** (borrado completo real en `onClearAllData` + coherencia de `PersistToDiskOptIn`/SQLite).
2. Resolver **`QA-101`** y **`QA-102`** (retirar etiqueta engañosa `OutOfProcessIpc` mientras `--plugin-host` sea stub de Fase 2, y registrar hosts de plugins en `NetworkPolicyGateway`).
3. Priorizar en la misma pasada **`QA-104`** (coordenadas físicas en OCR + selector de región) y **`QA-105`** (recarga en caliente de atajos/IPC), además de ampliar la suite de pruebas (`QA-106`) con tests automatizados para `V-03` y symlinks reales `V-08`.
