# Wireframes y Arquitectura de Vistas (MVP) — ResolveDesk

Especificación estructural de las 10 vistas responsivas (escritorio 1920x1080 px y móvil 360x800 px) alineada con el SRS (RNF-05) y el esquema real de PostgreSQL 16.

## 1. Mapa de Navegación por Rol

```mermaid
flowchart LR
    Login["V1: Login"] -->|"Auth JWT"| Layout["Layout Maestro (Sidebar + Navbar + SignalR)"]
    Login --> Register["V2: Registro Solicitante"]
    Register --> Login

    Layout --> Profile["V3: Perfil y Clave"]
    Layout --> Inbox["V4: Bandeja de Tickets"]
    Layout --> NewTicket["V5: Crear Ticket"]
    Inbox --> Detail["V6: Detalle de Ticket"]
    NewTicket --> Detail

    Layout -->|"Agente / Admin"| Dashboard["V7: Dashboard KPIs"]
    Layout -->|"Solo Admin"| Categories["V8: Categorías"]
    Layout -->|"Solo Admin"| SlaPolicies["V9: Políticas SLA"]
    Layout -->|"Solo Admin"| Users["V10: Usuarios y Roles"]
```

## 2. Wireframe Estructural del Layout Maestro

| Zona                         | Escritorio (1920x1080 px)                                                                                                                   | Móvil (360x800 px)                                                                     |
| ---------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------- |
| Barra superior (Navbar)      | Nombre/logo ResolveDesk, campana de alertas en tiempo real (SignalR, Sprint 3), indicador de rol y acceso rápido a perfil/cierre de sesión. | Botón hamburguesa para menú lateral, título de vista actual e icono de notificaciones. |
| Navegación lateral (Sidebar) | Fija a la izquierda (240 px); muestra únicamente enlaces permitidos por RBAC (Solicitante, Agente o Admin).                                 | Cajón desplegable (Drawer) oculto por defecto.                                         |
| Área de contenido principal  | Grilla fluida con encabezado de vista, acciones principales, filtros/tablas o paneles divididos.                                            | Columna única apilada verticalmente con scroll horizontal solo en tablas de datos.     |

## 3. Catálogo de las 10 Vistas Responsivas

| ID  | Vista                 | Roles autorizados        | Distribución y componentes principales                                                                                                                                                                                                                                                                                                                    | Requisito / Referencia   |
| --- | --------------------- | ------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------ |
| V1  | Inicio de Sesión      | Público                  | Tarjeta centrada con campos Email y Contraseña, botón Ingresar, alertas de validación y enlace a Registro.                                                                                                                                                                                                                                                | RF-01 (Sprint 2)         |
| V2  | Registro de Cuenta    | Público                  | Tarjeta centrada con Nombre completo, Email y Contraseña; asigna rol Solicitante por defecto.                                                                                                                                                                                                                                                             | RF-01 (Sprint 2)         |
| V3  | Perfil y Credenciales | Todos                    | Panel superior de datos personales y rol; formulario inferior para cambio de contraseña validando clave actual.                                                                                                                                                                                                                                           | RF-03 (Sprint 2)         |
| V4  | Bandeja de Tickets    | Todos (filtrado por rol) | Barra superior de filtros (Estado, Prioridad, Categoría, búsqueda por Folio), tabla paginada (Folio, Título, Estado, Prioridad, SLA, Agente) y botón Nuevo Ticket. En móvil se muestra como lista de tarjetas.                                                                                                                                            | RF-07, RF-09 (Sprint 2)  |
| V5  | Crear Ticket          | Solicitante, Admin       | Formulario en una columna: Título, selector de Categoría activa, selector de Prioridad (1 a 4), Descripción y zona de carga de adjuntos (máx. 5 MB por archivo, PNG/JPG/PDF/TXT/LOG).                                                                                                                                                                     | RF-07, RF-11 (Sprint 2)  |
| V6  | Detalle de Ticket     | Propietario o Staff      | Diseño de dos columnas en escritorio (apilado en móvil). Columna principal: encabezado con Folio y estado, descripción, hilo cronológico con switch Nota Interna (solo Agente/Admin) y lista de adjuntos. Columna lateral: controles de transición de estado, asignación de agente (con alerta 409 en conflicto), fechas SLA y bitácora (ticket_history). | RF-08 a RF-12 (Sprint 2) |
| V7  | Dashboard Gerencial   | Agente, Admin            | Fila superior de tarjetas KPI (Tickets por estado, % Cumplimiento SLA, MTTR), selector de rango de fechas, gráfica de carga por agente y tabla exportable.                                                                                                                                                                                                | RF-17 (Sprint 3)         |
| V8  | Gestión de Categorías | Admin                    | Tabla de categorías (Name, Description, IsActive) con modal o formulario lateral para crear, editar y activar/desactivar.                                                                                                                                                                                                                                 | RF-04 (Sprint 2)         |
| V9  | Políticas SLA         | Admin                    | Tabla editable por prioridad (1 Baja a 4 Crítica) con columnas FirstResponseMinutes, ResolutionMinutes e IsActive, validando resolución mayor o igual a primera respuesta.                                                                                                                                                                                | RF-05 (Sprint 2)         |
| V10 | Usuarios y Roles      | Admin                    | Tabla con filtros por rol/estado, selector para asignar/revocar roles (Solicitante, Agente, Admin) e interruptor IsActive.                                                                                                                                                                                                                                | RF-06 (Sprint 2)         |

## 4. Diseño Visual y Enlace a Figma / Prototipo

- **Estado actual:** Especificación estructural y mapa de navegación versionados en Markdown dentro del repositorio (permite arrancar el cliente React + Tailwind en el Sprint 3 sin bloqueos).
- **Enlace Figma / Stitch AI (opcional):** Pendiente de adjuntar al generar los mockups visuales de alta fidelidad en Sprint 3 (Issue #13).
