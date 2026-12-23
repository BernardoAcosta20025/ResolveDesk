# Diseño Arquitectónico y Diagramas (SDD) — ResolveDesk

Alineado directamente con el snapshot de migraciones EF Core 10.0.16 (ResolveDeskDbContextModelSnapshot.cs) sobre PostgreSQL 16.

## 1. Arquitectura en Capas (Clean Architecture)

```mermaid
flowchart TB
    Client[Cliente Web: React + TypeScript + Tailwind]
    API[ResolveDesk.WebAPI: REST + SignalR + JWT/RBAC]
    App[ResolveDesk.Application: Servicios, Interfaces, DTOs]
    Domain[ResolveDesk.Domain: Entidades, Enums, TicketStateMachine]
    Infra[ResolveDesk.Infrastructure: EF Core 10, Repositorios, Storage]
    PG[(PostgreSQL 16)]
    Redis[(Redis Cache)]

    Client -->|HTTPS / JSON / WebSocket| API
    API --> App
    API --> Infra
    App --> Domain
    Infra --> App
    Infra --> Domain
    Infra --> PG
    Infra --> Redis
```

## 2. Diagrama Entidad-Relación (DER Real — PostgreSQL 16)

```mermaid
erDiagram
    users ||--o{ refresh_tokens : "posee (Cascade)"
    users ||--o{ tickets : "solicita RequesterId (Restrict)"
    users |o--o{ tickets : "atiende AssignedAgentId (SetNull)"
    categories ||--o{ tickets : "clasifica (Restrict)"
    sla_policies ||..o{ tickets : "aplica por Priority (logica)"
    tickets ||--o{ ticket_comments : "contiene (Cascade)"
    tickets ||--o{ ticket_attachments : "adjunta (Cascade)"
    tickets ||--o{ ticket_history : "registra (Cascade)"
    users ||--o{ ticket_comments : "escribe AuthorId (Restrict)"
    users ||--o{ ticket_attachments : "sube UploadedById (Restrict)"
    users ||--o{ ticket_history : "ejecuta ChangedById (Restrict)"

    users {
        uuid Id PK
        varchar(150) FullName
        varchar(200) Email
        varchar(200) NormalizedEmail UK "lower(Email)"
        varchar(500) PasswordHash
        int Role
        boolean IsActive
        timestamptz CreatedAtUtc
    }
    refresh_tokens {
        uuid Id PK
        uuid UserId FK
        varchar(500) TokenHash UK
        varchar(500) ReplacedByTokenHash
        timestamptz CreatedAtUtc
        timestamptz ExpiresAtUtc
        timestamptz RevokedAtUtc
    }
    categories {
        int Id PK
        varchar(100) Name
        varchar(100) NormalizedName UK "lower(btrim(Name))"
        varchar(300) Description
        boolean IsActive
    }
    sla_policies {
        int Id PK
        int Priority UK
        int FirstResponseMinutes "CHECK > 0"
        int ResolutionMinutes "CHECK >= FirstResponse"
        boolean IsActive
    }
    tickets {
        uuid Id PK
        varchar(20) Folio UK
        varchar(200) Title
        varchar(4000) Description
        int Status "CHECK 1..6"
        int Priority "CHECK 1..4"
        int CategoryId FK
        uuid RequesterId FK
        uuid AssignedAgentId FK
        timestamptz CreatedAtUtc
        timestamptz FirstResponseAtUtc
        timestamptz ResolvedAtUtc
        timestamptz ClosedAtUtc
        timestamptz SlaDueAtUtc
        timestamptz SlaPausedAtUtc
        boolean IsSlaBreached "default false"
        xid xmin "RowVersion concurrencia"
    }
    ticket_comments {
        uuid Id PK
        uuid TicketId FK
        uuid AuthorId FK
        varchar(3000) Body
        boolean IsInternalNote "default false"
        timestamptz CreatedAtUtc
    }
    ticket_attachments {
        uuid Id PK
        uuid TicketId FK
        uuid UploadedById FK
        varchar(255) FileName
        varchar(100) ContentType
        bigint SizeBytes "CHECK 1..5242880"
        varchar(500) StoragePath UK
        timestamptz UploadedAtUtc
    }
    ticket_history {
        uuid Id PK
        uuid TicketId FK
        uuid ChangedById FK
        varchar(100) FieldName
        varchar(500) OldValue
        varchar(500) NewValue
        timestamptz ChangedAtUtc
    }
    ticket_folio_counters {
        int Year PK "CHECK 2000..9999"
        int LastSequence "CHECK >= 0"
    }
```

## 3. Máquina de Estados del Ticket

```mermaid
stateDiagram-v2
    [*] --> Abierto : CrearTicket (folio TCK-YYYY-XXXX)
    Abierto --> EnProceso : AsignarAgente (Agente o Admin)
    EnProceso --> EsperandoCliente : SolicitarInfoCliente (pausa SLA)
    EsperandoCliente --> EnProceso : ResponderCliente (reanuda SLA)
    EnProceso --> Resuelto : ResolverTicket (detiene SLA)
    Resuelto --> Cerrado : ConfirmarCierre
    Resuelto --> EnProceso : ReabrirTicket (antes de 48 h)
    Cerrado --> [*]
```
