# Guía de Compilación desde Código Fuente — Open Notch 1.0

Esta guía detalla cómo compilar, probar, auditar y empaquetar **Open Notch 1.0** de forma determinista y sin telemetría del SDK de .NET.

---

## 1. Prerrequisitos

- **Windows 11** (`x64`, Build `22621` / 22H2 o superior).
- **[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)** (`10.0.x`, verificado con `10.0.402`).
- **Git** para Windows.
- *(Opcional)* **Inno Setup 6** (`ISCC.exe`) si deseas compilar el instalador ejecutable `OpenNotch-1.0.0-win-x64-setup.exe`.
- *(Opcional)* **Windows 11 SDK** (`MakeAppx.exe`, `SignTool.exe`) únicamente si deseas empaquetar el Sparse Package opcional (`scripts/installer/AppxManifest.Sparse.xml`).

---

## 2. Desactivar la Telemetría del SDK de .NET

Antes de ejecutar cualquier comando `dotnet`, desactiva la telemetría de la CLI de .NET (los scripts en `scripts\` lo establecen automáticamente):

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "true"
```

---

## 3. Restaurar, Compilar y Probar la Solución

Open Notch utiliza **Central Package Management** (`Directory.Packages.props`), **bloqueo criptográfico de paquetes** (`packages.lock.json` con `--locked-mode`), **auditoría de vulnerabilidades NuGet** (`NuGetAuditMode=all`) y **compilación determinista** (`Deterministic=true`).

```powershell
# 1. Restaurar exactamente las versiones bloqueadas en packages.lock.json
dotnet restore OpenNotch.sln --locked-mode

# 2. Compilar toda la solución en Release x64
dotnet build OpenNotch.sln -c Release --no-restore

# 3. Ejecutar toda la batería de pruebas (Unit, Architecture, Integration)
dotnet test OpenNotch.sln -c Release --no-build --verbosity normal

# 4. Verificar 0 vulnerabilidades conocidas (directas y transitivas)
dotnet list OpenNotch.sln package --vulnerable --include-transitive
```

### Ejecutar los Spikes Empíricos de Rendimiento (Opcional)
Para reproducir las mediciones de `docs/PERFORMANCE_REPORT.md` (memoria RAM en reposo, frametime p99, SMTC, WASAPI, WMI, DPI):

```powershell
dotnet run --project tests/OpenNotch.Spikes/OpenNotch.Spikes.csproj -c Release
```

---

## 4. Generar un Release Portable (`scripts/build-release.ps1`)

El script [`scripts/build-release.ps1`](scripts/build-release.ps1) automatiza el empaquetado completo de release en `artifacts\`:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

*(También es compatible con Windows PowerShell 5.1 mediante `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1`.)*

### Qué realiza `scripts/build-release.ps1`
1. Fija `DOTNET_CLI_TELEMETRY_OPTOUT=1`.
2. Restaura dependencias en modo bloqueado (`--locked-mode`) para `win-x64`.
3. Publica `src\OpenNotch.App\OpenNotch.App.csproj` en `artifacts\publish\win-x64\` con:
   - `-c Release`
   - `-r win-x64`
   - `--self-contained false` (paquete compacto *framework-dependent* sobre .NET 10 Desktop Runtime)
   - `-p:PublishReadyToRun=true`
   - `-p:Deterministic=true`
   - `-p:DebugType=none` y `-p:DebugSymbols=false`
4. Copia los documentos legales obligatorios (`LICENSE`, `LICENSE-SDK`, `THIRD-PARTY-NOTICES.md`, `README.md`, `PRIVACY.md`) dentro del paquete portable.
5. Empaqueta `artifacts\OpenNotch-1.0.0-win-x64-portable.zip`.
6. Genera `artifacts\SHA256SUMS.txt` con los hashes SHA-256 reales de `OpenNotch-1.0.0-win-x64-portable.zip` y `publish/win-x64/OpenNotch.exe`.
7. Verifica automáticamente con `Get-FileHash` que todos los checksums coinciden al 100 %.

> **Aviso de firma:** El script genera artefactos **sin firmar (*unsigned*)** para verificación local y compilación reproducible. No aplica firmas falsas ni autofirmadas al binario de release.

---

## 5. Ejecutar la Auditoría Automatizada de Privacidad (`scripts/audit-privacy.ps1`)

Antes de publicar o tras modificar código, ejecuta el auditor estático y de humo de privacidad:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\audit-privacy.ps1
```

Este script comprueba de forma reproducible:
- Ausencia de patrones prohibidos en `src/` (`WH_KEYBOARD_LL`, `DangerousAcceptAnyServerCertificateValidator`, SDKs de telemetría como `ApplicationInsights` / `Sentry` / `AppCenter`).
- Presencia de `requestedExecutionLevel level="asInvoker"` en `app.manifest`.
- Configuración segura por defecto (`StrictOfflineMode = true`, `PersistToDiskOptIn = false`, `DefaultCopyToTempShelf = false`).
- `0` paquetes NuGet vulnerables y `0` paquetes `Ms-PL`.
- Prueba de humo real (`OpenNotch.exe --smoke-test`) verificando código de salida `0` (`0` peticiones de red salientes en arranque limpio).

---

## 6. Compilar el Instalador de Inno Setup 6 (Opcional)

Una vez generado `artifacts\publish\win-x64\` mediante `scripts\build-release.ps1`:

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" .\scripts\installer\OpenNotch.iss
```

El instalador resultante se escribirá en `artifacts\OpenNotch-1.0.0-win-x64-setup.exe` (**sin firmar** hasta pasar por el pipeline de firma de SignPath Foundation).

---

## 7. Estructura de Proyectos de la Solución

- `src/OpenNotch.PluginSdk` (`net10.0`, `Apache-2.0`): contratos públicos sin dependencia de WPF ni Win32.
- `src/OpenNotch.Core` (`net10.0`, `MPL-2.0`): modelos de dominio, puertos e invariantes de la máquina de estados.
- `src/OpenNotch.Infrastructure` (`net10.0`, `MPL-2.0`): `NetworkPolicyGateway`, SQLite WAL, JSON settings atómicos, DPAPI, Named Pipes IPC, EventBus y logger local sanitizado.
- `src/OpenNotch.Windows` (`net10.0-windows10.0.22621.0`, `MPL-2.0`): único hogar de `CsWin32` y servicios Win32/WinRT nativos.
- `src/OpenNotch.Media`, `OpenNotch.FileShelf`, `OpenNotch.Productivity`, `OpenNotch.Plugins`: módulos de dominio headless.
- `src/OpenNotch.UI`, `OpenNotch.Notch`, `OpenNotch.Widgets`, `OpenNotch.Settings`, `OpenNotch.App`: capa de interfaz WPF `.NET 10` y raíz de composición.
- `tests/*`: pruebas unitarias, pruebas de arquitectura (`NetArchTest.Rules`), pruebas de integración y spikes de rendimiento.
