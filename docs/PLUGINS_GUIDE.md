# Open Notch Plugin Ecosystem Guide / Guía del Ecosistema de Plugins

## English

### How Plugins Are Managed (Zero-Server, Privacy-First)
Open Notch never auto-downloads code or phones home to a proprietary store. Instead, plugins are managed through a transparent, GitHub-native workflow:

1. **Decentralized Distribution via GitHub Releases:**
   - Every plugin author hosts their source code and compiled `.onpkg` package (a standard ZIP containing `plugin.json` + the plugin `.dll`) on their own GitHub Releases page.
   - Packages are built in one command using `scripts/pack-plugin.ps1`, which also outputs the exact `.sha256` checksum.
2. **Curated Community Catalog (`catalog/plugins-catalog.json`):**
   - Verified open-source plugins are indexed in [`catalog/plugins-catalog.json`](../catalog/plugins-catalog.json) via Pull Request or the **Plugin Submission** issue template.
   - Each entry records the plugin ID, source URL, release URL, declared permissions, and verified SHA-256 hash.
3. **1-Click Safe Installation Inside Open Notch:**
   - Open **Settings → Plugins & About**.
   - Click **Install plugin (.onpkg / .zip)...** (or drop a plugin folder inside `%LOCALAPPDATA%\OpenNotch\Plugins\`).
   - Open Notch validates the archive against path traversal, inspects `plugin.json`, runs the static security scanner, and shows declared permissions.
   - Plugins remain **disabled by default** until you explicitly review and toggle them on (and optionally verify their SHA-256 right inside Settings).
4. **Dedicated Window by Default:**
   - Every standalone plugin (`EmbedInPreferredTab = false`, the default) automatically receives **its own dedicated window** in the Notch bottom dock and `< >` carousel, and can be reordered via drag-and-drop in **Settings → Appearance**.
   - Plugins directly extending a specific built-in tab (e.g., Media or Today) can opt in with `EmbedInPreferredTab => true`.

### Building & Packaging Your First Plugin
See the complete zero-permission reference plugin in [`samples/OpenNotch.Plugin.FocusPulse`](../samples/OpenNotch.Plugin.FocusPulse):

```powershell
# Package the sample plugin into artifacts\plugins\opennotch.sample.focus-pulse-1.0.0.onpkg + .sha256
.\scripts\pack-plugin.ps1 -ProjectPath .\samples\OpenNotch.Plugin.FocusPulse\OpenNotch.Plugin.FocusPulse.csproj
```

---

## Español

### Cómo se gestionan los plugins (Sin servidores propios, Privacidad primero)
Open Notch nunca descarga código automáticamente ni conecta con tiendas propietarias. El ecosistema de plugins funciona de forma transparente sobre GitHub:

1. **Distribución descentralizada en GitHub Releases:**
   - Cada autor publica el código fuente y el paquete compilado `.onpkg` (un ZIP estándar con `plugin.json` + el `.dll` del plugin) en los *Releases* de su repositorio.
   - El empaquetado se hace en un comando con `scripts/pack-plugin.ps1`, que genera además el hash `.sha256`.
2. **Catálogo comunitario curado (`catalog/plugins-catalog.json`):**
   - Los plugins open-source revisados se indexan en [`catalog/plugins-catalog.json`](../catalog/plugins-catalog.json) mediante Pull Request o usando la plantilla **Plugin Submission**.
   - Cada entrada incluye ID, repositorio, enlace de descarga, permisos declarados y hash SHA-256 verificado.
3. **Instalación segura en 1 clic dentro de Open Notch:**
   - Abre **Configuración → Plugins y Acerca de**.
   - Pulsa **Instalar plugin (.onpkg / .zip)...** (o copia la carpeta del plugin en `%LOCALAPPDATA%\OpenNotch\Plugins\`).
   - Open Notch valida el paquete contra *path traversal*, comprueba `plugin.json`, ejecuta el escáner estático y muestra todos los permisos.
   - Ningún plugin se ejecuta hasta que tú lo revisas y lo activas manualmente (con verificador SHA-256 integrado).
4. **Ventana propia por defecto:**
   - Cada plugin independiente (`EmbedInPreferredTab = false`, por defecto) crea automáticamente **su propia ventana dedicada** en el Notch y puede colocarse en la posición que quieras arrastrando en **Configuración → Apariencia**.
   - Solo si el plugin está diseñado específicamente para ampliar una ventana integrada, puede declarar `EmbedInPreferredTab => true`.

### Compilar y empaquetar tu primer plugin
Usa el plugin de ejemplo sin permisos en [`samples/OpenNotch.Plugin.FocusPulse`](../samples/OpenNotch.Plugin.FocusPulse):

```powershell
# Empaqueta el plugin en artifacts\plugins\opennotch.sample.focus-pulse-1.0.0.onpkg + .sha256
.\scripts\pack-plugin.ps1 -ProjectPath .\samples\OpenNotch.Plugin.FocusPulse\OpenNotch.Plugin.FocusPulse.csproj
```
