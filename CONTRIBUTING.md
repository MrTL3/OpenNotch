# Guía de Contribución — Open Notch

¡Gracias por tu interés en contribuir a **Open Notch**! Open Notch es un proyecto 100 % gratuito, de código abierto real y enfocado en la privacidad del usuario en Windows 11.

Todas las contribuciones (código, documentación, traducciones, pruebas o recursos visuales) deben cumplir estrictamente con las reglas de gobernanza, **DCO 1.1**, **Clean-Room Engineering**, privacidad y arquitectura descritas en este documento.

---

## 1. Licencias y Cabeceras SPDX

- **Núcleo de Open Notch (`src/` salvo `OpenNotch.PluginSdk`, `tests/`, `scripts/`):** licenciado bajo **Mozilla Public License 2.0 (`MPL-2.0`)** (ver [`LICENSE`](LICENSE)).
- **SDK público de plugins (`src/OpenNotch.PluginSdk/`):** licenciado bajo **Apache License 2.0 (`Apache-2.0`)** (ver [`LICENSE-SDK`](LICENSE-SDK)).

Todo archivo de código fuente nuevo debe incluir la cabecera SPDX correspondiente en su primera línea:

```csharp
// SPDX-License-Identifier: MPL-2.0
```

O para archivos bajo `src/OpenNotch.PluginSdk/`:

```csharp
// SPDX-License-Identifier: Apache-2.0
```

---

## 2. Developer Certificate of Origin (DCO 1.1) — Obligatorio

Open Notch utiliza **DCO 1.1** (en lugar de un CLA) para garantizar el principio *"inbound = outbound"*: tú conservas tus derechos de autor y nadie puede relicenciar unilateralmente las contribuciones de la comunidad a una licencia cerrada.

Cada commit enviado en un Pull Request **debe incluir una firma DCO** (`Signed-off-by`):

```bash
git commit -s -m "feat(media): mejorar sincronización de letras locales"
```

Esto añade automáticamente al final del mensaje de commit:

```text
Signed-off-by: Tu Nombre Real <tu.correo@ejemplo.com>
```

Al firmar tus commits con `-s`, certificas conforme a la especificación oficial de [Developer Certificate of Origin 1.1](https://developercertificate.org/) que:
1. La contribución fue creada total o parcialmente por ti y tienes derecho a enviarla bajo la licencia Open Source del repositorio; o
2. Se basa en una obra previa cubierta por una licencia Open Source compatible y declarada correctamente; o
3. Te fue entregada directamente por alguien que certificó los puntos anteriores sin modificaciones no atribuidas; y
4. Comprendes que el proyecto y tu contribución son públicos y se redistribuyen de forma permanente bajo las licencias del repositorio.

---

## 3. Reglas Estrictas de Ingeniería *Clean-Room*

Para proteger la integridad legal y reputacional de Open Notch frente a utilidades comerciales o propietarias de Windows y macOS (como utilidades comerciales de notch*, *DynamicLake*, *Alcove*, *MediaMate* o productos de terceros), las siguientes reglas son **obligatorias y bloqueantes** en toda contribución:

1. **Prohibición absoluta de ingeniería inversa de software propietario:**
   - **NO** desensambles, decompiles (con ILSpy, dnSpy, dotPeek, Ghidra u otras herramientas) ni inspecciones binarios, recursos XAML/SVG o estructuras internas de aplicaciones propietarias para derivar código de Open Notch.
   - Toda implementación debe construirse desde cero a partir de especificaciones funcionales propias y documentación oficial pública (Microsoft Learn, estándares abiertos).
2. **Atribución estricta de código Open Source compatible:**
   - Si te inspiras o incorporas código de otro proyecto Open Source compatible con `MPL-2.0` / `Apache-2.0`, verifica su licencia antes de abrir el PR y documenta la atribución completa en [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
3. **Marcas registradas y *Trade Dress*:**
   - **NO** utilices marcas registradas de terceros en nombres de producto, namespaces, identificadores de paquete, textos de UI ni metadatos.
4. **Recursos visuales 100 % originales o libres verificados:**
   - **NO** copies, calques ni extraigas iconos, ilustraciones, animaciones o sonidos de aplicaciones competidoras.
   - Usa únicamente activos creados originalmente para Open Notch o glifos nativos de Windows 11 (*Segoe Fluent Icons*) / bibliotecas con licencia libre verificada y atribuida.

---

## 4. Política de Dependencias NuGet y Licencias Permitidas

Open Notch aplica una política de **dependencias mínimas**: prefiere las APIs estándar de `.NET 10` y Win32/WinRT antes de añadir un paquete externo.

### Lista blanca de licencias NuGet permitidas
- `MIT`, `Apache-2.0`, `BSD-2-Clause`, `BSD-3-Clause`, `ISC`, `Zlib`, `Unlicense`, `0BSD`, `MPL-2.0`.

### Estrictamente prohibido
- **Licencias prohibidas:** `Ms-PL` (incompatible con copyleft en obra combinada), `GPL`/`AGPL` (escalada viral en núcleo `MPL-2.0`), licencias *source-available* no aprobadas por la OSI (`BSL`, `SSPL`, `CC-BY-NC`) y SDKs propietarios.
- **Paquetes prohibidos:** Cualquier librería de telemetría, analítica o *crash reporting* remoto (`ApplicationInsights`, `Sentry`, `AppCenter`, etc.).

Si añades o actualizas un paquete en `Directory.Packages.props`:
1. Regenera los archivos `packages.lock.json` afectados.
2. Verifica `0` vulnerabilidades con `dotnet list OpenNotch.sln package --vulnerable --include-transitive`.
3. Actualiza [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) con versión, licencia y titular exactos.

---

## 5. Reglas Arquitectónicas e Invariantes de Seguridad

Antes de abrir un Pull Request, asegúrate de respetar todos los invariantes validados automáticamente por `OpenNotch.ArchitectureTests` y `scripts/audit-privacy.ps1`:

- **DAG de 13 proyectos sin ciclos:** `OpenNotch.Widgets` y `OpenNotch.Notch` no deben referenciarse entre sí; `OpenNotch.PluginSdk` y `OpenNotch.Core` permanecen 100 % headless (`net10.0`, sin referencias a WPF ni Win32); `CsWin32` reside exclusivamente en `OpenNotch.Windows`.
- **Offline by Default:** Ningún módulo puede crear `HttpClient` ni sockets directos; toda salida de red opt-in debe pasar por `INetworkPolicyGateway`.
- **Mínimo privilegio y cero keyloggers:** Prohibido exigir elevación UAC (`asInvoker` siempre) y prohibido introducir hooks globales `WH_KEYBOARD_LL`.
- **Sin secretos en claro:** Nunca almacenes API keys ni tokens en `settings.json`, `data.db` ni logs; usa exclusivamente `ISecretStore` (Windows DPAPI).
- **Rendimiento:** No reintroducir `DropShadowEffect` en vivo en la ventana transparente ni dejar suscripciones permanentes a `CompositionTarget.Rendering` cuando el notch está en reposo (`0 FPS` en idle).

---

## 6. Flujo de Trabajo y Checklist de Pull Request

1. Haz fork del repositorio y crea una rama descriptiva (`feat/...`, `fix/...`, `docs/...`).
2. Desarrolla tus cambios manteniendo estilo consistente con `.editorconfig`.
3. Ejecuta localmente antes de subir:
   ```powershell
   $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
   dotnet restore OpenNotch.sln --locked-mode
   dotnet build OpenNotch.sln -c Release --no-restore
   dotnet test OpenNotch.sln -c Release --no-build
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\audit-privacy.ps1
   ```
4. Firma tus commits con `git commit -s` (DCO 1.1).
5. Abre el Pull Request describiendo claramente el problema, la solución y las pruebas ejecutadas.
