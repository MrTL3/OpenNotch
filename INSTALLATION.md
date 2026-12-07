# Guía de Instalación — Open Notch 1.0

## 1. Requisitos del Sistema

| Componente | Requisito Mínimo | Notas |
| :--- | :--- | :--- |
| **Sistema Operativo** | **Windows 11** (22H2 / Build `22621` o superior, 64 bits `x64`) | Diseñado exclusivamente para APIs modernas de Windows 11 |
| **Runtime** | **.NET 10.0 Desktop Runtime (`win-x64`)** | Requerido por el paquete compacto *framework-dependent* ReadyToRun |
| **Privilegios** | **Usuario estándar (`asInvoker`)** | No requiere permisos de Administrador ni elevación UAC |
| **Conexión a Internet** | **No requerida** | Funciona 100 % offline tras la instalación |

Si aún no tienes instalado **.NET 10 Desktop Runtime (x64)**, puedes instalarlo desde [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/10.0) o mediante WinGet:

```powershell
winget install Microsoft.DotNet.DesktopRuntime.10
```

---

## 2. Aviso Honesto sobre Firma Digital y Windows SmartScreen

> **Estado actual de firma:** Los builds locales generados con `scripts\build-release.ps1` (incluyendo `artifacts\OpenNotch-1.0.0-win-x64-portable.zip` y `OpenNotch.exe`) **NO están firmados digitalmente (*unsigned*)**.
>
> - **Verificación criptográfica disponible hoy:** Comprueba siempre la integridad del paquete mediante `artifacts\SHA256SUMS.txt` (instrucciones abajo).
> - **Aviso de SmartScreen:** Al ejecutar un binario sin firmar descargado de la web, Windows Defender SmartScreen puede mostrar *"Windows protegió su PC"*. Si has verificado el hash `SHA-256` o has compilado el binario desde el código fuente (`BUILDING.md`), puedes continuar haciendo clic en **Más información → Ejecutar de todas formas**.
> - **Plan para releases públicos oficiales:** Open Notch está preparado (licencia OSI `MPL-2.0`, builds deterministas, cero telemetría) para solicitar firma de código gratuita y automatizada mediante **SignPath Foundation** en releases públicos oficiales.

---

## 3. Opción A: Instalación Portable (ZIP `win-x64`) — Disponible Hoy

1. Obtén `OpenNotch-1.0.0-win-x64-portable.zip` y `SHA256SUMS.txt` desde `artifacts\` (o desde GitHub Releases).
2. **Verifica el checksum SHA-256** antes de extraer:
   ```powershell
   Get-FileHash .\OpenNotch-1.0.0-win-x64-portable.zip -Algorithm SHA256
   Get-Content .\SHA256SUMS.txt
   ```
   Asegúrate de que el hash hexadecimal coincide carácter por carácter con el registrado en `SHA256SUMS.txt`.
3. Extrae el archivo `.zip` en una carpeta de tu usuario con permisos de escritura estándar, por ejemplo:
   `%LocalAppData%\Programs\OpenNotch\`
4. Ejecuta `OpenNotch.exe`.
5. Al primer arranque, el asistente de bienvenida (*Onboarding*) te permitirá elegir modo de anclaje, apariencia y confirmar que **Strict Offline Mode** permanece activo.

> **Nota sobre datos de usuario:** Incluso en modo portable, tus ajustes y datos locales se almacenan de forma segura y separada en `%LocalAppData%\OpenNotch\`.

---

## 4. Opción B: Instalador por Usuario (Inno Setup 6 — Sin UAC)

El repositorio incluye el script completo de **Inno Setup 6** en [`scripts/installer/OpenNotch.iss`](scripts/installer/OpenNotch.iss) configurado estrictamente por usuario:

- `PrivilegesRequired=lowest` (`asInvoker`, **nunca** solicita UAC).
- Instala en `{localappdata}\Programs\OpenNotch`.
- Crea accesos directos opcionales en el Menú Inicio y Escritorio.
- Permite activar opcionalmente el inicio automático con Windows en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (desactivado por defecto si el usuario no lo marca).
- **Desinstalador limpio:** Elimina binarios, accesos directos y la clave de autoarranque en `HKCU`, **preservando** por defecto tu configuración en `%LocalAppData%\OpenNotch\` (ofreciendo un aviso opcional durante la desinstalación si deseas eliminar también tus datos locales).

Para compilar el instalador localmente tras ejecutar `scripts\build-release.ps1`, consulta [`BUILDING.md`](BUILDING.md).

---

## 5. Opción C: WinGet (Plantilla Lista para Releases Públicos)

Una vez publicado un release oficial en GitHub Releases con URL permanente y hash verificado, se suministra la plantilla de manifiesto en [`scripts/installer/winget-manifest.yaml`](scripts/installer/winget-manifest.yaml) para distribución mediante:

```powershell
winget install OpenNotch.OpenNotch
```

---

## 6. Opcional: Identidad de Paquete (*Sparse Package*) para Notificaciones de Windows

En Windows 11, la API WinRT `UserNotificationListener` exige que la aplicación cuente con **Package Identity**.

- **Sin Sparse Package (modo portable/instalador estándar):** Todas las funciones de Open Notch operan con normalidad excepto la lectura global de notificaciones de Windows; Open Notch detecta limpiamente la ausencia de identidad de paquete (`APPMODEL_ERROR_NO_PACKAGE`) y muestra un aviso transparente en Configuración sin errores ni cierres inesperados.
- **Con Sparse Package (opcional, avanzado):** El manifiesto minimalista [`scripts/installer/AppxManifest.Sparse.xml`](scripts/installer/AppxManifest.Sparse.xml) declara **únicamente** las dos capacidades estrictamente necesarias (`rescap:runFullTrust` y `uap3:userNotificationListener`). Para utilizarlo:
  1. Empaqueta el manifiesto con `MakeAppx.exe pack /d ... /p OpenNotch.Sparse.msix /nv` (del Windows 11 SDK).
  2. Firma el `.msix` con un certificado de confianza (en desarrollo local, un certificado de prueba instalado en *Trusted People* del usuario actual; en producción, un certificado público como SignPath Foundation).
  3. Registra el Sparse Package apuntando a la carpeta externa donde reside `OpenNotch.exe` mediante `Add-AppxPackage -ExternalLocation <ruta> -Path OpenNotch.Sparse.msix`.
  4. Activa **Notificaciones de Windows (Opt-In)** dentro de Open Notch y concede permiso cuando Windows muestre el diálogo de acceso a notificaciones.

---

## 7. Desinstalación Limpia y Borrado Total de Datos

### Desinstalar Open Notch
- **Versión Instalador:** Ve a *Configuración de Windows → Aplicaciones → Aplicaciones instaladas → Open Notch → Desinstalar*.
- **Versión Portable:** Cierra Open Notch desde el icono de la bandeja del sistema (*Salir de Open Notch*), desactiva *Iniciar con Windows* si lo habías habilitado y elimina la carpeta donde extrajiste `OpenNotch.exe`.

### Borrar tus datos locales (Opcional)
Puedes borrar todos los datos locales desde la propia aplicación en **Configuración → Privacidad y Red → Borrar todos mis datos locales**, o eliminar manualmente la carpeta:

```powershell
Remove-Item -Path "$env:LOCALAPPDATA\OpenNotch" -Recurse -Force
```

Si habilitaste el inicio automático y borraste el ejecutable manualmente, puedes limpiar también la entrada de registro de usuario actual:

```powershell
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "OpenNotch" -ErrorAction SilentlyContinue
```
