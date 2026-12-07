# Especificación UI/UX — Proyecto Open Notch

> **Fase:** Hito 0 — Investigación completa y definición técnica  
> **Responsable:** Agente 2 — UI/UX Research  
> **Alcance:** Sistema de diseño, geometría, materiales, física de movimiento, máquina de estados, arquitectura de paneles/widgets y adaptación multi-resolución/multi-monitor para **Open Notch** **exclusivamente en Windows 11** (`IMM-01`).
> **Alineación tecnológica:** Consolidado con la decisión de stack de [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) y [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) (**WPF sobre .NET 10 LTS en Modo Dual Especializado** + interop nativo `CsWin32`/`CsWinRT`, con Plan B desacoplado tras `INotchSurface`).

## Convención de Etiquetas Epistémicas

Todo el documento distingue explícitamente el origen y estatus de cada afirmación o especificación mediante tres etiquetas normativas:

- **`[HECHO]`** — Aspecto visual, funcional o técnico verificado directamente en la ficha oficial de **una utilidad comercial de notch** (Microsoft Store / landing page / changelog), en la documentación oficial de **Microsoft Learn (Windows 11 Fluent Design System 2 / WinUI 3 / Win32)** o en estándares públicos (**W3C WCAG**, **MIT Fluent System Icons**). Incluye referencia a la sección de fuentes.
- **`[HIPÓTESIS]`** — Estimación cuantitativa (dimensiones en DIPs, radios de curvatura, tiempos de retardo o proporciones) inferida por observación visual, ergonomía de escritorio Windows y patrones de mercado cuando **una utilidad comercial de notch** no publica especificaciones numéricas exactas.
- **`[PROPUESTA]`** — Decisión de diseño original, normativa y vinculante para **Open Notch**, diseñada bajo disciplina *Clean-Room UX* (100 % libre de assets, shaders o propiedad intelectual de utilidades comerciales de notch).

---

## 1. Filosofía Visual y Principios de Originalidad (Clean-Room UX)

### 1.1. Objetivo de experiencia: Familiaridad ergonómica, identidad 100 % propia

`[HECHO]` **una utilidad comercial de notch** popularizó en Windows 10/11 una experiencia inspirada en *Dynamic Island*: una píldora interactiva anclada en el borde superior central de la pantalla que permanece discreta en reposo (píldora mínima o anillo de estado) y se expande con fluidez al pasar el cursor, recibir notificaciones o interactuar con música con letras sincronizadas, File Shelf, portapapeles, Pomodoro y utilidades rápidas, ocultándose automáticamente en pantalla completa *(Fuentes [1], [2], [3])*.

`[PROPUESTA]` **Open Notch** persigue el mismo estándar de **calma, respuesta táctil-visual inmediata y utilidad sin fricción**, pero construye su identidad desde cero como un **componente nativo de Windows 11 Fluent Design System 2**. El principio rector es:

> **"Hardware-grade precision, Windows-native soul."**  
> El notch debe sentirse como si Microsoft hubiera diseñado una extensión orgánica de la barra de sistema de Windows 11, nunca como un port literal de macOS/iOS ni como un clon visual de utilidades comerciales de notch.

### 1.2. Matriz de Deslinde de Propiedad Intelectual (Clean-Room UX)

`[PROPUESTA]` Para garantizar cumplimiento estricto de propiedad intelectual y evitar cualquier riesgo de infracción de derechos de autor o *trade dress*, se establecen los siguientes límites infranqueables:

| Categoría | Permitido (Patrón funcional / ergonómico estándar) | Prohibido (Activos o expresión protegida) | Especificación Original de Open Notch |
| :--- | :--- | :--- | :--- |
| **Concepto e interacción** | Superficie flotante/anclada en borde superior central que se expande por hover/clic/arrastre (`[HECHO]` patrón común en la industria desktop). | Copiar nombres propios de marca (*una utilidad comercial de notch*, *Ask una utilidad comercial de notch*), textos de marketing o estructura de planes de pago. | Marca propia **Open Notch**, 100 % open-source, lenguaje de microcopy neutro y técnico en español/inglés. |
| **Geometría del contenedor** | Silueta en cápsula/notch con transición suave de ancho y alto. | Replicar curvas, proporciones o SVG de marca exacta de utilidades comerciales de notch. | Geometría paramétrica generada en tiempo real por código (superelipse $G^2$ y fillets inversos tangentes parametrizados). |
| **Materiales y shaders** | Uso de efecto translúcido esmerilado y sombras suaves. | Extraer o reimplementar shaders propietarios o texturas de ruido de utilidades comerciales de notch. | En el overlay del notch: superficie **Obsidian / OLED** y vidrio translúcido por composición vectorial WPF (con blur GPU nativo reservado a modo Floating rectangular o Plan B DirectComposition/Skia); en Configuración: **Mica real** de Windows 11 vía DWM + WPF Fluent Theme (.NET 10). |
| **Tipografía e iconografía** | Jerarquía tipográfica legible y glifos minimalistas. | Copiar paquetes de iconos propietarios o fuentes con licencia cerrada. | **Segoe UI Variable** (nativa de Windows 11) + **Segoe Fluent Icons** (OS) y **Fluent System Icons** (licencia MIT oficial de Microsoft). |
| **Compañero / Mascota opcional** | Presencia opcional de un indicador vivo/lúdico dentro del notch (`[HECHO]` una utilidad comercial de notch incluye una mini-mascota personalizable). | Copiar personajes, sprites, animaciones o conceptos visuales de la mascota de utilidades comerciales de notch. | **Lumen** (`[PROPUESTA]`): indicador geométrico abstracto/vectorial original (orbe/chispas minimalistas con 2 ojos vectoriales paramétricos) dibujado puramente por primitivas vectoriales WPF (`DrawingVisual`/`Path`), 100 % desactivable por defecto. |

### 1.3. Armonización con Windows 11 Fluent Design System 2

`[HECHO]` Según la documentación oficial de **Windows 11 Fluent Design System / Fluent 2**, el lenguaje visual nativo de Windows descansa sobre cuatro pilares: materiales con jerarquía espacial (**Mica** para lienzos persistentes de ventana y **Acrylic** para superficies transitorias/flyouts), esquinas redondeadas progresivas (8 px contenedores de nivel superior, 4 px controles internos), tipografía óptica (**Segoe UI Variable**) y profundidad mediante **combinación de elevación con sombra suave + trazo de borde sutil de 1 px** *(Fuentes [4], [5], [6], [7])*.

`[PROPUESTA]` Open Notch aplica estos principios con disciplina alineada a `ADR-003` y `ADR-004`:
1. **Superficie del Notch (transitoria/overlay):** En `Docked Notch` (cóncavo) emplea **OLED Negro Sólido** (por defecto) o **Vidrio Translúcido Vectorial** (calibrado sin artefactos DWM); en `Floating Pill` (convexo) se evaluará Acrylic DWM en Spike S1; **Mica real** se reserva exclusivamente para la ventana independiente de Configuración (WPF `.NET 10` con `AllowsTransparency="False"`).
2. **Cohesión de contornos:** Todos los estados del notch incluyen un trazo especular de **1 px físico** equivalente al patrón `SurfaceStrokeColorFlyout` de Windows 11, logrando separación impecable tanto sobre escritorios muy oscuros como sobre hojas blancas maximizadas.
3. **Respeto a la calma visual:** Cero publicidad, cero animaciones perpetuas estridentes en reposo, respeto total al modo oscuro/claro, color de acento del sistema, *Reduced Motion* y *Battery Saver*.

---

## 2. Geometría, Forma y Dimensiones del Notch

### 2.1. Modos de Anclaje y Silueta

`[HECHO]` una utilidad comercial de notch ofrece un notch anclado en el borde superior central, un modo de píldora mínima (*minimal pill*) y un estilo flotante (*floating style*) con tamaño ajustable *(Fuentes [1], [2], [3])*.

`[PROPUESTA]` Open Notch formaliza exactamente **tres modos de anclaje geométrico**, todos ellos con una única representación matemática paramétrica que permite interpolación fluida sin cortes:

#### A. Docked Notch (Anclado al borde superior — Modo por defecto en monitores estándar)
- **Posición vertical:** `y = 0 dip` (rasante absoluto con el borde superior del monitor activo).
- **Geometría superior ("orejas" cóncavas / fillets inversos):** En las dos uniones donde los laterales verticales del notch encuentran el borde superior (`y = 0`), la silueta se abre hacia afuera formando dos **arcos cóncavos tangentes** (*inverse shoulder fillets*) de radio $R_{\text{ear}} = 10\text{ dip}$ (reposo) a $14\text{ dip}$ (expandido).
- **Definición matemática de la oreja cóncava:** Para una semianchura de cuerpo $W/2$, altura $H$, radio inferior $R_{\text{bot}}$ y radio de oreja $R_{\text{ear}}$:
  - El borde superior comienza en $(-W/2 - R_{\text{ear}},\ 0)$ tangente al eje horizontal $y = 0$.
  - Describe una curva Bézier cúbica $G^2$-suavizada (o arco tangente de $90^\circ$ con factor de extensión $k = 0.5522847$ suavizado a $0.62$ para suavizar el cambio de curvatura) hasta $(-W/2,\ R_{\text{ear}})$.
  - Desciende verticalmente hasta $(-W/2,\ H - R_{\text{bot}})$ y redondea las esquinas inferiores con curvatura continua (squircle).
- **Efecto visual:** Genera la ilusión óptica de una extensión física del bisel superior del monitor, idéntica en calidad constructiva a un recorte industrial de aluminio/vidrio.

#### B. Floating Pill / Dynamic Island (Cápsula flotante separada del borde)
- **Posición vertical:** Separada del borde superior por un margen configurable `TopMargin` de **`8 dip`** por defecto (rango configurable: **`6–10 dip`**).
- **Geometría:** Cápsula continua sin orejas cóncavas; las cuatro esquinas comparten el mismo radio exterior $R_{\text{outer}}$ (en reposo $R_{\text{outer}} = H / 2$, formando una píldora perfecta; al expandirse transiciona suavemente hacia $R_{\text{outer}} = 24\text{ dip}$).
- **Ventaja ergonómica:** Deja libre el borde superior absoluto (`y = 0..7 dip`), evitando interferir con el *snap* de ventanas de Windows 11 o con los primeros píxeles superiores de las pestañas maximizadas de navegadores.

#### C. Minimal Pill (Píldora discreta / Modo ultra-compacto)
- **Posición vertical:** Anclada (`y = 0 dip` con orejas de $R_{\text{ear}} = 6\text{ dip}$) o flotante (`y = 4 dip`), seleccionable.
- **Geometría:** Indicador ultrafino de **`96 × 18 dip`** (anclada) o **`84 × 14 dip`** (flotante) en reposo sin actividad, que solo muestra un punto de estado sutil o un micro-anillo de actividad, expandiéndose únicamente ante hover intencional, HUD transitorio o arrastre de archivos.
- **Ventaja ergonómica:** Ideal para pantallas de baja resolución (`1366×768`) o usuarios que mantienen navegadores maximizados constantemente.

### 2.2. Tabla Normativa de Dimensiones por Estado (en DIPs)

`[HIPÓTESIS]` En capturas públicas y descripciones de utilidades comerciales de notch, el notch en reposo compacto ronda los ~180–220 dip de ancho por ~30–34 dip de alto, y el panel expandido completo ocupa aproximadamente ~480–620 dip de ancho por ~180–260 dip de alto.

`[PROPUESTA]` Open Notch establece dimensiones canónicas en **DIPs (Device Independent Pixels, 1 dip = 1 px a 96 DPI / 100 %)** con escala de tamaño de usuario seleccionable (`Compacto 0.9×`, `Estándar 1.0×`, `Amplio 1.1×`):

| Estado del Notch | Identificador | Modo Docked (`W × H` dip) | Modo Floating (`W × H` dip, `TopMargin`) | $R_{\text{outer}}$ (inf. / 4 esq.) | $R_{\text{ear}}$ (solo Docked) | Padding interno | Contenido principal |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Oculto Fullscreen** | `HiddenFullscreen` | `0 × 0` (fuera de vista `y = -H`) | `0 × 0` (`opacity = 0`) | — | — | — | Ninguno (inactivo y click-through total) |
| **Reposo mínimo (Minimal)** | `IdleDocked` (Minimal) | `96 × 18` | `84 × 14` (`y = 4`) | `9` / `7` (pill) | `6` | `4` | Micro-barra o punto de estado / micro-Status Ring |
| **Reposo mínimo (Estándar)** | `IdleDocked` (Standard) | `164 × 28` | `156 × 28` (`y = 8`) | `14` (pill) | `10` | `6` | Reloj discreto o vacío limpio OLED + micro-indicador |
| **Reposo activo compacto** | `IdleActiveCompact` | `248 × 32` | `240 × 32` (`y = 8`) | `16` (pill) | `10` | `6` | Slot izq. (carátula 20 dip / icono Pomodoro) + Slot der. (espectro audio / tiempo restante / Status Ring) |
| **HUD transitorio** | `HudOverlay` | `288 × 44` | `280 × 44` (`y = 8`) | `20` | `12` | `10` | Icono animado (20 dip) + etiqueta corta + barra de progreso/nivel + valor tabular (Volumen, Brillo, Caps Lock, Batería, Bluetooth) |
| **Expandido medio (Hover)** | `HoverPreview` | `380 × 112` | `372 × 112` (`y = 8`) | `22` | `12` | `12` | Vista previa interactiva rápida (mini reproductor con controles o resumen de Pomodoro/notificación) |
| **Objetivo Drag & Drop** | `DragDropTarget` | `420 × 132` | `412 × 132` (`y = 8`) | `24` | `14` | `12` | Zona de suelta de alto contraste para File Shelf con borde discontinuo y contador de archivos |
| **Expandido completo** | `ExpandedPanel` / `PinnedExpanded` | `560 × 248` *(máx. 640 × 312 con letras expandidas)* | `552 × 248` (`y = 8`) | `24` | `14` | `16` | Barra de pestañas + contenido principal (Media + Letras, File Shelf + Portapapeles, Productividad/Hoy, Sistema) |

> **Nota sobre altura de `IdleDocked`:** `[PROPUESTA]` La altura estándar de `28 dip` (y `18 dip` en modo Minimal) se elige deliberadamente por debajo de la altura estándar de la barra de pestañas de Windows 11 en Chrome/Edge/Firefox (`34–40 dip`), reduciendo al mínimo la oclusión de títulos de pestaña.

### 2.3. Curvatura Continua (Squircle), Radios Concéntricos y Trazo Especular

#### Curvas continuas ($G^2$) vs. Rectángulo redondeado estándar ($G^1$)
`[PROPUESTA]` Mientras que un rectángulo redondeado clásico (arcos circulares) sufre un salto discontinuo de curvatura ($G^1$) en la unión entre el segmento recto y el arco circular —percibido visualmente como un "quiebre" en radios grandes ($\ge 16\text{ dip}$)—, Open Notch utilizará **esquinas continuas de tipo superelipse suavizada (squircle / curva Bézier cúbica con suavidad $s = 0.60$)** para el contenedor principal del notch y sus tarjetas internas primarias. En controles pequeños ($\le 8\text{ dip}$, botones, sliders) se mantienen los radios estándar de Fluent (`4 dip` / `8 dip`) para cohesión total con Windows 11 Fluent Design System 2 y el WPF Fluent Theme de `.NET 10` `[HECHO]` *(Fuente [4])*.

#### Relación matemática de radios concéntricos
`[PROPUESTA]` Toda tarjeta, portada de álbum o zona de suelta anidada dentro del notch debe respetar estrictamente la **regla de concentricidad óptica**:

$$R_{\text{inner}} = \max\left(4\text{ dip},\ R_{\text{outer}} - P\right)$$

Donde $R_{\text{outer}}$ es el radio del contenedor padre y $P$ es el *padding* efectivo entre ambos bordes:
- Panel expandido (`R_outer = 24 dip`, `P = 16 dip`) → tarjetas internas principales con **`R_inner = 8 dip`** (coincidiendo exactamente con el token `OverlayCornerRadius` de Windows 11 `[HECHO]`).
- Tarjeta interna (`R_outer = 12 dip`, `P = 8 dip`) → botones o elementos anidados con **`R_inner = 4 dip`** (coincidiendo exactamente con `ControlCornerRadius` de Windows 11 `[HECHO]`).
- Estado `IdleActiveCompact` (`R_outer = 16 dip`, `P = 6 dip`) → mini carátula cuadrada con **`R_inner = 10 dip`** (o circular completa `50%` para iconos de estado).

#### Trazo especular Hairline (1 px físico)
`[HECHO]` Windows 11 Fluent Design emplea un trazo sutil de 1 px (`CardStrokeColorDefault` / `SurfaceStrokeColorFlyout`) para garantizar separación de bordes en modos claro y oscuro *(Fuentes [6], [7])*.

`[PROPUESTA]` El perímetro del notch se dibuja con un **trazo hairline de exactamente 1 píxel físico** (grosor lógico = $1.0 / \text{ScaleFactor}$ dip, p. ej. `0.5 dip` a 200 % DPI) con un **gradiente vertical especular**:
- **Borde superior/lateral (luz incidente):** `rgba(255, 255, 255, 0.18)` en modo oscuro / OLED; `rgba(255, 255, 255, 0.65)` (brillo interno) + borde externo `rgba(0, 0, 0, 0.14)` en modo claro.
- **Borde inferior (sombra de borde):** `rgba(255, 255, 255, 0.08)` en modo oscuro / OLED; `rgba(0, 0, 0, 0.18)` en modo claro.
- **Resultado:** El notch nunca "desaparece" sobre una terminal negra ni se ve sucio o pesado sobre un documento blanco de Word/Chrome.

---

## 3. Materiales, Transparencias, Color y Sombras

### 3.1. Modos Visuales de Superficie

`[HECHO]` una utilidad comercial de notch incluye una apariencia oscura tipo notch clásico y efectos *frosted glass* (vidrio esmerilado) pensados para integrarse con el escritorio de Windows, junto con mejoras de sombra suave y optimización en modo ahorro de batería *(Fuentes [1], [2], [3])*.  
`[HECHO]` En la especificación de Windows 11 Fluent Design, los materiales translúcidos equilibran tinte y opacidad efectiva para preservar contraste sobre fondos variables *(Fuente [7])*, pero como demuestra [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §4.2, `DWMWA_SYSTEMBACKDROP_TYPE` opera sobre rectángulos completos y genera artefactos en **orejas cóncavas**.

`[PROPUESTA]` Open Notch define **4 modos visuales de superficie** (seleccionables por el usuario o con conmutación automática), alineados normativamente con **`ADR-003`** y **`ADR-004`** (WPF `.NET 10`):

| Modo Visual | Superficie Base | Implementación Normativa v1 (WPF `Docked` Cóncavo) / Evolución GPU (`Floating` o Plan B) | Trazo Perimetral (1 px físico) | Uso Recomendado |
| :--- | :--- | :--- | :--- | :--- |
| **1. OLED Negro Sólido** *(Default)* | `#0A0A0C` (100 % opaco) | Superficie vectorial opaca sin blur; micro-viñeta interna sutil `#141418` al expandir | `#FFFFFF` @ 12 % (arriba) → 7 % (abajo) | Máxima nitidez, cero coste de blur, contraste WCAG AAA. |
| **2. Frosted Glass / Vidrio Translúcido Oscuro** | `#18181C` translúcido | **v1 Docked:** tinte vectorial semitransparente (`alpha ≥ 0.84`), gradiente especular interno y textura de ruido monocromo 1.5 % congelada (`Freeze()`), sin `DWMWA_SYSTEMBACKDROP_TYPE`.<br>**Floating (Spike S1) / Plan B GPU:** blur de fondo real DWM (`DWMSBT_TRANSIENTWINDOW` con `DWMWCP_ROUND`) o shader DirectComposition/Skia ($\sigma \approx 24\text{ dip}$). | `#FFFFFF` @ 16 % → 9 % | Integración fluida con Windows 11 Dark Mode sin artefactos cóncavos. |
| **3. Adaptativo Windows 11 (Light / Dark)** | Sigue `AppsUseLightTheme` / `SystemUsesLightTheme` | **Dark:** igual a Modo 2.<br>**Light:** `#F5F6F8` translúcido (`alpha ≥ 0.90`) + brillo especular interno (o Acrylic DWM en `Floating`/Plan B). | **Light:** borde externo `#000000` @ 14 % + brillo interno `#FFFFFF` @ 60 % | Usuarios que alternan modo Claro/Oscuro en Windows 11. |
| **4. Acento Dinámico (Sistema / Álbum)** | Base OLED o Modo 2 + tinte radial sutil | Extrae color dominante de la portada del álbum (en espacio **Oklab/OKLCH**, saturación limitada $C \le 0.14$, luminosidad $L \in [0.22, 0.34]$) o del **System Accent Color** de Windows; mezcla aditiva máxima 18 % en la tarjeta multimedia | Tinte armónico al 28 % en el arco del Status Ring / borde superior | Inmersión visual al reproducir música sin sacrificar legibilidad. |

**Degradación obligatoria por sistema (`[PROPUESTA]`):**
- Si **Windows Transparency Effects** está desactivado (`UISettings.AdvancedEffectsEnabled == false`) o **Energy Saver / Battery Saver** está activo, todos los modos translúcidos/Frosted degradan instantáneamente a su color sólido equivalente (`#1C1C20` en oscuro, `#F3F4F6` en claro) sin coste de composición adicional.

### 3.2. Paleta de Tokens de Color y Cumplimiento WCAG AA / AAA

`[HECHO]` Según **W3C WCAG 2.1 / 2.2**, el contraste mínimo requerido es: **4.5:1** para texto normal (AA), **7.0:1** para texto normal mejorado (AAA), **3.0:1** para texto grande ($\ge 18\text{ pt}$ o $14\text{ pt}$ bold) y **3.0:1** para componentes de interfaz de usuario y estados interactivos (Success Criterion 1.4.11) *(Fuente [12])*.

`[PROPUESTA]` Para garantizar cumplimiento **WCAG AA mínimo en todos los modos (y AAA en modo OLED y Alto Contraste)** incluso cuando el notch se sitúa sobre fondos brillantes o cambiantes:
1. **Límite de opacidad mínima de seguridad:** En modos Translúcidos / Frosted Glass, la opacidad efectiva de la capa base nunca baja de **`0.84`** (oscuro) ni **`0.90`** (claro) —equivalente funcional al límite de luminosidad de Fluent 2—, acotando el peor caso de luminancia filtrada desde el fondo.
2. **Evaluación de contraste sobre el peor fondo posible:** Todo token de texto se valida contra el fondo resultante de componer el material sobre blanco puro `#FFFFFF` (peor caso para tema oscuro) y negro puro `#000000` (peor caso para tema claro).

| Token Semántico | Modo OLED (`#0A0A0C`) | Translúcido Oscuro (peor caso sobre `#FFF` → ~`#2A2A2F`) | Translúcido Claro (peor caso sobre `#000` → ~`#D8DAE0`) | Contraste Mínimo Garantizado | Nivel WCAG |
| :--- | :--- | :--- | :--- | :---: | :---: |
| `TextPrimary` | `#F8F9FA` | `#FFFFFF` | `#111318` | `≥ 13.5:1` (OLED) / `≥ 11.2:1` (Acrylic) | **AAA** |
| `TextSecondary` | `#B4B8C2` | `#C8CDD6` | `#3B404C` | `≥ 8.8:1` (OLED) / `≥ 7.1:1` (Acrylic) | **AAA** |
| `TextTertiary` *(metadatos, tiempo inactivo)* | `#848A96` | `#9CA3AF` | `#525866` | `≥ 5.2:1` (OLED) / `≥ 4.6:1` (Acrylic) | **AA** |
| `AccentInteractive` *(botones activos, progreso)* | `#60CDFF` *(o Accent claro)* | `#60CDFF` | `#005FB8` | `≥ 7.4:1` (oscuro) / `≥ 4.7:1` (claro) | **AA / AAA** |
| `ControlBorder` *(focus, límites UI)* | `#FFFFFF` @ 26 % | `#FFFFFF` @ 30 % | `#000000` @ 38 % | `≥ 3.2:1` | **AA (SC 1.4.11)** |
| `FocusRing` *(teclado)* | `#FFFFFF` (2 dip ext.) + `#0A0A0C` (1 dip int.) | `#FFFFFF` + `#18181C` | `#111318` + `#FFFFFF` | `≥ 12:1` (doble anillo) | **AAA** |
| `StateSuccess` / `Warning` / `Danger` | `#5AD68A` / `#F7C948` / `#FF6B6B` | `#6CE09A` / `#FFD15C` / `#FF7B7B` | `#0F7B3F` / `#9A6700` / `#C42B1C` | `≥ 5.1:1` | **AA** |

### 3.3. Sombras de Elevación y Anillo de Estado (Status Ring)

`[HECHO]` Fluent Design organiza la elevación mediante niveles Z (Elevation 8 para tarjetas, Elevation 32 para flyouts, Elevation 128 para ventanas de nivel superior) combinando sombra ambiental + sombra direccional (*key shadow*) con bordes de 1 px *(Fuente [6])*. En la versión 1.3.2 de utilidades comerciales de notch se destacó específicamente la introducción de una sombra inferior más suave y natural bajo el notch *(Fuente [3])*.

`[PROPUESTA]` Open Notch utiliza un sistema de **doble sombra compuesta** (totalmente click-through en píxeles fuera de la silueta). Para evitar la sobrecarga del `DropShadowEffect` en vivo de WPF sobre `UpdateLayeredWindow` en 4K @ 200 % DPI (ver `QA-006` / Spike S1), la sombra se implementará preferentemente mediante **capas vectoriales/bitmap *9-slice* pre-renderizadas y congeladas (`Freeze()`)** (evaluando frente a `DropShadowEffect` en Spike S1, con margen acotado ≤ `24–32 dip` o sombra simplificada durante el morphing activo):

| Estado | Elevación Equivalente | Key Shadow (direccional) | Ambient Shadow (difusa) |
| :--- | :---: | :--- | :--- |
| `IdleDocked` / `IdleActiveCompact` | Nivel 8 | `0, 4 dip`, blur `10 dip`, `#000000` @ 22 % | `0, 1 dip`, blur `3 dip`, `#000000` @ 14 % |
| `HudOverlay` / `HoverPreview` | Nivel 32 | `0, 10 dip`, blur `24 dip`, `#000000` @ 30 % | `0, 2 dip`, blur `6 dip`, `#000000` @ 16 % |
| `ExpandedPanel` / `PinnedExpanded` / `DragDropTarget` | Nivel 64–128 | `0, 18 dip`, blur `42 dip`, `#000000` @ 38 % | `0, 4 dip`, blur `12 dip`, `#000000` @ 18 % |

*(En modo Claro sobre fondos claros, las opacidades de sombra se reducen en un 35 % para evitar halos grises sucios).*

#### Especificación del Anillo de Estado (Status Ring) y Halo Sutil
`[HECHO]` una utilidad comercial de notch cuenta con un anillo de estado (*status ring*) personalizable para comunicar actividad sin desplegar el panel completo *(Fuentes [1], [2])*.

`[PROPUESTA]` Open Notch implementa un **Status Ring perimetral de 1.5 dip** (o arco de progreso en el borde inferior/perimetral del notch) con semántica estricta y no invasiva:

| Evento / Estado Activo | Comportamiento Visual del Status Ring | Color Semántico |
| :--- | :--- | :--- |
| **Reproducción musical activa** | Brillo perimetral ultra-sutil (opacidad 25–40 %) que modula suavemente con el nivel RMS del audio (o pulso respiratorio lento de 3.2 s si el audio RMS no está disponible) | Color acento extraído del álbum (OKLCH suavizado) |
| **Pomodoro en curso (Enfoque / Descanso)** | Arco de progreso exacto (0 % → 100 %) recorriendo el borde inferior del notch + mini anillo circular en slot derecho | `#60CDFF` (Enfoque) / `#5AD68A` (Descanso) |
| **Recordatorio de hidratación / Alerta suave** | 2 pulsos suaves de onda perimetral (duración total 2.4 s) seguidos de un punto estático celeste hasta descartar | `#38BDF8` |
| **Arrastrando archivo (`DragDropTarget`)** | Borde perimetral continuo iluminado (opacidad 85 %) + resplandor interior suave (`inner glow` 8 dip) | Color de acento del sistema Windows |
| **Batería crítica (< 15 %) / Micrófono en uso** | Punto indicador fijo (sin parpadeo rápido, evitando fatiga visual y cumpliendo WCAG 2.3.1) | `#FF6B6B` (Batería) / `#F7C948` (Micrófono) |

---

## 4. Sistema de Animaciones y Física de Movimiento

### 4.1. Física de Muelles Amortiguados vs. Curvas Bézier Fluent

`[HECHO]` Windows 11 Fluent Design define curvas estándar Cubic Bézier (**Fast Out, Slow In** `cubic-bezier(0, 0, 0, 1)` para entradas de 150–300 ms y **Slow Out, Fast In** `cubic-bezier(1, 0, 1, 1)` para salidas) y modelos de muelles amortiguados (`DampingRatio` $\zeta$, `Period` $T$, `InitialVelocity` $v_0$) *(Fuentes [8], [9])*. En el stack seleccionado (**WPF .NET 10**, ver [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md)), este modelo físico se implementa mediante un **integrador determinista de resortes amortiguados (`SpringAnimator` en `OpenNotch.UI`)** sincronizado al reloj DWM vía `CompositionTarget.Rendering`, conservando equivalencia matemática exacta con los parámetros $\zeta/T$ de Fluent/Composition (lo que además garantiza portabilidad 1:1 si se activa el Plan B).

`[PROPUESTA]` Open Notch adopta un **modelo híbrido disciplinado**:
- **Muelles amortiguados (Damped Spring Physics)** para **toda transformación espacial y de forma (morphing)**: ancho, alto, posición Y, radio de esquina y escala de tarjetas. Los muelles son **naturalmente interrumpibles**: si el usuario retira el ratón a mitad de una expansión, el muelle conserva la velocidad instantánea y revierte sin saltos ni cortes.
- **Curvas Cubic Bézier Fluent** exclusivamente para **propiedades no espaciales**: opacidad (`Opacity`), blur, transiciones de color y aparición/desaparición de texto interno.

#### Equivalencia matemática para implementación cross-framework
Dado un muelle clásico definido por rigidez $k$ (*stiffness*), amortiguación $c$ (*damping*) y masa $m$ (*mass*, normalizada a $m = 1.0$):

$$\omega_n = \sqrt{\frac{k}{m}}, \qquad \zeta = \frac{c}{2\sqrt{k m}}, \qquad T = \frac{2\pi}{\omega_n}$$

- $\zeta < 1.0$ (*subamortiguado*): rebote orgánico muy leve (*overshoot* controlado $\le 4\%$, $\zeta \in [0.78, 0.88]$). **Nunca** usar $\zeta < 0.72$ en escritorio para evitar efecto "gelatina" o mareo.
- $\zeta \ge 1.0$ (*críticamente amortiguado*): llegada rápida y seca sin ningún rebote, ideal para contracciones (*collapse*), Drag & Drop y cambio de pestañas.

### 4.2. Tabla Normativa de Transiciones y Parámetros

`[PROPUESTA]` Todos los parámetros de movimiento quedan estandarizados en la siguiente tabla:

| Transición | Tipo de Curva | Rigidez ($k$) | Amortig. ($c$) | Masa ($m$) | Parámetros `SpringAnimator` ($\zeta$ / $T$) | Duración percibida | Comportamiento de Contenido Interno |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Hover Expand** (`Idle` → `HoverPreview`) | Spring (leve overshoot) | `380` | `32` | `1.0` | $\zeta = 0.82$, $T = 322\text{ ms}$ | ~260 ms | Fade-in con delay `50 ms`, `150 ms` `cubic-bezier(0,0,0,1)` |
| **Click Expand** (`Idle`/`Hover` → `ExpandedPanel`) | Spring (orgánico fluido) | `340` | `31` | `1.0` | $\zeta = 0.84$, $T = 340\text{ ms}$ | ~300 ms | Contenedor hace morphing primero; contenido entra con slide vertical `+6 dip → 0` + fade `180 ms` |
| **Collapse** (cualquier expandido → `Idle`) | Spring (críticamente amortiguado) | `460` | `43` | `1.0` | $\zeta = 1.00$, $T = 293\text{ ms}$ | ~210 ms | Contenido saliente hace fade-out rápido `90 ms` `cubic-bezier(1,0,1,1)` antes de comprimir geometría (evita texto aplastado) |
| **Morphing entre estados activos** (`IdleDocked` ↔ `IdleActiveCompact`) | Spring (muy suave) | `300` | `30` | `1.0` | $\zeta = 0.87$, $T = 363\text{ ms}$ | ~280 ms | Slots izquierdo/derecho deslizan desde el centro hacia los extremos con opacidad 0 → 1 |
| **HUD Toast In** (`Idle` → `HudOverlay`) | Spring (rápido y preciso) | `520` | `42` | `1.0` | $\zeta = 0.92$, $T = 275\text{ ms}$ | ~180 ms | Barra de nivel sigue valor en tiempo real (spring propio $k=650, c=48$, ~90 ms) |
| **HUD Toast Out** (`HudOverlay` → `Idle` tras dwell) | Spring (sin rebote) | `440` | `42` | `1.0` | $\zeta = 1.00$, $T = 300\text{ ms}$ | ~200 ms | Tiempo de permanencia (*dwell*): `1600 ms` tras último evento de tecla/rueda (reiniciable) |
| **Drag & Drop Expand** (`Idle` → `DragDropTarget`) | Spring (respuesta inmediata) | `580` | `48` | `1.0` | $\zeta = 1.00$, $T = 261\text{ ms}$ | ~160 ms | **Sin delay de entrada**; zona de suelta aparece al instante con fade `100 ms` |
| **Cambio de Pestaña** (dentro de `ExpandedPanel`) | Cubic Bézier Fluent | — | — | — | `cubic-bezier(0, 0, 0, 1)` | `180 ms` | Cross-fade + desplazamiento horizontal `±12 dip` según dirección de pestaña; indicador pill activo con spring ($k=500, c=40$) |
| **Letras Sincronizadas Karaoke** (línea a línea) | Spring (scroll) + Bézier (escala/blur) | `240` | `31` | `1.0` | $\zeta = 1.00$, $T = 405\text{ ms}$ | ~320 ms | Línea entrante crece `0.94× → 1.06×`, opacidad `0.45 → 1.0`, blur `1.5 dip → 0`; línea saliente encoge `1.06× → 0.92×`, opacidad `1.0 → 0.35` |

### 4.3. Independencia de Tasa de Refresco (60 / 120 / 144 / 240 Hz)

`[PROPUESTA]` Para que Open Notch se sienta idéntico en un portátil de 60 Hz y en un monitor gaming de 240 Hz sin consumir CPU innecesaria:
1. **Sincronización al reloj del compositor DWM:** El motor `SpringAnimator` se suscribe a **`CompositionTarget.Rendering`** en WPF (sincronizado con DWM VSync a la tasa nativa del monitor activo: 60/120/144/240 Hz) **únicamente mientras existan transiciones activas**, y se desuscribe inmediatamente al converger al equilibrio. (En caso de activarse el Plan B DirectComposition/Avalonia tras el Spike S1, se aplica el mismo modelo sobre el reloj de compositor nativo).
2. **Integración independiente del framerate ($\Delta t$ real):** Todo muelle se evalúa con solución cerrada analítica (o integrador RK4 / semi-implícito con paso de tiempo real `Stopwatch.GetTimestamp()`). Queda **prohibido** usar temporizadores fijos de 16 ms (`DispatcherTimer` / `SetTimer`) o `Storyboard` limitados a 60 FPS por defecto para animar el morphing principal.
3. **Cero trabajo en reposo (0 FPS idle):** Cuando el notch está en `IdleDocked` o `HiddenFullscreen` sin animaciones activas, la cadencia de renderizado cae a **0 FPS** (solo redibuja bajo demanda ante evento del sistema, cambio de minuto o entrada de ratón).

### 4.4. Accesibilidad: Reduced Motion y Modo Ahorro de Batería

`[HECHO]` Windows 11 expone la preferencia global *Configuración > Accesibilidad > Efectos visuales > Efectos de animación* mediante `Windows.UI.ViewManagement.UISettings.AnimationsEnabled` (con evento dinámico `AnimationsEnabledChanged`) y a nivel Win32 mediante `SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, ...)` *(Fuente [13])*. Además, los motores de animación custom (como `SpringAnimator` sobre `CompositionTarget.Rendering` en WPF) **no** heredan automáticamente esta desactivación y deben consultarla explícitamente *(Fuente [13])*.

`[PROPUESTA]` Open Notch implementa dos perfiles de degradación automática y en vivo:

1. **Cuando `AnimationsEnabled == false` (Reduced Motion):**
   - Se desactivan **todos** los muelles (`SpringAnimator`), desplazamientos espaciales, escalados de karaoke y animaciones de onda.
   - Las transiciones de estado (`Idle` ↔ `HoverPreview` ↔ `ExpandedPanel` ↔ `HudOverlay`) se convierten en un cambio instantáneo de geometría acompañado opcionalmente de un **cross-fade puro de 70 ms** (o 0 ms instantáneo si el usuario activa "Sin transiciones").
   - El visualizador de audio se sustituye por un icono estático de nota musical / indicador de nivel discreto.
   - Las letras sincronizadas avanzan por resaltado de color y negrita instantáneos sin zoom ni desenfoque móvil.
2. **Cuando Windows Energy Saver está activo (`PowerManager.EnergySaverStatus` + suscripción Win32 `PowerSettingRegisterNotification` sobre `GUID_POWER_SAVING_STATUS` `{E00958C0-C213-4ACE-AC77-FECCED2EEEA5}`, alineado con [TECHNICAL_RESEARCH.md](TECHNICAL_RESEARCH.md) §4.7):**
   - Los modos translúcidos/Frosted degradan a superficie opaca equivalente.
   - El visualizador espectral de audio y las animaciones de la mascota opcional se pausan o reducen a 15 Hz de muestreo de bajo consumo.
   - Se conservan las transiciones funcionales esenciales (expandir/colapsar/HUD) con techo de 30–60 FPS sin efectos secundarios de shaders.

---

## 5. Máquina de Estados e Interacciones con Ratón, Teclado y Arrastre

### 5.1. Diagrama de Máquina de Estados

`[PROPUESTA]` La siguiente máquina de estados gobierna de forma determinista todo el ciclo de vida visual del notch **por cada instancia/monitor**:

```mermaid
stateDiagram-v2
    [*] --> IdleDocked

    state "Reposo (Colapsado)" as IdleGroup {
        IdleDocked
        IdleActiveCompact
    }

    IdleDocked --> IdleActiveCompact : Actividad de fondo activa\n(Música, Pomodoro, Recordatorio)
    IdleActiveCompact --> IdleDocked : Fin de actividad de fondo

    IdleDocked --> HudOverlay : Evento sistema\n(Volumen, Brillo, Caps, Batería, BT)
    IdleActiveCompact --> HudOverlay : Evento sistema
    HudOverlay --> IdleDocked : Timeout dwell (1.6s)\nsin actividad de fondo
    HudOverlay --> IdleActiveCompact : Timeout dwell (1.6s)\ncon actividad de fondo
    HudOverlay --> ExpandedPanel : Clic izquierdo sobre HUD

    IdleDocked --> HoverPreview : Hover intencional\n(dwell 240ms + filtro trayectoria)
    IdleActiveCompact --> HoverPreview : Hover intencional\n(dwell 240ms + filtro trayectoria)
    HoverPreview --> IdleDocked : Salida ratón + grace (350ms)\nsin actividad
    HoverPreview --> IdleActiveCompact : Salida ratón + grace (350ms)\ncon actividad
    HoverPreview --> ExpandedPanel : Clic izquierdo o\nhover prolongado opcional

    IdleDocked --> ExpandedPanel : Clic izquierdo o Atajo global
    IdleActiveCompact --> ExpandedPanel : Clic izquierdo o Atajo global
    ExpandedPanel --> PinnedExpanded : Botón Pin o Clic medio (si config.)
    PinnedExpanded --> ExpandedPanel : Desfijar (Unpin)
    ExpandedPanel --> IdleDocked : Salida ratón + grace (400ms) / Esc / Clic fuera\n(sin actividad)
    ExpandedPanel --> IdleActiveCompact : Salida ratón + grace (400ms) / Esc / Clic fuera\n(con actividad)
    PinnedExpanded --> IdleActiveCompact : Esc explícito o Atajo cerrar\n(con actividad)
    PinnedExpanded --> IdleDocked : Esc explícito o Atajo cerrar\n(sin actividad)

    IdleDocked --> DragDropTarget : Arrastre de archivo/texto\nhacia corredor superior (0ms delay)
    IdleActiveCompact --> DragDropTarget : Arrastre hacia corredor superior
    HoverPreview --> DragDropTarget : Arrastre entra en zona
    DragDropTarget --> ExpandedPanel : Soltar archivo (Drop)\nmuestra File Shelf
    DragDropTarget --> IdleDocked : Cancelar arrastre / salir (sin actividad)
    DragDropTarget --> IdleActiveCompact : Cancelar arrastre / salir (con actividad)

    IdleDocked --> HiddenFullscreen : App Fullscreen detectada\nen este monitor
    IdleActiveCompact --> HiddenFullscreen : App Fullscreen detectada\nen este monitor
    HudOverlay --> HiddenFullscreen : App Fullscreen detectada\n(salvo HUD crítico opcional)
    HoverPreview --> HiddenFullscreen : App Fullscreen detectada
    ExpandedPanel --> HiddenFullscreen : App Fullscreen detectada
    PinnedExpanded --> HiddenFullscreen : App Fullscreen detectada\n(desfija automáticamente)
    HiddenFullscreen --> IdleDocked : Salida de Fullscreen (sin actividad)
    HiddenFullscreen --> IdleActiveCompact : Salida de Fullscreen (con actividad)
```

### 5.2. Interacciones de Ratón y Ergonomía Anti-Disparos Accidentales

`[HECHO]` Uno de los problemas ergonómicos mejor documentados en aplicaciones tipo Dynamic Island para Windows es la colisión con la barra de pestañas y los controles de ventana de navegadores maximizados en el borde superior (Ley de Fitts): un hover instantáneo provoca expansiones molestas al cruzar el cursor hacia una pestaña o el botón de cerrar *(Fuente [11])*.

`[PROPUESTA]` Open Notch resuelve este problema mediante un conjunto de reglas ergonómicas de precisión:

1. **Zona de activación superior (*Top Edge Trigger*):**
   - Limitada estrictamente al ancho visible del notch actual (sin invadir la zona izquierda de pestañas ni la esquina derecha de minimizar/maximizar/cerrar).
   - En modo `Floating Pill`, el espacio superior de `6–10 dip` por encima de la píldora es **100 % click-through** para permitir arrastrar o acoplar ventanas maximizadas al borde superior de Windows.
2. **Histéresis de entrada (*Hover Dwell + Filtro de Velocidad*):**
   - **Dwell por defecto:** `240 ms` (configurable entre `100 ms` y `500 ms`, o desactivación total del hover para modo *Click-only*).
   - **Filtro de trayectoria horizontal:** Si el cursor atraviesa la geometría del notch con velocidad horizontal $|v_x| > 600\text{ dip/s}$, el temporizador de *dwell* **no inicia** hasta que el cursor desacelera por debajo de `250 dip/s` dentro del hitbox. Esto elimina ~95 % de disparos accidentales al mover el ratón hacia la esquina superior derecha.
3. **Histéresis de salida (*Exit Grace Period + Margen de Tolerancia*):**
   - Al salir el cursor de `HoverPreview` o `ExpandedPanel`, se espera un **periodo de gracia de `350 ms` (`HoverPreview`) / `400 ms` (`ExpandedPanel`)** antes de colapsar.
   - Se mantiene un **colchón invisible de `12 dip`** alrededor del borde inferior/lateral durante el movimiento para evitar colapsos bruscos si el usuario roza el borde al apuntar a un botón cercano a la esquina.
   - Si un menú contextual o popup hijo está abierto, el auto-colapso queda suspendido hasta cerrar el menú.
4. **Click-through fuera de la geometría visible:**
   - En el stack seleccionado (**WPF `.NET 10` con `AllowsTransparency="True"`**, `ADR-003`), todos los píxeles con alfa `0` fuera de la silueta actual del notch son **automáticamente transparentes al ratón (*click-through*)** a nivel de sistema, sin romper `UIAutomation`, `ScrollViewer` ni eventos de puntero dentro de la geometría visible (los píxeles de sombra exterior permanecen no-hit-testables mediante `IsHitTestVisible="False"`). *(Únicamente si se activara el Plan B Avalonia/DirectComposition tras el Spike S1 se aplicaría hit-testing geométrico personalizado sobre la silueta en `WM_NCHITTEST`)*.
   - *Opción avanzada ("Modo Navegador Seguro"):* En estado `IdleDocked` (Minimal), se puede habilitar click-through pasivo (`WS_EX_TRANSPARENT` dinámico) hasta que se cumpla el *dwell* o se pulse un modificador (`Alt + Hover`).
5. **Mapeo de botones y rueda del ratón:**

| Gesto de Ratón | Sobre `IdleDocked` / `IdleActiveCompact` | Sobre `HoverPreview` / `ExpandedPanel` |
| :--- | :--- | :--- |
| **Clic izquierdo** | Expande directamente a `ExpandedPanel` | Interactúa con controles/pestañas; clic en zona vacía superior colapsa |
| **Clic medio** | Play / Pause multimedia rápido *(configurable: Pin directo)* | Alterna estado **Pin (`PinnedExpanded`)** |
| **Clic derecho** | Menú contextual ligero (Fijar, Cambiar estilo, Ocultar 30 min, Configuración, Salir) | Menú contextual del widget bajo el cursor o menú del notch |
| **Rueda arriba / abajo (`WM_MOUSEWHEEL`)** | Ajusta **Volumen del sistema** (±2 % por paso) mostrando `HudOverlay` fluido | Sobre barra de progreso: **scrubbing de canción (±5 s)**; sobre lista/letras/shelf: **scroll nativo**; sobre cabecera: **volumen** |
| **Clic fuera del notch** | Sin efecto | Colapsa `ExpandedPanel` inmediatamente (excepto en `PinnedExpanded`) |

### 5.3. Interacciones de Drag & Drop (File Shelf)

`[HECHO]` En una utilidad comercial de notch, el usuario puede arrastrar archivos hacia el notch para dejarlos temporalmente en el File Shelf y luego arrastrarlos fuera hacia cualquier otra aplicación *(Fuentes [1], [2])*.

`[PROPUESTA]` Flujo de interacción Drag & Drop sin fricción en Open Notch:
1. **Detección anticipada (0 ms de delay):** Cuando el sistema detecta una operación de arrastre activa con botón izquierdo presionado que entra en el corredor superior central (`y ≤ 48 dip` y centrado en el tercio central del monitor), el notch entra **inmediatamente** en `DragDropTarget` (ignorando el hover delay de 240 ms).
2. **Feedback visual inequívoco:** El contenedor se expande a `420 × 132 dip`, activa el borde discontinuo animado en color de acento, muestra el icono de caída Fluent (`ArrowDownload` / `FolderAdd`) y un texto contextual dinámico según el formato OLE detectado: *"Soltar 3 archivos en File Shelf"*, *"Guardar imagen en Shelf"* o *"Guardar fragmento de texto"*.
3. **Al soltar (Drop):** El notch pasa a `ExpandedPanel` en la pestaña **Shelf** mostrando las miniaturas recién añadidas con un destello suave de confirmación y permanece abierto `2.5 s` (o mientras el cursor permanezca encima).
4. **Drag-out nativo:** Cada tarjeta del File Shelf soporta arrastre saliente (`DoDragDrop` con `CF_HDROP`), permitiendo arrastrar uno o varios archivos directamente a WhatsApp, navegadores, Slack, Discord, VS Code o el Explorador de Windows. Al iniciar un drag-out hacia fuera del notch, el panel se **semi-transparenta al 35 % y colapsa tras 300 ms** para despejar la ventana destino.

### 5.4. Accesibilidad, Gestión de Foco y Navegación por Teclado

`[PROPUESTA]` Reglas estrictas de teclado y foco para no interrumpir jamás el flujo de trabajo en juegos, editores de código o documentos:

- **Política Zero Focus-Steal (`WS_EX_NOACTIVATE`):**
  - En los estados `IdleDocked`, `IdleActiveCompact`, `HudOverlay`, `HoverPreview` y `DragDropTarget`, la ventana del notch **jamás roba el foco de teclado** a la ventana activa.
  - Incluso al abrir `ExpandedPanel` con clic sobre botones de control (Play/Pause, cambiar pestaña, copiar portapapeles), los controles operan en modo no-activante salvo cuando el usuario hace clic explícitamente en un campo de texto (ej. añadir tarea rápida o buscar en portapapeles) o invoca el notch mediante atajo de teclado.
- **Restauración automática de foco:** Cuando el notch recibe foco explícito (por atajo global o edición de texto), guarda el `HWND` previo y al pulsar `Escape` o colapsar devuelve el foco limpiamente a la ventana anterior.
- **Atajos globales configurables (propuesta por defecto sin colisión con atajos nativos de Windows 11):**
  - `Win + Alt + N` → Alternar `ExpandedPanel` (con foco de teclado listo para `Tab` / flechas).
  - `Win + Alt + M` → Abrir directamente en pestaña **Media + Letras**.
  - `Win + Alt + F` → Abrir directamente en pestaña **File Shelf + Portapapeles**.
  - `Win + Alt + P` → Fijar / desfijar (`PinnedExpanded`).
  - `Escape` → Cerrar menú interno → o colapsar el notch y devolver el foco.
  - `Ctrl + Tab` / `Ctrl + Shift + Tab` (con foco en el notch) → Navegar entre pestañas del panel.
- **UI Automation (UIA) y Lectores de Pantalla:**
  - Todo control interactivo expone `AutomationProperties.Name`, `HelpText` y `AcceleratorKey`.
  - Los `HudOverlay` pasivos usan `AutomationLiveSetting.Polite` (opcionalmente configurable para no saturar NVDA/Narrator al subir volumen continuamente, anunciando solo el valor consolidado cada 400 ms).
  - Foco de teclado visible con **doble anillo de alto contraste** (`FocusRing` 2 dip + separación 1 dip).

---

## 6. Arquitectura de Paneles Secundarios y Sistema Visual de Widgets

### 6.1. Estructura de Navegación del Panel Expandido

`[PROPUESTA]` El panel expandido (`560 × 248 dip` estándar) mantiene una arquitectura plana de **un único nivel de pestañas**, evitando submenús profundos dentro de una superficie pequeña:

```
┌──────────────────────────────────────────────────────────────────────────┐
│  [ ♫ Media ]  [ ❐ Shelf ]  [ ◷ Hoy ]  [ ▤ Sistema ]       [📌] [⚙]      │  ← Cabecera (36 dip)
├──────────────────────────────────────────────────────────────────────────┤
│                                                                          │
│                      Área de Contenido del Panel                         │  ← Cuerpo dinámico
│                  (Grid de 8 dip, padding lateral 16 dip)                 │     (196 dip estándar,
│                                                                          │      hasta 260 dip en
│                                                                          │      modo Letras)
└──────────────────────────────────────────────────────────────────────────┘
```

- **Navegación superior (36 dip de altura):**
  - Izquierda: **Segmented Pill Bar** con 4 pestañas principales (ocultables individualmente desde Configuración si el usuario no usa alguna). La pestaña activa muestra icono **Filled (16 dip)** + etiqueta corta (`Body Strong`, 12–13 dip) sobre fondo pill translúcido (`rgba(255,255,255,0.10)`); las inactivas muestran icono **Regular (16 dip)** con tooltip al hover.
  - Derecha: Botones icónicos de `28 × 28 dip` (hitbox ≥ 32 dip efectivo):
    1. **Pin (`Pin` / `PinOff`):** Fija o desfija `PinnedExpanded`.
    2. **Configuración (`Settings`):** Abre la **ventana independiente de Configuración de Open Notch** (ventana estándar de Windows 11 en **WPF `.NET 10` Fluent Theme** con `AllowsTransparency="False"`, `WindowChrome` y **Mica real** vía `DWMWA_SYSTEMBACKDROP_TYPE`, instanciada bajo demanda y destruida al cerrar). Utiliza un **panel de navegación lateral propio estilizado en WPF Fluent** (sin depender de `NavigationView` de WinUI 3, inexistente de forma nativa en WPF) con las **8 secciones obligatorias**: *General*, *Apariencia*, *Comportamiento y Monitores*, *Widgets*, *Atajos*, ***Privacidad y Red*** (Modo Offline Estricto, permisos granulares opt-in, *Network Transparency Log*, exclusiones de portapapeles y borrado de datos locales), ***Plugins*** (gestión local, advertencia honesta de frontera de confianza y permisos `plugin.json`) y *Acerca de* (versión y `THIRD-PARTY-NOTICES.md`). El notch nunca intenta embutir formularios complejos de configuración dentro de la píldora.
    3. *(Opcional si está activada)* **Mascota "Lumen":** Micro-compañero vectorial original (20 × 20 dip) que descansa junto a los controles y reacciona sutilmente a música, Pomodoro o arrastre de archivos.

### 6.2. Gramática Visual de Widgets Desacoplados

`[PROPUESTA]` Para que Open Notch sea extensible y limpio, todo widget declara su presentación mediante **cuatro arquetipos normalizados** (slots):

| Arquetipo de Widget | Dimensiones Estándar (dip) | Dónde vive | Reglas de Composición |
| :--- | :---: | :--- | :--- |
| **`CompactSlotLeft` / `CompactSlotRight`** | `24–84 × 20` | `IdleActiveCompact` | Máximo 1 elemento visual por lado (carátula 20 dip, icono 16 dip, mini espectro 24 dip o temporizador tabular `04:59`). Prohibido texto largo o scroll. |
| **`HudBanner`** | `268 × 24` (interior) | `HudOverlay` | Estructura estricta de 3 zonas horizontales: Icono animado (`20 dip`) + Barra/Progreso fluida (`flex 1`, alto `6 dip`, radio `3 dip`) + Valor tabular (`36 dip`, alineado a la derecha). |
| **`MiniCard` (1×1 / 2×1)** | `124 × 88` / `256 × 88` | Grid de 2 filas × 4 cols en `Hoy` y `Sistema` | Padding `12 dip`, radio `12 dip`, fondo `CardSurface` (`rgba(255,255,255,0.05)` en oscuro), borde `1 px físico`. Máx. 1 métrica principal + 1 acción directa. |
| **`FullPanel`** | `528 × 192` *(o `256` extendido)* | Pestañas dedicadas (`Media`, `Shelf`) | Layout maestro en 2 columnas (`split 45% / 55%` con gap `12 dip`) o flujo completo horizontal. |

#### Rejilla de espaciado, Tipografía e Iconografía
- **Sistema de rejilla (Grid):** Múltiplos estrictos de **`4 dip`** para micro-espaciado y **`8 dip`** para márgenes y separación entre tarjetas (`4, 8, 12, 16, 20, 24 dip`).
- **Tipografía (`Segoe UI Variable`):** `[HECHO]` Basada en la rampa oficial de Windows 11 *(Fuente [10])*, adaptada a la densidad del notch:

| Rol en Open Notch | Token Tipográfico `OpenNotch.UI` (WPF `.NET 10`) | Peso | Tamaño / Interlineado | Notas de Diseño |
| :--- | :--- | :--- | :---: | :--- |
| **Micro-etiqueta / Badge** | `OpenNotchMicroCaptionStyle` | Medium (500) | `11 / 14 dip` | Etiquetas de estado, extensiones de archivo |
| **Metadatos / Artista / Subtítulo** | `OpenNotchCaptionStyle` | Regular (400) | `12 / 16 dip` | Color `TextSecondary`, truncado con elipsis |
| **Texto general / Pestaña / Tarea** | `OpenNotchBodyStyle` | Regular / Semibold | `13–14 / 18–20 dip` | Interfaz principal de tarjetas y listas |
| **Título de canción / Letra activa** | `OpenNotchBodyLargeStrongStyle` | Semibold (600) | `16–18 / 22–24 dip` | En letra karaoke activa escala dinámicamente a `1.06×` |
| **Cifra destacada (Pomodoro / CPU)** | `OpenNotchSubtitleTabularStyle` | Semibold (600) | `20–24 / 28 dip` | **Obligatorio** OpenType `tnum` (dígitos tabulares monoespaciados) para evitar vibración horizontal cada segundo |

- **Iconografía:** `[HECHO]` Se combina **Segoe Fluent Icons** (nativa de Windows 11 para glifos del sistema) y **Fluent System Icons** (`microsoft/fluentui-system-icons`, licencia **MIT**, incluyendo aviso de copyright de Microsoft en `THIRD-PARTY-NOTICES.md`) *(Fuente [14])*.
  - **Tamaños ópticos estrictos:** `16 dip` (compacto, pestañas, metadatos), `20 dip` (controles estándar, HUDs, acciones rápidas), `24 dip` (botón Play/Pause principal, iconos de estado vacío).
  - **Estados:** Variante **Regular** (trazo fino 1.5 px) para estado por defecto; variante **Filled** para estado activo, seleccionado o énfasis primario.

### 6.3. Especificación Visual por Categoría de Widgets

#### 1. Multimedia + Letras Sincronizadas (Pestaña `Media`)
`[HECHO]` una utilidad comercial de notch integra controles multimedia con carátula, volumen y letras sincronizadas que crecen y encogen línea a línea durante la reproducción *(Fuentes [1], [2], [3])*.
`[PROPUESTA]` Diseño de **Open Notch Media**:
- **Columna izquierda (Reproductor — `236 dip`):**
  - Carátula del álbum `72 × 72 dip` (`R = 10 dip`, sombra sutil interna) con transición cross-fade de `250 ms` al cambiar de pista.
  - Título (`15 dip Semibold`, marquee horizontal suave solo si desborda tras 1.5 s de pausa) y Artista (`12 dip Regular`, `TextSecondary`).
  - Barra de progreso interactiva (*scrubber*): línea de `4 dip` que crece a `6 dip` al hacer hover con punto de arrastre circular (`10 dip`), acompañada de tiempos tabulares (`01:24` / `03:48`).
  - Controles de transporte centrados: `Previous (20 dip)` · **`Play/Pause` (botón circular 36 dip, icono 20 dip)** · `Next (20 dip)`, flanqueados por botón de dispositivo de salida de audio (`Speaker`) y toggle de vista de letras (`TextQuote`).
- **Columna derecha (Letras Sincronizadas Karaoke — `280 dip`):**
  - Muestra **3 a 5 líneas centradas verticalmente** con máscara de desvanecimiento superior e inferior (`opacity gradient 0% → 100% → 100% → 0%`).
  - **Línea anterior:** escala `0.92×`, opacidad `35 %`, `Regular`.
  - **Línea actual:** escala `1.06×`, opacidad `100 %`, `Semibold`, color `TextPrimary` (con opcional tinte sutil del álbum).
  - **Línea siguiente:** escala `0.95×`, opacidad `58 %`, `Regular`.
  - Clic sobre cualquier línea permite buscar a ese instante de la canción (cuando el proveedor de media soporte *seek*). Si la pista no dispone de letras sincronizadas, la columna derecha colapsa graciosamente o muestra un ecualizador visual minimalista y cola/controles de volumen por app.

#### 2. File Shelf + Historial de Portapapeles (Pestaña `Shelf`)
`[HECHO]` una utilidad comercial de notch combina un estante temporal de archivos por arrastrar y soltar junto con el historial del portapapeles *(Fuentes [1], [2])*.
`[PROPUESTA]` Diseño de **Open Notch Shelf**:
- **Zona superior / izquierda — File Shelf (65 % del ancho):**
  - Carrusel/rejilla de tarjetas de archivo (`84 × 92 dip`, radio `10 dip`): miniatura real de Windows Shell (`IShellItemImageFactory`, `48 × 48 dip`), nombre truncado en 1 línea + pill de extensión (`.PNG`, `.PDF`, `.ZIP`).
  - Hover sobre una tarjeta revela overlay superior con 2 micro-acciones (`Copiar`, `Quitar ×`) y clic derecho ofrece `Abrir`, `Mostrar en Explorador`, `Copiar ruta`, `Eliminar del estante`.
  - Pie de sección con botón `Limpiar todo` y contador (`3 archivos · 14.2 MB`).
  - Estado vacío: zona de suelta limpia con borde discontinuo `1 dip` y texto *"Arrastra archivos aquí para tenerlos a mano"*.
- **Zona derecha — Portapapeles Rápido (35 % del ancho):**
  - Lista vertical compacta de los últimos 4–6 elementos copiados (texto truncado, mini-thumbnail si es imagen, muestra de color `14 × 14 dip` si es código `#HEX`).
  - Un solo clic copia el elemento al portapapeles activo y muestra un micro-check verde de confirmación (`600 ms`); icono de chincheta para fijar fragmentos frecuentes.

#### 3. Productividad y Enfoque (Pestaña `Hoy`)
`[HECHO]` una utilidad comercial de notch incluye temporizador Pomodoro tranquilo, lista diaria de tareas y recordatorios de hidratación *(Fuentes [1], [2])*.
`[PROPUESTA]` Diseño de **Open Notch Hoy**:
- **Tarjeta Pomodoro (`220 × 176 dip`):** Anillo circular vectorial (`88 dip` de diámetro, grosor `5 dip`, extremos redondeados) con tiempo tabular centrado (`25:00`), etiqueta de fase (*Enfoque* / *Pausa corta*), botón principal Iniciar/Pausar y acceso rápido para ajustar `25/5` o `50/10`. Al colapsar el notch, el progreso se proyecta automáticamente al `CompactSlotRight` y al **Status Ring**.
- **Columna derecha (`296 dip`, apilada en 2 bloques):**
  - **Tareas de hoy (116 dip):** Lista compacta de hasta 4 tareas visibles con scroll suave, checkbox circular Fluent (`16 dip`), entrada rápida `+ Nueva tarea...` (solo toma foco al hacer clic).
  - **Píldora de Hidratación / Hábito (48 dip):** Barra horizontal discreta con contador de vasos (`4 / 8 vasos`), botón rápido `+1` y silenciador de recordatorio por 1 hora.

#### 4. HUDs Transitorios de Windows (`HudOverlay`)
`[PROPUESTA]` Reemplazo visual cohesivo (u overlay complementario configurable) para eventos de hardware/sistema:
- **Volumen / Brillo:** Icono dinámico (4 niveles de altavoz o sol con rayos) + barra continua `6 dip` (rojo suave o tachado en mute) + porcentaje tabular (`64%`).
- **Caps Lock / Num Lock / Scroll Lock:** Píldora compacta `216 × 40 dip`, icono de tecla con estado encendido (acento Filled) o apagado (Regular gris) + texto `"Bloq Mayús activado"`.
- **Batería / Cargador:** Icono de batería con relleno exacto + rayo si está cargando + porcentaje y tiempo estimado restante.
- **Bluetooth / Audio conectado:** Icono del tipo de periférico (auriculares, teclado, ratón) + nombre del dispositivo + nivel de batería del periférico si Windows lo expone.
- **Micrófono silenciado:** Indicador breve de confirmación al usar atajo de mute global.

#### 5. Widgets de Ampliación Propios de Open Notch (Pestaña `Sistema`)
`[PROPUESTA]` Aprovechando la arquitectura modular open-source, Open Notch incorpora una pestaña dedicada a utilidades técnicas de Windows:
- **Monitor de Rendimiento Compacto (3 `MiniCard` 1×1):**
  - **CPU:** % tabular + mini sparkline vectorial de últimos 30 s (`24 dip` de alto).
  - **RAM:** GB usados / totales + barra de llenado segmentada.
  - **Red:** Velocidad instantánea `↓ 12.4 MB/s` / `↑ 1.8 MB/s` (actualizado cada 1 s solo cuando el panel está abierto para mantener 0 % overhead en reposo).
- **Accesos Rápidos de Sistema (`MiniCard` 2×1):** 4 interruptores táctiles/clicables (`No Molestar`, `Mantener pantalla encendida / Awake`, `Selector de salida de audio`, `Captura rápida`).
- **Extensibilidad de Widgets:** Contrato declarativo de slots (`CompactSlot`, `MiniCard`, `FullPanel`) que permitirá en hitos futuros cargar widgets adicionales (clima, calendario local/ICS, cronómetro, estado de compilación/CI) manteniendo coherencia visual automática.

---

## 7. Adaptación Multi-Resolución, Escalado DPI y Comportamiento Multi-Monitor

### 7.1. Per-Monitor DPI Awareness v2 y Límites Porcentuales

`[HECHO]` Microsoft Learn establece **Per-Monitor DPI Awareness v2 (PMv2)** (`<dpiAwareness>PerMonitorV2,PerMonitor</dpiAwareness>`) como el estándar obligatorio en Windows 11 para aplicaciones multi-monitor, garantizando escalado automático de áreas no-cliente, notificaciones inmediatas `WM_DPICHANGED` con rectángulo sugerido y soporte de `WM_GETDPISCALEDSIZE` *(Fuente [15])*.

`[PROPUESTA]` Open Notch debe declararse **PMv2** desde el manifiesto de aplicación y aplicar **reglas de sujeción proporcional (clamping)** sobre cada monitor en coordenadas lógicas (DIPs):

$$W_{\text{logical}} = \frac{W_{\text{px}}}{\text{ScaleFactor}}, \qquad H_{\text{logical}} = \frac{H_{\text{px}}}{\text{ScaleFactor}}$$

- **Ancho máximo del panel expandido:** $W_{\text{exp}} = \min\left(W_{\text{target}},\ 0.58 \cdot W_{\text{logical}}\right)$, con un mínimo utilizable de `340 dip` (activando modo 1 columna si $W_{\text{exp}} < 440\text{ dip}$).
- **Alto máximo del panel expandido:** $H_{\text{exp}} = \min\left(H_{\text{target}},\ 0.42 \cdot H_{\text{logical}}\right)$.
- **Ancho máximo en reposo activo:** $W_{\text{compact}} \le 0.28 \cdot W_{\text{logical}}$.
- **Trazo hairline y alineación de píxeles:** Todo borde se alinea a la rejilla de píxeles físicos del monitor actual (`round(val * scale) / scale`) tras cada `WM_DPICHANGED` para eliminar bordes borrosos en escalas fraccionarias (`125 %`, `150 %`, `175 %`).

### 7.2. Matriz de Adaptación por Resolución, Escala y Orientación

`[PROPUESTA]` Comportamiento normativo en las configuraciones reales más frecuentes de Windows:

| Perfil de Monitor | Resolución Física | Escala DPI Típica | Espacio Lógico (DIPs) | Modo Recomendado por Defecto | Reposo Activo (`W × H` dip) | Expandido Completo (`W × H` dip) | Adaptación de Layout |
| :--- | :---: | :---: | :---: | :--- | :---: | :---: | :--- |
| **Portátil compacto HD** | `1366 × 768` | `100 %` | `1366 × 768` | **Minimal Pill** o **Docked Compacto (0.9×)** | `220 × 28` | `504 × 224` | Reduce paddings a `12 dip`; limita altura máxima a `290 dip` (38 % de alto). |
| **Full HD Estándar** | `1920 × 1080` | `100 %` | `1920 × 1080` | **Docked Notch (1.0×)** | `248 × 32` | `560 × 248` | Layout canónico de referencia en 2 columnas. |
| **Portátil FHD 14"/15"** | `1920 × 1080` | `125 %` | `1536 × 864` | **Docked Notch** o **Floating Pill** | `240 × 30` | `544 × 240` | Redondeo de píxel físico estricto para nitidez en 125 %. |
| **QHD / 1440p** | `2560 × 1440` | `100 %–125 %` | `2560 × 1440` / `2048 × 1152` | **Docked** o **Floating Pill (1.0×)** | `248 × 32` | `560 × 248` *(hasta `620` con letras)* | Holgura amplia; las pestañas de navegador raramente alcanzan el centro. |
| **QHD Portátil HiDPI** | `2560 × 1440` | `150 %` | `1707 × 960` | **Docked Notch (1.0×)** | `248 × 32` | `552 × 244` | Equivalente ergonómico a 1080p con tipografía ultra-nítida. |
| **4K UHD** | `3840 × 2160` | `150 %–200 %` | `2560 × 1440` / `1920 × 1080` | **Docked** o **Floating Pill (1.0×)** | `248 × 32` | `560 × 248` | Assets/carátulas cargados a resolución nativa 2× (`144×144 px`); hairline `0.5 dip`. |
| **4K Pantalla pequeña (13")** | `3840 × 2160` | `250 %` | `1536 × 864` | **Docked Compacto** | `240 × 30` | `544 × 240` | Clamping vertical aplicado (`≤ 360 dip`). |
| **Ultrawide 21:9** | `3440 × 1440` | `100 %–125 %` | `3440 × 1440` / `2752 × 1152` | **Floating Pill** o **Docked (1.0×–1.1×)** | `264 × 32` | `600 × 256` | Ancho acotado en DIPs absolutos (nunca se estira proporcionalmente al 3440). |
| **Super Ultrawide 32:9** | `5120 × 1440` | `100 %` | `5120 × 1440` | **Floating Pill** | `264 × 32` | `600 × 256` | Opción de **Offset Horizontal / Posición por Zona** (centro absoluto o centrado sobre ventana activa / zona FancyZones). |
| **Vertical / Portrait** | `1080 × 1920` / `1440 × 2560` | `100 %–125 %` | `1080 × 1920` / `1152 × 2048` | **Floating Pill** | `224 × 30` | `460 × 312` *(1 columna apilada)* | **Reflow automático a 1 columna** (Reproductor arriba, Letras abajo; Shelf arriba, Portapapeles abajo) para no superar el 50 % del ancho. |

### 7.3. Estrategias Multi-Monitor

`[PROPUESTA]` Open Notch soporta **cuatro estrategias multi-monitor** explícitas en Configuración:

1. **`PrimaryOnly` (Monitor principal fijo — Default seguro):** El notch vive únicamente en el monitor marcado como principal en Windows. Consumo mínimo de memoria y GPU.
2. **`PinnedMonitor` (Monitor seleccionado por el usuario):** El usuario elige un monitor específico identificado de forma persistente por su **EDID / DevicePath** (no por índice numérico volátil `Display 1/2`, que cambia al reconectar cables USB-C/DisplayPort). Si ese monitor se desconecta, hace fallback temporal al monitor principal hasta su reconexión.
3. **`FollowCursor` (Seguimiento dinámico al monitor activo):** Una sola instancia del notch se traslada al monitor donde se encuentra el cursor:
   - **Histéresis anti-parpadeo:** El traslado solo ocurre cuando el cursor permanece en el nuevo monitor durante **`≥ 400 ms`** (o inmediatamente si entra en el corredor superior de ese monitor arrastrando un archivo).
   - **Bloqueo de traslado:** Nunca cambia de monitor mientras el estado sea `ExpandedPanel`, `PinnedExpanded` o mientras el usuario esté arrastrando dentro de la ventana actual.
   - **Transición visual limpia:** Fade-out rápido (`100 ms`) en el monitor origen + actualización `WM_DPICHANGED` + slide-in suave (`180 ms`) desde el borde superior del monitor destino.
4. **`PerMonitorIndependent` (Instancias independientes con perfiles por monitor):** Crea una superficie visual por cada monitor habilitado, con **perfiles guardados por monitor** (por ejemplo: *Docked Notch* en el monitor QHD central y *Minimal Pill* en el monitor vertical lateral). El estado de datos (música, Pomodoro, File Shelf) está sincronizado, pero el estado visual (`HoverPreview`, `ExpandedPanel`, `HiddenFullscreen`) es **100 % independiente por monitor**.

### 7.4. Comportamiento ante Pantalla Completa (Evaluación Por Monitor)

`[HECHO]` una utilidad comercial de notch se oculta automáticamente cuando el usuario entra en modo pantalla completa para juegos, vídeos o presentaciones *(Fuentes [1], [2])*.

`[PROPUESTA]` Open Notch evalúa la pantalla completa **estrictamente por `HMONITOR`** (nunca solo de forma global), evitando el error habitual de ocultar el notch en un monitor secundario cuando se juega en el monitor principal:

- **Criterios de detección por monitor:**
  1. Ventana en primer plano (o visible en el Z-order superior de ese `HMONITOR`) cuyo rectángulo cubre $\ge 99\%$ del `rcMonitor` completo (incluyendo la barra de tareas) y no es el escritorio (`Progman` / `WorkerW`).
  2. Aplicaciones exclusivas DirectX/Vulkan o estado `QUNS_RUNNING_D3D_FULL_SCREEN` / `QUNS_PRESENTATION_MODE` filtrado por el monitor que aloja la ventana activa.
- **Comportamiento resultante:**
  - En el monitor donde hay una app en pantalla completa → esa instancia pasa inmediatamente a **`HiddenFullscreen`** (desaparece con slide superior de `140 ms` y desactiva totalmente el hit-testing).
  - En los demás monitores (si el modo es `PerMonitorIndependent` o `PinnedMonitor` en el monitor libre) → el notch **permanece completamente funcional y visible**.
  - **Excepciones configurables:**
    - Lista blanca de apps que no ocultan el notch (p. ej. modo pantalla completa de un lector o IDE).
    - Opción *"Mostrar HUDs críticos (volumen/batería) sobre vídeo fullscreen"* (desactivada por defecto en juegos para evitar micro-stutters de DWM/MPO).

### 7.5. Protección Ergonómica frente a Barras de Pestañas de Navegadores Maximizados

`[HECHO]` En Windows 11, los navegadores modernos (Chrome, Edge, Firefox, Brave, Vivaldi) colocan la barra de pestañas y controles de ventana directamente en los primeros `34–42 dip` del borde superior, lo que provoca solapamiento directo con overlays centrados arriba *(Fuente [11])*.

`[PROPUESTA]` Open Notch incluye un conjunto integrado de **defensas Tab-Safe** activas por defecto:

1. **Geometría de bajo perfil:** En `IdleDocked` estándar (`28 dip` de alto) y `Minimal Pill` (`18 dip` de alto), la silueta nunca desciende hasta la barra de direcciones ni oculta el área inferior clicable de las pestañas.
2. **Detección de ventana maximizada con pestañas superiores (Modo *Smart Tab-Avoidance*, activable):**
   - Cuando la ventana activa en ese monitor está maximizada y pertenece a una clase/proceso de navegador conocido (o cualquier app en la lista configurable), Open Notch ofrece tres comportamientos seleccionables por el usuario:
     - **A. Auto-Minimal (Recomendado por defecto):** Reduce el notch a una pestaña/handle minimalista de **`120 × 10 dip`** (o `96 × 16 dip`) con hover dwell de `280 ms` y filtro de velocidad horizontal, dejando libre > 85 % del ancho de la barra de pestañas.
     - **B. Desplazamiento horizontal inteligente (*Smart Offset*):** Permite fijar un desplazamiento horizontal (`Left`, `Center`, `Right-Safe` reservando `180 dip` antes de los botones `— □ ×` de la ventana). En navegadores con pocas pestañas (alineadas a la izquierda), centrar ligeramente a la derecha (`+15%` o zona libre) elimina por completo toda superposición.
     - **C. Click-through + Invocación por borde o atajo:** El notch permanece visible como indicador pasivo semitransparente (opacidad 75 %, 100 % click-through) y solo responde si el cursor se detiene en el centro durante `300 ms` o al pulsar `Win + Alt + N`.
3. **Respeto a Windows Snap Layouts:** La esquina superior derecha (`≥ 180 dip` desde el borde derecho) y los últimos `8 dip` superiores en modo Floating nunca son interceptados por Open Notch, garantizando el funcionamiento intacto de *Maximize Hover Snap Layouts* y el arrastre de ventanas maximizadas.

---

## 8. Fuentes Consultadas

1. **Microsoft Store — Ficha oficial de utilidades comerciales de notch (editor: desarrolladores propietarios de terceros):** Descripción oficial de características (notch interactivo, letras sincronizadas línea a línea, File Shelf, portapapeles, Pomodoro, recordatorios de agua, estilos Minimal Pill / Floating / Frosted Glass, Status Ring, mascota, auto-ocultación en pantalla completa y changelog v1.3.x; ID alfanumérico exacto de Store `[NO VERIFICADO]` en metadatos web indexados).  
   URL: https://apps.microsoft.com/ (búsqueda: *una utilidad comercial de notch* — *desarrolladores propietarios de terceros*)
2. **una utilidad comercial de notch Official Landing Page (Rama Agustiyanto / desarrolladores propietarios de terceros):** Presentación visual y listado de capacidades de utilidades comerciales de notch para Windows 10/11.  
   URL: (referencia comercial eliminada)
3. **Notas de versión de utilidades comerciales de notch v1.3.x (Microsoft Store & GitHub Releases `referencia-externa`):** Mejoras de sombra natural inferior, estética *frosted glass*, optimización con Windows Battery Saver y transiciones de portada de álbum.  
   URL: (referencia comercial eliminada)
4. **Microsoft Learn — Corner Radius in Windows 11 (Fluent Design):** Especificación oficial de radios progresivos (8 px para contenedores top-level/flyouts, 4 px para controles internos, 0 px en ventanas maximizadas/acopladas).  
   URL: https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry
5. **Microsoft Learn — Materials in Windows 11 (Mica & Acrylic):** Diferenciación normativa entre Mica (lienzos persistentes) y Acrylic (superficies transitorias/flyouts).  
   URL: https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/materials
6. **Microsoft Learn — Layering and Elevation in Windows 11:** Rampa de elevación (niveles 1, 2, 8, 32, 128) y combinación de sombras con bordes de 1 px.  
   URL: https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering
7. **Microsoft Learn — Acrylic Material & Theme Resources (`AcrylicBrush`, `TintOpacity`, `TintLuminosityOpacity`, `CardStrokeColorDefault`, `SurfaceStrokeColorFlyout`):** Parámetros técnicos de transparencia y trazos de borde en WinUI 3.  
   URL: https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic
8. **Microsoft Learn — Motion in Windows Apps (Timing & Easing):** Curvas Cubic Bézier estándar (`cubic-bezier(0, 0, 0, 1)` y `cubic-bezier(1, 0, 1, 1)`) y duraciones de referencia (150 ms / 300 ms).  
   URL: https://learn.microsoft.com/en-us/windows/apps/design/motion/timing-and-easing
9. **Microsoft Learn — `SpringScalarNaturalMotionAnimation` (`Microsoft.UI.Composition`):** Propiedades físicas nativas (`DampingRatio`, `Period`, `InitialVelocity`, `FinalValue`) para animaciones de muelle aceleradas por GPU.  
   URL: https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.composition.springscalarnaturalmotionanimation
10. **Microsoft Learn — Typography in Windows 11 (Segoe UI Variable Type Ramp):** Escala tipográfica oficial en effective pixels (Caption 12/16, Body 14/20, Body Large 18/24, Subtitle 20/28, Title 28/36, Title Large 40/52, Display 68/92) y ejes ópticos (`opsz`, `wght`).  
    URL: https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography
11. **Análisis de UX y ergonomía en utilidades Dynamic Island para Windows:** Discusión de comunidad y patrones de diseño sobre colisión con barras de pestañas de navegadores, Ley de Fitts, retardos de hover (200–300 ms) y click-through (`WS_EX_TRANSPARENT`).  
    Fuentes agregadas de comunidad Windows/UX (Reddit, Medium, NotchPixel).
12. **W3C — Web Content Accessibility Guidelines (WCAG) 2.1 / 2.2:** Requisitos normativos de contraste de texto (AA 4.5:1 / 3:1, AAA 7:1 / 4.5:1) y contraste no textual de componentes UI (SC 1.4.11, 3:1).  
    URL: https://www.w3.org/WAI/WCAG21/Understanding/contrast-minimum.html  
    URL: https://www.w3.org/WAI/WCAG21/Understanding/non-text-contrast.html
13. **Microsoft Learn — `UISettings.AnimationsEnabled` y Win32 `SPI_GETCLIENTAREAANIMATION`:** Consulta y suscripción dinámica a la preferencia del sistema de efectos de animación (*Reduced Motion*) en WinUI 3 y Composition.  
    URL: https://learn.microsoft.com/en-us/uwp/api/windows.ui.viewmanagement.uisettings.animationsenabled
14. **Microsoft Fluent UI System Icons (GitHub — Licencia MIT) y Segoe Fluent Icons:** Especificación de tamaños ópticos (16, 20, 24 px), variantes Regular/Filled y términos de licencia MIT.  
    URL: https://github.com/microsoft/fluentui-system-icons  
    URL: https://learn.microsoft.com/en-us/windows/apps/design/style/segoe-fluent-icons-font
15. **Microsoft Learn — High DPI Desktop Application Development on Windows (Per-Monitor DPI Awareness v2):** Declaración de manifiesto `PerMonitorV2`, manejo de `WM_DPICHANGED`, `WM_GETDPISCALEDSIZE` y escalado multi-monitor.  
    URL: https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows
