# InventoryApp Architecture Overview

```mermaid
flowchart TB
    subgraph Clients
        PDA["PDA browser<br/>(React app, planned)"]
        ADM["Administrator<br/>(Platform Admin / Tenant Admin)"]
    end

    ENTRA["Microsoft Entra ID<br/>app registration, scope access_as_user,<br/>app role Platform.Admin"]

    subgraph API["InventoryApp.Api (ASP.NET Core, Azure App Service)"]
        direction TB

        subgraph AUTH["Authentication and authorization"]
            EJ["EmployeeJwt scheme<br/>signed JWT is only a pointer;<br/>session checked on every request"]
            EN["Entra scheme<br/>RS256, tid, oid, scp<br/>ResolveAdministratorAsync"]
            POL["Policies<br/>inventory permissions, EmployeeSession,<br/>TenantAdmin:*, PlatformAdmin:*,<br/>default deny"]
            RL["Rate limits<br/>login, change-pin, enroll"]
        end

        TC["TenantContext (scoped)<br/>set only server-side:<br/>session or admin mapping"]

        subgraph CTRL["Controllers (DTOs in and out)"]
            AC["AuthController<br/>enroll, login, logout, change-pin"]
            PC["ProductsController"]
            ADC["AdminController<br/>api/admin"]
            PLC["PlatformController<br/>api/platform/tenants"]
            PTC["PlatformTenantController<br/>summary and tenant administrators"]
        end

        subgraph DATA["InventoryDbContext (EF Core)"]
            QF["Tenant query filter"]
            SG["SaveChanges guard"]
            RA["Admin restriction:<br/>no inventory data (D8)"]
        end
    end

    DB[("Azure SQL<br/>every key and FK includes TenantId")]

    PDA -->|"1. enroll: device cookie inv_device<br/>2. login: badge + PIN"| AC
    PDA -->|"Bearer employee token"| EJ
    ADM -->|"sign in"| ENTRA
    ENTRA -->|"Entra access token"| ADM
    ADM -->|"Bearer Entra token"| EN

    EJ --> POL
    EN --> POL
    RL -.-> AC
    EJ --> TC
    EN --> TC
    POL --> CTRL
    TC --> DATA
    CTRL --> DATA
    DATA --> DB

    PC -. "inventory permissions" .-> EJ
    ADC -. "Tenant Admin policies" .-> EN
    PLC -. "Platform policies" .-> EN
    PTC -. "Platform policies" .-> EN

    subgraph CICD["GitHub Actions CI/CD"]
        CI["Build, migration check,<br/>tests on SQL Server 2022"]
        CD["main only: dotnet ef database update,<br/>then deploy to the App Service"]
    end

    CI --> CD
    CD -->|"migrations"| DB
    CD -->|"deploy"| API
```

- Two separate authentication schemes: an employee token never works on admin endpoints, and an Entra token never works on employee endpoints.
- The tenant comes only from `TenantContext`, set server-side from the stored session or the administrator mapping, never from client input. The query filter, the `SaveChanges` guard and the database keys enforce isolation.
- Administrator requests can't see or write inventory data (D8). A Platform Admin only manages tenants and Tenant Admin mappings (D19).
- Dotted lines show which scheme each controller's policies use.
