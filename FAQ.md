# Preguntas Frecuentes (FAQ) — Open Notch 1.0

### 1. ¿Por qué Windows SmartScreen muestra un aviso al abrir `OpenNotch.exe`?
Porque los builds compilados localmente en `artifacts\` son **sin firmar (*unsigned*)** — nunca afirmamos que un binario esté firmado si no lo está.
- Puedes verificar la integridad exacta del archivo comparando su hash con `artifacts\SHA256SUMS.txt` (`Get-FileHash`) o compilar tú mismo el ejecutable desde el código fuente ([`BUILDING.md`](BUILDING.md)).
- Para releases públicos oficiales, Open Notch tiene previsto incorporarse a **[SignPath Foundation](https://signpath.org/)** para obtener firma de código gratuita para proyectos Open Source aprobados por la OSI.

### 2. ¿Open Notch se conecta a Internet en algún momento si no activo nada?
**No.** En una instalación limpia, `StrictOfflineMode` está activado por defecto y todos los módulos online (letras LRCLIB, clima Open-Meteo, divisas, actualizaciones, IA) están desactivados. Puedes auditarlo tú mismo siguiendo las pruebas `V-01`–`V-08` de [`PRIVACY.md`](PRIVACY.md) o ejecutando `scripts\audit-privacy.ps1`.

### 3. ¿Por qué las Notificaciones de Windows muestran que falta "Package Identity" en la versión portable?
Windows 11 restringe la API WinRT `UserNotificationListener` exclusivamente a aplicaciones con **Package Identity** (MSIX o *Sparse Package*). En la versión portable/instalador clásico sin identidad de paquete, Open Notch detecta esta condición de forma limpia (`APPMODEL_ERROR_NO_PACKAGE`), no falla y deshabilita únicamente esa integración informándote con transparencia. Si deseas habilitarla, consulta la sección *Sparse Package* en [`INSTALLATION.md`](INSTALLATION.md) y [`scripts/installer/AppxManifest.Sparse.xml`](scripts/installer/AppxManifest.Sparse.xml).

### 4. ¿Es seguro usar el historial de portapapeles con KeePass, Bitwarden o 1Password?
**Sí.** El historial de portapapeles vive únicamente en **RAM volátil por defecto** (no se guarda en disco salvo opt-in explícito), se borra al cerrar Open Notch, respeta los formatos oficiales de exclusión de Windows y gestores de contraseñas (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory = 0`, `CanUploadToCloudClipboard = 0`, `Clipboard Viewer Ignore`), excluye por defecto procesos de gestores conocidos (`KeePass`, `KeePassXC`, `Bitwarden`, `1Password`, `Enpass`, `ProtonPass`) y cuenta con **Modo Incógnito** en un clic.

### 5. ¿Por qué Open Notch no muestra temperaturas de CPU en el monitor de rendimiento?
En Windows 11, leer sensores térmicos de CPU suele requerir controladores de kernel elevados (como `WinRing0`, bloqueados por HVCI/Memory Integrity y con amplio historial de vulnerabilidades). Open Notch respeta estrictamente el principio de mínimo privilegio (`asInvoker`, sin UAC y sin drivers de kernel), por lo que muestra únicamente métricas seguras y nativas de usuario estándar (CPU, RAM, GPU, VRAM y recuento de procesos).

### 6. ¿Por qué Open Notch usa `RenderMode.SoftwareOnly` en WPF? ¿No va más lento?
Al contrario: en ventanas transparentes por píxel (`AllowsTransparency="True"`), WPF con aceleración D3D9 realiza un costoso ida y vuelta `GPU → CPU readback → UpdateLayeredWindow` y reserva entre `74` y `144 MB` extra en el heap del controlador gráfico. Tal como se demostró empíricamente en [`docs/PERFORMANCE_REPORT.md`](docs/PERFORMANCE_REPORT.md), usar `RenderMode.SoftwareOnly` junto con sombras *9-slice* pre-horneadas redujo el consumo de RAM privada en reposo un **64 %** (`115.02 MB → 41.32 MB`) y mejoró el frametime p99 (`11.64 ms → 8.95 ms`), manteniendo **`0 FPS`** cuando el notch está quieto.

### 7. ¿El notch interfiere con juegos o vídeos a pantalla completa o con las pestañas del navegador?
- **Pantalla completa:** `HideInFullscreen` está activado por defecto para ocultar el notch automáticamente durante juegos, vídeos y presentaciones a pantalla completa.
- **Pestañas del navegador:** El modo de evitación de pestañas (`TabAvoidance = AutoMinimal`) y el modo *Floating Pill* evitan solapar pestañas en navegadores maximizados.
- **Foco de ventanas:** El notch usa `WS_EX_NOACTIVATE`, por lo que nunca roba el foco de tu ventana activa al aparecer un HUD o al pasar el cursor.

### 8. ¿Puedo ocultar el notch cuando comparto pantalla en Teams, Zoom, Discord u OBS?
**Sí.** Haz clic derecho en el icono de la bandeja del sistema y selecciona **Alternar Ocultar en Pantalla Compartida** (o actívalo en *Configuración → Privacidad y Red*). Open Notch aplica `SetWindowDisplayAffinity(hWnd, WDA_EXCLUDEFROMCAPTURE)`, haciendo que el notch siga siendo visible para ti pero completamente invisible para capturas y compartición de pantalla DWM.

### 9. ¿Los plugins de terceros se ejecutan en un sandbox aislado?
En la Fase 1 (v1.0), los plugins nativos se cargan mediante `AssemblyLoadContext`, que **no constituye un sandbox de seguridad** en .NET moderno: un plugin aprobado se ejecuta con los permisos de tu cuenta de Windows. Por transparencia, Open Notch nunca descarga ni ejecuta plugins automáticamente, realiza un escaneo estático previo (`PluginStaticScanner`), exige aprobación explícita con advertencia clara y prepara el protocolo IPC out-of-process (`--plugin-host`) para la Fase 2. Instala únicamente plugins de código abierto en los que confíes.

### 10. ¿Cómo puedo enviar notificaciones locales al notch desde mis scripts o CI local?
Activa **IPC local por Named Pipes** en Configuración (desactivado por defecto) y ejecuta:

```powershell
OpenNotch.exe notify "Despliegue completado" "Servicio actualizado en local" 3500
```

El canal Named Pipe (`OpenNotch.IPC.<TuUsuario>`) está restringido exclusivamente a tu cuenta de Windows (`PipeOptions.CurrentUserOnly`).

### 11. ¿Cómo elimino por completo Open Notch y todos sus datos?
Consulta la sección **Desinstalación Limpia y Borrado Total de Datos** en [`INSTALLATION.md`](INSTALLATION.md). En resumen: usa **Configuración → Privacidad y Red → Borrar todos mis datos locales**, cierra la app y ejecuta el desinstalador (o borra la carpeta portable y `%LocalAppData%\OpenNotch\`).
