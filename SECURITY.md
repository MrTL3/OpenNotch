# Política de Seguridad — Open Notch

La seguridad y la privacidad de los usuarios de Windows 11 son requisitos arquitectónicos bloqueantes en **Open Notch**. Este documento detalla las versiones con soporte, el proceso de divulgación responsable de vulnerabilidades y los controles de seguridad implementados.

---

## 1. Versiones con Soporte de Seguridad

| Versión | Estado de Soporte |
| :--- | :---: |
| `1.0.x` | Soportada activamente |
| `< 1.0.0` (pre-releases internos) | Sin soporte |

---

## 2. Cómo Reportar una Vulnerabilidad de Forma Responsable

**Por favor, NO reportes vulnerabilidades de seguridad en Issues públicos ni discusiones abiertas.**

1. Utiliza **GitHub Private Vulnerability Reporting** en la pestaña *Security → Advisories → Report a vulnerability* del repositorio de Open Notch.
2. Incluye, en la medida de lo posible:
   - Versión exacta de Open Notch y compilación de Windows 11.
   - Descripción clara del impacto (por ejemplo: fuga de secretos, evasión del `NetworkPolicyGateway`, *path traversal* en File Shelf, exposición del portapapeles o escalada de privilegios).
   - Pasos mínimos reproducibles o prueba de concepto (PoC).
3. **Compromiso de respuesta:**
   - Acuse de recibo inicial en un plazo objetivo de **72 horas**.
   - Evaluación de severidad y plan de remediación en **7 días**.
   - Publicación coordinada del parche y aviso de seguridad (advisory) otorgando crédito al investigador si así lo desea.

---

## 3. Controles de Seguridad Implementados en Open Notch 1.0

### 3.1 Principio de Mínimo Privilegio (`asInvoker`)
- El manifiesto de aplicación (`src/OpenNotch.App/app.manifest`) declara `<requestedExecutionLevel level="asInvoker" uiAccess="false" />`.
- Open Notch **nunca** solicita elevación UAC, corre estrictamente en `Medium Integrity Level` y respeta el aislamiento UIPI de Windows.
- Los sensores de hardware que requieren drivers de kernel elevados (como controladores `WinRing0` para temperaturas de CPU) están **deliberadamente excluidos** del núcleo.

### 3.2 Cero Hooks Globales de Teclado (`WH_KEYBOARD_LL`)
- Los atajos globales se registran exclusivamente mediante `RegisterHotKey` (`WM_HOTKEY`).
- La detección de Caps Lock e idioma de teclado utiliza consultas pasivas de estado (`GetKeyState` sobre `VK_CAPITAL` y `GetForegroundWindow`/`GetKeyboardLayout`), eliminando el riesgo de exposición de pulsaciones y reduciendo falsos positivos heurísticos en AV/EDR.

### 3.3 `NetworkPolicyGateway` (`Deny-by-Default`)
- Ningún módulo del núcleo instancia `HttpClient` directamente; todas las peticiones opt-in atraviesan `OpenNotch.Infrastructure.NetworkPolicyGateway`.
- **Bloqueo total por defecto:** `StrictOfflineMode = true` impide abrir sockets en una instalación limpia.
- **Transporte endurecido:** TLS 1.3 preferente (`SslProtocols.Tls13 | SslProtocols.Tls12`), validación estricta de certificados y revocación (`CheckCertificateRevocationList = true`), `UseCookies = false`, *User-Agent* mínimo no identificativo (`OpenNotch/1.0 (+https://github.com/OpenNotch/OpenNotch)`), timeout de `10 s`, máximo `3` redirecciones manuales con **bloqueo de degradación HTTPS→HTTP** y **bloqueo de saltos fuera de la allowlist del módulo**.
- Única excepción HTTP permitida: direcciones loopback (`127.0.0.1`, `localhost`, `::1`) exclusivamente para inferencia de IA local (p. ej. Ollama) cuando el usuario la habilita manualmente.

### 3.4 Protección de Secretos, Portapapeles, File Shelf e IPC
- **Secretos (`ISecretStore`):** API keys BYOK y secretos se cifran mediante **Windows DPAPI** (`ProtectedData.Protect` con `DataProtectionScope.CurrentUser` y entropía dedicada) en `%LocalAppData%\OpenNotch\secrets.dpapi`. Nunca se escriben secretos en claro en `settings.json`, `data.db` ni logs.
  - *Límite técnico honesto:* En aplicaciones de escritorio estándar, DPAPI protege frente a fugas en backups, acceso de otros usuarios locales o lectura accidental de configuraciones, pero no puede detener malware que ya se ejecute con los mismos privilegios dentro de tu sesión activa de Windows.
- **Portapapeles:** Historial volátil en RAM por defecto; inspección previa de `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory = 0`, `CanUploadToCloudClipboard = 0` y `Clipboard Viewer Ignore`, más lista negra de gestores de contraseñas conocidos.
- **File Shelf:** Modo referencia por ruta por defecto; normalización con `Path.GetFullPath` acotada a `TempShelf\`; rechazo de `FileAttributes.ReparsePoint` (symlinks y junctions) en copias/borrados; bloqueo de lectura automática de miniaturas/metadatos sobre rutas UNC (`\\...`) para evitar fugas de hashes Net-NTLMv2.
- **IPC local (`NamedPipeIpcServer`):** Desactivado por defecto (`EnableLocalIpcOptIn = false`); cuando se habilita, crea el canal `OpenNotch.IPC.<UserName>` restringido estrictamente con `PipeOptions.CurrentUserOnly`.

### 3.5 Honestidad sobre el Modelo de Confianza de Plugins
- En .NET moderno, **`AssemblyLoadContext` NO es un sandbox de seguridad** (CAS fue eliminado). Los plugins in-process (Fase 1) se ejecutan con los permisos completos de tu cuenta de Windows.
- Open Notch mitiga este riesgo exigiendo: (a) desactivación por defecto y aprobación explícita del usuario por plugin con advertencia clara; (b) manifiesto `plugin.json` declarativo y escaneo estático previo (`PluginStaticScanner`) de llamadas sensibles; (c) inyección mínima del SDK (`OpenNotch.PluginSdk`) sin acceso al `ISecretStore` ni al portapapeles completo; y (d) protocolo IPC preparado para aislamiento en proceso separado (`--plugin-host`, Fase 2).

---

## 4. Seguridad de Cadena de Suministro y Estado de Firma Digital

- **Bloqueo criptográfico de dependencias:** `RestorePackagesWithLockFile=true` + `dotnet restore --locked-mode`.
- **Auditoría continua de vulnerabilidades:** `NuGetAuditMode=all`, `NuGetAuditLevel=moderate` (`0` CVEs verificados en `OpenNotch.sln`).
- **Compilación determinista:** `Deterministic=true` en `Directory.Build.props`.
- **Estado actual de firma digital (Honestidad estricta):**
  - Los builds compilados localmente en `artifacts\` son **binarios SIN FIRMAR (*unsigned*)**.
  - La integridad se verifica mediante `artifacts\SHA256SUMS.txt` con `Get-FileHash`.
  - Para releases públicos oficiales, Open Notch planea utilizar firma de código gratuita con claves protegidas en HSM mediante **[SignPath Foundation](https://signpath.org/)**.
