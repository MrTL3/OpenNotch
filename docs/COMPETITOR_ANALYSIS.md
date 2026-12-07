# Análisis Competitivo: Alternativas de Dynamic Island / Notch para Windows (y Contrastes de UX en macOS)

> **Proyecto:** Open Notch — Hito 0 (Investigación completa y definición técnica)  
> **Rol:** Agente 1 — Dynamic Notch UX Research  
> **Convenciones de trazabilidad:**  
> - `[HECHO]` Dato verificado mediante búsqueda web pública (con referencia numerada a la sección de Fuentes).  
> - `[NO VERIFICADO]` Dato sin evidencia pública fiable disponible tras la búsqueda.  
> - `[HIPÓTESIS]` Inferencia técnica basada en el stack o evidencias del proyecto.  
> - `[PROPUESTA]` Recomendación estratégica o arquitectónica para **Open Notch**.  
> **Principio legal estricto:** Ningún código de terceros debe reutilizarse sin compatibilidad explícita de licencia. Para **Open Notch** se prioriza siempre una **implementación limpia original (*clean-room*)** tomando solo aprendizaje de diseño/UX y buenas prácticas arquitectónicas.

---

## 1. Competidores obligatorios investigados (Windows)

### 1.1 QNotch (`Somafet/qnotch`)
- **Enlace / Repositorio:** `https://github.com/Somafet/qnotch` | Web: `https://qnot.ch/` | Microsoft Store / Scoop / Chocolatey `[HECHO]` [1][2].
- **Plataforma:** Windows 10 (19041 / 2004+), Windows 11 y macOS `[HECHO]` [1][3].
- **Licencia:** **MIT License** (100% libre y Open Source) `[HECHO]` [1][3].
- **Lenguaje y Framework:** **C# / .NET 10 con WPF** en Windows; **Swift / AppKit** nativo en macOS `[HECHO]` [1][2][4].
- **Arquitectura y dependencias clave:** Shell modular centrado en un núcleo ligero con ~16 extensiones aisladas dentro de su propio directorio (`src/QNotch/Modules` en Windows), requiriendo enganches mínimos de registro. Expone CLI (`QNotch.exe notify`), *named pipes* y endpoints HTTP locales para notificaciones programables. Requiere `.NET Desktop Runtime` `[HECHO]` [2].
- **Funcionalidades principales:** Controles multimedia, clima, bandeja/accesos rápidos de archivos, calculadora, estado de auriculares, historial de portapapeles buscable (texto, código, enlaces, imágenes), monitorización de sistema en tiempo real (**CPU, GPU, temperaturas, RAM**) con modo juego *click-through*, integración con agentes de código IA (*Claude Code*, *Codex*) y exportación/importación de configuración entre Windows y macOS `[HECHO]` [1][2][3].
- **Rendimiento / huella de recursos:** Diseñado con enfoque *"performance-first"*. En Windows reporta **~0.08% de un núcleo CPU en reposo** y **~42 MB de RAM** `[HECHO]` [1].
- **Actividad del proyecto:** Proyecto reciente y activo (lanzamiento verificado en noviembre de 2026 en GitHub, Scoop y Microsoft Store). Número exacto de estrellas en GitHub: `[NO VERIFICADO]` `[HECHO]` [3].
- **Reutilización y compatibilidad legal:** Licencia **MIT** altamente permisiva (compatible con proyectos MIT/Apache/GPL conservando aviso de copyright). Aun así, para **Open Notch** se recomienda **implementación limpia original** tomando como referencia su patrón de módulos aislados y su interfaz de notificaciones locales (`[PROPUESTA]`).

---

### 1.2 V-Notch (`w0otdev/V-Notch`)
- **Enlace / Repositorio:** `https://github.com/w0otdev/V-Notch` `[HECHO]` [5].
- **Plataforma:** Windows 10 (build 19041+) y Windows 11, arquitectura **64-bit (x64)** `[HECHO]` [6].
- **Licencia:** **Apache License 2.0** (libre y Open Source) `[HECHO]` [5][6].
- **Lenguaje y Framework:** **C# (~77.4%)** + **C++ (~19.3%)**, sobre **.NET 10 Desktop Runtime** con motor nativo C++ que usa **DirectX 11** y aceleración **AVX2 SIMD** `[HECHO]` [5][6].
- **Arquitectura y dependencias clave:** Arquitectura híbrida C# + núcleo nativo C++/DirectX 11 dedicado a efectos ópticos *Liquid Glass* (refracciones/transparencias aceleradas por GPU). Integración directa con herramientas de escritorio como *MyDockFinder* `[HECHO]` [5][6].
- **Funcionalidades principales:** Píldora compacta y modo *Dynamic Island* flotante, controles multimedia con letras sincronizadas de Spotify, ruido blanco ambiental, *file shelf*, historial del portapapeles, traducción en vivo, estadísticas de sistema, indicadores de privacidad y lanzador estilo Spotlight (`Alt + Space`) `[HECHO]` [5].
- **Rendimiento / huella de recursos:** Optimizado para arranque rápido y bajo consumo en reposo mediante código nativo x64/AVX2 (cifras exactas de MB/CPU en reposo: `[NO VERIFICADO]`) `[HECHO]` [6].
- **Actividad del proyecto:** **Mantenimiento activo**, alrededor de **~125–130+ estrellas** en GitHub y *releases* frecuentes (serie v2.4.x con *hotfixes* regulares) `[HECHO]` [6].
- **Reutilización y compatibilidad legal:** Licencia **Apache 2.0** (permisiva con cláusula de patentes; compatible con Apache 2.0 y GPLv3, requiere mantener `NOTICE` y avisos de licencia). Para **Open Notch** se recomienda no copiar código y mantener implementación limpia original, aprendiendo de su separación entre UI y renderizado acelerado (`[PROPUESTA]`).

---

### 1.3 Proyectos llamados "Dynamic Notch" en GitHub (Windows)
La búsqueda en GitHub muestra que **no existe un único proyecto** llamado "Dynamic Notch" para Windows, sino al menos **dos repositorios distintos** que usan ese nombre o subtítulo. Deben diferenciarse estrictamente:

#### A) `Aaravdalal/DynamicNotch`
- **Enlace / Repositorio:** `https://github.com/Aaravdalal/DynamicNotch` `[HECHO]` [7].
- **Plataforma:** Windows `[HECHO]` [7].
- **Licencia:** **Sin licencia / Todos los derechos reservados — NO reutilizable** (el repositorio no declara ningún archivo `LICENSE` ni licencia OSI) `[HECHO]` [8].
- **Lenguaje y Framework:** **Electron (Node.js / JavaScript)** `[HECHO]` [7][9].
- **Arquitectura y dependencias clave:** Aplicación web empaquetada en Chromium/Electron (`npm install` / `npm start`, más ejecutable `.exe` compilado) `[HECHO]` [9].
- **Funcionalidades principales:** Hora, estado de batería, clima y bolsa (*stocks*), control de música y reproducción de YouTube Picture-in-Picture dentro del notch, sincronización de mensajes del teléfono mediante QR, llamadas entrantes, búsqueda por voz, temporizadores e indicador de grabación de voz `[HECHO]` [7][9].
- **Rendimiento / huella de recursos:** Cifras exactas `[NO VERIFICADO]`. `[HIPÓTESIS]` Al estar basado en Electron, hereda la sobrecarga habitual de memoria y tamaño de paquete de un proceso Chromium embebido (>100 MB RAM en ejecución típica).
- **Actividad del proyecto:** Proyecto indie / experimental de autor individual (menciona uso de Copilot/Claude para compilación y commits). Número exacto de estrellas y fecha exacta de último commit: `[NO VERIFICADO]` `[HECHO]` [9].
- **Reutilización y compatibilidad legal:** **Estrictamente prohibida cualquier reutilización de código** al carecer de licencia explícita (`Todos los derechos reservados`). Solo referencia conceptual de UX.

#### B) `imnakul/venu---Dynamic-Notch-for-Windows` (Venu — Dynamic Notch for Windows)
- **Enlace / Repositorio:** `https://github.com/imnakul/venu---Dynamic-Notch-for-Windows` `[HECHO]` [10].
- **Plataforma:** Windows 10 y Windows 11 `[HECHO]` [10].
- **Licencia:** **MIT License** `[HECHO]` [10][11].
- **Lenguaje y Framework:** **Rust** nativo con aceleración por hardware (`egui`, **Direct2D**, **DirectWrite**) `[HECHO]` [11].
- **Arquitectura y dependencias clave:** Renderizado directo sobre Direct2D/DirectWrite con blur acrílico de fondo en tiempo real y empaquetado mediante Inno Setup (`venu.exe`) `[HECHO]` [11].
- **Funcionalidades principales:** Acabados *multi-glass* con desenfoque en vivo, controles multimedia, notificaciones de escritorio, información del sistema, recordatorios y seguimiento de uso de agentes IA (*Claude Code* / *Codex*) `[HECHO]` [10][11].
- **Rendimiento / huella de recursos:** Enfoque ligero y acelerado por GPU gracias a Rust + Direct2D (cifras exactas de MB/CPU: `[NO VERIFICADO]`) `[HECHO]` [11].
- **Actividad del proyecto:** Activo, **~30+ estrellas** en GitHub con distribuciones en GitHub Releases `[HECHO]` [11].
- **Reutilización y compatibilidad legal:** Licencia **MIT** (permisiva). Preferible mantener implementación limpia original en **Open Notch** (`[PROPUESTA]`).

---

## 2. Otros proyectos relevantes para Windows (Open Source y Comerciales)

### 2.1 DynamicWin (`FlorianButz/DynamicWin` y forks comunitarios)
- **Enlace / Repositorio:** `https://github.com/FlorianButz/DynamicWin` (forks relevantes: `59xa/DynamicWin-Legacy`, `manuelsawade/dynamic-win`) `[HECHO]` [12][13].
- **Plataforma:** Windows 10 y Windows 11 `[HECHO]` [12].
- **Licencia:** **CC BY-SA 4.0** (Creative Commons Attribution-ShareAlike 4.0 International — licencia pensada para obras creativas, problemática para software y con efecto *copyleft* fuerte) `[HECHO]` [12].
- **Lenguaje y Framework:** **C# / .NET** con **WPF** para ventanas y **SkiaSharp** (y librería *FenUI* en versiones recientes) para renderizado acelerado por hardware `[HECHO]` [12][13].
- **Arquitectura y dependencias clave:** Ventana WPF transparente con renderizado propio vía SkiaSharp; el repositorio principal actúa fundamentalmente como host de *releases* `[HECHO]` [12][13].
- **Funcionalidades principales:** Controles multimedia, integración de calendario, bandeja de archivos y portapapeles, vista de Bluetooth, widgets y monitorización básica del sistema `[HECHO]` [12].
- **Rendimiento / huella de recursos:** Cifras exactas `[NO VERIFICADO]`; el uso de SkiaSharp permite animaciones fluidas aceleradas por hardware `[HECHO]` [13].
- **Actividad del proyecto:** **~665–670+ estrellas** (uno de los pioneros más conocidos en Windows). El repositorio original detuvo o pausó su desarrollo activo principal, dando lugar a forks comunitarios y transición a sucesores V3 `[HECHO]` [12][13].
- **Reutilización y compatibilidad legal:** **NO recomendado reutilizar código**: CC BY-SA 4.0 es incompatible con licencias permisivas (MIT/Apache) y es desaconsejada para código fuente por la propia Creative Commons.

### 2.2 Atoll (`Fuwni/dynamic-island-windows`)
- **Enlace / Repositorio:** `https://github.com/Fuwni/dynamic-island-windows` `[HECHO]` [12][14].
- **Plataforma:** Windows 10 y Windows 11 `[HECHO]` [14].
- **Licencia:** **MIT License** `[HECHO]` [12][14].
- **Lenguaje y Framework:** **C# / WPF (.NET 10)** `[HECHO]` [12][14].
- **Arquitectura y dependencias clave:** Aplicación nativa WPF con físicas de animación tipo resorte (*springy*), OCR de capturas y chat IA `[HECHO]` [12].
- **Funcionalidades principales:** Controles de música con letras en vivo, clima, capturas con OCR, chat IA integrado, widgets y personajes animados `[HECHO]` [12][14].
- **Rendimiento / huella de recursos:** Cifras exactas `[NO VERIFICADO]`.
- **Actividad del proyecto:** **Activo**, **~160–165+ estrellas** en GitHub, con *releases* regulares (serie v1.8+) `[HECHO]` [12][14].
- **Reutilización y compatibilidad legal:** Licencia **MIT** permisiva; priorizar implementación limpia original en **Open Notch** (`[PROPUESTA]`).

### 2.3 Pillar (`warpirate/pillar-dynamic-island-for-windows`)
- **Enlace / Repositorio:** `https://github.com/warpirate/pillar-dynamic-island-for-windows` `[HECHO]` [14].
- **Plataforma:** Windows `[HECHO]` [14].
- **Licencia:** **MIT License** `[HECHO]` [14].
- **Lenguaje y Framework:** **Tauri 2 + Rust + React (18/19) + TypeScript** `[HECHO]` [14].
- **Arquitectura y dependencias clave:** Backend nativo en Rust sobre Tauri 2 (utilizando WebView2 del sistema en lugar de empaquetar Chromium), logrando binarios de **~3 MB** `[HECHO]` [14][15].
- **Funcionalidades principales:** Píldora *always-on-top*, controles multimedia, temporizadores de enfoque, estadísticas del sistema en vivo y asistente IA privado `[HECHO]` [14].
- **Rendimiento / huella de recursos:** Binario muy compacto (~3 MB); RAM en ejecución `[NO VERIFICADO]` (`[HIPÓTESIS]` menor que Electron pero sujeto al consumo base de WebView2, típicamente 40–90 MB).
- **Actividad del proyecto:** Activo, **~32+ estrellas** `[HECHO]` [14].
- **Reutilización y compatibilidad legal:** Licencia **MIT** permisiva; mantener implementación limpia original (`[PROPUESTA]`).

### 2.4 GhostyNav (`TheCidSama/GhostyNav`)
- **Enlace / Repositorio:** `https://github.com/TheCidSama/GhostyNav` `[HECHO]` [11][15].
- **Plataforma:** Windows 10 y Windows 11 `[HECHO]` [11].
- **Licencia:** **MIT License** `[HECHO]` [11][15].
- **Lenguaje y Framework:** **C# / WPF (.NET 10)** `[HECHO]` [11].
- **Arquitectura y dependencias clave:** Aplicación nativa WPF ligera `[HECHO]` [11].
- **Funcionalidades principales:** Reproductor multimedia, centro de control, estadísticas del sistema, historial de portapapeles, lanzador de apps y asistente de voz Gemini con mascota *pixel-ghost* `[HECHO]` [11][15].
- **Rendimiento / huella de recursos:** Reporta huella muy reducida de **~27 MB de RAM** `[HECHO]` [11][15].
- **Actividad del proyecto:** Repositorio público reciente; número exacto de estrellas `[NO VERIFICADO]` `[HECHO]` [11].
- **Reutilización y compatibilidad legal:** Licencia **MIT** permisiva; mantener implementación limpia original (`[PROPUESTA]`).

### 2.5 Islet (`goprocker/Islet`) y Ripple (`TopMyster/Ripple`) — Referencias Electron
- **Islet (`https://github.com/goprocker/Islet`):** Windows 10/11 | **MIT** | **Electron / JS-TS** | ~14+ estrellas | Multimedia, estado de *Claude Code* / *Codex*, notificaciones, batería, temporizadores, acciones de portapapeles y mascota gato `[HECHO]` [14][15].
- **Ripple (`https://github.com/TopMyster/Ripple`):** Multiplataforma (Windows, macOS, Linux) | **MIT** | **Electron / Node.js** | ~195+ estrellas | Dynamic Island multiplataforma `[HECHO]` [14].
- **Valoración técnica:** Confirman que Electron acelera prototipos multiplataforma, pero conlleva mayor huella de RAM/disco que WPF, WinUI 3 o Rust/C++ (`[HIPÓTESIS]`).

### 2.6 FluentFlyout (`unchihugo/FluentFlyout`) y ModernFlyouts (`ModernFlyouts-Community/ModernFlyouts`) — Referencias de HUDs Nativos Windows
Aunque **no son notches completos**, son las dos referencias técnicas clave del ecosistema Windows para reemplazo de HUDs de sistema y multimedia:
- **FluentFlyout (`https://github.com/unchihugo/FluentFlyout`):**
  - **Plataforma:** Windows 11 `[HECHO]` [16].
  - **Licencia:** **GPL-3.0** (copyleft fuerte — incompatible con licencias permisivas como MIT/Apache; NO mezclar código) `[HECHO]` [16].
  - **Lenguaje y Framework:** **100% C# con WinUI 3** (Fluent 2 Design) `[HECHO]` [16].
  - **Funcionalidades:** Flyouts modernos para controles multimedia, audio, teclas de bloqueo (Caps/Num/Scroll Lock) y widgets de barra de tareas `[HECHO]` [16].
  - **Actividad:** Muy maduro y activo, **~4.9K–5.0K+ estrellas** `[HECHO]` [16].
- **ModernFlyouts (`https://github.com/ModernFlyouts-Community/ModernFlyouts`):**
  - **Plataforma:** Windows 10 y Windows 11 `[HECHO]` [16].
  - **Licencia:** **MIT License** `[HECHO]` [17].
  - **Lenguaje y Framework:** **C# / .NET 6 / WPF + ModernWpf UI** `[HECHO]` [16].
  - **Funcionalidades:** Reemplazo Fluent Design para los flyouts nativos de volumen, brillo, modo avión y teclas de bloqueo `[HECHO]` [16][17].
  - **Actividad:** **~4.1K estrellas**, pero **archivado oficialmente el 15 de noviembre de 2025** (solo lectura, sin mantenimiento activo) `[HECHO]` [16][17].

### 2.7 Competidores comerciales propietarios en Windows (Notchify y NotchPixel)
Relevantes como referencia de mercado y UX junto a **una utilidad comercial de notch**:
- **Notchify (`https://notchify.app` / Microsoft Store):**
  - **Licencia / Precio:** Código cerrado comercial; prueba gratuita + pago único (~$1.99–$3.49 USD según región) `[HECHO]` [13].
  - **Stack y rendimiento:** **WPF nativo autocontenido**, sin telemetría ni anuncios, **<100 MB RAM en reposo**, soporte hasta 240 Hz `[HECHO]` [13].
  - **Funciones destacadas:** Media + barra de progreso interactiva (*seek*) + letras karaoke, identificación de canciones, grabador de pantalla integrado con audio, >20 widgets, historial de portapapeles (texto, enlaces, imágenes, archivos), centro de notificaciones y 8 posiciones en pantalla `[HECHO]` [13].
- **NotchPixel (`https://notchpixel.com` / Microsoft Store):**
  - **Licencia / Precio:** Código cerrado comercial; 7 días de prueba + **$9.99 USD** pago único `[HECHO]` [18].
  - **Stack y rendimiento:** App nativa ligera de Windows (**~13 MB RAM en reposo**) `[HECHO]` [17].
  - **Funciones destacadas:** Transferencia de archivos PC ↔ teléfono vía QR en Wi-Fi local sin app móvil, tira de rendimiento en juegos (**FPS, CPU, GPU, RAM, red y temperaturas** a 10 Hz), portapapeles, recordatorios, mute de micrófono en 1 tecla y batería de periféricos Bluetooth `[HECHO]` [17][19].

---

## 3. Contrastes de UX en macOS (solo referencia de diseño — otra plataforma)

> **Aclaración de plataforma:** Los siguientes proyectos están diseñados para **macOS** (donde el hardware MacBook integra un notch físico y las APIs del sistema son Swift/AppKit). Se incluyen exclusivamente como referencia de estándares de UX que los usuarios esperan ver replicados en Windows.

| Proyecto (macOS) | Enlace / Licencia | Precio | Referencia clave de UX |
| :--- | :--- | :--- | :--- |
| **TheBoringNotch** (`TheBoredTeam/boring.notch`) | GitHub Open Source — **GPL-3.0** `[HECHO]` [17][18] | Gratis | **>11,500 estrellas** en GitHub: demuestra una demanda masiva por una alternativa **100% Open Source y gratuita** frente a apps de pago como NotchNook. Integra controles multimedia, *AirDrop/Shelf*, calendario y estética fluida macOS `[HECHO]` [17][18]. |
| **NotchNook** (`lo.cafe`) | Propietario / Código cerrado `[HECHO]` [18] | Classic $15 / Pro $19 (o $2–$3/mes); prueba 48 h `[HECHO]` [18] | Referente visual del nicho (bandeja de archivos *Tray*, espejo de cámara, multimedia, integraciones IA en Pro). Ha iniciado expansión hacia Windows `[HECHO]` [18]. |
| **DynamicLake Pro** | Propietario / Código cerrado (`dynamiclake.com`) `[HECHO]` [18] | ~$12.60–$16.90 pago único (3 dispositivos) `[HECHO]` [18] | Referente en micro-interacciones estilo iOS Dynamic Island (notificaciones enriquecidas, llamadas, clima, controles rápidos) `[HECHO]` [18]. |

---

## 4. Matriz Comparativa Consolidada

| Proyecto | Plataforma | Licencia | Lenguaje / Framework | Huella / Rendimiento | Actividad / Estrellas | Reutilización legal |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **una utilidad comercial de notch** *(objetivo paridad)* | Win 10 (1809+)/11 | Propietario Freemium | `[NO VERIFICADO]` (binario ~1.9 MB) | Paquete ~1.8–1.9 MB; RAM `[NO VERIFICADO]` | Activo (v1.3.x); 0 reseñas Store `[HECHO]` | **NO reutilizable** |
| **QNotch** (`Somafet/qnotch`) | Win 10 (2004+)/11 + macOS | **MIT** | C# / .NET 10 / WPF (+ Swift Mac) | **~42 MB RAM, ~0.08% CPU** idle | Activo (nov 2026); estrellas `[NO VERIFICADO]` | Compatible MIT *(preferir clean-room)* |
| **V-Notch** (`w0otdev/V-Notch`) | Win 10 (2004+)/11 (x64) | **Apache 2.0** | C# (.NET 10) + C++ (DX11/AVX2) | Optimizado nativo; cifras `[NO VERIFICADO]` | Activo (v2.4.x); **~125–130+ ★** | Compatible Apache 2.0 *(preferir clean-room)* |
| **DynamicNotch** (`Aaravdalal`) | Windows | **Sin licencia (ARR)** | Electron / Node.js | `[NO VERIFICADO]` *(peso Electron)* | Indie; estrellas `[NO VERIFICADO]` | **NO reutilizable** |
| **Venu Dynamic Notch** (`imnakul`) | Win 10/11 | **MIT** | Rust (`egui`, Direct2D/DirectWrite) | Nativo GPU; cifras `[NO VERIFICADO]` | Activo; **~30+ ★** | Compatible MIT *(preferir clean-room)* |
| **DynamicWin** (`FlorianButz`) | Win 10/11 | **CC BY-SA 4.0** | C# / .NET / WPF + SkiaSharp | Acelerado Skia; cifras `[NO VERIFICADO]` | **~670+ ★**; original pausado, forks activos | **NO recomendado** (CC BY-SA incompatible) |
| **Atoll** (`Fuwni`) | Win 10/11 | **MIT** | C# / WPF (.NET 10) | `[NO VERIFICADO]` | Activo (v1.8+); **~165+ ★** | Compatible MIT *(preferir clean-room)* |
| **Pillar** (`warpirate`) | Windows | **MIT** | Tauri 2 / Rust / React / TS | Binario **~3 MB**; RAM `[NO VERIFICADO]` | Activo; **~32+ ★** | Compatible MIT *(preferir clean-room)* |
| **GhostyNav** (`TheCidSama`) | Win 10/11 | **MIT** | C# / WPF (.NET 10) | **~27 MB RAM** | Reciente; estrellas `[NO VERIFICADO]` | Compatible MIT *(preferir clean-room)* |
| **Islet** (`goprocker`) | Win 10/11 | **MIT** | Electron / JS-TS | `[NO VERIFICADO]` *(peso Electron)* | Activo; **~14+ ★** | Compatible MIT *(preferir clean-room)* |
| **Ripple** (`TopMyster`) | Win / macOS / Linux | **MIT** | Electron / Node.js | `[NO VERIFICADO]` *(peso Electron)* | **~195+ ★** | Compatible MIT *(preferir clean-room)* |
| **FluentFlyout** (`unchihugo`) | Win 11 *(solo flyouts)* | **GPL-3.0** | C# / WinUI 3 | Nativo Fluent 2 | Muy activo; **~5.0K+ ★** | **Copyleft GPL-3.0** (NO mezclar con MIT) |
| **ModernFlyouts** | Win 10/11 *(solo flyouts)* | **MIT** | C# / WPF (.NET 6) | Nativo WPF | **~4.1K ★ — Archivado (nov 2025)** | MIT *(referencia histórica)* |
| **Notchify** | Win 10/11 | Propietario ($1.99–$3.49) | C# / WPF autocontenido | **<100 MB RAM**, 240 Hz | Activo comercial | **NO reutilizable** |
| **NotchPixel** | Win 10 (2004+)/11 | Propietario ($9.99) | Nativo Windows (`[NO VERIFICADO]`) | **~13 MB RAM** idle | Activo comercial | **NO reutilizable** |
| **TheBoringNotch** *(contraste)* | **macOS** | **GPL-3.0** | Swift / SwiftUI (macOS) | Nativo macOS | Muy activo; **>11.5K ★** | Otra plataforma + GPL-3.0 |

---

## 5. Lecciones Aprendidas y Brechas de Mercado

### Lecciones técnicas y de arquitectura observadas
1. **El ecosistema ganador en Windows es nativo ligero (C#/WPF/.NET moderno, WinUI 3, o Rust/C++ + Direct2D/DX11) `[HECHO]` / `[HIPÓTESIS]`:** Los proyectos mejor valorados por rendimiento en Windows (*QNotch* ~42 MB / 0.08% CPU, *GhostyNav* ~27 MB, *NotchPixel* ~13 MB, *V-Notch* C#+C++/DX11, *Venu* Rust/D2D, *Atoll* WPF .NET 10) descartan Electron por su consumo permanente en segundo plano. Para una app que reside permanentemente en pantalla, Open Notch adopta un presupuesto estricto de dos niveles: **Meta (`Target`) ≤ 55 MB RAM y < 0.5 % CPU** y **Umbral bloqueante (`Hard Gate`) ≤ 65 MB RAM y < 1.0 % CPU en reposo** (`[PROPUESTA]`).
2. **Estabilidad de overlays en pantalla completa y periféricos `[HECHO]`:** La experiencia de utilidades comerciales de notch (bugs previos minimizando juegos fullscreen e interfiriendo con mandos Bluetooth [4]) y el modo *click-through* de *QNotch* [1] demuestran que la detección fiable de pantalla completa (DirectX/Vulkan/borderless), el uso correcto de estilos Win32 (`WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, `WS_EX_TRANSPARENT` selectivo) y hooks seguros son obligatorios desde el día 1 (`[PROPUESTA]`).
3. **Arquitectura modular y notificaciones programables `[HECHO]` / `[PROPUESTA]`:** El diseño de módulos aislados y APIs locales (CLI / *named pipes* / HTTP local) de *QNotch* [2] permite escalar funciones sin convertir el núcleo en un monolito difícil de mantener.
4. **Higiene de licencias `[HECHO]`:** Varios proyectos populares presentan trampas legales (*DynamicWin* en CC BY-SA 4.0, *FluentFlyout* en GPL-3.0, *Aaravdalal/DynamicNotch* sin licencia, *una utilidad comercial de notch/Notchify/NotchPixel* propietarios). **Open Notch** debe nacer con código 100 % propio (*clean-room*) y una licencia OSI clara y verificada —véase el análisis legal definitivo en [OPEN_SOURCE_LICENSE.md](OPEN_SOURCE_LICENSE.md) (recomendación primaria: **`MPL-2.0`** para el núcleo + **`Apache-2.0`** para el SDK de plugins, sujeta a confirmación del propietario)— (`[PROPUESTA]`).

### Brechas de mercado que justifican el valor diferencial de Open Notch
1. **No existe aún el "TheBoringNotch de Windows" `[HECHO]` / `[HIPÓTESIS]`:** Mientras en macOS *TheBoringNotch* superó las **11,500 estrellas** demostrando la demanda de una referencia Open Source pulida, en Windows el mercado está fragmentado entre:
   - Apps **propietarias con paywall** (*una utilidad comercial de notch*, *Notchify*, *NotchPixel*), donde funciones básicas (multi-monitor, Frosted Glass, historial de portapapeles > 5 ítems, Pomodoro personalizable) están bloqueadas o requieren confiar binarios cerrados con hooks de teclado.
   - Proyectos **Open Source jóvenes o fragmentados** (*DynamicWin* con desarrollo principal estancado y licencia CC BY-SA; *QNotch*, *Atoll*, *V-Notch*, *Venu* con enfoques parciales —unos orientados a *coding agents*, otros a estética *Liquid Glass*, otros sin suite completa de productividad tipo una utilidad comercial de notch).
2. **Vacío tras el archivo de ModernFlyouts (noviembre 2025) `[HECHO]`:** Con *ModernFlyouts* archivado y *FluentFlyout* enfocado solo en flyouts de Windows 11, existe una oportunidad clara de unificar **HUDs modernos de sistema** (volumen, brillo, Caps Lock, idioma, Wi-Fi, Bluetooth/auriculares, batería) dentro de un notch limpio, personalizable y diseñado **exclusivamente para Windows 11** (`IMM-01`) (`[PROPUESTA]`).
3. **Combinación inédita en un solo producto libre `[PROPUESTA]`:** Ningún proyecto Open Source de Windows reúne simultáneamente con acabado de producto:
   - **Paridad total con utilidades comerciales de notch sin paywalls** (multimedia + letras LRCLIB + File Shelf + Pomodoro personalizable + agua + tareas/calendario + OCR offline + IA BYOK opcional + Frosted Glass + multi-monitor).
   - **Capacidades de power-user** (portapapeles avanzado ilimitado y buscable, monitorización CPU/RAM/GPU/Red, control de aplicaciones, temporizadores/alarmas/notas avanzadas, panel de accesos rápidos y atajos configurables).
   - **Sistema de plugins abierto y auditable** que permita a la comunidad extender integraciones (agentes IA, webhooks, dispositivos, widgets) sin inflar el núcleo base.

---

## 6. Fuentes consultadas

1. **GitHub — `Somafet/qnotch`:** `https://github.com/Somafet/qnotch` — Respalda: licencia MIT, plataformas Windows/macOS, rendimiento en Windows (~0.08% CPU, ~42 MB RAM), stack C#/WPF (.NET 10) + Swift/AppKit y características principales.
2. **Sitio oficial de QNotch (`qnot.ch`):** `https://qnot.ch/` — Respalda: arquitectura modular (~16 extensiones en `src/QNotch/Modules`), CLI `QNotch.exe notify`, *named pipes*/HTTP local, Game Mode *click-through*, Scoop/Chocolatey y sincronización de configuración.
3. **Microsoft Store — Ficha de QNotch:** `apps.microsoft.com` — Respalda: lanzamiento en noviembre de 2026, requisito Windows 10 19041.0+, integraciones con *Claude Code*/*Codex* y distribución en Store.
4. **GitHub / documentación técnica de `Somafet/qnotch`:** `https://github.com/Somafet/qnotch` — Respalda: confirmación de uso de WPF/.NET 10 en Windows y Swift/AppKit en macOS.
5. **GitHub — `w0otdev/V-Notch`:** `https://github.com/w0otdev/V-Notch` — Respalda: licencia Apache 2.0, funciones (DirectX 11 Liquid Glass, MyDockFinder, Spotify lyrics, file shelf, clipboard, traducción, Spotlight `Alt+Space`, privacidad).
6. **GitHub & Trendshift — Estadísticas y Releases de `w0otdev/V-Notch`:** `github.com/w0otdev/V-Notch` y `trendshift.io` — Respalda: ~125–130+ estrellas, composición C# (~77.4%) + C++ (~19.3%) con AVX2 SIMD, x64, Windows 10 19041+ / .NET 10 y serie de releases v2.4.x.
7. **GitHub — `Aaravdalal/DynamicNotch`:** `https://github.com/Aaravdalal/DynamicNotch` — Respalda: stack Electron/Node.js, plataforma Windows y funciones (música, YouTube PiP, clima/bolsa, QR sync móvil, voz, temporizadores).
8. **Verificación de licencia en GitHub — `Aaravdalal/DynamicNotch`:** `https://github.com/Aaravdalal/DynamicNotch` — Respalda: ausencia explícita de archivo `LICENSE` / licencia open source (Todos los derechos reservados por defecto).
9. **README de `Aaravdalal/DynamicNotch`:** `https://github.com/Aaravdalal/DynamicNotch` — Respalda: ejecución vía `npm install`/`npm start`, empaquetado `.exe` y estilo de desarrollo indie.
10. **GitHub — `imnakul/venu---Dynamic-Notch-for-Windows`:** `https://github.com/imnakul/venu---Dynamic-Notch-for-Windows` — Respalda: nombre Venu Dynamic Notch, licencia MIT, Rust, blur en tiempo real, multi-glass, multimedia, notificaciones y tracking de IA.
11. **GitHub & Web de autor (`nakulsrivastava.com`) + `TheCidSama/GhostyNav`:** `https://github.com/imnakul/venu---Dynamic-Notch-for-Windows`, `https://github.com/TheCidSama/GhostyNav` — Respalda: ~30+ estrellas de Venu, `egui`/Direct2D/DirectWrite, Inno Setup; y de GhostyNav: WPF .NET 10, MIT, ~27 MB RAM, Gemini voice assistant, media, clipboard y app launcher.
12. **GitHub & Open-Repo & Trendshift — `FlorianButz/DynamicWin` y `Fuwni/dynamic-island-windows` (Atoll):** `https://github.com/FlorianButz/DynamicWin`, `https://github.com/Fuwni/dynamic-island-windows` — Respalda: DynamicWin (~665–670+ estrellas, C#, CC BY-SA 4.0, FenUI, releases-only y forks) y Atoll (~160–165+ estrellas, C#/WPF .NET 10, MIT, v1.8+, lyrics/OCR/AI).
13. **Sitio oficial de Notchify, Windows Central, Reddit & forks de DynamicWin:** `https://notchify.app`, `windowscentral.com`, `reddit.com`, `github.com` — Respalda: Notchify (WPF nativo <100 MB RAM, 240 Hz, ~$1.99–$3.49 pago único, grabador de pantalla, >20 widgets, 8 posiciones) y estado comunitario de DynamicWin (SkiaSharp, `DynamicWin-Legacy` de `59xa`, `manuelsawade/dynamic-win`).
14. **GitHub — `goprocker/Islet`, `TopMyster/Ripple`, `warpirate/pillar-dynamic-island-for-windows`:** `github.com` — Respalda: Islet (Electron, MIT, ~14+ estrellas), Ripple (Electron multiplataforma, MIT, ~195+ estrellas) y Pillar (Tauri 2/React/Rust, MIT, ~32+ estrellas, binario ~3 MB).
15. **Resumen comparativo de repositorios Dynamic Notch en GitHub (`github.com`):** Respalda: verificación cruzada de stacks Electron, WPF .NET 10, Rust y Tauri 2.
16. **GitHub & Reddit — `unchihugo/FluentFlyout` y `ModernFlyouts-Community/ModernFlyouts`:** `https://github.com/unchihugo/FluentFlyout`, `https://github.com/ModernFlyouts-Community/ModernFlyouts` — Respalda: FluentFlyout (100% C#, WinUI 3, GPL-3.0, ~4.9K–5.0K+ estrellas) y ModernFlyouts (C#/.NET 6/WPF/ModernWpf, ~4.1K estrellas).
17. **GitHub, NotchPixel & Reddit — `TheBoredTeam/boring.notch`, `NotchPixel` y archivo de `ModernFlyouts`:** `https://github.com/TheBoredTeam/boring.notch`, `https://notchpixel.com`, `https://github.com/ModernFlyouts-Community/ModernFlyouts` — Respalda: TheBoringNotch (>11,500 estrellas, GPL-3.0, macOS), NotchPixel (~13 MB RAM, FPS strip a 10 Hz, QR file sharing) y archivo oficial de ModernFlyouts el 15 de noviembre de 2025 bajo licencia MIT.
18. **Webs oficiales y comparativas de precios (NotchPixel, Notchify, DynamicLake, TheBoringNotch, NotchNook):** `notchpixel.com`, `notchify.app`, `dynamiclake.com`, `boringnotch.com`, `getseam.app` — Respalda: plataformas, modelos de licencia cerrada/abierta y precios verificados de todas las herramientas comerciales y de macOS.
19. **NotchPixel (`notchpixel.com`):** Respalda: desambiguación explícita de funciones (transferencia Wi-Fi por QR y batería de periféricos Bluetooth) que pertenecen a NotchPixel y no a una utilidad comercial de notch.
