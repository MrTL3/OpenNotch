// SPDX-License-Identifier: MPL-2.0
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using OpenNotch.Core;

namespace OpenNotch.UI;

/// <summary>
/// Live, lossless WPF logical/visual-tree localizer supporting instant zero-restart switching
/// between es-ES (source) and en-US across all static XAML labels, headers, tooltips, context menus,
/// and code-constructed controls without interfering with data-bound properties.
/// </summary>
public static class UiLocalizer
{
    private static readonly DependencyProperty OriginalTextProperty =
        DependencyProperty.RegisterAttached("OriginalText", typeof(string), typeof(UiLocalizer), new PropertyMetadata(null));

    private static readonly DependencyProperty OriginalHeaderProperty =
        DependencyProperty.RegisterAttached("OriginalHeader", typeof(string), typeof(UiLocalizer), new PropertyMetadata(null));

    private static readonly DependencyProperty OriginalToolTipProperty =
        DependencyProperty.RegisterAttached("OriginalToolTip", typeof(string), typeof(UiLocalizer), new PropertyMetadata(null));

    private static readonly DependencyProperty OriginalTitleProperty =
        DependencyProperty.RegisterAttached("OriginalTitle", typeof(string), typeof(UiLocalizer), new PropertyMetadata(null));

    private static readonly DependencyProperty AutoHookedProperty =
        DependencyProperty.RegisterAttached("AutoHooked", typeof(bool), typeof(UiLocalizer), new PropertyMetadata(false));

    private static readonly Dictionary<string, string> EsToEn = new(StringComparer.Ordinal)
    {
        // Window & Navigation
        ["Open Notch — Configuración"] = "Open Notch — Settings",
        ["Configuración de Open Notch"] = "Open Notch Settings",
        ["Configuración"] = "Settings",
        ["Configuración..."] = "Settings...",
        ["General"] = "General",
        ["Apariencia"] = "Appearance",
        ["Notch y Monitores"] = "Notch & Monitors",
        ["Widgets y Productividad"] = "Widgets & Productivity",
        ["Integraciones"] = "Integrations",
        ["Privacidad y Red"] = "Privacy & Network",
        ["Atajos"] = "Hotkeys",
        ["Atajos globales"] = "Global Hotkeys",
        ["Plugins y Acerca de"] = "Plugins & About",
        ["Minimizar"] = "Minimize",
        ["Maximizar / Restaurar"] = "Maximize / Restore",
        ["Cerrar"] = "Close",
        ["Atrás"] = "Back",
        ["Siguiente"] = "Next",
        ["Anterior"] = "Previous",
        ["Omitir"] = "Skip",
        ["Salir de Open Notch"] = "Exit Open Notch",
        ["100% Local-First • 0 Telemetría"] = "100% Local-First • 0 Telemetry",
        ["•  Asistente de bienvenida"] = "•  Welcome Wizard",
        ["•  Autor:"] = "•  Author:",
        ["•  Licencia:"] = "•  License:",

        // Notch Context Menu & Header Controls
        ["Fijar panel"] = "Pin panel",
        ["Desfijar panel"] = "Unpin panel",
        ["Fijar / Desfijar"] = "Pin / Unpin",
        ["Fijar / Desfijar panel"] = "Pin / Unpin panel",
        ["Fijar / Desfijar panel expandido"] = "Pin / Unpin expanded panel",
        ["Fijar panel (Win+Alt+P)"] = "Pin panel (Win+Alt+P)",
        ["Estilo de anclaje"] = "Anchor style",
        ["Docked Notch (Borde superior)"] = "Docked Notch (Top edge)",
        ["Floating Pill (Cápsula flotante)"] = "Floating Pill (Detached)",
        ["Barra superior mínima (Solo línea fina)"] = "Minimal Top Bar (Thin line)",
        ["Ocultar 30 min"] = "Snooze 30 min",
        ["Ocultar Notch en capturas y pantalla compartida"] = "Hide Notch from screen capture & sharing",
        ["Página anterior"] = "Previous page",
        ["Página siguiente"] = "Next page",
        ["Volver al panel"] = "Back to panel",

        // Lumen Companion
        ["¡Haz clic para acariciar a Lumen!"] = "Click to pet Lumen!",
        ["¡Hola! Soy Lumen. Completa Pomodoros o hábitos reales para subirme de nivel ✨"] = "Hi! I'm Lumen. Complete Pomodoros or real habits to level me up ✨",
        ["Lumen · Feliz ✨"] = "Lumen · Happy ✨",
        ["Lumen ✨ · Clic izq: acariciar · Clic der: cuidar y acciones"] = "Lumen ✨ · Left-click: pet · Right-click: care & actions",
        ["Lumen sigue el ritmo de tu música 🎵 · ¡Haz clic para que salte!"] = "Lumen dances to your music 🎵 · Click to make it jump!",
        ["Nv. 1 · Chispa"] = "Lv. 1 · Spark",
        ["♥ Felicidad"] = "♥ Mood",
        ["⚡ Energía"] = "⚡ Energy",
        ["✋ Mimos"] = "✋ Pet",
        ["🍎 Alimentar"] = "🍎 Feed",
        ["✨ Jugar"] = "✨ Play",
        ["😴 Siesta"] = "😴 Nap",
        ["🍅 Pomodoro"] = "🍅 Pomodoro",
        ["💧 +1 Vaso"] = "💧 +1 Glass",
        ["⚡ Awake"] = "⚡ Awake",
        ["🎙 Mic"] = "🎙 Mic",

        // Media & Lyrics
        ["Letras"] = "Lyrics",
        ["Letras sincronizadas"] = "Synced lyrics",
        ["Mostrar u ocultar panel de letras"] = "Show or hide lyrics panel",
        ["Recargar letras"] = "Reload lyrics",
        ["Silenciar / Activar audio"] = "Mute / Unmute audio",
        ["Volumen"] = "Volume",

        // Pomodoro, Water, File Shelf, Clipboard (Dedicated pages & XAML)
        ["Sesiones hoy: "] = "Sessions today: ",
        ["Progreso de ronda"] = "Round progress",
        ["Largo"] = "Long",
        ["Meta diaria"] = "Daily goal",
        [" · Meta diaria"] = " · Daily goal",
        ["+1 vaso"] = "+1 glass",
        ["Posponer 1h"] = "Snooze 1h",
        ["Suelta archivos aquí"] = "Drop files here",
        ["Arrastra fuera para mover sin duplicar · Ctrl para copiar"] = "Drag out to move without copying · Ctrl to copy",
        ["Arrastra cualquier archivo fuera para moverlo"] = "Drag any file out to move it",
        ["Arrastra aquí para guardarlos a mano"] = "Drop files here to keep them handy",
        ["Arrastra archivos aquí"] = "Drop files here",
        ["Soltar archivos en File Shelf"] = "Drop files into File Shelf",
        ["Suelta archivos para aparcarlos y arrástralos fuera a cualquier ventana sin perder el original."] = "Drop files to park them and drag them out to any window without losing the original.",
        ["Arrastra esta tarjeta hacia otra app para compartir el archivo"] = "Drag this card into another app to move or share the file",
        ["Abrir"] = "Open",
        ["Mostrar en Explorador"] = "Show in Explorer",
        ["Copiar ruta"] = "Copy path",
        ["Quitar del Shelf"] = "Remove from Shelf",
        ["Limpiar"] = "Clear",
        ["Limpiar todo"] = "Clear all",
        ["Portapapeles"] = "Clipboard",
        ["Buscar en el portapapeles..."] = "Search clipboard...",
        ["Buscar en historial..."] = "Search history...",
        ["Buscar..."] = "Search...",
        ["Incógnito"] = "Incognito",
        ["Pausar captura del portapapeles (modo incógnito)"] = "Pause clipboard capture (incognito mode)",
        ["Pausa en modo incógnito (dejar de capturar temporalmente)"] = "Incognito pause (temporarily stop capturing)",
        ["Ocultar captura"] = "Hide capture",
        ["Mic · Mudo"] = "Mic · Muted",
        ["Oculto · ON"] = "Hidden · ON",
        ["Notificaciones"] = "Notifications",
        ["RAM volátil · Contraseñas excluidas"] = "Volatile RAM · Passwords excluded",
        ["Todo"] = "All",
        ["Texto"] = "Text",
        ["Imagen"] = "Image",
        ["Color"] = "Color",
        ["Código"] = "Code",
        ["Vaciar"] = "Clear",
        ["Vaciar historial"] = "Clear history",
        ["Sin entradas en el historial"] = "No clipboard entries yet",
        ["Portapapeles privado vacío"] = "Private clipboard is empty",
        ["Historial volátil en RAM · Contraseñas excluidas automáticamente"] = "Volatile RAM history · Passwords automatically excluded",
        ["Clic para copiar al portapapeles"] = "Click to copy to clipboard",
        ["· Copiado ✓"] = "· Copied ✓",
        ["· No encontrado"] = "· Not found",
        ["Copiar"] = "Copy",
        ["Fijar"] = "Pin",
        ["Eliminar"] = "Delete",

        // Today, Calendar, Timers, Notes
        ["Tareas de hoy"] = "Today's Tasks",
        ["Calendario"] = "Calendar",
        ["Timers y Notas"] = "Timers & Notes",
        ["Importar .ics"] = "Import .ics",
        ["Exportar .ics"] = "Export .ics",
        ["Añadir tarea"] = "Add task",
        ["Añadir tarea para este día..."] = "Add a task for this day...",
        ["Añadir una tarea para hoy y pulsar Enter..."] = "Add a task for today and press Enter...",
        ["Escribe arriba y pulsa Enter para organizar tu día"] = "Type above and press Enter to organize your day",
        ["Sin tareas pendientes hoy"] = "No pending tasks today",
        ["Sin tareas este día · Usa «Importar .ics» para traer tu agenda."] = "No tasks on this day · Use \"Import .ics\" to load your calendar.",
        ["Eliminar tarea"] = "Delete task",
        ["Mes anterior"] = "Previous month",
        ["Mes siguiente"] = "Next month",
        ["Timers y Alarmas"] = "Timers & Alarms",
        ["Etiqueta del temporizador"] = "Timer label",
        ["Etiqueta..."] = "Label...",
        ["Minutos para cuenta atrás"] = "Countdown minutes",
        ["Hora de alarma (HH:mm)"] = "Alarm time (HH:mm)",
        ["+ Timer"] = "+ Timer",
        ["+ Crono"] = "+ Watch",
        ["+ Alarma"] = "+ Alarm",
        ["Sin temporizadores activos"] = "No active timers",
        ["Notas rápidas"] = "Quick notes",
        ["Buscar notas"] = "Search notes",
        ["+ Nueva"] = "+ New",
        ["Título de la nota"] = "Note title",
        ["Título de la nota..."] = "Note title...",
        ["Escribe una nota en Markdown..."] = "Write a Markdown note...",
        ["Guardar"] = "Save",
        ["+ Añadir"] = "+ Add",

        // Utilities: Math, OCR, Weather, Prayer, AI
        ["Calculadora & OCR"] = "Math & OCR",
        ["Clima"] = "Weather",
        ["IA"] = "AI",
        ["Quick Math & Conversor"] = "Quick Math & Converter",
        ["Cálculo instantáneo 100% offline"] = "Instant 100% offline math",
        ["Ej: (25 * 4) + 12, 10 km to mi, 50 USD to EUR"] = "e.g. (25 * 4) + 12, 10 km to mi, 50 USD to EUR",
        ["Ej: (25*4)+12 · 10 km to mi"] = "e.g. (25*4)+12 · 10 km to mi",
        ["Soporta fórmulas, sqrt(), °C↔°F, km↔mi, kg↔lb y divisas opt-in."] = "Supports formulas, sqrt(), °C↔°F, km↔mi, kg↔lb & opt-in FX.",
        ["Convertir"] = "Convert",
        ["Smart OCR"] = "Smart OCR",
        ["Capturar"] = "Capture",
        ["Pulsa «Capturar» para extraer texto de la pantalla con Windows OCR (0 datos enviados)."] = "Click \"Capture\" to extract text from your screen with Windows OCR (0 data sent).",
        ["Ciudad (ej: Madrid)..."] = "City (e.g. London)...",
        ["Escribe tu ciudad (ej: Madrid) y pulsa Enter"] = "Type your city (e.g. London) and press Enter",
        ["Buscar"] = "Search",
        ["Actualizar"] = "Refresh",
        ["Actualizar clima"] = "Refresh weather",
        ["Horarios de Oración"] = "Prayer Times",
        ["BYOK remoto"] = "Remote BYOK",
        ["Escribe tu consulta o texto a traducir (nunca se envía automáticamente)"] = "Type your question or text to translate (never sent automatically)",
        ["Escribe tu pregunta o texto a traducir..."] = "Type your question or text to translate...",
        ["Preguntar"] = "Ask",
        ["Traducir"] = "Translate",
        ["Respuesta"] = "Response",
        ["Envío estrictamente manual: nada sale del equipo hasta pulsar un botón."] = "Strictly manual send: nothing leaves your PC until you click a button.",

        // System Control & Monitor
        ["Controles"] = "Controls",
        ["Muestreo 1s bajo demanda"] = "1s on-demand sampling",
        ["Actualizar dispositivos de audio y brillo"] = "Refresh audio & brightness devices",
        ["Memoria RAM"] = "Memory RAM",
        ["Motor activo"] = "Active engine",
        ["Red"] = "Network",
        ["proc."] = "proc.",
        ["↑ Sub."] = "↑ Up",
        ["↓ Desc."] = "↓ Down",
        ["Brillo"] = "Brightness",
        ["Salida"] = "Output",
        ["Mezclador por app"] = "App mixer",
        ["Sin apps reproduciendo audio."] = "No apps playing audio.",
        ["Accesos rápidos"] = "Quick actions",

        // Settings — 1. General
        ["Inicio del sistema, idioma, asistente de bienvenida y gestión de perfiles JSON."] = "Startup, language, welcome wizard, and JSON profile management.",
        ["Iniciar con Windows"] = "Start with Windows",
        ["Lanza Open Notch automáticamente al iniciar tu sesión de usuario."] = "Automatically launch Open Notch when you sign in to Windows.",
        ["Idioma de la interfaz"] = "Interface language",
        ["Selecciona el idioma preferido para textos y formatos."] = "Choose your preferred language for labels and formats.",
        ["Nombre del perfil activo"] = "Active profile name",
        ["Identificador local almacenado en settings.json."] = "Local identifier stored in settings.json.",
        ["Asistente de bienvenida"] = "Welcome wizard",
        ["Relanzar Onboarding"] = "Relaunch Onboarding",
        ["Abre nuevamente la guía de 4 pasos para ajustar el estilo visual y revisar los permisos opt-in."] = "Reopen the 4-step guide to adjust visual style and review opt-in permissions.",
        ["Perfiles JSON y respaldo"] = "JSON profiles & backup",
        ["Exportar, importar o restaurar configuración"] = "Export, import, or reset configuration",
        ["Los perfiles exportados nunca incluyen claves API ni secretos DPAPI."] = "Exported profiles never include API keys or DPAPI secrets.",
        ["Exportar perfil JSON..."] = "Export JSON profile...",
        ["Importar perfil JSON..."] = "Import JSON profile...",
        ["Restaurar valores predeterminados"] = "Reset to defaults",

        // Settings — 2. Appearance
        ["Personaliza el material de superficie, escala y elementos visuales del Notch."] = "Customize the Notch surface material, scale, colors, and window order.",
        ["Tema de superficie del Notch"] = "Notch surface theme",
        ["Tema de superficie"] = "Surface theme",
        ["OLED Sólido"] = "OLED Solid",
        ["Negro puro #0A0A0C con contraste máximo WCAG AAA."] = "Pure black #0A0A0C with maximum WCAG AAA contrast.",
        ["Negro puro #0A0A0C de contraste máximo."] = "Pure black #0A0A0C with maximum contrast.",
        ["Frosted Dark"] = "Frosted Dark",
        ["Superficie oscura translúcida con degradación automática si el ahorro de energía está activo."] = "Translucent dark surface that degrades automatically when Energy Saver is active.",
        ["Cristal oscuro translúcido con brillo especular."] = "Translucent dark glass with subtle specular highlight.",
        ["Adaptativo Windows 11"] = "Adaptive Windows 11",
        ["Se adapta dinámicamente al tema claro u oscuro de Windows 11."] = "Adapts dynamically to your Windows 11 light or dark theme.",
        ["Sigue el tema claro u oscuro del sistema."] = "Follows Windows system light or dark theme.",
        ["Acento Dinámico"] = "Dynamic Accent",
        ["Extrae tinte OKLCH acotado y acento accesible desde la carátula en reproducción."] = "Extracts bounded OKLCH tint and accessible accent from active album art.",
        ["Tinte OKLCH acotado según la carátula activa."] = "Bounded OKLCH tint extracted from active album art.",
        ["Escala del Notch"] = "Notch scale",
        ["Ajusta el tamaño proporcional de la cápsula y el panel expandido (0.75× – 1.35×)."] = "Adjust the proportional size of the pill and expanded panel (0.75× – 1.35×).",
        ["Opacidad del fondo del Notch"] = "Notch background opacity",
        ["Controla cuánta transparencia tiene el fondo del Notch (70% – 100%)."] = "Controls background transparency of the Notch (70% – 100%).",
        ["Color de acento personalizado"] = "Custom accent color",
        ["Personaliza el color principal de botones, ecualizador, barras y de Lumen."] = "Customize the primary accent for buttons, equalizer, bars, and Lumen.",
        ["Cian Windows"] = "Windows Cyan",
        ["Violeta Neón"] = "Neon Violet",
        ["Esmeralda"] = "Emerald",
        ["Ámbar Dorado"] = "Golden Amber",
        ["Rosa Coral"] = "Coral Pink",
        ["Blanco Puro"] = "Pure White",
        ["Modo Bajos Recursos (Ultra-Ligero)"] = "Low-Resource Mode (Ultra-Light)",
        ["Optimizado para PCs modestos: desactiva sombras, limita animaciones a 30 Hz y minimiza uso de CPU/RAM."] = "Optimized for modest PCs: disables shadows, caps animations at 30 Hz, and minimizes CPU/RAM.",
        ["Anillo de estado (Status Ring)"] = "Status Ring",
        ["Muestra un borde luminoso sutil alrededor del Notch durante Pomodoro, reproducción o alertas."] = "Displays a subtle glowing border around the Notch during Pomodoro, playback, or alerts.",
        ["Mascota virtual interactiva Lumen"] = "Interactive virtual pet Lumen",
        ["Compañero con humor, energía y caricias: clic izquierdo para acariciar, clic derecho para cuidar, dar energía, siesta o acciones rápidas."] = "Companion with mood, energy, and leveling: left-click to pet, right-click for care and quick actions.",
        ["Orden de ventanas en el Notch"] = "Notch window order",
        ["Restablecer orden"] = "Reset order",
        ["Arrastra y suelta las ventanas para elegir dónde aparece cada una en la barra inferior y el carrusel del Notch"] = "Drag and drop windows to choose where each appears in the bottom dock and carousel",
        ["Incluye ventanas integradas y tus plugins independientes activos. Los cambios se aplican al instante."] = "Includes built-in windows and your active standalone plugins. Changes apply instantly.",
        ["Arrastra para mover esta ventana"] = "Drag to move this window",
        ["Mover arriba"] = "Move up",
        ["Mover abajo"] = "Move down",
        ["Mostrar u ocultar esta ventana en el Notch"] = "Show or hide this window in the Notch",

        // Settings — 3. Notch & Monitors
        ["Geometría, tiempos de interacción, defensas Tab-Safe y comportamiento multi-monitor."] = "Geometry, interaction timings, Tab-Safe defenses, and multi-monitor behavior.",
        ["Modo de anclaje"] = "Anchor mode",
        ["Docked (pegado al borde), Floating (píldora flotante) o Minimal (ultracompacta)."] = "Docked (top edge), Floating (detached pill), or Minimal (thin top bar).",
        ["Margen superior flotante"] = "Floating top margin",
        ["Separación desde el borde superior en modo Floating/Minimal (0 – 48 dip)."] = "Gap from the top screen edge in Floating/Minimal mode (0 – 48 dip).",
        ["Desplazamiento horizontal (Offset)"] = "Horizontal offset",
        ["Mueve el Notch a izquierda o derecha respecto al centro del monitor (-400 a +400 dip)."] = "Shift the Notch left or right from monitor center (-400 to +400 dip).",
        ["Interacción y temporización"] = "Interaction & timing",
        ["Expandir vista previa al pasar el cursor (Hover Expand)"] = "Expand preview on hover (Hover Expand)",
        ["Permite desplegar el Notch sin hacer clic manteniendo el puntero sobre la cápsula."] = "Expands the Notch without clicking when hovering over the pill.",
        ["Retardo de entrada (Hover Dwell)"] = "Hover dwell delay",
        ["Evita aperturas accidentales al cruzar hacia pestañas superiores."] = "Prevents accidental triggers when crossing toward browser tabs.",
        ["Gracia de salida (Exit Grace)"] = "Exit grace delay",
        ["Tiempo antes de contraer el panel tras salir el cursor."] = "Delay before collapsing the panel after the pointer leaves.",
        ["Pantalla completa y defensas Tab-Safe"] = "Fullscreen & Tab-Safe defenses",
        ["Ocultar en aplicaciones a pantalla completa"] = "Hide in fullscreen apps",
        ["Oculta automáticamente el Notch en juegos, vídeos y presentaciones fullscreen."] = "Automatically hides the Notch in fullscreen games, videos, and presentations.",
        ["Permitir HUD crítico sobre pantalla completa"] = "Allow critical HUD over fullscreen",
        ["Muestra alertas esenciales (ej. batería crítica o volumen) aunque haya pantalla completa."] = "Shows essential alerts (e.g. critical battery or volume) even during fullscreen.",
        ["Defensa Tab-Safe para navegadores maximizados"] = "Tab-Safe defense for maximized browsers",
        ["Evita interferir con la barra de pestañas de Chrome, Edge, Firefox o Brave."] = "Avoids obstructing the tab strip of Chrome, Edge, Firefox, or Brave.",
        ["Multi-Monitor"] = "Multi-Monitor",
        ["Estrategia Multi-Monitor"] = "Multi-Monitor strategy",
        ["Define en qué monitores se renderiza y cómo sigue tu flujo de trabajo."] = "Choose which monitors show the Notch and how it follows your workflow.",
        ["Monitor fijado (DeviceId)"] = "Pinned monitor (DeviceId)",
        ["Actualizar monitores"] = "Refresh monitors",

        // Settings — 4. Widgets & Productivity
        ["Activa las pestañas del panel expandido y ajusta Pomodoro, hidratación y horarios de oración."] = "Configure expanded panel tabs, Pomodoro, hydration, and prayer times.",
        ["Pestañas visibles en el panel expandido"] = "Visible tabs in expanded panel",
        ["Media (Reproducción y letras)"] = "Media (Playback & lyrics)",
        ["File Shelf (Bandeja de archivos)"] = "File Shelf (Drop tray)",
        ["Hoy (Tareas, notas, agenda)"] = "Today (Tasks, calendar, notes)",
        ["Sistema (Audio, brillo, métricas)"] = "System (Audio, brightness, metrics)",
        ["Utilidades (OCR, Math, IA)"] = "Utilities (OCR, Math, Weather, AI)",
        ["Temporizador Pomodoro"] = "Pomodoro Timer",
        ["Enfoque (minutos)"] = "Focus (minutes)",
        ["Descanso corto (minutos)"] = "Short break (minutes)",
        ["Descanso largo (minutos)"] = "Long break (minutes)",
        ["Ciclos antes de descanso largo"] = "Cycles before long break",
        ["Recordatorio de hidratación"] = "Hydration Reminder",
        ["Activar recordatorio de hidratación"] = "Enable hydration reminder",
        ["Envía un aviso discreto en el Notch para beber agua periódicamente."] = "Shows a gentle Notch reminder to drink water periodically.",
        ["Intervalo (minutos)"] = "Interval (minutes)",
        ["Meta diaria (vasos)"] = "Daily goal (glasses)",
        ["Horarios de oración (cálculo astronómico 100% offline)"] = "Prayer times (100% offline astronomical calculation)",
        ["Activar horarios de oración"] = "Enable prayer times",
        ["Calcula Fajr, Dhuhr, Asr, Maghrib e Isha localmente sin conexión a internet."] = "Calculates Fajr, Dhuhr, Asr, Maghrib, and Isha locally offline.",
        ["Latitud (-90 a 90)"] = "Latitude (-90 to 90)",
        ["Longitud (-180 a 180)"] = "Longitude (-180 to 180)",
        ["Pausar reproducción multimedia automáticamente durante la oración"] = "Automatically pause media playback during prayer times",

        // Settings — 5. Integrations
        ["HUDs de sistema, notificaciones de Windows, File Shelf, portapapeles e IPC local."] = "System HUDs, Windows notifications, File Shelf, clipboard, and local IPC.",
        ["HUDs de hardware y estado"] = "Hardware & status HUDs",
        ["HUD de Volumen"] = "Volume HUD",
        ["HUD de Brillo (eDP / DDC-CI)"] = "Brightness HUD (eDP / DDC-CI)",
        ["HUD de Batería y energía"] = "Battery & power HUD",
        ["HUD de Bluetooth"] = "Bluetooth HUD",
        ["HUD de Caps Lock"] = "Caps Lock HUD",
        ["HUD de Idioma de teclado"] = "Keyboard layout HUD",
        ["Duración de popups HUD"] = "HUD popup duration",
        ["Tiempo que permanecen visibles las píldoras emergentes de volumen, brillo y estado (600 – 5000 ms)."] = "How long volume, brightness, and status HUD popups stay visible (600 – 5000 ms).",
        ["Notificaciones de Windows (UserNotificationListener)"] = "Windows Notifications (UserNotificationListener)",
        ["Mostrar notificaciones de Windows en el Notch (Opt-In)"] = "Show Windows notifications in the Notch (Opt-In)",
        ["Requiere Package Identity (instalación MSIX) y permiso de acceso a notificaciones en Windows."] = "Requires Package Identity (MSIX install) and Windows notification access permission.",
        ["Comprobar estado"] = "Check status",
        ["Copiar archivos a la bandeja temporal por defecto"] = "Copy files to temporary shelf by default",
        ["Si está desactivado, File Shelf guarda únicamente referencias sin duplicar archivos en disco."] = "When disabled, File Shelf stores lightweight references without duplicating files on disk.",
        ["Cuota máxima temporal (MB)"] = "Max temp shelf quota (MB)",
        ["Tiempo de vida TTL (horas)"] = "Time-to-live TTL (hours)",
        ["Limpiar copias temporales automáticamente al cerrar Open Notch"] = "Clear temporary copies automatically on exit",
        ["Portapapeles inteligente"] = "Smart Clipboard",
        ["Habilitar historial del portapapeles (RAM volátil por defecto)"] = "Enable clipboard history (volatile RAM by default)",
        ["Por privacidad, los elementos viven solo en memoria RAM y se purgan al cerrar salvo que actives persistencia."] = "For privacy, entries stay in volatile RAM and are cleared on exit unless you opt into disk persistence.",
        ["Persistir historial en disco SQLite (Opt-In)"] = "Persist history to local SQLite disk (Opt-In)",
        ["Guarda entradas no excluidas entre reinicios en tu base de datos local."] = "Saves non-excluded entries across restarts in your local database.",
        ["Modo Incógnito (pausa la captura de historial)"] = "Incognito Mode (pause history capture)",
        ["Máximo de entradas (10 – 500)"] = "Max entries (10 – 500)",
        ["Auto-expiración (minutos)"] = "Auto-expiration (minutes)",
        ["Procesos excluidos (separados por comas — ej. gestores de contraseñas)"] = "Excluded processes (comma-separated — e.g. password managers)",
        ["Automatización local"] = "Local automation",
        ["IPC Local vía Named Pipes (Opt-In)"] = "Local IPC via Named Pipes (Opt-In)",
        ["Permite que scripts y herramientas locales del mismo usuario envíen alertas al Notch mediante Named Pipe ACL restringido (sin puertos TCP)."] = "Allows local scripts and tools under your user account to send Notch alerts via ACL-restricted Named Pipe (no TCP ports).",

        // Settings — 6. Privacy & Network
        ["Control absoluto sobre cada conexión saliente, claves cifradas DPAPI y transparencia en tiempo real."] = "Full control over every outbound request, DPAPI encrypted keys, and real-time transparency.",
        ["Modo Offline Estricto (Interruptor maestro — Invariante V-01)"] = "Strict Offline Mode (Master switch — Invariant V-01)",
        ["Bloquea el 100% de las peticiones salientes en INetworkPolicyGateway. Desactívalo solo si deseas habilitar capacidades específicas debajo."] = "Blocks 100% of outbound network requests in INetworkPolicyGateway. Disable only to allow specific opt-in features below.",
        ["Privacidad visual y contenido sensible"] = "Visual privacy & sensitive content",
        ["Ocultar en pantalla compartida y capturas (WDA_EXCLUDEFROMCAPTURE)"] = "Hide from screen sharing & capture (WDA_EXCLUDEFROMCAPTURE)",
        ["Excluye la superficie del Notch de OBS, Teams, Discord, Zoom y capturas de pantalla."] = "Excludes the Notch surface from OBS, Teams, Discord, Zoom, and screenshots.",
        ["Enmascarar códigos 2FA / OTP y datos sensibles en notificaciones"] = "Mask 2FA / OTP codes and sensitive data in notifications",
        ["Oculta automáticamente códigos de verificación y contraseñas temporales en el Notch."] = "Automatically redacts verification codes and one-time passwords in the Notch.",
        ["Permisos granulares de red (Opt-In)"] = "Granular network permissions (Opt-In)",
        ["Letras sincronizadas (LRCLIB)"] = "Synced lyrics (LRCLIB)",
        ["Consulta únicamente metadatos de canción al dominio configurado."] = "Queries only song title/artist metadata to the configured domain.",
        ["URL base HTTPS de LRCLIB"] = "LRCLIB HTTPS base URL",
        ["Clima local (Open-Meteo)"] = "Local weather (Open-Meteo)",
        ["Sin GPS ni API key; las coordenadas se redondean a 2 decimales (~1.1 km) por privacidad."] = "No GPS or API key; coordinates are rounded to 2 decimals (~1.1 km) for privacy.",
        ["Ciudad (etiqueta)"] = "City (label)",
        ["Latitud (2 dec.)"] = "Latitude (2 dec.)",
        ["Longitud (2 dec.)"] = "Longitude (2 dec.)",
        ["Tipos de cambio de divisas (Quick Math)"] = "Currency exchange rates (Quick Math)",
        ["Descarga tasas públicas bajo demanda para conversiones monetarias."] = "Fetches public exchange rates on demand for currency conversions.",
        ["Comprobación manual de actualizaciones (GitHub Releases)"] = "Manual update checks (GitHub Releases)",
        ["Nunca descarga binarios ni ejecuta comprobaciones en segundo plano sin tu acción."] = "Never downloads binaries or checks in the background without your action.",
        ["Inteligencia Artificial (Local Ollama & Remota BYOK)"] = "AI Assistant (Local Ollama & Remote BYOK)",
        ["IA Local — Ollama (127.0.0.1 loopback)"] = "Local AI — Ollama (127.0.0.1 loopback)",
        ["Inferencia 100% local en tu equipo; tus prompts nunca salen a internet."] = "100% local inference on your PC; prompts never leave your machine.",
        ["Endpoint loopback Ollama"] = "Ollama loopback endpoint",
        ["Modelo Ollama"] = "Ollama model",
        ["IA Remota BYOK (Compatible con OpenAI API)"] = "Remote BYOK AI (OpenAI & Gemini compatible)",
        ["Requiere desactivar Modo Offline Estricto. Solo usa HTTPS al endpoint exacto que configures."] = "Requires disabling Strict Offline Mode. Uses HTTPS strictly to your configured endpoint (OpenAI or Gemini).",
        ["Endpoint HTTPS BYOK"] = "BYOK HTTPS endpoint",
        ["Modelo remoto"] = "Remote model",
        ["API Key BYOK (cifrada exclusivamente en Windows DPAPI — nunca en settings.json)"] = "BYOK API Key (encrypted exclusively via Windows DPAPI — never in settings.json)",
        ["Guardar en DPAPI"] = "Save to DPAPI",
        ["Eliminar clave"] = "Delete key",
        ["Registro Local de Conexiones (Network Transparency Log)"] = "Local Network Transparency Log",
        ["Exportar JSON..."] = "Export JSON...",
        ["Hora"] = "Time",
        ["Función"] = "Feature",
        ["Capacidad"] = "Capability",
        ["Host"] = "Host",
        ["Método"] = "Method",
        ["Decisión"] = "Decision",
        ["HTTP"] = "HTTP",
        ["Tráfico"] = "Traffic",
        ["Duración"] = "Duration",
        ["Ruta / Motivo"] = "Path / Reason",
        ["Borrar todos mis datos locales"] = "Delete all my local data",
        ["Elimina secretos DPAPI, historial de portapapeles, archivos temporales, bases de datos locales, registro de red y restaura settings.json a Offline Estricto."] = "Erases DPAPI secrets, clipboard history, temporary files, local databases, network log, and resets settings.json to Strict Offline.",

        // Settings — 7. Hotkeys
        ["Configura los 6 atajos globales registrados mediante RegisterHotKey. Haz clic en una caja y pulsa una combinación o escríbela directamente (ej. Win+Alt+N)."] = "Configure all 6 global hotkeys registered via RegisterHotKey. Click a box and press a key combo or type it directly (e.g. Win+Alt+N).",
        ["Alternar panel expandido"] = "Toggle expanded panel",
        ["Abre o contrae la vista principal de Open Notch."] = "Opens or collapses the main Open Notch panel.",
        ["Alterna el estado PinnedExpanded para mantener el Notch abierto."] = "Toggles PinnedExpanded mode to keep the Notch open.",
        ["Abrir pestaña Media"] = "Open Media tab",
        ["Salta directamente a los controles de reproducción y letras."] = "Jumps directly to playback controls and synced lyrics.",
        ["Abrir pestaña File Shelf"] = "Open File Shelf tab",
        ["Abrir File Shelf"] = "Open File Shelf",
        ["Despliega tu bandeja temporal de archivos."] = "Opens your temporary File Shelf tray.",
        ["Smart OCR local"] = "Local Smart OCR",
        ["Activar Smart OCR local"] = "Trigger local Smart OCR",
        ["Reconoce texto de una región de la pantalla usando Windows.Media.Ocr 100% offline."] = "Extracts text from a screen region using Windows.Media.Ocr 100% offline.",
        ["IA rápida"] = "Quick AI",
        ["Abrir asistente de IA rápida"] = "Open Quick AI assistant",
        ["Abre la entrada rápida para Ollama local o BYOK opt-in."] = "Opens the quick prompt for local Ollama or opt-in BYOK AI.",
        ["Restaurar atajos predeterminados"] = "Reset default hotkeys",

        // Settings — 8. Plugins & About
        ["Gestiona extensiones declarativas, verifica integridad SHA-256 y revisa las licencias de Open Notch."] = "Manage declarative extensions, verify SHA-256 integrity, and review Open Notch licenses.",
        ["Advertencia de seguridad — Frontera de confianza AssemblyLoadContext"] = "Security notice — AssemblyLoadContext trust boundary",
        ["Plugins descubiertos"] = "Discovered plugins",
        ["Instalar plugin (.onpkg / .zip)..."] = "Install plugin (.onpkg / .zip)...",
        ["Redescubrir plugins"] = "Rediscover plugins",
        ["Abrir carpeta Plugins\\"] = "Open Plugins\\ folder",
        ["No hay plugins instalados todavía."] = "No plugins installed yet.",
        ["Verificador de integridad SHA-256 de paquetes de plugins"] = "Plugin package SHA-256 integrity verifier",
        ["Comprueba un archivo DLL o paquete de plugin contra su hash SHA-256 oficial antes de activarlo."] = "Verify a plugin DLL or package file against its official SHA-256 hash before enabling it.",
        ["Ruta del archivo de plugin a verificar"] = "Plugin file path to verify",
        ["Examinar..."] = "Browse...",
        ["Hash SHA-256 esperado (64 caracteres hexadecimales)"] = "Expected SHA-256 hash (64 hex characters)",
        ["Verificar SHA-256"] = "Verify SHA-256",
        ["Acerca de Open Notch"] = "About Open Notch",

        // Onboarding Wizard
        ["Bienvenido a Open Notch"] = "Welcome to Open Notch",
        ["Un centro vivo minimalista para Windows 11 diseñado bajo privacidad verificable, fluidez nativa y control total del usuario."] = "A minimalist living hub for Windows 11 crafted with verifiable privacy, native fluidity, and complete user control.",
        ["Garantía Offline-by-Default • 0 Telemetría"] = "Offline-by-Default Guarantee • 0 Telemetry",
        ["En una instalación limpia, Open Notch genera exactamente 0 paquetes salientes. Sin cuentas obligatorias, sin analíticas, sin seguimiento y sin procesos en segundo plano ocultos."] = "On a clean install, Open Notch sends exactly 0 outbound packets. No accounts, no analytics, no tracking, and no hidden background processes.",
        ["Portapapeles en RAM volátil"] = "Volatile RAM Clipboard",
        ["El historial permanece solo en memoria y excluye automáticamente gestores de contraseñas conocidos."] = "History stays in RAM only and automatically excludes known password managers.",
        ["Secretos cifrados con Windows DPAPI"] = "Secrets encrypted with Windows DPAPI",
        ["Si decides añadir una clave BYOK de IA, nunca se escribe en settings.json."] = "If you add a remote BYOK AI key, it is never written to settings.json.",
        ["Registro de Transparencia de Red"] = "Network Transparency Log",
        ["Cada petición opt-in pasa por una única puerta de enlace (INetworkPolicyGateway) con auditoría local en vivo."] = "Every opt-in request passes through a single gateway (INetworkPolicyGateway) with live local auditing.",
        ["Software libre (MPL-2.0 / Apache-2.0)"] = "Free & Open Source (MPL-2.0 / Apache-2.0)",
        ["Núcleo abierto, modular y auditable con SDK de plugins declarativo."] = "Open, modular, auditable core with a declarative plugin SDK.",
        ["Elige tu estilo y superficie"] = "Choose your style & surface",
        ["Puedes cambiar el anclaje, escala y tema en cualquier momento desde Configuración."] = "You can change anchor mode, scale, and theme anytime in Settings.",
        ["Estilo del Notch"] = "Notch Style",
        ["Docked"] = "Docked",
        ["Anclado al borde superior con orejas suaves."] = "Anchored to the top edge with smooth concave ears.",
        ["Floating"] = "Floating",
        ["Píldora flotante moderna despegada del borde."] = "Modern floating pill detached from the top edge.",
        ["Minimal"] = "Minimal",
        ["Compacta y discreta, ideal para pestañas de navegador."] = "Compact and discreet, ideal for browser tab strips.",
        ["Funciones opcionales (Opt-In transparente)"] = "Optional features (Transparent Opt-In)",
        ["Todas las funciones que requieren inicio automático o red comienzan desactivadas. Elige solo lo que quieras usar."] = "All features requiring auto-start or network access start disabled. Choose only what you want to use.",
        ["Registra Open Notch en el inicio de sesión del usuario actual (sin privilegios de administrador)."] = "Registers Open Notch for your current user sign-in (no administrator privileges).",
        ["Aplica WDA_EXCLUDEFROMCAPTURE para presentaciones y llamadas."] = "Applies WDA_EXCLUDEFROMCAPTURE for presentations and calls.",
        ["Letras sincronizadas vía LRCLIB (Opt-In de red)"] = "Synced lyrics via LRCLIB (Network Opt-In)",
        ["Consulta título/artista en lrclib.net para mostrar letras sincronizadas en la pestaña Media."] = "Queries song title/artist on lrclib.net to display synced lyrics in the Media tab.",
        ["Clima local vía Open-Meteo (Opt-In de red)"] = "Local weather via Open-Meteo (Network Opt-In)",
        ["Sin API key ni GPS; usa coordenadas redondeadas configurables posteriormente."] = "No API key or GPS; uses rounded coordinates configurable anytime.",
        ["IA Local con Ollama (127.0.0.1 — 100% sin internet)"] = "Local AI with Ollama (127.0.0.1 — 100% offline)",
        ["Conecta únicamente con tu instancia local de Ollama si la tienes instalada."] = "Connects strictly to your local Ollama instance if installed.",
        ["Todo listo — Atajos principales"] = "All set — Key shortcuts",
        ["Pasa el cursor sobre el borde superior, arrastra archivos al Notch o utiliza estos atajos globales en cualquier momento:"] = "Hover over the top edge, drag files onto the Notch, or use these global hotkeys anytime:",
        ["Consejo: puedes abrir Configuración en cualquier momento desde el icono de la bandeja del sistema o desde el botón de ajustes dentro del Notch."] = "Tip: you can open Settings anytime from the system tray icon or the gear button inside the Notch.",
        ["Empezar a usar Open Notch"] = "Start using Open Notch",
    };

    /// <summary>
    /// Translates a known Spanish UI string to the active language, returning the input unchanged if no entry matches.
    /// </summary>
    public static string Translate(string? spanishText)
    {
        if (string.IsNullOrEmpty(spanishText))
        {
            return spanishText ?? string.Empty;
        }

        if (!OpenNotchStrings.IsEnglish)
        {
            return spanishText;
        }

        return EsToEn.TryGetValue(spanishText, out string? english)
            ? english
            : spanishText;
    }

    /// <summary>
    /// Hooks a WPF Window or UserControl so it automatically localizes on Loaded and whenever LanguageChanged fires.
    /// </summary>
    public static void AttachAutoLocalize(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if ((bool)root.GetValue(AutoHookedProperty))
        {
            ApplyToTree(root);
            return;
        }

        root.SetValue(AutoHookedProperty, true);

        void OnLanguageChanged(object? sender, string lang)
        {
            if (root.Dispatcher.CheckAccess())
            {
                ApplyToTree(root);
            }
            else
            {
                _ = root.Dispatcher.BeginInvoke(() => ApplyToTree(root));
            }
        }

        root.Loaded += (_, _) => ApplyToTree(root);
        root.Unloaded += (_, _) =>
        {
            if (root is Window)
            {
                OpenNotchStrings.LanguageChanged -= OnLanguageChanged;
                root.SetValue(AutoHookedProperty, false);
            }
        };
        OpenNotchStrings.LanguageChanged += OnLanguageChanged;

        ApplyToTree(root);
    }

    /// <summary>
    /// Applies the active language across every open Window in the WPF Application.
    /// </summary>
    public static void ApplyToApplication(Application? app)
    {
        if (app is null)
        {
            return;
        }

        foreach (Window window in app.Windows)
        {
            ApplyToTree(window);
        }
    }

    /// <summary>
    /// Recursively localizes all non-data-bound static strings within a WPF logical/visual subtree.
    /// </summary>
    public static void ApplyToTree(DependencyObject? root)
    {
        if (root is null)
        {
            return;
        }

        var visited = new HashSet<DependencyObject>();
        Walk(root, visited);
    }

    private static void Walk(DependencyObject node, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(node))
        {
            return;
        }

        LocalizeNode(node);

        if (node is FrameworkElement fe)
        {
            if (fe.ContextMenu is { } cm)
            {
                Walk(cm, visited);
            }

            if (fe.Resources is not null)
            {
                foreach (object? value in fe.Resources.Values)
                {
                    if (value is ContextMenu resMenu)
                    {
                        Walk(resMenu, visited);
                    }
                }
            }

            if (fe.ToolTip is DependencyObject tooltipObj)
            {
                Walk(tooltipObj, visited);
            }
        }

        if (node is DataGrid dataGrid)
        {
            foreach (DataGridColumn col in dataGrid.Columns)
            {
                LocalizeDataGridColumnHeader(col);
            }
        }

        // Logical children (covers collapsed views, templates, ItemsControl static items, MenuItem submenus)
        foreach (object? child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject depChild)
            {
                Walk(depChild, visited);
            }
        }

        // Visual children (covers DataTemplates & ControlTemplates once materialized)
        if (node is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                Walk(VisualTreeHelper.GetChild(node, i), visited);
            }
        }
    }

    private static void LocalizeNode(DependencyObject node)
    {
        if (node is Window window)
        {
            LocalizeStringProperty(window, Window.TitleProperty, OriginalTitleProperty);
        }

        if (node is TextBlock tb)
        {
            LocalizeStringProperty(tb, TextBlock.TextProperty, OriginalTextProperty);
        }

        if (node is ContentControl cc && cc.Content is string)
        {
            LocalizeStringProperty(cc, ContentControl.ContentProperty, OriginalTextProperty);
        }

        if (node is HeaderedContentControl hcc && hcc.Header is string)
        {
            LocalizeStringProperty(hcc, HeaderedContentControl.HeaderProperty, OriginalHeaderProperty);
        }

        if (node is HeaderedItemsControl hic && hic.Header is string)
        {
            LocalizeStringProperty(hic, HeaderedItemsControl.HeaderProperty, OriginalHeaderProperty);
        }

        if (node is FrameworkElement fe && fe.ToolTip is string)
        {
            LocalizeStringProperty(fe, FrameworkElement.ToolTipProperty, OriginalToolTipProperty);
        }
    }

    private static void LocalizeDataGridColumnHeader(DataGridColumn col)
    {
        if (col.Header is not string current || BindingOperations.IsDataBound(col, DataGridColumn.HeaderProperty))
        {
            return;
        }

        string? original = col.GetValue(OriginalHeaderProperty) as string;
        if (original is null)
        {
            if (!EsToEn.ContainsKey(current))
            {
                return;
            }

            original = current;
            col.SetValue(OriginalHeaderProperty, original);
        }

        string target = Translate(original);
        if (!string.Equals(current, target, StringComparison.Ordinal))
        {
            col.Header = target;
        }
    }

    private static void LocalizeStringProperty(
        DependencyObject targetObj,
        DependencyProperty textProp,
        DependencyProperty originalStorageProp)
    {
        if (BindingOperations.IsDataBound(targetObj, textProp))
        {
            return;
        }

        if (targetObj.GetValue(textProp) is not string current || string.IsNullOrWhiteSpace(current))
        {
            return;
        }

        string? original = targetObj.GetValue(originalStorageProp) as string;
        if (original is null)
        {
            if (!EsToEn.ContainsKey(current))
            {
                return;
            }

            original = current;
            targetObj.SetValue(originalStorageProp, original);
        }

        string translated = Translate(original);
        if (!string.Equals(current, translated, StringComparison.Ordinal))
        {
            targetObj.SetValue(textProp, translated);
        }
    }
}
