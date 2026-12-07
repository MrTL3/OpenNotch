# Investigación Técnica y Funcional de utilidades comerciales de notch (Windows)

> **Proyecto:** Open Notch — Hito 0 (Investigación completa y definición técnica)  
> **Rol:** Agente 1 — Dynamic Notch UX Research  
> **Convenciones de trazabilidad:**  
> - `[HECHO]` Afirmación respaldada por evidencia pública verificada (con referencia numerada a la sección de Fuentes).  
> - `[NO VERIFICADO]` Dato no encontrado o sin confirmación pública fiable tras búsqueda exhaustiva.  
> - `[HIPÓTESIS]` Inferencia técnica razonada a partir de hechos observables (no confirmada directamente por el autor).  
> - `[PROPUESTA]` Definición o ampliación planteada para **Open Notch**.

---

## 1. Ficha del producto

| Campo | Detalle | Etiqueta |
| :--- | :--- | :--- |
| **Nombre comercial** | **una utilidad comercial de notch** (con nivel superior **utilidades comerciales de notch**) | `[HECHO]` [1][2] |
| **Autor / Editor** | Desarrollado por **Rama Agustiyanto** (usuario de GitHub `rama2555`) y publicado bajo el nombre **desarrolladores propietarios de terceros** en Microsoft Store. | `[HECHO]` [1][3][4] |
| **Categoría** | Utilidad de escritorio / barra dinámica tipo *Dynamic Island* ("living notch") para Windows. | `[HECHO]` [1][2] |
| **Canales de distribución** | 1. **Microsoft Store** (editor: **desarrolladores propietarios de terceros**, recomendado por el autor para actualizaciones automáticas y ausencia de alertas de antivirus; ID alfanumérico exacto de Store: `[NO VERIFICADO]` en metadatos web indexados).<br>2. **Descarga directa** desde GitHub Releases (`github.com/referencia-externa/releases`) y web oficial (`(sitio externo eliminado) utilidad comercial de notch`) en formato `.zip` (`Installer.zip`) con instalador ejecutable (`Installer.exe`). | `[HECHO]` [2][3][4][5][6] |
| **Requisitos de SO** | **Windows 10 versión 17763.0 (1809) o superior** y **Windows 11**. Requisitos mínimos de periféricos: teclado y ratón integrados. | `[HECHO]` [1][7] |
| **Tamaño del paquete** | Aproximadamente **1.8 MB – 1.9 MB** en la ficha de Microsoft Store. | `[HECHO]` [1][7] |
| **Modelo de negocio** | **Freemium propietario** (código cerrado). No requiere creación de cuenta, ni suscripción mensual, ni muestra telemetría/analítica. | `[HECHO]` [2][8][9] |
| **Precios verificados** | - **una utilidad comercial de notch (Free):** Descarga y uso gratuito de las funciones base.<br>- **utilidades comerciales de notch:** Compra única perpetua (*one-time purchase*) de **$2.99 USD** en Microsoft Store (con ajuste de precios regionales y alternativa de pago local mediante **QRIS** en Indonesia con activación por clave de licencia). | `[HECHO]` [1][2][5][8] |
| **Licencia de software** | Propietaria (NO es código abierto bajo licencia OSI). Aunque utiliza un repositorio público en GitHub para publicar *releases*, *issues* y la landing page de GitHub Pages, no distribuye código fuente abierto reutilizable. | `[HECHO]` [2][6] |

---

## 2. Catálogo funcional exhaustivo verificado

### A. Dynamic Notch (Comportamiento, estados y navegación)
- **Estados del notch:**
  - **Reposo / Compacto:** Permanece discretamente anclado en el borde superior central de la pantalla en forma compacta o estilo *pill* minimalista `[HECHO]` [1][2].
  - **Expandido:** Se despliega con animaciones suaves (optimizadas para menor consumo en v1.3) para mostrar reproductor, productividad, *shelf*, widgets o resultados de *Ask una utilidad comercial de notch* `[HECHO]` [1][2][5].
  - **Flotante (*Floating style*):** Modo visual de **utilidades comerciales de notch** que desancla el notch del borde superior para que flote sobre la pantalla `[HECHO]` [1].
  - **Oculto en pantalla completa:** Detección automática que oculta el notch durante videojuegos en pantalla completa, reproducción de vídeo a pantalla completa y presentaciones `[HECHO]` [1][2].
- **Disparadores de interacción:**
  - **Hover (pasar el cursor)** y **clic** sobre el notch para expandir o cambiar vistas `[HECHO]` [2][4].
  - **Arrastrar archivos (Drag & Drop)** hacia la zona superior para activar el *File Shelf* `[HECHO]` [1][2].
  - **Notificaciones entrantes:** Muestra una píldora breve (*short pill*) de lectura rápida al llegar mensajes/notificaciones `[HECHO]` [1].
  - **Atajos de teclado globales:** Verificados `Ctrl + Alt + Space` (*Ask una utilidad comercial de notch*) y `Ctrl + Alt + T` (*Smart OCR*) `[HECHO]` [5]. Otros atajos configurables por el usuario: `[NO VERIFICADO]`.
- **Paneles y páginas secundarias:**
  - **Página `Today` (Pro):** Vista agregada del día (agenda de Google Calendar, vista de tareas/calendario) `[HECHO]` [1].
  - **Página `Widgets` (Pro):** Página de widgets personalizables (clima, batería, hora, etc.) `[HECHO]` [1][2][5].
  - **Vista de música / letras sincronizadas** y **Shelf + Clipboard** `[HECHO]` [1][5].
  - Existencia de una página nombrada literalmente `Home`: `[NO VERIFICADO]` (la documentación pública nombra explícitamente `Today page`, `Widgets`, `Shelf` y el reproductor, sin confirmar el rótulo exacto `Home`).
- **Mascota y anillo de estado:**
  - **Mascota (*Mascot*):** Opción de personalización que coloca un pequeño personaje animado dentro del notch `[HECHO]` [1].
  - **Anillo de estado (*Status ring*):** Indicador visual circular en el notch capaz de reflejar estados como el nivel de batería `[HECHO]` [1][4].

### B. Multimedia
- **Reproductores soportados:** Compatible con cualquier reproductor que exponga sesiones multimedia estándar de Windows (verificados en documentación: **Spotify**, **Apple Music** y pestañas de navegadores como **YouTube**) `[HECHO]` [2][4].
- **Controles y presentación:**
  - Controles de reproducción (reproducir/pausar, pista anterior/siguiente) y control deslizante de volumen `[HECHO]` [1][2].
  - Portada del álbum (*Album Art*) con transición animada fluida hacia el reproductor al abrir el notch (*Album Art Glides*, añadido en v1.3) `[HECHO]` [5].
  - Seguimiento de duración de pista (el changelog confirma correcciones de precisión de duración específicamente para Apple Music) `[HECHO]` [4]. Barra de progreso interactiva con *seeking* (arrastrar para adelantar/retroceder): `[NO VERIFICADO]`.
- **Letras sincronizadas (*Synced Lyrics*):**
  - Funcionan en tiempo real tipo karaoke, redimensionando y animando el contenedor dinámicamente con cada línea de la canción `[HECHO]` [1][2].
  - **Fuente verificada:** API pública de **LRCLIB** (`lrclib.net`), consultada enviando título, artista y duración de la canción activa `[HECHO]` [2][9]. Si una canción nueva o local no está indexada en LRCLIB, no muestra letras `[HECHO]` [5].
- **Gestión de múltiples reproductores:**
  - Soporte verificado desde v1.1/v1.2 (*Smart Media Switching*): rastrea fuentes activas de audio y permite cambiar entre reproductores haciendo **clic sobre la portada del álbum** `[HECHO]` [4].

### C. Productividad
- **Pomodoro:** Temporizador de enfoque integrado con diseño circular e indicador visual tipo *Live Activity* ("breathing indicator") `[HECHO]` [1][4]. En la versión gratuita ofrece duraciones estándar; en **utilidades comerciales de notch** permite configurar **duraciones personalizadas** `[HECHO]` [1]. (El valor exacto por defecto en minutos, p. ej. 25/5, figura como `[NO VERIFICADO]`).
- **Recordatorio de hidratación (*Water Reminder*):** Recordatorios periódicos de ingesta de agua con registro diario guardado localmente `[HECHO]` [1][9].
- **Lista de tareas (*To-do list*) y vista calendario:** Lista diaria de tareas en la versión gratuita `[HECHO]` [1]. La vista mensual / *To-do calendar* y la integración con **Google Calendar** están disponibles en **utilidades comerciales de notch** `[HECHO]` [1][5].
- **Horarios de oración (*Worldwide Prayer Times*):** Módulo opcional con cálculo solar local (*sun arc*), recordatorios discretos y opción para pausar automáticamente la música durante los intervalos de oración `[HECHO]` [1][4][5].
- **Funciones de productividad NO confirmadas en una utilidad comercial de notch:**
  - Temporizadores múltiples/genéricos independientes del Pomodoro: `[NO VERIFICADO]`.
  - Módulo dedicado de notas rápidas (*Quick Notes*): `[NO VERIFICADO]`.
  - Alarmas independientes (fuera de Pomodoro, hidratación, calendario y oración): `[NO VERIFICADO]`.

### D. File Shelf & Portapapeles
- **File Shelf (bandeja temporal de archivos):**
  - Permite arrastrar y soltar archivos sobre el notch para mantenerlos a mano y arrastrarlos posteriormente hacia cualquier aplicación o carpeta `[HECHO]` [1][2].
  - Soporta **selección múltiple** mediante `Ctrl + clic` y `Shift + clic` (introducido en v1.1/v1.2) `[HECHO]` [4].
  - Se almacena localmente en el directorio del perfil de usuario `[HECHO]` [9].
  - Previsualizaciones enriquecidas de documentos/imágenes dentro del Shelf: `[NO VERIFICADO]`.
  - Persistencia y recuperación garantizada tras reinicio del sistema: `[HIPÓTESIS]` (al guardarse en el directorio del perfil de usuario según la política de privacidad [9], es probable que persista, pero el comportamiento exacto de expiración/recuperación es `[NO VERIFICADO]`).
- **Historial del portapapeles (*Clipboard History*):**
  - Se ubica junto al *File Shelf*, permitiendo copiar de nuevo con un clic o arrastrar elementos hacia fuera `[HECHO]` [1][5].
  - **Límite gratuito verificado:** **5 elementos** recientes `[HECHO]` [4][5].
  - **utilidades comerciales de notch:** Desbloquea un historial extendido de mayor capacidad `[HECHO]` [1]. (El tope numérico exacto en Pro, o si es ilimitado, es `[NO VERIFICADO]`).

### E. Integración con Windows
| Integración / HUD | Estado en una utilidad comercial de notch | Evidencia y detalle |
| :--- | :--- | :--- |
| **HUD de volumen** | Confirmado `[HECHO]` | Intercepta teclas multimedia mediante hook de bajo nivel para mostrar overlay limpio [2][5][9]. |
| **HUD de brillo** | Confirmado `[HECHO]` | Overlay visual al modificar el brillo del sistema [2][5][9]. |
| **HUD de Caps Lock** | Confirmado `[HECHO]` | Indicador visual al activar/desactivar Bloq Mayús [2][5][9]. |
| **Idioma / distribución de teclado** | Confirmado `[HECHO]` | Indicador visual de cambio de *keyboard layout/language* [2][5][9]. |
| **Notificaciones de Windows** | Confirmado `[HECHO]` | Píldora breve emergente (*short pill*) al recibir notificaciones [1]. |
| **Estado de batería** | Confirmado `[HECHO]` | Visible mediante *status ring* y widgets; incluye optimización para *Windows Battery Saver* (v1.3) [2][4][5]. |
| **Detección de pantalla completa** | Confirmado `[HECHO]` | Ocultación automática en juegos, vídeos y presentaciones [1][4]. |
| **Ajustes avanzados de HUD y popups** | Confirmado (Pro) `[HECHO]` | Personalización de HUD/popups reservada a utilidades comerciales de notch [1]. |
| **HUD dedicado de Wi-Fi** | `[NO VERIFICADO]` | Sin confirmación oficial en la documentación de utilidades comerciales de notch (no confundir con funciones de transferencia Wi-Fi de competidores como NotchPixel). |
| **HUD dedicado de Bluetooth / Auriculares** | `[NO VERIFICADO]` | No consta confirmación oficial en una utilidad comercial de notch (las menciones de batería de AirPods/aurbuds en búsquedas correspondían a NotchPixel, no a una utilidad comercial de notch). Solo consta corrección de interferencia con mandos Bluetooth en v1.1/v1.2 [4]. |
| **Inicio automático con Windows** | `[NO VERIFICADO]` | Funcionalidad estándar esperada (`[HIPÓTESIS]`), pero no documentada explícitamente en las fuentes públicas consultadas. |

### F. Personalización
- **Ajustes de forma y estilo:** Ajuste de tamaño del notch, modo *pill* minimalista, mascota animada y *status ring* `[HECHO]` [1].
- **Estilos exclusivos Pro:** **Frosted Glass** (efecto cristal esmerilado con estabilidad de sombras mejorada en v1.3) y **Floating style** (notch desanclado flotante) `[HECHO]` [1][5].
- **Multi-monitor:** **Display picker** (selector de monitor donde vive el notch), reservado a **utilidades comerciales de notch** `[HECHO]` [1].
- **HUD y popups:** Controles de configuración de HUD/popups en **utilidades comerciales de notch** `[HECHO]` [1].
- **Atajos documentados:** `Ctrl + Alt + Space` (*Ask una utilidad comercial de notch*), `Ctrl + Alt + T` (*Smart OCR*), `Tab` (cambiar a pestaña *Translate* dentro de *Ask una utilidad comercial de notch*) `[HECHO]` [5].
- **Editor completo de temas/colores personalizados:** `[NO VERIFICADO]`.

### G. Funciones AI y Utilidades (utilidades comerciales de notch / v1.3)
- **Ask una utilidad comercial de notch (Pro):** Asistente de IA integrado directamente en el notch, invocable con `Ctrl + Alt + Space`. Funciona bajo modelo **BYOK** (*Bring Your Own Key*) utilizando la **propia clave gratuita de Gemini API** del usuario (también se mencionan integraciones compatibles con Google Cloud Vertex AI en fichas de Store) `[HECHO]` [1][5].
- **Translate (Pro):** Traducción lado a lado con detección automática de idioma, accesible presionando `Tab` dentro de *Ask una utilidad comercial de notch* (apoyada en la clave Gemini del usuario) `[HECHO]` [5].
- **Smart OCR:** Reconocimiento óptico de caracteres invocable con `Ctrl + Alt + T` para seleccionar un área de pantalla y copiar texto. Funciona **100% offline** mediante el motor nativo de reconocimiento de texto de Windows `[HECHO]` [5]. (Nivel exacto Free vs Pro: listado frecuentemente junto al paquete v1.3/Pro en la Store `[HECHO]` [1], pero su disponibilidad exacta en Free es `[NO VERIFICADO]`).
- **Quick Math & Conversor de divisas/unidades:** Cálculo matemático rápido y conversión de monedas/unidades mientras se escribe `[HECHO]` [1][5].
- **Clima (*Weather*, Pro):** Widget meteorológico impulsado por **MET Norway**. Si se usa "Mi ubicación", las coordenadas se redondean a ~1 km por privacidad antes de consultar el servicio `[HECHO]` [1][5].

---

## 3. Tabla comparativa estricta: Gratuito vs utilidades comerciales de notch

| Funcionalidad | una utilidad comercial de notch Free | utilidades comerciales de notch ($2.99 USD pago único) | Evidencia |
| :--- | :---: | :---: | :--- |
| Notch interactivo en borde superior + modo pill minimalista | Sí | Sí | `[HECHO]` [1][5] |
| Ocultación automática en pantalla completa | Sí | Sí | `[HECHO]` [1] |
| Controles multimedia + portada + volumen + cambio de fuente | Sí | Sí | `[HECHO]` [1][4] |
| Letras sincronizadas (LRCLIB) | Sí | Sí | `[HECHO]` [1][2] |
| File Shelf (arrastrar/soltar + multiselección) | Sí | Sí | `[HECHO]` [1][4] |
| Historial del portapapeles | Limitado (**5 ítems**) | **Extendido** (límite exacto `[NO VERIFICADO]`) | `[HECHO]` [1][4][5] |
| Temporizador Pomodoro | Duración estándar | **Duraciones personalizables** | `[HECHO]` [1] |
| Recordatorios de agua y lista de tareas diaria | Sí | Sí | `[HECHO]` [1] |
| HUDs básicos (volumen, brillo, Caps Lock, idioma) + notificaciones pill | Sí | Sí + **controles avanzados de HUD/popups** | `[HECHO]` [1][2][5] |
| Mascota animada y Status Ring | Sí | Sí | `[HECHO]` [1] |
| Horarios de oración globales (*Prayer Times*) | `[NO VERIFICADO]` (mencionado como opcional/Pro según versión) | Sí | `[HECHO]` [1] / `[NO VERIFICADO]` en Free |
| **Ask una utilidad comercial de notch** (IA con Gemini API key propia) | No | **Sí** | `[HECHO]` [1][5] |
| **Translate** (traducción lado a lado) | No | **Sí** | `[HECHO]` [1][5] |
| **Smart OCR** (offline Windows OCR) | `[NO VERIFICADO]` | **Sí** | `[HECHO]` [1][5] |
| **Quick Math & conversor de divisas** | `[NO VERIFICADO]` | **Sí** | `[HECHO]` [1][5] |
| **Página Today** + **Google Calendar** + **To-do Calendar** | No | **Sí** | `[HECHO]` [1] |
| **Widget de Clima** (MET Norway) y **Página de Widgets** | No | **Sí** | `[HECHO]` [1][5] |
| **Frosted Glass** y **Floating style** | No | **Sí** | `[HECHO]` [1] |
| **Display Picker** (selección de monitor en multi-pantalla) | No | **Sí** | `[HECHO]` [1] |

---

## 4. Arquitectura y tecnología observable de utilidades comerciales de notch

- **Naturaleza del código:** **Código cerrado (propietario)** `[HECHO]` [2][6]. El repositorio `github.com/referencia-externa` únicamente aloja empaquetados de instalación (`Installer.zip` / `Installer.exe`), el rastreador de incidencias y la web de documentación; el autor no ha publicado el lenguaje ni el código fuente `[HECHO]` [6].
- **Indicadores técnicos observables verificados:**
  - **Huella binaria extremadamente ligera:** ~1.8 MB – 1.9 MB en Microsoft Store `[HECHO]` [1][7].
  - **Compatibilidad WinRT/Win10:** Requiere Windows 10 build `17763` (1809) o superior `[HECHO]` [1][7], umbral habitual de APIs modernas de Windows 10 (WinRT Media/OCR/Store).
  - **Hooks de bajo nivel:** El FAQ y la política de privacidad confirman explícitamente que una utilidad comercial de notch utiliza hooks de teclado/sistema de bajo nivel para capturar teclas de volumen, brillo, Caps Lock e idioma `[HECHO]` [5][9].
  - **APIs nativas locales:** Utiliza el motor nativo offline de **Windows OCR** para *Smart OCR*, sesiones multimedia de Windows (SMTC) para reproductores y eventos de *Windows Battery Saver* `[HECHO]` [2][5].
  - **Persistencia y privacidad:** Almacenamiento exclusivamente local en el directorio de perfil de usuario, sin backend propio de telemetría ni cuentas. Solo realiza peticiones salientes a terceros bajo demanda: `lrclib.net` (letras), MET Norway (clima), Google Gemini/Vertex AI (con clave del usuario) y Google Calendar / Microsoft Store `[HECHO]` [5][9].
- **Inferencia de stack tecnológico `[HIPÓTESIS]`:**
  - Con ~1.9 MB de tamaño instalado, queda **descartado Electron** (que supera los 80–150 MB) y es muy improbable cualquier runtime autocontenido pesado.
  - Es muy probable que esté implementado en **C++/Win32 + Direct2D/WinRT** o en **C# / WPF (.NET dependiente de framework)**, lo cual explicaría tanto el peso mínimo como el acceso directo a Win32 hooks y APIs WinRT. Sin embargo, el lenguaje y framework exactos son **`[NO VERIFICADO]`**.

---

## 5. Limitaciones conocidas, quejas de usuarios y puntos débiles

1. **Ausencia de código abierto pese a usar hooks de teclado de bajo nivel `[HECHO]`:** Al emplear hooks globales de teclado en un binario de código cerrado, el instalador independiente (`.exe`) dispara **falsos positivos en antivirus** (confirmado en el propio FAQ de utilidades comerciales de notch [5]) y exige confianza ciega por parte del usuario en su política de privacidad.
2. **Incidencias históricas de estabilidad en overlays de Windows `[HECHO]`:** Los changelogs oficiales reflejan fricciones técnicas reales en versiones tempranas (corregidas progresivamente en v1.1–v1.3):
   - Minimización accidental de videojuegos en pantalla completa por la ventana del overlay `[HECHO]` [4].
   - Interferencia de hooks en segundo plano con mandos Bluetooth `[HECHO]` [4].
   - Desaparición de archivos en el *File Shelf* si se cancelaba un arrastre hacia el escritorio `[HECHO]` [4].
   - Inconsistencias en cambios de pista y duración incorrecta en Apple Music `[HECHO]` [4].
3. **Barreras de pago en ergonomía básica `[HECHO]`:** Funciones fundamentales para usuarios de escritorio modernos —como elegir monitor (**Display picker**), estilo **Frosted Glass**, modo **Floating**, duraciones personalizadas de **Pomodoro** o guardar más de **5 elementos** en el portapapeles— están bloqueadas tras utilidades comerciales de notch `[HECHO]` [1][5].
4. **Adopción y validación pública limitada `[HECHO]`:** Al momento de la investigación, la ficha de utilidades comerciales de notch en Microsoft Store no presentaba un volumen significativo de reseñas públicas indexadas `[HECHO]` [10], y la actividad en foros como Reddit es escasa en comparación con herramientas consolidadas `[HECHO]` [11].
5. **Dependencia de servicios externos y carencias para perfiles técnicos `[HECHO]` / `[HIPÓTESIS]`:**
   - Las letras dependen enteramente de que la canción exista en LRCLIB `[HECHO]` [5].
   - Carece de monitorización técnica de sistema (CPU, RAM, GPU, red, temperaturas), control rápido de aplicaciones/procesos, lanzador de comandos o **sistema de plugins** comunitarios (`[NO VERIFICADO]` que existan en una utilidad comercial de notch; ausentes en toda su documentación oficial).

---

## 6. Diferenciación explícita: Paridad con utilidades comerciales de notch vs Ampliaciones de Open Notch

La siguiente matriz establece la frontera exacta entre lo que **Open Notch** implementará para lograr paridad completa (y 100% gratuita/abierta) con utilidades comerciales de notch frente a las capacidades diferenciales propias de Open Notch:

| Dominio | Paridad original con utilidades comerciales de notch (todo gratis y Open Source en Open Notch) `[PROPUESTA]` | Ampliaciones propias de Open Notch `[PROPUESTA]` |
| :--- | :--- | :--- |
| **Notch & UI** | Estados compacto/pill, expandido, flotante, *Frosted Glass* / acrílico, *Display Picker* multi-monitor, ocultación inteligente en pantalla completa, *status ring* y mascota opcional. | Perfiles visuales/temas completos editables, soporte multi-posición (bordes/esquinas opcionales), motor de animaciones a alta tasa de refresco y accesibilidad por teclado completa. |
| **Multimedia** | Control SMTC (Spotify, navegadores, etc.), portadas animadas, volumen, cambio entre múltiples reproductores y letras sincronizadas (LRCLIB). | Barra de progreso interactiva (*seek*) verificada, visualizador de espectro ligero, caché local de letras y soporte de fuentes de letras extensibles vía plugin. |
| **Productividad** | Pomodoro con duraciones personalizables, recordatorio de agua, lista de tareas diaria, vista de calendario / Google Calendar y módulo opcional de horarios de oración. | **Temporizador avanzado** (múltiples cronómetros, cuentas atrás simultáneas y alarmas independientes), **notas rápidas** con persistencia Markdown y sincronización opcional con servicios externos. |
| **Shelf & Portapapeles** | *File Shelf* con arrastrar/soltar, multiselección y recuperación segura ante arrastres cancelados. | **Portapapeles avanzado ilimitado y gratuito**: búsqueda instantánea, fijado (*pin*), categorías (texto, código, enlaces, imágenes), previsualización enriquecida y reglas de exclusión de gestores de contraseñas. |
| **Integración Windows & Sistema** | HUDs de volumen, brillo, Caps Lock, idioma de teclado, notificaciones en píldora y estado de batería. | **Monitor de rendimiento en tiempo real en espacio de usuario `asInvoker`** (CPU, RAM, GPU uso/VRAM y tráfico de red —excluyendo temperaturas de núcleo en v1 para no requerir drivers de kernel bloqueados por HVCI/Defender—), **HUDs completos de Wi-Fi, Bluetooth y batería de auriculares**, **info del sistema** detallada y **control de aplicaciones** (cambio rápido, volumen por app, cierre/enfoque). |
| **Utilidades, Control y Extensibilidad** | *Ask* (IA BYOK opcional), traducción, *Smart OCR* offline (Windows OCR), calculadora rápida/conversor y clima. | **Panel de accesos rápidos** (micrófono mute, capturas, toggles de sistema), **atajos globales personalizables**, **integraciones externas opcionales** (p. ej. estado de agentes IA / webhooks / CLI) y **arquitectura de plugins** documentada para extensiones de terceros. |
| **Confianza y Licencia** | Almacenamiento local sin cuentas ni telemetría. | **100% Open Source auditable** (eliminando la caja negra sobre hooks de teclado) y cero funciones tras muros de pago. |

---

## 7. Fuentes consultadas

1. **Microsoft Store — Ficha oficial de utilidades comerciales de notch (editor: desarrolladores propietarios de terceros):** `https://apps.microsoft.com/` (búsqueda: *una utilidad comercial de notch* — *desarrolladores propietarios de terceros*; ID alfanumérico de Store `[NO VERIFICADO]`) — Respalda: autor/editor (desarrolladores propietarios de terceros / Rama Agustiyanto), requisitos (Windows 10 17763+), tamaño (~1.8–1.9 MB), catálogo completo de funciones Free vs Pro, precio de utilidades comerciales de notch ($2.99 USD pago único), Today page, Frosted Glass, Floating style, Display Picker, HUD/popup settings, Mascot, Status Ring y ocultación en pantalla completa.
2. **AlternativeTo — Perfil de utilidades comerciales de notch:** `https://alternativeto.net` (entrada de utilidades comerciales de notch para Windows) — Respalda: naturaleza propietaria freemium (no código abierto), enlaces oficiales (`(sitio externo eliminado) utilidad comercial de notch`), integración LRCLIB, reproductores soportados, HUDs de volumen/brillo/Caps Lock/idioma y posicionamiento frente a alternativas de macOS.
3. **Sitio web oficial de utilidades comerciales de notch (GitHub Pages):** `(referencia comercial eliminada)` — Respalda: precios y pago local QRIS, FAQ oficial (LRCLIB, Smart OCR offline nativo de Windows, ubicación redondeada a ~1 km con MET Norway, falsos positivos de antivirus por hooks de teclado), atajos (`Ctrl+Alt+Space`, `Ctrl+Alt+T`, `Tab`), modelo BYOK con Gemini API key y límite de 5 ítems en portapapeles gratuito.
4. **Repositorio oficial en GitHub (`referencia-externa`):** `(referencia comercial eliminada) y `(referencia comercial eliminada) — Respalda: changelogs v1.1/v1.2 (Prayer Times con sun arc y pausa automática de media, multiselección `Ctrl`/`Shift`, Smart Media Switching al clicar portada, corrección de bugs de minimización de juegos fullscreen, mandos Bluetooth, cancelación de drag-out y Apple Music), *status ring* con batería y rastreador de incidencias.
5. **Changelogs de versión v1.3 (Microsoft Store & GitHub Pages):** `apps.microsoft.com` y `(sitio externo eliminado) utilidad comercial de notch` — Respalda: *Ask una utilidad comercial de notch*, *Translate*, *Smart OCR*, *Quick Math & Currency*, *Album Art Glides*, optimizaciones para *Windows Battery Saver*, sombras/Frosted Glass mejorados y licenciamiento regional.
6. **GitHub Releases de `referencia-externa` (empaquetado):** `(referencia comercial eliminada) — Respalda: distribución en `Installer.zip` / `Installer.exe` sin código fuente abierto en el repositorio.
7. **Especificaciones de sistema en Microsoft Store (`apps.microsoft.com`):** Respalda: Windows 10 versión 17763.0+, requisitos de teclado/ratón y tamaño aproximado de descarga (~1.8–1.9 MB).
8. **Política de distribución y precios en `(sitio externo eliminado) utilidad comercial de notch`:** Respalda: modelo freemium sin suscripciones ni cuentas, y compra perpetua vía Store o clave de licencia.
9. **Política de privacidad de utilidades comerciales de notch (referenciada en Microsoft Store y web oficial):** `apps.microsoft.com` / `(sitio externo eliminado) utilidad comercial de notch` — Respalda: almacenamiento estrictamente local en perfil de usuario, ausencia de analítica/cuentas, alcance restringido del hook de teclado (solo volumen/brillo/Caps Lock/idioma) y detalle de peticiones externas a LRCLIB y Microsoft Store.
10. **Sección de reseñas de Microsoft Store para una utilidad comercial de notch (desarrolladores propietarios de terceros):** `apps.microsoft.com` — Respalda: ausencia de reseñas y valoraciones públicas indexadas al momento de la consulta.
11. **Comunidades de personalización Windows en Reddit (`reddit.com` — r/Windows11, r/windowsapps, r/coolgithubprojects):** Respalda: contexto del ecosistema de notches en Windows y escasa presencia de hilos dedicados específicamente a quejas detalladas sobre una utilidad comercial de notch frente a competidores.
