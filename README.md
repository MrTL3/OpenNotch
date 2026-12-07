<div align="center">

# Open Notch

**A native, 100% free, open-source, zero-telemetry Dynamic Notch for Windows 11.**  
**Un Dynamic Notch nativo, 100 % gratuito, de código abierto y cero telemetría para Windows 11.**

[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#download--descarga)
[![.NET 10](https://img.shields.io/badge/.NET%2010-WPF-512BD4?style=flat-square&logo=dotnet&logoColor=white)](#architecture--arquitectura)
[![RAM: 9–30 MB](https://img.shields.io/badge/RAM-9--30%20MB-10B981?style=flat-square)](#-ultra-low-resource-footprint--consumo-ultrabajo-de-recursos)
[![License: MPL-2.0](https://img.shields.io/badge/Core-MPL--2.0-orange?style=flat-square)](LICENSE)
[![SDK: Apache-2.0](https://img.shields.io/badge/Plugin%20SDK-Apache--2.0-blue?style=flat-square)](LICENSE-SDK)
[![Privacy](https://img.shields.io/badge/Telemetry-0%20Outbound%20Calls-2EA043?style=flat-square)](PRIVACY.md)

[🇬🇧 English](#-english) • [🇪🇸 Español](#-español) • [⚡ 9–30 MB RAM](#-ultra-low-resource-footprint--consumo-ultrabajo-de-recursos) • [⬇ Easy `.exe` Download](#-download--descarga) • [🧩 Plugins](#-plugin-ecosystem--ecosistema-de-plugins) • [⚖️ Attribution Policy](#-mandatory-attribution--política-obligatoria-de-atribución)

<br />

<img src="assets/mockups/open-notch-demo.gif" alt="Open Notch — Live Windows 11 Dynamic Notch Demo" width="880" />

<br />

<details>
<summary><strong>📸 View High-DPI UI Previews / Ver vistas detalladas de la interfaz</strong></summary>
<br />

<img src="assets/mockups/open-notch-hero.png" alt="Open Notch — Windows 11 OLED Dynamic Notch Media & Lyrics" width="880" />

<br />

<img src="assets/mockups/open-notch-showcase.png" alt="Open Notch — Pomodoro, System Monitor, Today & Calendar, and Standalone Plugin Windows" width="880" />

</details>

</div>

---

<a id="-ultra-low-resource-footprint--consumo-ultrabajo-de-recursos"></a>
## ⚡ Ultra-Low Resource Footprint / Consumo Ultrabajo de Recursos

Built natively in **C# / WPF (.NET 10)** — **no Electron, no Chromium, no WebView2**. Animations run purely on demand (`0 FPS` when idle) and working-set memory automatically trims in standby:

| Mode / Modo | Active (In Use) / En uso | Standby (Idle) / En reposo | Idle CPU & FPS |
| :--- | :---: | :---: | :---: |
| **Normal Mode / Modo Normal** | **~30 MB RAM** | **15–20 MB RAM** | `~0% CPU` · `0 FPS` |
| **Low-Resource Mode / Modo Bajos Recursos** | **~15 MB RAM** | **~9 MB RAM** | `~0% CPU` · `0 FPS` |

---

## ⬇ Download / Descarga

Get the latest release from **[GitHub Releases](https://github.com/MrTL3/OpenNotch/releases/latest)** — no account, no subscription, no paywalls:

| Package / Paquete | Best for / Recomendado para | Requires `.NET`? |
| :--- | :--- | :---: |
| **`OpenNotch-Setup-1.0.0-win-x64.exe`** *(Recommended)* | 1-click guided Windows 11 installer (per-user, **no Admin/UAC needed**, Start Menu shortcut & clean uninstaller) | **No** *(bundled)* |
| **`OpenNotch-1.0.0-win-x64-standalone.exe`** | Instant portable single-file `.exe` — double-click and run from any folder or USB drive | **No** *(bundled)* |
| **`OpenNotch-1.0.0-win-x64-portable.zip`** | Lightweight archive (~10 MB) for systems that already have [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) | Yes (.NET 10) |
| **`opennotch.sample.focus-pulse-1.0.0.onpkg`** | Official zero-permission sample plugin to try standalone plugin windows | — |

> **Transparency & SmartScreen Notice / Aviso de SmartScreen:**  
> Community releases are currently **unsigned** (`SignPath Foundation` free OSS code-signing planned). Windows SmartScreen may show a one-time warning on first run (*More info → Run anyway*). You can verify every download against `SHA256SUMS.txt` using:
> ```powershell
> Get-FileHash .\OpenNotch-Setup-1.0.0-win-x64.exe -Algorithm SHA256
> ```

---

<a id="-english"></a>
## 🇬🇧 English

### Why Open Notch?
- **100% Free & Open Source:** Every feature—Floating Pill, Minimal Top Bar, Frosted Glass, Multi-Monitor, Monthly Calendar + `.ics` import, Sky-Adaptive Weather, AI Assistant (Ollama + OpenAI + Gemini BYOK), Live Translator, and Standalone Plugins—is completely free forever.
- **Offline by Default (`StrictOfflineMode = true`):** Clean start performs **`0` outbound network requests**. Every online feature is opt-in through a single `INetworkPolicyGateway` with a live **Network Transparency Log**.
- **Ultra-Light & Fluid (9–30 MB RAM):** Native C# / WPF (.NET 10) with liquid-droplet spring animations (`0 FPS` at rest) — **~30 MB RAM active / 15–20 MB standby** in Normal mode, and down to **~15 MB active / ~9 MB in standby** in Low-Resource mode, with `asInvoker` least privilege and **zero global keyboard hooks (`WH_KEYBOARD_LL`)**.
- **Instant Bilingual UI (`EN` ↔ `ES`):** Switch between English and Spanish in real time under **Settings → General** with zero restart.

### Quick Start & Usage Guide (English)
1. **Expand / Collapse the Notch:** Hover over the top-center notch (or thin top bar in *Minimal* mode) for a quick preview, or click to expand. Click the **Pin** icon to keep it open while working.
2. **Switch Windows:** Use the bottom floating icon dock, the `<` / `>` carousel arrows, or drag-and-drop to customize the exact position of every window (and standalone plugins!) in **Settings → Appearance → Notch window order**.
3. **Media & Synced Lyrics:** Play music in Spotify, YouTube, Edge/Chrome, or VLC. Scroll the mouse wheel over the notch to adjust volume; click **Lyrics** to show/hide synced karaoke lyrics (opt-in via LRCLIB).
4. **File Shelf & Private Clipboard:**
   - Drag any file onto the top notch to park it in **File Shelf** (*ReferenceOnly* by default—no duplicate copies), then drag it out into any app to move it cleanly (`Ctrl` while dragging to copy).
   - **Clipboard** stays in volatile RAM by default, automatically ignores password managers (`Bitwarden`, `1Password`, `KeePassXC`, `ProtonPass`), and includes a 1-click **Incognito** pause toggle.
5. **Productivity, Calendar & Utilities:**
   - **Pomodoro & Water:** Customizable focus/break durations, daily glass goals, and soft synthesized completion chimes.
   - **Today & Calendar:** Manage daily tasks, browse the interactive monthly calendar, and click **Import `.ics`** to load calendars exported from Google Calendar, Outlook, or Apple Calendar 100% locally.
   - **Utilities:** Instant offline **Quick Math & Unit Converter**, **Windows Smart OCR** (`0` network calls), **Sky-Adaptive Weather** (opt-in Open-Meteo with live header badge), and **AI / Translator** (local Ollama or DPAPI-encrypted OpenAI/Gemini BYOK).
6. **System & Screen-Sharing Privacy:** Monitor live CPU/RAM/GPU/Network on demand, mix per-app audio (WASAPI), control monitor brightness, or toggle **Hide from screen capture (`WDA_EXCLUDEFROMCAPTURE`)** in one click for calls and OBS.
7. **Default Global Hotkeys** *(all customizable in Settings → Hotkeys)*:
   - `Win+Alt+N` — Toggle expanded Notch
   - `Win+Alt+P` — Pin / Unpin Notch
   - `Ctrl+Alt+M` — Open Media tab
   - `Ctrl+Alt+S` — Open File Shelf
   - `Ctrl+Alt+T` — Open Smart OCR & Quick Math
   - `Ctrl+Alt+Space` — Open Quick AI & Translator

---

<a id="-español"></a>
## 🇪🇸 Español

### ¿Por qué Open Notch?
- **100 % Gratuito y Open Source real:** Todas las funciones —Floating Pill, Barra superior mínima, Frosted Glass, Multi-Monitor, Calendario mensual + importación `.ics`, Clima adaptativo al cielo, Asistente IA (Ollama + OpenAI + Gemini BYOK), Traductor y Plugins con ventana propia— son gratis para siempre, sin suscripciones ni muro de pago.
- **Offline por defecto (`StrictOfflineMode = true`):** En un arranque limpio realiza **`0` peticiones de red salientes**. Toda función online es estrictamente opt-in mediante `INetworkPolicyGateway` con **Registro de Transparencia de Red** en vivo.
- **Ultraligero y fluido (9–30 MB de RAM):** Nativo en C# / WPF (.NET 10) con animaciones viscosas tipo gota (`0 FPS` en reposo) — **~30 MB de RAM en uso / 15–20 MB en reposo** en modo Normal, y hasta **~15 MB en uso / ~9 MB en reposo** en modo Bajos Recursos, con mínimo privilegio `asInvoker` y **cero hooks globales de teclado (`WH_KEYBOARD_LL`)**.
- **Cambio de idioma al instante (`ES` ↔ `EN`):** Cambia entre Español e Inglés en tiempo real desde **Configuración → General** sin reiniciar.

### Guía rápida de uso (Español)
1. **Desplegar / Plegar el Notch:** Acerca el cursor al borde superior para ver la vista previa rápida o haz clic para expandirlo. Pulsa el icono de **chincheta (Pin)** para mantenerlo abierto mientras trabajas.
2. **Personalizar el orden de ventanas:** Usa el dock inferior o las flechas `<` / `>` del carrusel. En **Configuración → Apariencia → Orden de ventanas en el Notch** puedes **arrastrar y soltar** cada ventana (incluidos tus plugins independientes) para elegir su posición exacta.
3. **Multimedia y Letras:** Controla Spotify, YouTube, navegadores o VLC, ajusta el volumen con la rueda del ratón sobre el notch y despliega letras sincronizadas estilo karaoke (opt-in vía LRCLIB).
4. **File Shelf y Portapapeles Privado:**
   - Arrastra cualquier archivo al notch para aparcarlo en **File Shelf** (modo *Referencia* por defecto, sin duplicar archivos) y arrástralo fuera hacia otra ventana para moverlo (mantén `Ctrl` si prefieres copiarlo).
   - **Portapapeles** vive en RAM volátil por defecto, excluye automáticamente gestores de contraseñas (`Bitwarden`, `1Password`, `KeePassXC`, `ProtonPass`) y ofrece botón **Incógnito** en un clic.
5. **Productividad, Calendario y Utilidades:**
   - **Pomodoro y Agua:** Duraciones personalizables, metas diarias y avisos sonoros tenues sintetizados localmente.
   - **Hoy y Calendario:** Gestiona tus tareas, navega el calendario mensual interactivo y pulsa **Importar `.ics`** para cargar tu agenda de Google Calendar, Outlook o Apple Calendar 100 % en local.
   - **Utilidades:** **Quick Math y conversor** offline, **Smart OCR** nativo de Windows, **Clima con iluminación adaptativa al cielo** (badge visible en todo el Notch) y **Asistente IA / Traductor** (Ollama local o BYOK OpenAI/Gemini cifrado con DPAPI).
6. **Sistema y Privacidad en pantalla compartida:** Monitoriza CPU/RAM/GPU/Red bajo demanda, usa el mezclador de volumen por app (WASAPI), ajusta el brillo o activa **Ocultar en capturas (`WDA_EXCLUDEFROMCAPTURE`)** en un clic para llamadas y OBS.
7. **Atajos globales predeterminados** *(editables en Configuración → Atajos)*:
   - `Win+Alt+N` — Abrir / cerrar el Notch
   - `Win+Alt+P` — Fijar / desfijar el panel
   - `Ctrl+Alt+M` — Abrir pestaña Media
   - `Ctrl+Alt+S` — Abrir File Shelf
   - `Ctrl+Alt+T` — Abrir Smart OCR y Quick Math
   - `Ctrl+Alt+Space` — Abrir IA rápida y Traductor

---

<a id="-plugin-ecosystem--ecosistema-de-plugins"></a>
## 🧩 Plugin Ecosystem / Ecosistema de Plugins

Open Notch uses a **zero-server, GitHub-native plugin model** built on [`OpenNotch.PluginSdk`](src/OpenNotch.PluginSdk) (`Apache-2.0`):
- **Dedicated window per plugin:** Every standalone plugin automatically creates its own window in the Notch dock & carousel (unless it explicitly sets `EmbedInPreferredTab => true` to extend a specific built-in tab).
- **1-click installation:** Download any `.onpkg` or `.zip` plugin package and click **Settings → Plugins → Install plugin (.onpkg / .zip)...**. Open Notch validates against path traversal, runs the static security scanner, verifies SHA-256 on demand, and keeps new plugins **disabled until you explicitly approve them**.
- **Community Catalog:** Submit open-source plugins to [`catalog/plugins-catalog.json`](catalog/plugins-catalog.json) via Pull Request or the **Plugin Submission** issue template, and package them in one command using `.\scripts\pack-plugin.ps1`.
- **Full guide:** See [`docs/PLUGINS_GUIDE.md`](docs/PLUGINS_GUIDE.md) and the sample plugin in [`samples/OpenNotch.Plugin.FocusPulse`](samples/OpenNotch.Plugin.FocusPulse).

---

<a id="-architecture--arquitectura"></a>
## 🏗️ Architecture & Building from Source / Arquitectura y Compilación

13-project strict DAG (`OpenNotch.App` → `Notch`, `Widgets`, `Settings`, `UI`, `Windows`, `Media`, `FileShelf`, `Productivity`, `Plugins`, `Infrastructure`, `Core`, `PluginSdk`) with **47 automated tests** (`Unit`, `Integration`, `Architecture`) and `scripts/audit-privacy.ps1`.

```powershell
# Build & test everything (requires .NET 10 SDK on Windows 11 x64)
dotnet restore OpenNotch.sln --locked-mode
dotnet build OpenNotch.sln -c Release --no-restore
dotnet test OpenNotch.sln -c Release --no-build

# Build Portable ZIP + Standalone Single-File .exe + Inno Setup Installer (if ISCC is installed)
.\scripts\build-release.ps1 -BuildStandaloneExe -BuildInstaller

# Run the full privacy & security audit
.\scripts\audit-privacy.ps1
```

---

<a id="-mandatory-attribution--política-obligatoria-de-atribución"></a>
## ⚖️ Mandatory Attribution & Cloning Policy / Política Obligatoria de Atribución y Clonado

- **Core License:** [Mozilla Public License 2.0 (`MPL-2.0`)](LICENSE)
- **Plugin SDK License:** [Apache License 2.0 (`Apache-2.0`)](LICENSE-SDK)
- **Legal Attribution Notice:** [`NOTICE`](NOTICE)

**English:**  
You are welcome to clone, fork, study, and build upon Open Notch under `MPL-2.0` / `Apache-2.0`. However, **every clone, fork, redistribution, or derivative project MUST**:
1. **Clearly mention and link to the original Open Notch repository** in its `README.md`, About page, or documentation (e.g., *"Based on Open Notch — https://github.com/MrTL3/OpenNotch"*).
2. **Preserve [`LICENSE`](LICENSE), [`LICENSE-SDK`](LICENSE-SDK), [`NOTICE`](NOTICE), and [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)** intact in source and binary distributions (enforced under `MPL-2.0 §3.1/§3.4` and `Apache-2.0 §4(d)`).
3. Keep modified `MPL-2.0` source files open under `MPL-2.0` and clearly mark modifications.

**Español:**  
Puedes clonar, hacer fork, estudiar y mejorar Open Notch bajo `MPL-2.0` / `Apache-2.0`, pero **es obligatorio que cualquier proyecto clonado, fork o derivado**:
1. **Mencione y enlace visiblemente al repositorio original de Open Notch** en su `README.md`, sección «Acerca de» o documentación (p. ej.: *"Basado en Open Notch — https://github.com/MrTL3/OpenNotch"*).
2. **Conserve intactos [`LICENSE`](LICENSE), [`LICENSE-SDK`](LICENSE-SDK), [`NOTICE`](NOTICE) y [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)** en distribuciones de código fuente y binarios (exigido legalmente por `MPL-2.0 §3.1/§3.4` y `Apache-2.0 §4(d)`).
3. Mantenga disponibles bajo `MPL-2.0` los archivos modificados del núcleo e indique los cambios realizados.

---

## 📚 Additional Documentation

[`INSTALLATION.md`](INSTALLATION.md) • [`BUILDING.md`](BUILDING.md) • [`PRIVACY.md`](PRIVACY.md) • [`SECURITY.md`](SECURITY.md) • [`CONTRIBUTING.md`](CONTRIBUTING.md) • [`FAQ.md`](FAQ.md) • [`docs/PLUGINS_GUIDE.md`](docs/PLUGINS_GUIDE.md) • [`CHANGELOG.md`](CHANGELOG.md)
