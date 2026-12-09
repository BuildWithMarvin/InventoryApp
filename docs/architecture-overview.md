# InventoryApp Architecture Overview

A multi-tenant inventory backend for warehouse staff. This is the short version; the detailed technical diagram is in [ARCHITECTURE.md](ARCHITECTURE.md).

```mermaid
flowchart TB
    PDA["Employee PDA browser<br/>React app: planned"]
    ADM["Administrator<br/>no UI yet"]
    ENTRA["Microsoft Entra ID<br/>administrator sign-in"]

    subgraph API["ASP.NET Core Web API (Azure App Service)"]
        AUTH["Authentication and authorization<br/>employees: device + badge + PIN<br/>administrators: Entra token"]
        CTRL["Controllers<br/>HTTP endpoints, DTOs"]
        TC["TenantContext<br/>current tenant per request"]
        EF["Entity Framework Core<br/>tenant filter on every query"]
    end

    DB[("Azure SQL Database")]
    GH["GitHub Actions<br/>build, test, migrate, deploy"]

    PDA -->|"login, requests"| AUTH
    ADM -->|"1. sign in"| ENTRA
    ADM -->|"2. requests with token"| AUTH
    AUTH --> CTRL
    AUTH -.->|"sets tenant"| TC
    CTRL --> EF
    TC -.->|"scopes"| EF
    EF --> DB
    GH -->|"migrations"| DB
    GH -->|"deploy"| API
```

## Components

- **Clients.** Warehouse employees use a browser on a shared PDA. The React frontend is **planned, not built**. Administrators have **no UI yet**; today the admin endpoints are called directly with an Entra token.
- **Microsoft Entra ID.** Signs administrators in. The API only validates the token it issues. Platform Admins manage tenants; Tenant Admins manage one tenant's employees, devices and roles.
- **Authentication and authorization.** One layer in front of every endpoint, with two separate paths. Employees authenticate with an enrolled device, a badge barcode and a PIN. Administrators authenticate with Entra. A token from one path is never valid for the other, and anything unmarked is denied.
- **Controllers.** Handle the HTTP requests and map to and from DTOs. There is **no separate service layer**: controllers use the EF Core context directly, and the business rules live in the domain entities.
- **TenantContext.** Holds the current tenant for the request. It is set only on the server, from the session or the administrator mapping, never from client input.
- **Entity Framework Core.** All database access. Every query is filtered to the current tenant, and writes for another tenant are refused. Administrator requests cannot read or write inventory data at all.
- **Azure SQL Database.** Persistent storage. The schema is designed so the database itself rejects references across tenants.
- **GitHub Actions.** On every push it builds and runs the tests against a real SQL Server. On `main` it also applies the EF Core migrations to Azure SQL and deploys to the Azure App Service.

## What is implemented

| Area | Status |
|---|---|
| Multi-tenancy, employee login (device, badge, PIN), roles and permissions | Implemented and tested |
| Administrator sign-in with Entra and administration endpoints | Implemented; a real Entra token was accepted by the local API, the deployed App Service is not yet verified |
| Products endpoints | Implemented |
| Storage location and stock +/- endpoints | Not built yet |
| React frontend, admin UI | Not started |
| MFA for administrators | Not set up (out of scope for now) |
