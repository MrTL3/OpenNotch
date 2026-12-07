# Third-Party Notices — Open Notch 1.0

Este documento enumera todas las bibliotecas y componentes de terceros utilizados por **Open Notch 1.0** (núcleo bajo `MPL-2.0` y `OpenNotch.PluginSdk` bajo `Apache-2.0`), verificados directamente contra `Directory.Packages.props`, los archivos `packages.lock.json` y el comando `dotnet list OpenNotch.sln package --vulnerable --include-transitive`.

## Resumen de Cumplimiento de Licencias y Cadena de Suministro

- **Licencias de dependencias en ejecución (runtime):** 100 % `MIT` y `Apache-2.0` (con SQLite en dominio público).
- **Licencias en pruebas (no distribuidas en binarios):** `MIT`, `Apache-2.0` y `BSD-3-Clause`.
- **Dependencias `Ms-PL`:** **`0`** (prohibidas por política de compatibilidad copyleft en `docs/OPEN_SOURCE_LICENSE.md`).
- **Dependencias `GPL`/`AGPL` o propietarias en runtime:** **`0`**.
- **SDKs de telemetría o analítica:** **`0`**.
- **Vulnerabilidades conocidas (NuGet Audit, directas y transitivas):** **`0`** (verificado en los 17 proyectos de `OpenNotch.sln`).

---

## 1. Dependencias Directas de Ejecución (Incluidas en Binarios Publicados)

Definidas centralmente en `Directory.Packages.props`:

| Paquete NuGet | Versión | Licencia (SPDX) | Autor / Titular | Uso en Open Notch |
| :--- | :---: | :---: | :--- | :--- |
| `Microsoft.Extensions.DependencyInjection` | `10.0.0` | `MIT` | Microsoft Corporation | Contenedor de inyección de dependencias en `OpenNotch.App` |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | `10.0.0` | `MIT` | Microsoft Corporation | Contratos de DI en `OpenNotch.Infrastructure` |
| `Microsoft.Extensions.Hosting` | `10.0.0` | `MIT` | Microsoft Corporation | Ciclo de vida del host de aplicación |
| `Microsoft.Extensions.Hosting.Abstractions` | `10.0.0` | `MIT` | Microsoft Corporation | Abstracciones de hosting |
| `Microsoft.Extensions.Logging.Abstractions` | `10.0.0` | `MIT` | Microsoft Corporation | Registro de diagnóstico estrictamente local y sanitizado |
| `Microsoft.Data.Sqlite.Core` | `10.0.0` | `MIT` | Microsoft Corporation | Proveedor ADO.NET para base de datos local `data.db` (modo WAL) |
| `SQLitePCLRaw.bundle_e_sqlite3` | `2.1.14` | `Apache-2.0` | Eric Sink / SourceGear, LLC | Binario nativo y enlazador de SQLite 3 (SQLite es Public Domain) |
| `System.Security.Cryptography.ProtectedData` | `10.0.0` | `MIT` | Microsoft Corporation | Cifrado local de secretos mediante Windows DPAPI (`CurrentUser`) |
| `System.Management` | `10.0.0` | `MIT` | Microsoft Corporation | Consulta local de brillo WMI/batería/hardware bajo `asInvoker` |

---

## 2. Dependencias Transitivas de Ejecución

Resueltas criptográficamente en `packages.lock.json` a partir de los paquetes directos anteriores:

| Paquete NuGet | Versión | Licencia (SPDX) | Titular |
| :--- | :---: | :---: | :--- |
| `Microsoft.Extensions.Configuration` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.Abstractions` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.Binder` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.CommandLine` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.EnvironmentVariables` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.FileExtensions` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.Json` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Configuration.UserSecrets` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Diagnostics` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Diagnostics.Abstractions` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.FileProviders.Abstractions` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.FileProviders.Physical` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.FileSystemGlobbing` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Logging` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Logging.Configuration` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Logging.Console` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Logging.Debug` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Logging.EventLog` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Logging.EventSource` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Options` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Options.ConfigurationExtensions` | `10.0.0` | `MIT` | Microsoft Corporation |
| `Microsoft.Extensions.Primitives` | `10.0.0` | `MIT` | Microsoft Corporation |
| `SQLitePCLRaw.core` | `2.1.14` | `Apache-2.0` | Eric Sink / SourceGear, LLC |
| `SQLitePCLRaw.lib.e_sqlite3` | `2.1.14` | `Apache-2.0` | Eric Sink / SourceGear, LLC (incluye SQLite, Public Domain) |
| `SQLitePCLRaw.provider.e_sqlite3` | `2.1.14` | `Apache-2.0` | Eric Sink / SourceGear, LLC |
| `System.CodeDom` | `10.0.0` | `MIT` | Microsoft Corporation |

---

## 3. Herramientas Exclusivas de Compilación (No Redistribuidas en Binarios)

Marcadas con `PrivateAssets="all"` en `OpenNotch.Windows.csproj`; solo participan durante la compilación para generar declaraciones P/Invoke seguras en tiempo de compilación:

| Paquete NuGet | Versión | Licencia | Titular | Notas |
| :--- | :---: | :---: | :--- | :--- |
| `Microsoft.Windows.CsWin32` | `0.3.264` | `MIT` | Microsoft Corporation | Generador fuente Roslyn para P/Invoke Win32 |
| `Microsoft.Windows.SDK.Win32Metadata` | `68.0.4-preview` | Microsoft Windows SDK License | Microsoft Corporation | Metadatos de compilación transitivos de `CsWin32` (no redistribuidos) |
| `Microsoft.Windows.WDK.Win32Metadata` | `0.13.25-experimental` | Microsoft Windows SDK License | Microsoft Corporation | Metadatos de compilación transitivos de `CsWin32` (no redistribuidos) |
| `Microsoft.Windows.SDK.Win32Docs` | `0.1.42-alpha` | Microsoft Windows SDK License | Microsoft Corporation | Documentación XML de compilación transitiva de `CsWin32` (no redistribuida) |

---

## 4. Dependencias Exclusivas de Pruebas (No Redistribuidas en Binarios)

Utilizadas únicamente bajo `tests/` (`UnitTests`, `ArchitectureTests`, `IntegrationTests`):

| Paquete NuGet | Versión | Tipo | Licencia (SPDX) | Titular |
| :--- | :---: | :---: | :---: | :--- |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | Directa | `MIT` | Microsoft Corporation |
| `Microsoft.CodeCoverage` | `17.14.1` | Transitiva | `MIT` | Microsoft Corporation |
| `Microsoft.TestPlatform.ObjectModel` | `17.14.1` | Transitiva | `MIT` | Microsoft Corporation |
| `Microsoft.TestPlatform.TestHost` | `17.14.1` | Transitiva | `MIT` | Microsoft Corporation |
| `Newtonsoft.Json` | `13.0.3` | Transitiva | `MIT` | James Newton-King |
| `xunit` | `2.9.3` | Directa | `Apache-2.0` | .NET Foundation |
| `xunit.runner.visualstudio` | `3.1.1` | Directa | `Apache-2.0` | .NET Foundation |
| `xunit.abstractions` | `2.0.3` | Transitiva | `Apache-2.0` | .NET Foundation |
| `xunit.analyzers` | `1.18.0` | Transitiva | `Apache-2.0` | .NET Foundation |
| `xunit.assert` | `2.9.3` | Transitiva | `Apache-2.0` | .NET Foundation |
| `xunit.core` | `2.9.3` | Transitiva | `Apache-2.0` | .NET Foundation |
| `xunit.extensibility.core` | `2.9.3` | Transitiva | `Apache-2.0` | .NET Foundation |
| `xunit.extensibility.execution` | `2.9.3` | Transitiva | `Apache-2.0` | .NET Foundation |
| `NSubstitute` | `5.3.0` | Directa | `BSD-3-Clause` | NSubstitute Contributors |
| `Castle.Core` | `5.1.1` | Transitiva | `Apache-2.0` | Castle Project Contributors |
| `NetArchTest.Rules` | `1.3.2` | Directa | `MIT` | Ben Morris |
| `Mono.Cecil` | `0.11.3` | Transitiva | `MIT` | Jb Evain |

---

## 5. Plataforma, Tipografías y Servicios Externos Opcionales (Opt-In)

- **.NET 10 Desktop Runtime & WPF:** Licenciados por Microsoft Corporation bajo **MIT** (instalados por el usuario o mediante el runtime del sistema).
- **Segoe UI Variable y Segoe Fluent Icons:** Tipografías e iconos provistos nativamente por Windows 11 (sin redistribución de fuentes en Open Notch).
- **Servicios de red opcionales (desactivados por defecto — `StrictOfflineMode = true`):**
  - **Open-Meteo (`api.open-meteo.com`, `geocoding-api.open-meteo.com`):** Datos meteorológicos opcionales ofrecidos bajo licencia **CC-BY 4.0** (`https://open-meteo.com/`). Atribución requerida cuando el usuario habilita el módulo de clima.
  - **LRCLIB (`lrclib.net`):** Base de datos comunitaria de letras sincronizadas de código abierto (`https://lrclib.net/`), utilizada únicamente si el usuario habilita explícitamente las letras online.
  - **Frankfurter (`api.frankfurter.app` / `api.frankfurter.dev`):** Tipos de cambio de referencia del Banco Central Europeo, utilizada únicamente si el usuario habilita explícitamente la actualización de divisas.

---

## 6. Avisos de Derechos de Autor Requeridos

### Paquetes Microsoft (`MIT`)
Copyright (c) .NET Foundation and Contributors / Microsoft Corporation. Todos los derechos reservados. Distribuidos bajo la licencia MIT (`https://opensource.org/licenses/MIT`).

### SQLitePCLRaw (`Apache-2.0`)
Copyright 2014-2024 SourceGear, LLC (Eric Sink). Distribuido bajo Apache License, Version 2.0 (texto completo en [`LICENSE-SDK`](LICENSE-SDK)). SQLite integrado en `e_sqlite3` ha sido dedicado al dominio público por sus autores.

### xUnit.net (`Apache-2.0`)
Copyright (c) .NET Foundation and Contributors. Distribuido bajo Apache License, Version 2.0 (texto completo en [`LICENSE-SDK`](LICENSE-SDK)).

### Castle.Core (`Apache-2.0`)
Copyright (c) 2004-2022 Castle Project. Distribuido bajo Apache License, Version 2.0.

### NSubstitute (`BSD-3-Clause`)
Copyright (c) 2009-2024 Anthony Egerton, David Tchepak y contribuidores de NSubstitute. Distribuido bajo BSD 3-Clause License (`https://opensource.org/licenses/BSD-3-Clause`).

### NetArchTest.Rules & Mono.Cecil (`MIT`)
Copyright (c) 2021 Ben Morris (`NetArchTest.Rules`); Copyright (c) Jb Evain (`Mono.Cecil`). Distribuidos bajo la licencia MIT.
