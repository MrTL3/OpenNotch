# Análisis y Recomendación de Licencia Open Source — Open Notch

> **Proyecto:** Open Notch (Windows 11 — Hito 0: Investigación completa y definición técnica)
> **Responsable de dominio:** Agente 4 — Security & Privacy
> **Estado:** Análisis técnico-legal para decisión del propietario en Hito 0
> **Aviso legal:** Este documento constituye un análisis de ingeniería y gobernanza Open Source basado en fuentes oficiales (OSI, FSF, Mozilla, Apache, Microsoft). No sustituye el asesoramiento jurídico formal de un abogado especializado en propiedad intelectual.
> **Convención epistemológica:** **`[HECHO]`** (dato verificable con fuente), **`[HIPÓTESIS]`** (escenario estratégico estimado), **`[PROPUESTA]`** (recomendación sujeta a confirmación final del propietario del proyecto).

---

## 1. Requisitos Legales Derivados de la Misión de Open Notch

La licencia elegida para Open Notch debe alinearse estrictamente con las decisiones inamovibles del proyecto (100 % gratuito, código abierto real, privacidad total, sin servidores ni cuentas obligatorias) y con la realidad técnica de Windows 11 / .NET:

1. **Licencia genuinamente Open Source aprobada por la OSI** `[PROPUESTA]`:
   - Debe garantizar las libertades de uso, estudio, modificación y redistribución sin restricciones discriminatorias.
   - Quedan **descartadas** licencias *source-available* no aprobadas por la OSI (como BSL, SSPL, Elastic License o Creative Commons Non-Commercial para código), ya que rompen la promesa de software libre/open source y descalifican al proyecto de ecosistemas OSS y programas gratuitos como **SignPath Foundation** (`[HECHO]`: SignPath exige licencia aprobada por la OSI).

2. **Compatibilidad técnica y jurídica con el ecosistema Windows / .NET** `[HECHO]`:
   - El runtime de **.NET**, **WPF** y gran parte de las bibliotecas de Microsoft en NuGet están bajo **licencia MIT**.
   - Sin embargo, si la arquitectura final eligiera **Windows App SDK / WinUI 3**, debe tenerse en cuenta que mientras varios repositorios del SDK son MIT, **componentes centrales de WinUI 3 (`microsoft-ui-xaml`) y ciertos binarios redistribuibles del runtime se distribuyen bajo modelos *shared-source* / términos propietarios de Microsoft** (no completamente compilables ni distribuibles como software libre puro).
   - La gran mayoría de paquetes comunitarios de NuGet utilizan **MIT**, **Apache-2.0**, **BSD-2/3-Clause** o **MPL-2.0**, y una minoría heredada usa **Ms-PL** (Microsoft Public License).

3. **Claridad en materia de patentes** `[PROPUESTA]`:
   - Se priorizan licencias modernas que incluyan una **concesión explícita de patentes** (*express patent grant*) y una **cláusula defensiva de terminación por litigio de patentes**, protegiendo tanto a los mantenedores como a los usuarios frente a reclamaciones sobre interfaces de escritorio o integraciones del sistema.

4. **El dilema estratégico central: Forks cerrados/freemium vs. Adopción, Store y Plugins**:
   - **Licencias permisivas (`MIT`, `Apache-2.0`):** Maximizan adopción, compatibilidad total con cualquier dependencia y publicación trivial en Microsoft Store. **Riesgo:** cualquier empresa o tercero puede clonar el 100 % de Open Notch, cerrarlo, añadirle telemetría o muros de pago (*freemium* tipo "Open Notch Pro") y venderlo sin devolver ni una sola línea de mejora a la comunidad.
   - **Copyleft débil a nivel de archivo (`MPL-2.0`) o de biblioteca (`LGPL-3.0`):** Obliga a que cualquier modificación sobre los archivos existentes de Open Notch siga publicándose como código abierto bajo la misma licencia, desincentivando fuertemente la apropiación cerrada del núcleo. Al mismo tiempo, permite enlazar limpiamente con dependencias de plataforma (incluso binarios propietarios de Windows App SDK), publicar sin fricción legal en Microsoft Store y permitir que terceros desarrollen plugins bajo la licencia que prefieran.
   - **Copyleft fuerte (`GPL-3.0`, `AGPL-3.0`):** Ofrece la **barrera máxima** contra forks cerrados/freemium: toda obra derivada o combinada redistribuida debe abrir el 100 % de su código fuente bajo GPL-3.0. **Contrapartidas reales (`[HECHO]`):**
     - *Compatibilidad con WinUI 3 / Windows App SDK:* Si el proyecto utiliza binarios propietarios redistribuidos que no califican claramente bajo la excepción de "System Libraries" de GPL-3.0, surgen zonas grises legales que requieren excepciones explícitas o elegir un stack 100 % OSI (como WPF sobre .NET).
     - *Fricción con Microsoft Store:* Aunque `[HECHO]` el Microsoft Store App Developer Agreement permite especificar términos de licencia propios (en lugar de los *Standard Application License Terms* por defecto) y **no prohíbe de plano** las apps GPL-3.0, persisten fricciones prácticas y legales bien documentadas (caso VideoLAN/VLC y postura de la FSF): la Sección 10 de GPL-3.0 prohíbe imponer "restricciones adicionales" y la Sección 3 prohíbe DRM que impida ejecutar código modificado (*anti-tivoization*). Publicar en Store exige garantizar distribución sin DRM restrictivo y acceso claro al código fuente correspondiente.
     - *Impacto en plugins in-process:* Un plugin cargado en el mismo espacio de memoria (`AssemblyLoadContext`) suele interpretarse como obra combinada bajo GPL-3.0, lo que obliga a que los plugins sean compatibles con GPL-3.0 (salvo que se añada una excepción de enlace bajo la Sección 7 o se ejecuten fuera de proceso vía IPC).
     - *(Nota sobre AGPL-3.0:* Al ser Open Notch una aplicación puramente local de escritorio sin servidor web/SaaS, AGPL-3.0 no aporta ventaja práctica relevante sobre GPL-3.0 y añade mayor fricción de adopción corporativa).*

---

## 2. Matriz Comparativa Detallada

| Criterio | **MIT** | **Apache-2.0** | **MPL-2.0** | **GPL-3.0** |
| :--- | :--- | :--- | :--- | :--- |
| **Categoría OSI** `[HECHO]` | Permisiva | Permisiva | Copyleft débil (nivel de archivo) | Copyleft fuerte (proyecto completo) |
| **Concesión explícita de patentes + cláusula defensiva** `[HECHO]` | **No** (solo implícita) | **Sí** (explícita y defensiva) | **Sí** (explícita y defensiva) | **Sí** (explícita y defensiva) |
| **Protección contra forks cerrados / freemium** | **Nula** (pueden cerrar y vender todo sin devolver cambios) | **Nula** (solo protege marca y aviso `NOTICE`) | **Media-Alta** (toda mejora a archivos de Open Notch debe abrirse; nuevos archivos aparte podrían cerrarse) | **Máxima** (toda obra derivada/combinada debe abrir el 100 % bajo GPL-3.0) |
| **Compatibilidad con Microsoft Store** `[HECHO]` | **Excelente** (cero fricción) | **Excelente** (cero fricción) | **Muy alta** (permite empaquetado Store sin conflicto de Sección 10/anti-tivoization) | **Condicionada / con fricción** (posible con licencia personalizada, sin DRM y enlace explícito al código fuente, pero requiere cuidado legal frente a SALT y Sección 10/3) |
| **Compatibilidad con WPF/.NET (MIT)** `[HECHO]` | Total | Total | Total | Total |
| **Compatibilidad con Windows App SDK / WinUI 3 (partes shared-source)** `[HECHO]` | Total | Total | **Total** (copyleft acotado a archivos MPL, sin conflicto al enlazar con frameworks de plataforma) | **Zona gris** (depende de la interpretación de "System Library" si se redistribuyen binarios WinUI 3 no-OSS; requeriría excepción) |
| **Compatibilidad con NuGet: MIT / BSD / Apache-2.0** `[HECHO]` | Total | Total | **Total** (se preservan avisos y licencias originales) | **Total** (MIT y Apache-2.0 son compatibles unidireccionalmente con GPL-3.0) |
| **Compatibilidad con NuGet: Ms-PL** `[HECHO]` | Compatible (con cuidado en fuente) | Precaución (choque de cláusulas si se mezcla código fuente) | **Incompatible** en la misma obra fuente (Ms-PL impide relicenciar fuente) | **Incompatible** en enlace directo (`[HECHO]`: FSF clasifica Ms-PL como incompatible con GPL) |
| **Impacto en desarrolladores de plugins (in-process)** | Libertad total (MIT, Apache, GPL, propietarios) | Libertad total (con protección de patentes) | **Libertad alta:** plugins pueden usar MIT, Apache-2.0, MPL-2.0 o GPL-3.0 (vía *Secondary Licenses* Sec. 3.3) sin contagio | **Restrictivo:** plugins in-process deben ser compatibles con GPL-3.0 (salvo excepción Sec. 7 o aislamiento out-of-process/IPC) |
| **Compatibilidad con SignPath Foundation (firma gratuita)** `[HECHO]` | Elegible | Elegible | Elegible | Elegible |
| **Complejidad de cumplimiento para contribuidores** | Mínima | Baja | Baja-Media (cabecera SPDX por archivo) | Media (control estricto de compatibilidad de dependencias) |

*(Nota sobre **LGPL-3.0**: En aplicaciones de escritorio .NET con enlace dinámico y posible publicación AOT/self-contained, LGPL-3.0 impone obligaciones técnicas engorrosas de permitir al usuario re-enlazar ejecutables modificados, lo que en la práctica ofrece peor ergonomía que MPL-2.0 para una app de escritorio C#).*

---

## 3. Recomendación Primaria y Alternativas Argumentadas

> **Decisión pendiente de confirmación del propietario en Hito 0:** La elección de licencia es una decisión estratégica del propietario del proyecto. A continuación se presenta una **recomendación primaria** equilibrada y dos **alternativas claramente acotadas** según la prioridad final del propietario y el stack UI elegido.

### 3.1 Recomendación Primaria: **MPL-2.0** (Núcleo) + **Apache-2.0** (SDK de Plugins) `[PROPUESTA]`

- **Licencia del núcleo (`OpenNotch`):** **Mozilla Public License 2.0 (`MPL-2.0`)** *(manteniendo habilitada la compatibilidad estándar con Secondary Licenses de la Sección 3.3)*.
- **Licencia del SDK público de contratos (`OpenNotch.PluginSdk`):** **Apache-2.0** (o **MIT**).

**Justificación técnica y estratégica:**
1. **Bloquea el parasitismo sobre el núcleo sin asfixiar el ecosistema:** Si un tercero realiza un fork de Open Notch y corrige bugs, añade mejoras al motor del notch o modifica módulos existentes, **está legalmente obligado a publicar el código fuente de todos los archivos modificados bajo MPL-2.0**.
2. **Alineada con `ADR-003` (WPF `.NET 10` MIT) e inmune a futuros cambios de stack:** Aunque el Hito 0 selecciona **WPF sobre `.NET 10` (100 % MIT)** (`ADR-003`), `MPL-2.0` funciona sin ninguna ambigüedad jurídica tanto con WPF como con eventuales integraciones de Plan B o componentes de plataforma Microsoft.
3. **Camino limpio a Microsoft Store y WinGet:** Si en el futuro Open Notch decide publicarse en Microsoft Store (además de GitHub Releases y WinGet), `MPL-2.0` evita las fricciones legales y debates sobre Sección 3/10 de la GPL-3.0.
4. **Máxima atracción para creadores de plugins:** Los desarrolladores comunitarios pueden crear plugins bajo MIT, Apache-2.0, MPL-2.0 o GPL-3.0 con total seguridad jurídica y sin que Open Notch tenga que redactar excepciones legales a medida.
5. **Protección moderna de patentes:** Incluye concesión explícita de patentes y cláusula defensiva anti-litigios (ventaja clara sobre MIT).

### 3.2 Alternativa Fuerte (Máxima Defensa Anti-Fork Cerrado): **GPL-3.0-or-later** + **Apache-2.0** (SDK) + Excepción de Plugins `[PROPUESTA]`

- **Cuándo elegir esta alternativa:** Si el propietario considera **inaceptable incluso el escenario teórico** de que alguien tome el núcleo de Open Notch y le añada archivos nuevos cerrados/de pago para vender un fork *freemium* empaquetado.
- **Condiciones técnicas necesarias para adoptarla sin riesgos legales:**
  1. Confirmar un stack UI **100 % compatible con GPL-3.0** (por ejemplo, **WPF sobre .NET**, íntegramente MIT, evitando dependencias de binarios propietarios de WinUI 3 que no estén cubiertos con claridad por la excepción *System Library*).
  2. Definir la postura sobre **plugins**: exigir que los plugins sean Open Source compatibles con GPL-3.0, **o bien** incluir una excepción explícita de enlace bajo la Sección 7 de GPL-3.0 para plugins que solo consuman `OpenNotch.PluginSdk`, **o bien** aislarlos en procesos separados vía IPC (Fase 2).
  3. Definir la estrategia de distribución: priorizar **GitHub Releases + WinGet** (cero fricción con GPL-3.0) y, si algún día se publica en Microsoft Store, adjuntar explícitamente la licencia GPL-3.0 en la ficha de la tienda, desactivar cualquier DRM restrictivo y ofrecer enlace directo al código fuente exacto de cada versión.

### 3.3 Alternativa Permisiva (Máxima Simplicidad): **Apache-2.0** `[PROPUESTA]`

- **Cuándo elegir esta alternativa:** Solo si el propietario decide renunciar explícitamente a la protección copyleft y priorizar la máxima adopción comercial/empresarial posible.
- **Por qué Apache-2.0 y no MIT:** Apache-2.0 ofrece la misma libertad de uso que MIT pero añade **concesión explícita de patentes**, cláusula defensiva de patentes, protección explícita contra uso no autorizado de marcas del proyecto y preservación obligatoria del archivo `NOTICE`.

---

## 4. Gobernanza de Contribuciones y Propiedad Intelectual (*Clean-Room*)

### 4.1 DCO vs. CLA: Recomendación de **DCO 1.1** `[PROPUESTA]`

| Aspecto | **DCO (Developer Certificate of Origin 1.1)** | **CLA (Contributor License Agreement)** |
| :--- | :--- | :--- |
| **Mecanismo** `[HECHO]` | Línea `Signed-off-by: Nombre <email>` en cada commit (`git commit -s`), validada automáticamente en PRs. | Contrato legal firmado por cada contribuidor (individual o corporativo) que cede derechos o concede licencia amplia al mantenedor. |
| **Fricción para contribuidores** | **Mínima** (segundos, sin trámites legales corporativos). | **Alta** (frena PRs pequeñas y suele exigir aprobación legal en empresas). |
| **Confianza de la comunidad OSS** | **Muy alta:** el mantenedor no puede relicenciar unilateralmente a propietario el código de la comunidad (se aplica el principio *"inbound = outbound"*). | **Menor:** suele generar desconfianza ante posibles cambios futuros a licencias cerradas/*source-available* (precedentes conocidos en la industria). |

- **`[PROPUESTA]` Adoptar DCO 1.1** desde el primer commit del repositorio, verificado automáticamente en GitHub Actions (ej. DCO check obligatorio en `main`). Esto refuerza de forma creíble y verificable la promesa de Open Notch de permanecer **100 % Open Source para siempre**.

### 4.2 Gestión Automatizada de Licencias de Terceros `[PROPUESTA]`

1. **Lista blanca de licencias NuGet permitidas en el repositorio:**
   - Permitidas automáticamente (si núcleo = `MPL-2.0` o `Apache-2.0`): `MIT`, `Apache-2.0`, `BSD-2-Clause`, `BSD-3-Clause`, `ISC`, `Zlib`, `Unlicense`, `0BSD`, `MPL-2.0`.
   - **Prohibidas o sujetas a bloqueo de CI:** Licencias propietarias/comerciales, no-OSI (`CC-BY-NC`, `BSL`, `SSPL`), **`Ms-PL`** (incompatible con copyleft en obra combinada `[HECHO]`), y **`GPL`/`AGPL`** (si el núcleo se licencia bajo `MPL-2.0` o `Apache-2.0`, para evitar escalada viral involuntaria).
2. **Automatización con `dotnet-project-licenses`:**
   - `[HECHO]` La herramienta CLI **`dotnet-project-licenses`** inspecciona el grafo completo de dependencias resueltas en `project.assets.json` (directas y transitivas) y genera informes y archivos de avisos de terceros.
   - `[PROPUESTA]` Ejecutar `dotnet-project-licenses` en el pipeline de CI en cada PR y release para:
     - Validar que el 100 % de las dependencias pertenecen a la lista blanca (fallar CI si aparece una licencia desconocida o prohibida).
     - Regenerar y empaquetar automáticamente **`THIRD-PARTY-NOTICES.md`** dentro del repositorio, del instalador y de la pantalla *"Acerca de → Licencias de Terceros"* dentro de Open Notch.
3. **Cabeceras SPDX:** Incluir identificador estándar en la primera línea de los archivos fuente (ej. `// SPDX-License-Identifier: MPL-2.0`) conforme a la especificación REUSE / SPDX para facilitar auditorías automáticas.

### 4.3 Reglas Estrictas de *Clean-Room* (Frente a una utilidad comercial de notch y Competidores) `[PROPUESTA]`

Para blindar la integridad legal y reputacional de Open Notch frente a productos comerciales o propietarios de Windows/macOS (como **una utilidad comercial de notch**, **DynamicLake**, **Alcove**, **MediaMate**, **BoringNotch** o **Dynamic Island de Apple**), se establecen reglas de cumplimiento obligatorio para todos los mantenedores y contribuidores (documentadas en `CONTRIBUTING.md`):

1. **Código fuente (*Clean-Room Engineering*):**
   - **Prohibido** desensamblar, decompilar (ej. ILSpy, dnSpy, Ghidra) o inspeccionar binarios de utilidades propietarias como utilidades comerciales de notch o competidores comerciales para derivar implementación, estructuras internas o recursos.
   - Toda la arquitectura y el código de Open Notch se diseñan e implementan desde cero a partir de especificaciones funcionales propias y documentación pública de Windows/Microsoft Learn.
   - Si se referencia algún algoritmo o solución de otro proyecto Open Source compatible, debe verificarse compatibilidad de licencia y conservarse atribución exacta en `THIRD-PARTY-NOTICES.md`.

2. **Nombres, marcas registradas y *Trade Dress*:**
   - **Prohibido** utilizar marcas registradas de terceros (*"Dynamic Island"*, *"una utilidad comercial de notch"*, nombres de apps propietarias) en el nombre del producto, identificadores de paquete MSIX, namespaces, dominios o títulos de fichas de tienda.
   - Las referencias comparativas en documentación técnica o investigación deben limitarse a análisis fáctico y neutral, nunca a imitación comercial.

3. **Iconos, gráficos, animaciones y mascota:**
   - **Prohibido** extraer, calcar o reutilizar iconos, ilustraciones, sonidos, archivos XAML/SVG o animaciones de utilidades comerciales de notch o de cualquier competidor.
   - Todos los recursos visuales de Open Notch (logotipo, animaciones del notch, mascota opcional si existiera) deben ser **100 % creación original del proyecto** (publicados bajo licencia libre definida, ej. `CC-BY-4.0` o `MIT` para assets técnicos, con reserva razonable de marca sobre el logotipo oficial si se desea) o provenir de bibliotecas con licencia abierta verificada y atribuida (ej. **Microsoft Fluent System Icons** bajo MIT, o glifos del sistema **Segoe Fluent Icons** provistos por Windows 11).
   - El lenguaje visual deberá seguir una identidad propia coherente con **Windows 11 Fluent Design**, diferenciándose deliberadamente de clonaciones pixel-a-pixel de software propietario.

---

## 5. Fuentes Consultadas

1. **Open Source Initiative (OSI):** Criterios de aprobación de licencias Open Source y textos oficiales de MIT, Apache-2.0, MPL-2.0 y GPL-3.0. (`https://opensource.org/licenses/`)
2. **Mozilla Foundation — MPL 2.0 FAQ & Secondary Licenses (Section 3.3):** Copyleft a nivel de archivo, concesión de patentes y compatibilidad con Apache-2.0 y GPL-3.0. (`https://www.mozilla.org/en-US/MPL/2.0/FAQ/`)
3. **Apache Software Foundation — Apache License 2.0 & GPL Compatibility:** Compatibilidad unidireccional con GPL-3.0 e incompatibilidad con GPL-2.0; concesión defensiva de patentes. (`https://www.apache.org/licenses/GPL-compatibility.html`)
4. **Free Software Foundation (FSF) — Various Licenses and Comments about Them:** Clasificación de compatibilidad de MIT, Apache-2.0, MPL-2.0 y la incompatibilidad de **Ms-PL** con la GPL; postura frente a tiendas de aplicaciones con DRM/restricciones adicionales. (`https://www.gnu.org/licenses/license-list.html`, `https://www.fsf.org/`)
5. **Microsoft Store App Developer Agreement (ADA) & Standard Application License Terms (SALT):** Reglas sobre términos de licencia personalizados frente a SALT y requisitos de cumplimiento al distribuir software FOSS en Microsoft Store. (`https://learn.microsoft.com/`)
6. **Caso histórico VideoLAN / VLC y App Stores (Jean-Baptiste Kempf / FSF):** Documentación sobre los retos de compatibilidad de licencias copyleft estrictas con términos y mecanismos de tiendas de aplicaciones. (`https://www.jbkempf.com/`, `https://www.fsf.org/`)
7. **Microsoft — Windows App SDK / WinUI 3 (`microsoft-ui-xaml`) Licensing:** Distinción entre repositorios/wrappers bajo MIT y componentes *shared-source* / términos de redistribución del framework WinUI 3. (`https://github.com/microsoft/WindowsAppSDK`, `https://github.com/microsoft/microsoft-ui-xaml`)
8. **Developer Certificate of Origin (DCO 1.1):** Texto y principios de gobernanza frente a CLAs en proyectos Open Source. (`https://developercertificate.org/`)
9. **NuGet / `dotnet-project-licenses`:** Automatización de auditoría de licencias transitivas y generación de `THIRD-PARTY-NOTICES` en proyectos .NET. (`https://www.nuget.org/packages/dotnet-project-licenses`)
10. **SignPath Foundation:** Requisitos de licencia OSI para elegibilidad de firma de código gratuita en Windows. (`https://signpath.org/`)
