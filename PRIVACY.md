# Privacidad y Verificación Auditable — Open Notch 1.0

La privacidad en **Open Notch** no es una promesa de marketing: es un conjunto de **invariantes técnicos verificables** que cualquier usuario o auditor independiente puede comprobar directamente en su equipo.

---

## 1. Compromisos Innegociables de Privacidad

1. **Offline by Default (`0` peticiones de red en instalación limpia):** En una instalación nueva, `StrictOfflineMode` está activado (`true`) y todos los módulos online están desactivados (`false`). Open Notch realiza **`0` conexiones TCP/UDP** y **`0` consultas DNS** al arrancar y durante el uso diario local.
2. **Cero telemetría y cero analítica:** No recopilamos estadísticas de uso, eventos de producto, huellas de hardware, UUIDs persistentes ni reportes automáticos de fallos.
3. **Cero cuentas y cero servidores propios:** Open Notch no requiere cuenta ni opera servidores propios.
4. **Transparencia total en red (*Network Transparency Log*):** Si decides habilitar voluntariamente algún módulo online, **el 100 % de las peticiones** (permitidas o bloqueadas) queda registrado localmente en **Configuración → Privacidad y Red → Registro de Conexiones** (dominio, puerto, ruta sanitizada sin parámetros ni tokens, estado, código HTTP, bytes y duración). Este registro jamás sale de tu equipo.
5. **Control total sobre tus datos:** Todos los datos locales se almacenan en formato abierto bajo `%LocalAppData%\OpenNotch\` y pueden eliminarse en un clic desde **Configuración → Privacidad y Red → Borrar todos mis datos locales**.

---

## 2. Mapa Completo de Datos Locales

Open Notch solo escribe dentro de `%LocalAppData%\OpenNotch\`:

| Ruta | Contenido | Persistencia / Privacidad |
| :--- | :--- | :--- |
| `settings.json` | Preferencias de usuario en JSON legible | Nunca contiene secretos ni API keys en texto plano |
| `data.db` | Base de datos SQLite local (modo WAL): notas, caché local de letras/clima, historial de portapapeles *solo si es opt-in* | 100 % local, borrable en un clic |
| `secrets.dpapi` | Secretos cifrados con **Windows DPAPI (`CurrentUser`)** (solo si configuras API keys BYOK) | Nunca se escribe en texto plano |
| `TempShelf\` | Copias temporales del File Shelf *solo si activas modo copia temporal* | Por defecto se limpia al salir (`ClearTempShelfOnExit = true`) |
| `Plugins\` | Plugins instalados y aprobados explícitamente por el usuario | Nunca descarga código remoto automáticamente |
| `Logs\opennotch.log` | Registros de diagnóstico locales sanitizados con rotación | Jamás se envían a Internet; nunca registran contraseñas ni tokens |

*(Nota técnica honesta sobre SSD: en unidades SSD modernas con wear-leveling y TRIM, eliminar un archivo en espacio de usuario no garantiza el borrado físico inmediato de celdas flash. Para protección física en reposo, recomendamos mantener activo **BitLocker / Cifrado de dispositivo** de Windows 11).*

---

## 3. Servicios Externos Opcionales (Todos DESACTIVADOS por Defecto)

Para que cualquiera de los siguientes servicios realice una conexión, primero debes desactivar **Modo Offline Estricto** y habilitar manualmente ese módulo concreto:

| Módulo Opt-In | Estado Inicial | Destino Permitido (`Allowlist`) | Qué se envía y mitigaciones aplicadas |
| :--- | :---: | :--- | :--- |
| **Letras sincronizadas** | **OFF** | `lrclib.net` (o URL HTTPS self-hosted del usuario) | Solo artista/título/álbum/duración de pistas musicales; nunca rutas de archivos locales; caché persistente local en SQLite. |
| **Clima local** | **OFF** | `api.open-meteo.com`, `geocoding-api.open-meteo.com` | Sin geolocalización automática del SO; ciudad elegida manualmente; coordenadas redondeadas a **2 decimales** (~1,1 km); datos bajo licencia CC-BY 4.0. |
| **Divisas** | **OFF** | `api.frankfurter.app`, `api.frankfurter.dev` | Consulta de tipos de cambio diarios sin datos personales; modo manual 100 % offline disponible. |
| **Comprobación de actualizaciones** | **OFF** | `api.github.com` | Solo bajo acción explícita del usuario; nunca descarga ni ejecuta instaladores automáticamente. |
| **Asistente IA local** | **OFF** | `http://127.0.0.1:11434` / `localhost` / `::1` | Tráfico estrictamente local en loopback (p. ej. Ollama); ningún dato sale del equipo. |
| **Asistente IA remoto (BYOK)** | **OFF** | Endpoint HTTPS configurado por el usuario | Solo texto enviado explícitamente por el usuario al pulsar enviar; API key almacenada en `secrets.dpapi`; cero envío en segundo plano. |

---

## 4. Auditoría Reproducible de Privacidad (`V-01` – `V-08`)

Puedes ejecutar la verificación automatizada incluida en el repositorio:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\audit-privacy.ps1
```

Además, cualquier usuario o auditor independiente puede reproducir manualmente las **8 pruebas auditables** definidas en la especificación de seguridad de Open Notch:

| ID | Prueba Auditable | Cómo Reproducirla | Criterio Objetivo de Aceptación (PASS) |
| :-: | :--- | :--- | :--- |
| **V-01** | **Cero tráfico en instalación limpia y reposo** | Ejecuta `OpenNotch.exe` (o `OpenNotch.exe --smoke-test`) monitorizando con **Wireshark** o **Sysinternals TCPView** durante 15 minutos de uso local (música SMTC, notas, Pomodoro, File Shelf, portapapeles). | **`0` paquetes TCP/UDP salientes** y **`0` consultas DNS** originadas por `OpenNotch.exe`. |
| **V-02** | **Contención estricta en sistema de archivos** | Filtra **Sysinternals Process Monitor (ProcMon)** por `Process Name is OpenNotch.exe`. | **`0` operaciones de escritura (`WriteFile`/`CreateFile`)** fuera de `%LocalAppData%\OpenNotch\`. Cero lecturas sobre perfiles de navegadores o almacenes de contraseñas. |
| **V-03** | **Respeto a exclusión de contraseñas en portapapeles** | Copia secretos de prueba desde **KeePassXC**, **Bitwarden**, **1Password** o mediante script PowerShell con `ExcludeClipboardContentFromMonitorProcessing` y `CanIncludeInClipboardHistory = 0`. | **`0` apariciones** en la UI del historial, **`0` registros** en `data.db` y **`0` coincidencias** en `Logs\`. |
| **V-04** | **Ausencia de secretos en texto plano** | Guarda una API key de prueba (ej. `sk-opennotch-audit-secret-12345`) en Configuración y ejecuta `Select-String -Path "$env:LOCALAPPDATA\OpenNotch\*" -Recurse -Pattern "sk-opennotch-audit-secret-12345"`. | **`0` coincidencias** en texto plano en `settings.json`, `data.db` y `Logs\`; secreto cifrado únicamente en `secrets.dpapi`. |
| **V-05** | **Mínimo privilegio y ausencia de hook keylogger** | Inspecciona `OpenNotch.exe` con **Sysinternals Process Explorer** y revisa el código con `scripts\audit-privacy.ps1`. | `Integrity: Medium`, `Elevated: False`, manifiesto `asInvoker`, y **`0` llamadas activas** a `SetWindowsHookEx(..., WH_KEYBOARD_LL, ...)`. |
| **V-06** | **Exclusión en pantalla compartida** | Activa *"Ocultar en pantalla compartida"* (`WDA_EXCLUDEFROMCAPTURE`) desde la bandeja o Configuración y graba/captura con **OBS Studio** o la **Herramienta Recortes**. | El notch es visible en tu pantalla física pero **completamente invisible** en la captura/grabación DWM. |
| **V-07** | **Fidelidad del Network Transparency Log** | Desactiva temporalmente *Modo Offline Estricto*, habilita un módulo opt-in (p. ej. Clima) y compara las peticiones en **Wireshark** con **Configuración → Privacidad y Red → Registro de Conexiones**. | **100 % de las conexiones observadas** aparecen registradas con dominio, ruta sanitizada, estado y bytes, sin rutas locales, UUIDs ni coordenadas con > 2 decimales. |
| **V-08** | **Defensa de File Shelf (Symlink + UNC)** | Arrastra al File Shelf un enlace simbólico (`mklink`) hacia un archivo externo y una ruta UNC (`\\192.0.2.1\share\test.txt`) monitorizando TCP 445. | Open Notch rechaza copiar/borrar a través de `ReparsePoint` y genera **`0` tráfico SMB/TCP 445** hacia rutas UNC. |
