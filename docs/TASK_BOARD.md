# TASK BOARD — OPEN NOTCH

> **Responsable:** Agente 0 — Project Manager  
> **Última actualización:** 2026-12-06  
> **Estados válidos:** `Planificado` · `En desarrollo` · `Implementado` · `Probado` · `Auditado` · `Completado`

| Hito | Tarea | Agente | Dependencias | Estado | Pruebas | Auditoría | Bloqueos |
| :--- | :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| **Hito 0** | Investigación completa y 15 docs obligatorios | Agentes 0–5 | Ninguna | **Completado** | Verificación externa (6 fuentes) | **Aprobado (Pasada 2)** | Ninguno |
| **Hito 1.1** | Repositorio Git, `OpenNotch.sln`, 13+4 proyectos, CPM, CI | Agente 0 + Agente 3 | Hito 0 | **En desarrollo** | Pendiente (`dotnet build`) | Pendiente | Ninguno |
| **Hito 1.2** | Spikes S1–S5 reproducibles (rendimiento, interacción, fullscreen, notif, SMTC/audio/BT/DDC) | Agente 4 + Agente 5 + Agente 7 | Hito 1.1 | **Planificado** | Pendiente (harness `OpenNotch.Spikes`) | Pendiente | Ninguno |
| **Hito 1.3** | Núcleo `PluginSdk`, `Core` (8 estados), `Infrastructure` (EventBus, JSON, SQLite, DPAPI, NetGate), `App` + ArchitectureTests | Agente 3 + Agente 9 | Hito 1.1 | **Planificado** | Pendiente (`xUnit` + `NetArchTest`) | Pendiente | Ninguno |
| **Hito 2** | Dynamic Notch WPF (Docked/Floating/Minimal, `SpringAnimator`, 8 estados, Tab-Safe, Multi-Monitor, Fullscreen, Explorer recovery) | Agente 2 + Agente 5 + Agente 4 | Hito 1 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 3** | Motor de Widgets, widgets básicos, Settings Fluent+Mica (8 secciones), Temas y Perfiles | Agente 2 + Agente 6 | Hito 2 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 4** | Multimedia SMTC, interpolación defensiva, LRCLIB opt-in, Notificaciones + HUD media | Agente 7 + Agente 4 | Hito 3 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 5** | HUDs Windows (Vol/Brillo/Bat/Caps/Layout/WiFi/BT), File Shelf seguro y Portapapeles privado | Agente 4 + Agente 7 + Agente 9 | Hito 4 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 6** | Productividad (Pomodoro, Agua, Tareas/Calendario/ICS, Notas, Quick Math/Divisas, Smart OCR, Clima, Oración, IA local/BYOK) | Agente 6 + Agente 4 | Hito 5 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 7** | Plugins (SDK, ALC + Out-of-Process IPC host), CLI/Named Pipes, Monitor `asInvoker`, Mixer por app y Quick Actions | Agente 8 + Agente 4 + Agente 6 | Hito 6 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 8** | Hardening de Privacidad (`V-01`–`V-08`), Seguridad, Estabilidad, Accesibilidad y Rendimiento | Agente 9 + Agente 10 | Hito 7 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 9** | Experiencia final, Onboarding, coherencia visual con especificación una utilidad comercial de notch y estados vacíos/error | Agente 2 + Agente 1 | Hito 8 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 10** | Pruebas funcionales completas (`FEATURE_MATRIX.md`), integración, regresión y rendimiento final | Agente 10 | Hito 9 | **Planificado** | Pendiente | Pendiente | Ninguno |
| **Hito 11** | Instalador Windows (Inno/Portable/MSIX manifests), compilación Release x64, SHA-256 y Docs públicas | Agente 0 + Agente 9 + Agente 10 | Hito 10 | **Planificado** | Pendiente | Pendiente | Ninguno |
