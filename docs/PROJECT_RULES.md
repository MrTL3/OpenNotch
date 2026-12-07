# PROJECT RULES — OPEN NOTCH

> **Versión:** 1.0 (Hito 0)  
> **Última actualización:** 2026-12-06  
> **Responsable:** Agente 0 — Project Manager

---

## 1. Decisiones Inamovibles del Proyecto

Las siguientes decisiones son obligatorias y **ningún agente ni colaborador podrá modificarlas sin autorización expresa del propietario del proyecto**:

1. **Plataforma exclusiva:** Windows 11.
2. **Diseño visual:** Fiel a la experiencia visual, fluidez, animaciones y comportamiento de utilidades comerciales de notch, construido mediante implementación y recursos gráficos **100 % originales** (sin copiar assets, marcas ni código propietario).
3. **Alcance funcional:** Reproducir todas las funcionalidades verificables de utilidades comerciales de notch e incorporar funcionalidades adicionales de alto valor claramente diferenciadas como ampliaciones de Open Notch.
4. **Gratuidad total:** Todas las funciones serán gratuitas para siempre.
5. **Sin monetización restrictiva:** Sin suscripciones, sin licencias prémium, sin muros de pago ni funciones bloqueadas.
6. **Código abierto:** Licencia libre/open source clara y verificada.
7. **Privacidad radical (Zero Telemetry):** Sin telemetría, sin analítica, sin recopilación de datos ni seguimiento de usuarios.
8. **Sin cuentas obligatorias:** La aplicación debe funcionar completamente sin iniciar sesión ni crear cuentas.
9. **Sin servidores propios obligatorios:** La aplicación no depende de infraestructura backend propia para operar.
10. **Local-first:** Preferencia estricta por procesamiento y almacenamiento local; cualquier conexión externa (p. ej. letras sincronizadas o clima) será opcional, explícita y transparente.

---

## 2. Reglas de Ejecución del Hito 0

1. **Cero código de aplicación en Hito 0:** No comenzar a programar ni generar proyectos `.csproj`/código fuente durante este hito.
2. **No modificar proyectos externos:** No clonar ni editar repositorios de terceros en el espacio de trabajo.
3. **Propiedad intelectual limpia (Clean-Room):** Prohibido copiar código propietario, recursos binarios, iconos, mascotas o textos registrados de utilidades comerciales de notch u otros proyectos incompatibles.
4. **Integridad de requisitos:** No eliminar requisitos previamente definidos; cualquier ajuste de alcance requiere registro formal en `DECISIONS.md` y aprobación del propietario.
5. **Propiedad exclusiva de documentos durante ejecución paralela:** Ningún par de agentes trabajará simultáneamente sobre el mismo archivo. El Agente 0 asigna propietarios exclusivos por documento y consolida los resultados finales.
6. **Trazabilidad de fuentes:** Toda afirmación fáctica sobre una utilidad comercial de notch, competidores, APIs de Windows o licencias debe registrar su fuente consultada.
7. **Taxonomía epistémica obligatoria:** Todos los documentos técnicos y de investigación deben diferenciar explícitamente:
   - `[HECHO]` — Información verificada en fuente primaria o documentación oficial.
   - `[HIPÓTESIS]` — Inferencia técnica o funcional razonada pendiente de validación empírica en Hito 1+.
   - `[PROPUESTA]` — Decisión de diseño, arquitectura o alcance propuesta para Open Notch.
   - `[NO VERIFICADO]` — Dato sobre el que no existe evidencia pública suficiente (prohibido inventar).
8. **Documentación viva:** `MASTER_PLAN.md` se actualiza tras cada fase o tarea completada.
9. **Inmutabilidad estratégica:** No alterar las decisiones inamovibles sin autorización expresa del propietario.
10. **Puerta de cierre obligatoria (Stop Gate):** No avanzar automáticamente al Hito 1; detenerse al completar Hito 0 y esperar autorización expresa del propietario.

---

## 3. Gobernanza Multiagente

| Agente | Rol | Responsabilidad Principal | Documentos Asignados (Escritura Exclusiva) |
| :--- | :--- | :--- | :--- |
| **Agente 0** | Project Manager | Coordinación, consolidación, trazabilidad, resolución de conflictos y cierre | `MASTER_PLAN.md`, `PROJECT_RULES.md`, `REQUIREMENTS.md`, `FEATURE_MATRIX.md`, `DECISIONS.md`, `RISK_REGISTER.md`, `MILESTONES.md`, `TEST_STRATEGY.md` |
| **Agente 1** | Dynamic Notch UX Research | Investigación funcional de utilidades comerciales de notch y análisis comparativo de alternativas open source | `NOTCH_FUNCTIONAL_RESEARCH.md`, `COMPETITOR_ANALYSIS.md` |
| **Agente 2** | UI/UX Research | Especificación visual, geometría, animaciones, estados, widgets y multimonitor | `UI_UX_SPECIFICATION.md` |
| **Agente 3** | Windows Engineering | Evaluación tecnológica (.NET/WPF/WinUI 3/WinRT/Win32) y arquitectura modular | `TECHNICAL_RESEARCH.md`, `ARCHITECTURE_PROPOSAL.md` |
| **Agente 4** | Security & Privacy | Modelo de amenazas, arquitectura de privacidad y selección de licencia open source | `SECURITY_AND_PRIVACY.md`, `OPEN_SOURCE_LICENSE.md` |
| **Agente 5** | QA Auditor | Auditoría independiente de todos los entregables, detección de contradicciones y control de calidad | `QA_AUDIT_REPORT.md` |

---

## 4. Criterios de Control de Calidad (QA)

Todo hallazgo detectado por el **Agente 5 — QA Auditor** se clasifica obligatoriamente según la siguiente escala:

- **CRÍTICO:** Impide continuar. Incluye contradicciones graves, violación de decisiones inamovibles, decisiones arquitectónicas sin justificación, afirmaciones fabricadas sin evidencia o documentos faltantes/incompletos. **Bloquea el cierre del Hito 0.**
- **ALTO:** Requiere solución antes de pasar al Hito 1. Incluye lagunas de requisitos relevantes, riesgos técnicos clave sin mitigación o dependencias no resueltas.
- **MEDIO:** Debe planificarse e incorporarse al backlog o al Hito 1.
- **BAJO:** Mejora editorial, de claridad o refinamiento opcional.

**Regla de cierre:** El Agente 0 no puede declarar cerrado el Hito 0 mientras exista cualquier hallazgo `CRÍTICO` abierto o una decisión arquitectónica fundamental sin justificación técnica verificada.

---

## 5. Convenciones de Identificadores

- Requisitos: `REQ-FUNC-XXX`, `REQ-NFR-XXX`, `REQ-UX-XXX`, `REQ-PRIV-XXX`, `REQ-EXT-XXX`
- Decisiones de Arquitectura (ADRs): `ADR-XXX`
- Riesgos: `RISK-XXX`
- Hallazgos de QA: `QA-XXX`
