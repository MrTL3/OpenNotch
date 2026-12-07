# Seguridad y Privacidad — Open Notch

> **Proyecto:** Open Notch (Windows 11 — Hito 0: Investigación completa y definición técnica)
> **Responsable de dominio:** Agente 4 — Security & Privacy
> **Estado:** Definición técnica de referencia (Hito 0)
> **Convención epistemológica:** Cada afirmación relevante se etiqueta explícitamente como **`[HECHO]`** (respaldado por documentación oficial o estándar verificable), **`[HIPÓTESIS]`** (supuesto técnico a validar en prototipo/Hito 1) o **`[PROPUESTA]`** (decisión de diseño recomendada para aprobación).

---

## 1. Principios Innegociables de Privacidad (*Privacy by Design & by Default*)

Estos principios derivan directamente de las decisiones fundacionales inamovibles de Open Notch y tienen rango de **requisito arquitectónico bloqueante** (ninguna PR ni release puede vulnerarlos):

1. **Offline by Default (Cero tráfico de red en reposo y primer arranque)** `[PROPUESTA]`:
   - En una instalación limpia recién iniciada, Open Notch **DEBE realizar exactamente `0` peticiones de red salientes** (ni HTTP/HTTPS, ni DNS, ni UDP, ni comprobaciones automáticas de versión, ni descarga de fuentes/iconos remotos).
   - Toda funcionalidad principal (controles multimedia SMTC, portapapeles local, File Shelf, temporizador/Pomodoro, notas rápidas, calendario local, indicadores de volumen/brillo/Caps Lock, Smart OCR offline y monitor de rendimiento local) **DEBE operar 100 % en local** sin conexión a Internet. *(Un eventual módulo futuro opcional de espejo de cámara —Hito 5+— operará igualmente 100 % en local y solo abrirá el dispositivo bajo clic explícito del usuario).*
   - Este invariante es objetivamente auditable mediante captura de paquetes (ver Sección 8).

2. **Cero telemetría, cero analítica y cero rastreo** `[PROPUESTA]`:
   - **Prohibida** toda telemetría de uso, eventos de producto, métricas de rendimiento remotas o *analytics*.
   - **Prohibido** el envío automático de informes de fallos (*crash reporting* como Sentry, AppCenter, Backtrace, Application Insights). En caso de fallo crítico, Open Notch genera un volcado/registro de diagnóstico **estrictamente local** en `%LocalAppData%\OpenNotch\Logs\`, sanitizado (sin contenido de portapapeles, rutas personales sensibles ni secretos), que solo el usuario puede inspeccionar y adjuntar manualmente en GitHub Issues si así lo decide.
   - **Prohibida** la generación o transmisión de identificadores únicos persistentes de dispositivo, usuario o instalación (UUID de máquina, MAC, MachineGuid, SID de Windows).
   - **Cero cuentas obligatorias** y **cero servidores propios obligatorios** (no existe backend central de Open Notch).

3. **Desactivación explícita de telemetría heredada de SDKs y dependencias** `[HECHO]` / `[PROPUESTA]`:
   - `[HECHO]` Según Microsoft Learn (*Manage .NET SDK and .NET CLI telemetry*), el SDK/CLI de .NET envía telemetría de herramientas de compilación por defecto (desactivable con `DOTNET_CLI_TELEMETRY_OPTOUT=1`), mientras que **el runtime de .NET ejecutando una aplicación ya compilada no recopila ni envía telemetría por defecto** salvo que el desarrollador añada librerías explícitas de telemetría.
   - `[PROPUESTA]` En todos los scripts de desarrollo, contenedores y workflows de CI/CD de Open Notch se establecerá obligatoriamente `DOTNET_CLI_TELEMETRY_OPTOUT=1`.
   - `[PROPUESTA]` Queda **terminantemente prohibido** incorporar paquetes NuGet o SDKs de terceros que incluyan telemetría oculta, *phone-home*, licenciamiento online o analítica (ej. `Microsoft.ApplicationInsights`, `Sentry`, `Microsoft.AppCenter`, SDKs de analítica o *feature flags* remotos). Además, si se utiliza WebView2 en algún módulo futuro (se recomienda evitarlo en el núcleo), deberá bloquearse cualquier canal de telemetría/red no autorizado o descartarse en favor de renderizado nativo.

---

## 2. Modelo de Amenazas (STRIDE) Específico para Open Notch

### 2.1 Superficie de Ataque

Open Notch es una utilidad de escritorio residente y siempre visible (*always-on-top*) en Windows 11 que, según los módulos habilitados por el usuario, interactúa con siete superficies de alta sensibilidad:

1. **Portapapeles del sistema:** Contiene temporalmente contraseñas, claves SSH/API, códigos 2FA, datos bancarios e información confidencial copiada desde otras aplicaciones.
2. **File Shelf (estante temporal de archivos):** Manipula rutas, metadatos, miniaturas y copias temporales de archivos arrastrados por el usuario, exponiendo riesgos de *path traversal*, enlaces simbólicos, rutas UNC remotas (fuga NTLM) y persistencia indeseada de archivos confidenciales.
3. **Notificaciones de Windows (`UserNotificationListener`):** Acceso al flujo global de notificaciones del sistema, que habitualmente incluye códigos OTP/2FA, mensajes privados, correos y alertas médicas o bancarias.
4. **Detección de teclado (Caps Lock / atajos globales):** Cualquier monitorización global de teclado crea tanto riesgo real de exposición de pulsaciones como riesgo operativo de ser clasificado como *keylogger* por software AV/EDR (Windows Defender, CrowdStrike, SentinelOne, etc.).
5. **Sesiones multimedia (SMTC — `GlobalSystemMediaTransportControls`):** Expone títulos, artistas, carátulas y estado de reproducción (incluyendo pestañas de navegador, vídeos privados o llamadas), con riesgo de fuga visual en pantalla compartida o fuga de metadatos si se habilita consulta online de letras.
6. **Plugins de terceros:** Código externo cargado en el entorno de Open Notch que podría intentar leer secretos en memoria, exfiltrar portapapeles/archivos, eludir el `Network Privacy Gate` o escalar persistencia.
7. **Funciones de red opcionales (opt-in):** Peticiones salientes a APIs de terceros (letras, clima, divisas, actualizaciones, calendario externo, proveedor de IA) que exponen dirección IP, consultas, ubicación aproximada o credenciales BYOK (*Bring Your Own Key*).

### 2.2 Matriz STRIDE de Amenazas y Mitigaciones Obligatorias

| ID | Categoría STRIDE | Superficie | Amenaza concreta | Impacto | Probabilidad | Mitigación técnica obligatoria `[PROPUESTA]` |
| :--- | :--- | :--- | :--- | :---: | :---: | :--- |
| **T-01** | **Information Disclosure** | Portapapeles | Captura y almacenamiento (en UI o SQLite) de contraseñas copiadas desde gestores de contraseñas (KeePass, Bitwarden, 1Password, Windows Password Manager). | **Crítico** | Alta (sin control) | Escucha vía `AddClipboardFormatListener`; inspección previa obligatoria de formatos `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory` (`DWORD == 0`), `CanUploadToCloudClipboard` (`DWORD == 0`) y `Clipboard Viewer Ignore`. Lista negra de procesos origen + Modo Incógnito rápido + almacenamiento en RAM por defecto. |
| **T-02** | **Information Disclosure** | Notificaciones / SMTC / UI | Exposición accidental de códigos 2FA, mensajes privados, contraseñas o títulos multimedia durante videollamadas o capturas de pantalla (Teams, Zoom, OBS, Discord). | **Alto** | Alta | Integrar `SetWindowDisplayAffinity(hWnd, WDA_EXCLUDEFROMCAPTURE)` como interruptor rápido y automático en "Modo Privacidad / Presentación"; opción de enmascarar cuerpo de notificaciones y códigos numéricos (4–8 dígitos); pausa automática en modo Focus Assist / pantalla completa. |
| **T-03** | **Tampering / Info Disclosure** | File Shelf | Arrastrar un archivo malicioso, enlace simbólico (`ReparsePoint`), *junction* o ruta con `..\` que fuerce lectura/borrado fuera del directorio gestionado, o ruta UNC (`\\atacante\recurso`) que filtre hashes NTLM al leer metadatos/miniaturas. | **Alto** | Media | Modo referencia por ruta por defecto (sin copiar contenido); bloqueo de resolución automática de rutas UNC (`\\...`) para miniaturas/metadatos; validación canónica con `Path.GetFullPath` + verificación de prefijo base; rechazo de `FileAttributes.ReparsePoint` en operaciones de copia/borrado; límite de tamaño y número de elementos. |
| **T-04** | **Information Disclosure** | Datos locales y secretos | Lectura de API keys propias del usuario (IA BYOK) o tokens OAuth (calendario opcional) en texto plano desde `settings.json`, logs o backups del equipo. | **Alto** | Media | Prohibición absoluta de guardar secretos en JSON/SQLite en claro. Uso obligatorio de **Windows DPAPI** (`ProtectedData.Protect`, `DataProtectionScope.CurrentUser` + entropía de aplicación) o **Windows Credential Manager**. Redacción automática de cabeceras `Authorization` y tokens en logs locales. |
| **T-05** | **Elevation of Privilege / Info Disclosure** | Plugins de terceros | Un plugin malicioso o comprometido cargado in-process lee DPAPI/memoria de Open Notch, intercepta portapapeles o abre sockets propios saltándose el `Network Privacy Gate`. | **Crítico** | Media | Documentar y comunicar explícitamente que `AssemblyLoadContext` **NO** es un sandbox de seguridad; consentimiento informado por plugin; catálogo curado con código fuente abierto y verificación SHA-256; aislamiento out-of-process (IPC + proceso restringido) planificado para Fase 2 en plugins no confiables. |
| **T-06** | **Repudiation / Info Disclosure** | Funciones de red opcionales | Fuga silenciosa de IP, ubicación precisa (coordenadas GPS), historial de canciones (títulos privados/archivos locales) o huella de hardware a servicios externos (LRCLIB, Open-Meteo, GitHub). | **Alto** | Media | `Network Privacy Gate` con bloqueo total por defecto (*deny-by-default*); activación granular opt-in por módulo; redondeo de coordenadas climáticas (~2 decimales); no enviar rutas ni nombres de archivo locales a LRCLIB (solo artista/título limpios con confirmación/filtro); *Network Transparency Log* auditable en UI. |
| **T-07** | **Spoofing / Tampering** | Red y Actualizaciones | Ataque Man-in-the-Middle (MITM), secuestro DNS o binario manipulado al comprobar actualizaciones o consultar APIs externas. | **Alto** | Baja | Solo HTTPS con TLS 1.3 (mínimo TLS 1.2), validación estricta de certificados del almacén de Windows (prohibido ignorar errores TLS); no auto-ejecutar instaladores sin verificación criptográfica (checksum SHA-256 + firma Authenticode / SignPath). |
| **T-08** | **Spoofing / Tampering (AV/EDR)** | Teclado (Caps Lock / atajos) | Uso de `WH_KEYBOARD_LL` que pueda abusarse como keylogger si se compromete el proceso o dispare bloqueos/cuarentena heurística en Windows Defender / EDR corporativos. | **Medio-Alto** | Alta (si se usa hook global) | Usar exclusivamente `RegisterHotKey` (`WM_HOTKEY`) para atajos globales; evitar `WH_KEYBOARD_LL` para Caps Lock empleando consulta pasiva de estado (`GetKeyState`/`GetAsyncKeyState` solo sobre `VK_CAPITAL`/`VK_NUMLOCK`) cuando esté activado; prohibición de almacenar o registrar teclas; firma de código oficial. |
| **T-09** | **Elevation of Privilege** | Proceso / Instalador | Abuso de permisos elevados si Open Notch corriera como administrador (ej. *shatter attacks*, apertura de archivos arrastrados con privilegios de administrador, DLL hijacking). | **Crítico** | Baja (si se mitiga) | Ejecución estricta como usuario estándar (`asInvoker`, `Medium Integrity Level`); prohibido solicitar elevación UAC; carga explícita de DLLs nativas con `DefaultDllImportSearchPaths(DllImportSearchPath.System32)` para impedir *DLL search order hijacking*. |
| **T-10** | **Denial of Service (DoS)** | Portapapeles / File Shelf / Notificaciones / Red | Bloqueo del hilo UI o consumo descontrolado de RAM/disco por copia de imágenes gigantes en portapapeles, tormenta de notificaciones, cientos de archivos en Shelf o API externa colgada. | **Medio** | Media | Límites estrictos de tamaño por ítem en portapapeles (ej. truncar texto > 1 MB, redimensionar/limitar bitmaps > 10 MB), *rate-limiting* en escucha de notificaciones, *timeouts* HTTP cortos (5–10 s) con `CancellationToken` y cuota máxima de almacenamiento temporal en File Shelf. |
| **T-11** | **Tampering (Supply Chain)** | Paquetes NuGet / CI-CD | Compromiso de una dependencia transitiva NuGet (*typosquatting*, *dependency confusion*, toma de cuenta de mantenedor) que inyecte telemetría o código malicioso en releases. | **Crítico** | Baja-Media | Política de dependencias mínimas, `packages.lock.json` obligatorio con `--locked-mode`, `NuGetAuditMode=all`, SBOM CycloneDX en cada release, builds deterministas y firma de código en CI (SignPath). |
| **T-12** | **Tampering / Spoofing** | IA opcional (SSRF / Prompt Injection) | Endpoint de IA configurado erróneamente apuntando a servicios internos no deseados, o texto de notificación/portapapeles inyectando instrucciones si el usuario pide resumir contenido. | **Medio** | Baja-Media | La función de IA es 100 % opt-in y desactivada por defecto; nunca envía contenido del portapapeles o notificaciones automáticamente (solo texto seleccionado explícitamente por el usuario); validación estricta de esquema URL (`https://` para remotos, `http://127.0.0.1` o `http://localhost` permitido exclusivamente para inferencia local como Ollama). |

---

## 3. Arquitectura de Control de Conexiones Externas (`Network Privacy Gate`)

### 3.1 Diseño del Gate Centralizado (`Deny-by-Default`) `[PROPUESTA]`

Ningún módulo ni componente del núcleo de Open Notch podrá instanciar `HttpClient` ni abrir sockets directamente. Toda salida de red autorizada deberá atravesar un único servicio centralizado (`INetworkPolicyGateway`, implementando el patrón *Network Privacy Gate* mediante `GuardedHttpMessageHandler` en `OpenNotch.Infrastructure`):

```text
[Módulo opcional (ej. Letras / Clima)]
        │
        ▼  (declara FeatureId + Purpose + TargetHost)
┌──────────────────────────────────────────────────────────┐
│                  Network Privacy Gate                    │
│  1. ¿Modo Offline Estricto activo? ──► SÍ: BLOQUEAR      │
│  2. ¿FeatureId habilitado (opt-in)? ──► NO: BLOQUEAR     │
│  3. ¿Host en allowlist del módulo? ──► NO: BLOQUEAR      │
│  4. ¿TLS 1.3/1.2 válido (o localhost IA)? ──► NO: BLOQ.  │
│  5. Sanitizar cabeceras (User-Agent, sin cookies/IDs)    │
│  6. Registrar evento en Network Transparency Log local   │
└──────────────────────────────────────────────────────────┘
        │
        ▼ (Solo si pasa los 6 controles)
   [Salida HTTPS controlada con timeout estricto]
```

### 3.2 Permisos Granulares Opt-In por Función

Por defecto, en una instalación limpia, el interruptor maestro **Modo Offline Estricto** está **ACTIVADO** y todos los módulos de red están **DESACTIVADOS**:

| Función opcional | Estado inicial | Servicio / Destino permitido | Políticas reales de privacidad verificadas y mitigaciones `[HECHO]` / `[PROPUESTA]` |
| :--- | :---: | :--- | :--- |
| **Letras sincronizadas** | **OFF** | `lrclib.net` (o URL self-hosted del usuario) | `[HECHO]` LRCLIB es gratuito, open source y sin API key obligatoria; exige un `User-Agent` identificativo de la app (`Nombre/Versión (+URL)`); registra logs estándar de servidor temporalmente y analíticas de búsqueda anónimas (sin IP ni identidad de usuario) que pueden mostrar búsquedas populares públicamente (fuente: `lrclib.net`).<br>`[PROPUESTA]` Enviar únicamente artista/título/álbum/duración de pistas musicales confirmadas; **nunca** enviar títulos de archivos locales con rutas ni contenido no musical; caché local persistente en SQLite para no repetir peticiones; permitir configurar instancia propia de LRCLIB. |
| **Clima local** | **OFF** | `api.open-meteo.com` (y geocodificación manual) | `[HECHO]` Open-Meteo no requiere API key ni cuenta, declara cumplimiento GDPR y sin cookies de rastreo en su web; sus logs de servidor pueden conservar IP y coordenadas geográficas hasta un máximo de **90 días** sin compartirlos con terceros; el tier gratuito es no comercial bajo licencia **CC-BY 4.0** (fuente: `open-meteo.com`).<br>`[PROPUESTA]` **Sin geolocalización automática del SO** por defecto; el usuario elige ciudad manualmente; redondear latitud/longitud a **2 decimales** (~1,1 km de precisión) antes de enviar la petición; caché local mínima de 30 minutos; incluir atribución CC-BY 4.0 en el módulo. |
| **Conversor de divisas** | **OFF** | Banco Central Europeo / API pública sin registro (ej. Frankfurter) | `[PROPUESTA]` Descarga puntual de tipos de cambio diarios (sin parámetros personales) y caché local offline durante 24 h; entrada de tasa manual disponible en modo 100 % offline. |
| **Comprobación de actualizaciones** | **OFF** (o solo botón manual) | `api.github.com/repos/<owner>/OpenNotch/releases/latest` | `[PROPUESTA]` Desactivada en el primer arranque. Por defecto, solo se ejecuta cuando el usuario pulsa explícitamente *"Buscar actualizaciones"*. Opcionalmente opt-in a comprobación semanal. Nunca descarga ni ejecuta binarios en segundo plano sin confirmación explícita y verificación SHA-256. |
| **Calendario externo** | **OFF** | Archivo `.ics` local (offline) o CalDAV / OAuth explícito | `[PROPUESTA]` Priorizar suscripción/lectura de calendario local o Windows Calendar; si en el futuro se añade CalDAV/OAuth, exigir autorización explícita y almacenar tokens solo en DPAPI/Credential Manager. |
| **Asistente IA opcional** | **OFF** | `http://127.0.0.1:11434` (Ollama local) o endpoint/API key BYOK del usuario | `[PROPUESTA]` Priorizar inferencia 100 % local (Ollama / LM Studio en `localhost`). Si el usuario configura un proveedor remoto con su propia API key (BYOK), mostrar aviso claro de que el texto enviado saldrá al proveedor elegido; **cero** envío automático en segundo plano. |

### 3.3 Registro Local Transparente de Conexiones (*Network Transparency Log*) `[PROPUESTA]`

Open Notch incorporará una pestaña en **Configuración → Privacidad y Red → Registro de Conexiones** visible en todo momento para el usuario:
- **Campos registrados por cada petición (permitida o bloqueada):** `Timestamp (UTC y local)`, `Módulo (FeatureId)`, `Dominio y puerto`, `Método y ruta sanitizada (sin query params sensibles ni tokens)`, `Estado (Permitida / Bloqueada por Offline / Bloqueada por Allowlist)`, `Código HTTP`, `Bytes enviados`, `Bytes recibidos`, `Duración (ms)`.
- **Retención:** Búfer circular en memoria (últimos 500 eventos) o tabla SQLite local purgada automáticamente cada 7 días, con botón de **exportar JSON/CSV para auditoría** y botón de **vaciar ahora**.
- **Invariante:** Este registro **jamás** abandona el equipo del usuario.

### 3.4 Reglas Criptográficas de Transporte y Minimización de Metadatos `[PROPUESTA]`

- **Protocolo obligatorio:** TLS 1.3 preferente (`SslProtocols.Tls13 | SslProtocols.Tls12`), prohibidos SSLv3, TLS 1.0 y TLS 1.1. HTTP sin cifrar **prohibido globalmente**, con la única excepción explícita de direcciones loopback (`127.0.0.1`, `[::1]`, `localhost`) para servicios de IA locales como Ollama.
- **Validación de certificados:** Validación estricta mediante el almacén raíz de Windows + revocación CRL/OCSP (`CheckCertificateRevocationList = true`). Prohibido asignar `DangerousAcceptAnyServerCertificateValidator`.
- **Timeouts y redirecciones:** Timeout total por petición de 10 s (conexión 5 s), máximo 3 redirecciones y **bloqueo automático de redirecciones que salten fuera de la allowlist del módulo** o degraden de HTTPS a HTTP.
- **Minimización de cabeceras:** Deshabilitar cookies (`UseCookies = false`), no enviar `Referer`, no enviar idioma/región del sistema salvo que la función lo pida explícitamente (ej. clima localizado), y usar un `User-Agent` mínimo sin huella de SO/CPU/hardware (ej. `OpenNotch/1.0 (+https://github.com/<org>/OpenNotch)` únicamente donde el servicio lo requiera, como LRCLIB).

---

## 4. Protección de Datos Sensibles Locales

### 4.1 Estructura de Almacenamiento Local `[PROPUESTA]`

Todos los datos escritos por Open Notch residirán exclusivamente bajo `%LocalAppData%\OpenNotch\` (perfil del usuario actual, protegido por ACL NTFS estándar del usuario de Windows):

```text
%LocalAppData%\OpenNotch\
├── settings.json           # Configuración legible y exportable (NUNCA contiene secretos)
├── data.db                 # SQLite local (notas, caché de clima/letras, historial opt-in)
├── secrets.dpapi           # Blob cifrado con Windows DPAPI (solo si existen secretos BYOK/OAuth)
├── TempShelf\              # Solo si el usuario activa modo copia temporal en File Shelf
├── Plugins\                # Plugins instalados manualmente por el usuario + manifiestos
└── Logs\                   # Logs locales sanitizados con rotación (máx. 5 MB x 3 archivos)
```

- **Transparencia:** `settings.json` y `data.db` permanecen en formato abierto, legible y exportable/borrable por el usuario (sin ofuscación propietaria oculta).
- **Portabilidad y borrado total:** Un botón *"Borrar todos mis datos locales"* en Configuración elimina `data.db`, `secrets.dpapi`, `TempShelf\` y `Logs\` de forma inmediata.

### 4.2 Almacenamiento de Secretos (Windows DPAPI y Credential Manager)

- `[HECHO]` Según Microsoft Learn, `System.Security.Cryptography.ProtectedData` expone la **Data Protection API (DPAPI)** de Windows. Con `DataProtectionScope.CurrentUser`, los bytes cifrados solo pueden descifrarse bajo el contexto de la cuenta de usuario de Windows que los cifró, sin que la aplicación deba gestionar claves maestras propias; el parámetro `optionalEntropy` añade una capa adicional vinculada a la aplicación. Como alternativa nativa para pares recurso/usuario/contraseña visibles para el usuario, Windows ofrece el **Credential Manager** (`CredWrite`/`CredRead` o `Windows.Security.Credentials.PasswordVault`).
- `[HECHO]` Limitación real del modelo de amenazas: en aplicaciones de escritorio clásicas ejecutándose bajo la sesión del usuario, **ni DPAPI ni `PasswordVault` protegen frente a malware que ya se ejecuta con los mismos privilegios del usuario actual** (un *infostealer* en la sesión activa puede invocar `CryptUnprotectData`). Sí protegen eficazmente contra exposición en backups, copias accidentales de `settings.json`, lectura por otros usuarios locales del equipo y análisis estático de discos sin las credenciales del usuario.
- `[PROPUESTA]`
  - Secretos estructurados de cuenta (si se añade CalDAV/OAuth): **Windows Credential Manager** (permite al usuario auditarlos o revocarlos desde el Panel de Control de Windows).
  - Secretos arbitrarios (API keys BYOK de IA, tokens JSON): **DPAPI** (`ProtectedData.Protect` con `DataProtectionScope.CurrentUser` + entropía dedicada) guardados en `secrets.dpapi`.
  - **Regla dura:** `settings.json` jamás almacenará claves, contraseñas ni tokens en texto plano; el serializer incluirá una prueba unitaria de regresión que verifique la ausencia de campos secretos.

### 4.3 Privacidad del Portapapeles

- `[HECHO]` Windows Vista y versiones posteriores proporcionan **`AddClipboardFormatListener`** (`WM_CLIPBOARDUPDATE`), mecanismo gestionado por el SO que reemplaza a la antigua y frágil cadena `SetClipboardViewer`.
- `[HECHO]` Según Microsoft Learn (*Cloud Clipboard and Clipboard History Formats*) y la implementación estándar de gestores de contraseñas como **Bitwarden, KeePass/KeePassXC, 1Password y Windows Password Manager**, las aplicaciones marcan el contenido sensible del portapapeles mediante formatos registrados específicos:
  - `ExcludeClipboardContentFromMonitorProcessing` (cualquier presencia del formato exige ignorar por completo el elemento).
  - `CanIncludeInClipboardHistory` (valor `DWORD` igual a `0` prohíbe registrar el elemento en el historial).
  - `CanUploadToCloudClipboard` (valor `DWORD` igual a `0` indica restricción de sincronización).
  - `Clipboard Viewer Ignore` (formato heredado ampliamente utilizado por KeePass y herramientas clásicas).
- `[PROPUESTA]` Reglas obligatorias del monitor de portapapeles de Open Notch:
  1. **RAM volátil por defecto (persistencia en disco opt-in):** El historial de portapapeles se mantiene **exclusivamente en memoria volátil (RAM) por defecto** (se borra automáticamente al cerrar Open Notch, con interruptor para desactivarlo completamente), siendo la persistencia en SQLite un opt-in explícito con auto-expiración configurable (ej. 15 min, 1 h, 24 h).
  2. **Respeto estricto de formatos de exclusión:** Al recibir `WM_CLIPBOARDUPDATE`, **antes de leer el contenido de texto/imagen**, Open Notch consultará los formatos presentes (`EnumClipboardFormats` / `IsClipboardFormatAvailable`). Si detecta `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`, o `CanIncludeInClipboardHistory == 0`, **abortará inmediatamente sin leer ni cachear el payload**.
  3. **Lista negra de procesos origen:** Consultar `GetClipboardOwner()` → `GetWindowThreadProcessId()` (y ventana activa como respaldo) para ignorar por defecto ejecutables de gestores de contraseñas conocidos (`KeePass.exe`, `KeePassXC.exe`, `Bitwarden.exe`, `1Password.exe`, `Enpass.exe`, `ProtonPass.exe`) y ofrecer lista personalizable al usuario.
  4. **Pausa rápida ("Modo Incógnito del Portapapeles"):** Atajo/botón de un clic en el notch para pausar la captura temporalmente (ej. 5 min, 15 min o hasta reactivación) + botón de borrado instantáneo de todo el historial.

### 4.4 Privacidad y Seguridad del File Shelf

- `[PROPUESTA]` **Referencia por ruta vs. copia temporal:**
  - **Modo por defecto (`ReferenceOnly`):** El File Shelf almacena únicamente la ruta canónica y metadatos ligeros (nombre, tamaño, icono de tipo). No duplica archivos confidenciales en `%LocalAppData%`, evitando dejar copias huérfanas en disco.
  - **Modo copia temporal (`TempCopy`, opt-in o solo para recortes/streams sin archivo en disco):** Almacena copias exclusivamente dentro de `%LocalAppData%\OpenNotch\TempShelf\` con TTL configurable (por defecto: eliminar al retirar del Shelf o al cerrar Open Notch).
- `[HECHO]` **Honestidad sobre "borrado seguro":** En unidades SSD modernas con *wear-leveling*, sobreaprovisionamiento y TRIM, sobrescribir un archivo en espacio de usuario **no garantiza** la destrucción física de los bloques flash previos.
- `[PROPUESTA]` Open Notch ofrecerá limpieza automática y eliminación inmediata de temporales sin prometer "borrado criptográfico de grado militar" en SSD; en la documentación de usuario recomendará habilitar **BitLocker / Cifrado de dispositivo de Windows** para protección física en reposo.
- `[PROPUESTA]` **Defensa contra Path Traversal, Symlinks y fugas NTLM:**
  - Normalizar toda ruta con `Path.GetFullPath()` y comprobar que las operaciones de copia/limpieza permanezcan estrictamente dentro de `%LocalAppData%\OpenNotch\TempShelf\`.
  - Comprobar `FileAttributes.ReparsePoint` en archivo y directorios padre antes de copiar o eliminar para evitar ataques de redirección por enlaces simbólicos o *NTFS junctions*.
  - Detectar rutas UNC (`\\servidor\recurso`) y no generar miniaturas ni leer metadatos automáticamente sobre ellas para impedir filtraciones silenciosas de hashes Net-NTLMv2 hacia servidores externos.

### 4.5 Privacidad de Notificaciones y Pantalla Compartida

- `[HECHO]` Según Microsoft Learn, la API Win32 **`SetWindowDisplayAffinity(hWnd, WDA_EXCLUDEFROMCAPTURE)`** (disponible desde Windows 10 v2004 y en Windows 11, aplicable a ventanas *top-level* propiedad del propio proceso) hace que el **Desktop Window Manager (DWM)** omita por completo la ventana del búfer de captura en capturas de pantalla y compartición de pantalla (Teams, Zoom, Discord, OBS, Windows Graphics Capture), dejando visible lo que hay detrás, mientras el usuario local sigue viéndola normalmente.
- `[HECHO]` Microsoft advierte explícitamente que `WDA_EXCLUDEFROMCAPTURE` **no es un mecanismo DRM infalible**: no protege frente a cámaras externas ni controladores de captura a nivel de kernel que eludan DWM.
- `[PROPUESTA]`
  - **Interruptor "Ocultar en pantalla compartida" (`WDA_EXCLUDEFROMCAPTURE`):** Disponible con un clic desde el notch y configurable para permanecer siempre activo.
  - **Modo Privacidad de Notificaciones:** Opción de ocultar el cuerpo del mensaje mostrando únicamente icono + nombre de app (ej. *"WhatsApp — 1 mensaje nuevo"*), filtro local opcional que censura posibles códigos OTP/2FA (patrones de 4 a 8 dígitos cerca de palabras como código/OTP/verificación) y silencio automático cuando Windows activa **No molestar / Focus Assist** o una app está en pantalla completa (presentaciones/juegos).

---

## 5. Principio de Mínimo Privilegio y Seguridad del Sistema

### 5.1 Ejecución Sin Elevación (`asInvoker`) `[PROPUESTA]`

- El manifiesto Win32 de Open Notch declarará estrictamente:
  ```xml
  <requestedExecutionLevel level="asInvoker" uiAccess="false" />
  ```
- **Prohibido** exigir elevación UAC (`requireAdministrator` o `highestAvailable`) para instalar, ejecutar o actualizar Open Notch (instalación por usuario en `%LocalAppData%` o paquete MSIX por usuario).
- **Respeto a UIPI (*User Interface Privilege Isolation*):** Open Notch corre en `Medium Integrity Level`. Si el usuario interactúa con una ventana elevada (`High IL`), Open Notch **no intentará** eludir UIPI ni inyectar código en procesos ajenos.
- **Protección contra DLL Hijacking:** Toda declaración P/Invoke nativa deberá anotarse con `[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` (o `SafeDirectories` cuando proceda).

### 5.2 Estrategia Segura para Teclado (Atajos Globales y Caps Lock)

- `[HECHO]` El uso de hooks globales de bajo nivel (`SetWindowsHookEx` con **`WH_KEYBOARD_LL`**) intercepta todas las pulsaciones del sistema operativo y es una de las señales heurísticas más frecuentes que disparan **falsos positivos de *keylogger* en soluciones AV y EDR** (Windows Defender, CrowdStrike, SentinelOne), además de ampliar innecesariamente la superficie de ataque.
- `[HECHO]` Windows proporciona **`RegisterHotKey` / `UnregisterHotKey`** (mensajes `WM_HOTKEY`), gestionado por el sistema operativo sin interceptar el flujo global de teclas, y **`GetKeyState` / `GetAsyncKeyState`** (o `Keyboard.IsKeyToggled(Key.CapsLock)` en WPF) para consultar exclusivamente el bit de estado de teclas de bloqueo (`VK_CAPITAL`, `VK_NUMLOCK`, `VK_SCROLL`).
- `[PROPUESTA]`
  1. **Atajos globales:** Implementación **exclusiva** mediante `RegisterHotKey` (`WM_HOTKEY`). Prohibido `WH_KEYBOARD_LL` para atajos.
  2. **Indicador de Caps Lock / Num Lock:** Utilizar consulta pasiva de estado (`GetKeyState` / `GetAsyncKeyState` únicamente sobre `VK_CAPITAL` y `VK_NUMLOCK`, nunca sobre teclas alfanuméricas) con intervalo ligero (ej. 150–250 ms, pausado en reposo/pantalla bloqueada) solo si el usuario habilita el indicador.
  3. `[HIPÓTESIS]` El sondeo ligero cada ~150–200 ms sobre `VK_CAPITAL`/`VK_NUMLOCK` tendrá un coste de CPU prácticamente indetectable (< 0,05 %) y latencia visual imperceptible, evitando por completo la necesidad de `WH_KEYBOARD_LL`. Esta hipótesis deberá medirse en el prototipo del Hito 1; incluso si se evaluara una opción dirigida por eventos en el futuro, jamás podrá activarse por defecto ni retener ningún código de tecla distinto de `VK_CAPITAL`/`VK_NUMLOCK`.

### 5.3 Minimización de Capacidades en MSIX / Sparse Package

- `[HECHO]` Según Microsoft Learn, APIs WinRT como `UserNotificationListener` requieren **Package Identity** en Windows 11, lo cual puede proporcionarse mediante un **MSIX** completo o un **Sparse Package** (*Package with External Location*, con `uap10:AllowExternalContent="true"`). Un proceso Win32 con identidad de paquete utiliza `TrustLevel="mediumIL"` y `RuntimeBehavior="win32App"`, requiriendo la capacidad restringida `rescap:runFullTrust`. Además, leer notificaciones del sistema requiere declarar `uap3:userNotificationListener` **y** solicitar consentimiento explícito al usuario en tiempo de ejecución mediante `UserNotificationListener.Current.RequestAccessAsync()`.
- `[PROPUESTA]` Si se utiliza MSIX o Sparse Package:
  - Declarar **únicamente** `rescap:runFullTrust` y, si se integra el listener de notificaciones, `uap3:userNotificationListener`.
  - **No declarar** capacidades innecesarias (`broadFileSystemAccess`, `location`, `microphone`, `contacts`, `appointments`, `documentsLibrary`). El acceso a cámara (para el módulo opcional de espejo rápido) solo se abrirá bajo demanda explícita al pulsar el botón del espejo y se cerrará inmediatamente al colapsar el notch (garantizando que el LED físico de cámara se apague al instante).

---

## 6. Modelo de Seguridad para el Sistema de Plugins

### 6.1 Honestidad Técnica sobre la Frontera de Confianza en .NET

- `[HECHO]` Según la documentación oficial de Microsoft Learn, **`AssemblyLoadContext` en .NET moderno (.NET Core / .NET 5–9+) NO proporciona ningún límite de seguridad ni sandbox**. Code Access Security (CAS) fue eliminado de .NET moderno. Todo código cargado en un `AssemblyLoadContext` personalizado se ejecuta con **los mismos permisos completos del proceso huésped**, comparte el espacio de memoria del proceso y puede invocar reflexión, P/Invoke, abrir sockets directos o acceder a DPAPI bajo la cuenta del usuario actual. Su propósito real es exclusivamente el **aislamiento de versiones de dependencias** y la **descarga de ensamblados** (`isCollectible: true`).

### 6.2 Estrategia de Seguridad por Fases `[PROPUESTA]`

Para no crear una "falsa sensación de seguridad" (*security theater*), Open Notch aplicará un modelo honesto en dos fases:

1. **Fase 1 (Plugins in-process opcionales — v1.x):**
   - **Frontera de confianza transparente:** La UI mostrará una advertencia clara y obligatoria antes de habilitar cualquier plugin de terceros: *"Los plugins nativos se ejecutan dentro de Open Notch con los permisos de tu cuenta de Windows. Instala únicamente plugins de código abierto en los que confíes."*
   - **Manifiesto declarativo obligatorio (`plugin.json`, esquema canónico alineado con [ARCHITECTURE_PROPOSAL.md](ARCHITECTURE_PROPOSAL.md) §4.1):** Cada plugin debe declarar `schemaVersion`, `id`, `name`, `version`, `author`, `sourceUrl`, `license`, `sdkVersion`, `entryAssembly`, `entryType`, `uiMode` (`"declarative"`) y lista de capacidades solicitadas (`permissions`: `ui.widget`, `media.read`, `network.hosts:<dominio>`, `storage.pluginLocal`). La integridad criptográfica **`sha256`** se verifica **externamente** contra el índice curado o archivo `.sha256` fuera del paquete (nunca auto-declarada dentro del propio `plugin.json`). Aunque el manifiesto no puede detener a un binario nativo malicioso in-process, sirve como **contrato auditable** para revisión comunitaria, escaneo estático previo a la carga (detección de uso no declarado de `System.Net`, `DllImport`, `Process.Start`, `ProtectedData`) y control de los servicios inyectados por el SDK (`IOpenNotchPluginContext`).
   - **Principio de inyección mínima:** El host **nunca** expone al SDK referencias al `ISecretStore`, al historial de portapapeles completo ni a tokens del núcleo. Si un plugin solicita acceso de red a través del SDK, las peticiones pasan por el `Network Privacy Gate` y aparecen etiquetadas con el ID del plugin en el *Network Transparency Log*.

2. **Fase 2 (Aislamiento real out-of-process — v2.x):**
   - `[HECHO]` Microsoft recomienda utilizar **procesos separados** comunicados por IPC para aislar código no confiable en .NET.
   - `[PROPUESTA]` Introducir un *host* de plugins en proceso separado (`OpenNotch.PluginHost.exe`) comunicado mediante **Named Pipes / JSON-RPC**, ejecutado con **Windows Job Objects** (límites de CPU/RAM/procesos hijos) y perfil de integridad reducido (**Low Integrity Level** o **AppContainer** cuando no requiera acceso a disco), ofreciendo un sandbox real del sistema operativo para widgets de terceros.

### 6.3 Política de Distribución de Plugins `[PROPUESTA]`

- **Sin ejecución remota silenciosa:** Open Notch **nunca** descargará ni ejecutará código de plugins automáticamente en segundo plano.
- **Instalación manual o catálogo curado:**
  - Instalación local desde carpeta/`.onplugin` verificando integridad `SHA-256`.
  - Si se habilita (opt-in) un índice comunitario en GitHub, cada entrada del índice exigirá: repositorio público bajo licencia OSI compatible, compilación reproducible desde fuente, metadatos de permisos y **checksum SHA-256 fijado por versión**.

---

## 7. Auditoría de Dependencias y Cadena de Suministro (*Supply Chain*)

### 7.1 Gobernanza de Dependencias NuGet `[PROPUESTA]`

- **Política de dependencias mínimas:** Preferir APIs estándar de .NET y Win32/WinRT nativas frente a librerías de terceros para utilidades simples.
- **Checklist obligatoria por cada nuevo paquete NuGet en PR:**
  1. Licencia aprobada y compatible con la licencia de Open Notch (ver `OPEN_SOURCE_LICENSE.md`).
  2. Verificación manual del código fuente confirmando **cero telemetría** y **cero conexiones de red ocultas**.
  3. Grafo transitivo reducido, repositorio activo y paquete firmado en NuGet.org.

### 7.2 Controles Automatizados en Build y CI/CD `[HECHO]` / `[PROPUESTA]`

| Control | Mecanismo técnico en .NET | Propósito |
| :--- | :--- | :--- |
| **Bloqueo criptográfico de dependencias** | `<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>` + `packages.lock.json` en Git + `dotnet restore --locked-mode` en CI `[HECHO]` | Impide derivas silenciosas de dependencias transitivas y valida hashes de contenido de cada paquete NuGet. |
| **Detección continua de CVEs** | `<NuGetAuditMode>all</NuGetAuditMode>`, `<NuGetAuditLevel>moderate</NuGetAuditLevel>` + `dotnet list package --vulnerable --include-transitive` `[HECHO]` | Falla el pipeline de CI si existe cualquier vulnerabilidad conocida (directa o transitiva) de severidad moderada o superior. |
| **SBOM por release** | Generación automática en formato **CycloneDX** (`CycloneDX` / `dotnet-cyclonedx`) o **SPDX** `[HECHO]` | Publica un inventario auditable de todos los componentes, versiones y hashes incluidos en cada binario distribuido. |
| **Builds reproducibles** | `<ContinuousIntegrationBuild>true</ContinuousIntegrationBuild>` y `<Deterministic>true</Deterministic>` `[HECHO]` | Elimina rutas locales y marcas temporales no deterministas para permitir verificar que el binario coincide con el código fuente público. |
| **Verificación de integridad** | Publicación de `SHA256SUMS.txt` (y atestación de procedencia SLSA / GitHub Artifact Attestations) en cada release `[PROPUESTA]` | Permite a cualquier usuario o gestor de paquetes (WinGet) verificar que el instalador no ha sido manipulado. |

### 7.3 Plan de Firma de Código Open Source y SmartScreen `[HECHO]` / `[PROPUESTA]`

- `[HECHO]` Microsoft modificó el comportamiento de **Windows SmartScreen**: hoy en día, ningún certificado estándar ni servicio cloud garantiza por sí solo reputación limpia instantánea en la primera descarga; la reputación se construye progresivamente mediante descargas de binarios firmados de forma consistente con la misma identidad criptográfica.
- `[HECHO]` **SignPath Foundation** ofrece firma de código **100 % gratuita** para proyectos open source (licencia OSI, repositorio público, distribución gratuita y sin malware/telemetría abusiva), manteniendo las claves en HSM y ofreciendo integración nativa con GitHub Actions.
- `[HECHO]` **Azure Trusted Signing** (rebrandizado como *Azure Artifact Signing*) ofrece certificados cloud gestionados desde **$9.99/mes** (nivel Basic, hasta 5.000 firmas/mes), con restricción geográfica para desarrolladores individuales (principalmente EE. UU. y Canadá; otras regiones suelen requerir entidad jurídica).
- `[PROPUESTA]` **Plan escalonado de firma para Open Notch:**
  1. **Etapa temprana (alpha/beta):** Publicación de `SHA256SUMS.txt`, builds reproducibles y transparencia total en GitHub Releases (advirtiendo honestamente sobre el aviso inicial de SmartScreen en binarios sin firmar).
  2. **Etapa v1.0 (objetivo prioritario, coste $0):** Solicitar admisión en **SignPath Foundation** cumpliendo sus políticas de revisión y pipelines protegidos en GitHub Actions para firmar instaladores y ejecutables automáticamente.
  3. **Alternativa de respaldo:** Evaluar Azure Artifact Signing (si existe patrocinio/entidad elegible) o distribución complementaria vía **WinGet** (manifiestos validados por SHA-256) y/o **Microsoft Store** (donde el empaquetado MSIX cuenta con la cadena de firma de la tienda).

---

## 8. Verificación de Privacidad (Criterios Auditables)

Cualquier usuario o auditor independiente **DEBE** poder reproducir las siguientes pruebas antes de cada release mayor y obtener **100 % de conformidad**:

| # | Prueba auditable | Herramientas sugeridas | Criterio de aceptación objetivo (PASS) |
| :-: | :--- | :--- | :--- |
| **V-01** | **Cero tráfico en instalación limpia y reposo** | Wireshark, Sysinternals TCPView, Firewall de Windows (perfil estricto) | Instalar/ejecutar Open Notch en un entorno limpio durante 15 minutos usando música local, notas, temporizador, File Shelf y portapapeles. Resultado exigido: **`0` paquetes TCP/UDP salientes y `0` consultas DNS** originadas por `OpenNotch.exe`. |
| **V-02** | **Contención estricta en sistema de archivos** | Sysinternals Process Monitor (ProcMon) filtrado por `Process Name is OpenNotch.exe` | Resultado exigido: **`0` operaciones `WriteFile`/`CreateFile` con escritura** fuera de `%LocalAppData%\OpenNotch\`. Cero lecturas sobre perfiles de navegadores (`Chrome`, `Edge`, `Firefox`) o almacenes de contraseñas. |
| **V-03** | **Respeto a exclusión de contraseñas en portapapeles** | KeePassXC / Bitwarden / script PowerShell con `ExcludeClipboardContentFromMonitorProcessing` y `CanIncludeInClipboardHistory = 0` | Copiar 5 secretos de prueba. Resultado exigido: **0 apariciones** en la UI del historial, **0 registros** en `data.db` y **0 coincidencias** en volcado de cadenas de logs. |
| **V-04** | **Ausencia de secretos en texto plano** | Búsqueda con `Select-String` / `strings` sobre `%LocalAppData%\OpenNotch\` tras configurar una API key BYOK de prueba | Resultado exigido: **0 apariciones** del secreto en `settings.json`, `data.db` y `Logs\`; presencia únicamente como blob cifrado DPAPI o en Credential Manager. |
| **V-05** | **Mínimo privilegio y ausencia de hook keylogger** | Sysinternals Process Explorer, API Monitor / revisión estática del código | Verificar `Integrity: Medium`, `Elevated: False`, manifiesto `asInvoker`. Verificar mediante análisis estático que no existen llamadas activas a `SetWindowsHookEx(..., WH_KEYBOARD_LL, ...)` en el núcleo por defecto. |
| **V-06** | **Exclusión en pantalla compartida** | OBS Studio (Captura de pantalla) y Herramienta Recortes de Windows | Activar *"Ocultar en pantalla compartida"*. Resultado exigido: el notch es visible en el monitor físico pero **completamente invisible** en la grabación/captura DWM (`WDA_EXCLUDEFROMCAPTURE`). |
| **V-07** | **Fidelidad del Network Transparency Log** | Fiddler / Wireshark + UI de Open Notch | Activar manualmente un módulo opt-in (ej. Clima). Comprobar que **el 100 % de las conexiones observadas en Wireshark** aparecen reflejadas con exactitud (dominio, hora, bytes) en el *Network Transparency Log* interno y que el cuerpo/URL no contiene rutas locales, UUID ni coordenadas con > 2 decimales. |
| **V-08** | **Defensa File Shelf (Symlink + UNC)** | `mklink` (symlink apuntando a archivo externo) y ruta UNC simulada | Verificar que Open Notch rechaza copiar/borrar a través del symlink y no dispara tráfico SMB/TCP 445 hacia una ruta UNC. |

---

## 9. Fuentes Consultadas

1. **Microsoft Learn — Cloud Clipboard and Clipboard History Formats:** Documentación oficial de `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory` y `CanUploadToCloudClipboard`. (`https://learn.microsoft.com/`)
2. **Microsoft Learn — `AddClipboardFormatListener` / `WM_CLIPBOARDUPDATE`:** Documentación oficial Win32 sobre monitorización moderna del portapapeles. (`https://learn.microsoft.com/`)
3. **KeePass Documentation — Clipboard Security:** Uso del formato `Clipboard Viewer Ignore` y cooperación con gestores de portapapeles. (`https://keepass.info/`)
4. **Bitwarden / Gestores de contraseñas modernos:** Implementación de `ExcludeClipboardContentFromMonitorProcessing` en Windows. (`https://bitwarden.com/`)
5. **Microsoft Learn — `System.Security.Cryptography.ProtectedData` (DPAPI) y `DataProtectionScope.CurrentUser`:** Protección de secretos vinculados al perfil de usuario en Windows. (`https://learn.microsoft.com/`)
6. **Microsoft Learn — `Windows.Security.Credentials.PasswordVault` vs DPAPI:** Alcance de almacenamiento en Windows Credential Manager y consideraciones en aplicaciones desktop clásicas. (`https://learn.microsoft.com/`, `https://www.meziantou.net/`)
7. **Microsoft Learn — `SetWindowDisplayAffinity` (`WDA_EXCLUDEFROMCAPTURE`):** Exclusión de ventanas top-level en capturas DWM desde Windows 10 v2004 / Windows 11 y sus límites no-DRM. (`https://learn.microsoft.com/`)
8. **Microsoft Learn — `AssemblyLoadContext` & .NET Security Boundaries:** Confirmación explícita de que `AssemblyLoadContext` no es un límite de seguridad ni sandbox y recomendación de aislamiento por procesos. (`https://learn.microsoft.com/`)
9. **Microsoft Learn — MSIX Sparse Packages (`AllowExternalContent`), `rescap:runFullTrust` y `uap3:userNotificationListener`:** Capacidades de manifiesto e identidad de paquete para Win32 en Windows 11. (`https://learn.microsoft.com/`)
10. **Microsoft Learn — .NET SDK / CLI Telemetry (`DOTNET_CLI_TELEMETRY_OPTOUT`):** Alcance de la telemetría de herramientas CLI frente a aplicaciones compiladas. (`https://learn.microsoft.com/`)
11. **Microsoft Learn — `RegisterHotKey` y `GetKeyState` / `GetAsyncKeyState`:** Alternativas nativas seguras frente a `SetWindowsHookEx(WH_KEYBOARD_LL)` para evitar falsos positivos AV/EDR. (`https://learn.microsoft.com/`)
12. **Microsoft Learn / NuGet — `packages.lock.json`, `RestorePackagesWithLockFile`, `NuGetAudit` y `dotnet list package --vulnerable`:** Controles de cadena de suministro en .NET y CycloneDX SBOM. (`https://learn.microsoft.com/`, `https://cyclonedx.org/`)
13. **SignPath Foundation & Azure Trusted Signing (Artifact Signing):** Programas de firma de código para proyectos open source, costes, elegibilidad y evolución de reputación en Windows SmartScreen. (`https://signpath.org/`, `https://learn.microsoft.com/`)
14. **LRCLIB — API Guidelines & Privacy Policy:** Requisitos de `User-Agent`, logs de servidor, analítica anónima de búsquedas y opción de self-hosting. (`https://lrclib.net/`)
15. **Open-Meteo — Terms of Use & Privacy Policy:** Tier gratuito sin API key (CC-BY 4.0 no comercial), cumplimiento GDPR y retención de logs de IP/coordenadas hasta 90 días. (`https://open-meteo.com/`)
