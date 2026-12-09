# InventoryApp: multi-tenancy and security refactor, project context

Last updated: 2026-12-06, after Phase 4c. Phases 0 to 4b are on `main` (tip `0c4ef27`), pushed, and the CI/CD pipeline ran successfully (reported by the user). Phase 4c (separation of Platform Admin from operational management) is committed locally on `ft/platform-admin-separation`, **not pushed and not merged**; CI and CD have not run on it. Phase 4b is commit `6005e09`, Phase 4a `3ad849e`, Phase 3 `f0d071d`.
Purpose: a standalone starting context for a new Claude Code session. Read this first, then `CLAUDE.md` (conventions, commands, test rules). `CLAUDE.md` describes how the code works today; this file records **why**, what was **decided by whom**, and **what is left**.

## How to read this document

Every statement about a decision carries one of three labels. Do not promote a lower label to a higher one without asking the user.

| Label | Meaning |
|---|---|
| **CONFIRMED** | The user stated it explicitly. Change it only if the user says so. |
| **ASSUMPTION** | Claude proposed or chose it. The user told Claude to use best practices and reasonable assumptions, and to proceed, but did not confirm the item individually. Implemented where noted. Each can be revisited. |
| **OPEN** | Unresolved, unverified or not yet decided. Do not resolve silently; raise it when it becomes relevant. |

## 1. Project in one paragraph

Proof-of-concept inventory system: ASP.NET Core Web API (`net10.0`, EF Core, SQL Server, Azure SQL in production) used by warehouse staff on shared PDA devices. The former MAUI client was **removed** (2026-11-23) in favour of a React frontend (CONFIRMED earlier; no React code exists yet). The API must stay frontend-agnostic (plain JSON over HTTP). The ongoing work turns the single-tenant, unauthenticated API into a secure, multi-tenant system. Projects: `InventoryApp.Api`, `InventoryApp.Tests`.

## 2. Working agreements with the user (CONFIRMED)

- Work in **small, independently testable phases**. Before each phase, briefly state its scope and intended outcome.
- Ask questions **only** when a decision fundamentally changes the architecture, has significant security implications, is hard to reverse, or needs a business decision that cannot reasonably be inferred. Otherwise decide on best practice, document the assumption briefly, and continue. No long lists of open questions.
- **Commit locally at the end of each phase** (explicitly confirmed). **Never push or merge without the user's approval.** The user asked for pushes explicitly after Phases 1, 2 and 3; do not assume standing permission.
- Do not invent decisions or silently resolve open questions (this document's own rule).
- Preserve existing functionality where possible; avoid unnecessary abstractions and overengineering.
- **Keep this document in step with the code.** After every phase or significant task, review and update it so it shows the *verified* state, not the intended one: only implemented functionality is marked done; decisions, implementation, test verification and open issues are kept apart; tests are recorded as *existing*, *executed* (with result and environment) or neither, never as passing because they exist; an open issue is removed only after the implementation or decision is verified complete; confirmed decisions and their rationale are preserved, not silently changed; anything that could not be verified (Azure, GitHub Actions, production) is said so; the completion report ends with a short summary of the documentation changes. Documentation maintenance never changes decisions, deploys, resets databases, merges or pushes.
- Commit messages end with the attribution line `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>` (from the session's configuration).

## 3. Original requirements (CONFIRMED)

**Two authentication mechanisms.**
- *Warehouse employees:* shared PDAs; device identified by barcode; employee identified by personal badge barcode; optional employee PIN; backend-managed sessions; signed JWT access tokens; server-side session validation and revocation.
- *Administrators and IT:* Microsoft Entra ID; role-based authorization; Entra for privileged administrative operations.
- Employees do not necessarily have Entra accounts.

**Multi-tenancy from the start.** `Tenant` entity; employees, devices, products, roles and sessions belong to a tenant; strict isolation at database and API level; **never trust a TenantId (or EmployeeId) from the client**; tenant-specific role assignments and permissions; database constraints that prevent cross-tenant references.

**Separation of concerns:** authentication, tenant resolution, employee identification, role-based authorization and device authentication are separate. Employee roles live in the InventoryApp database; Entra manages privileged admin identities, not warehouse employees.

**Security:** derive employee identity from the validated session token; validate device identity; session expiry and revocation; brute-force protection for PINs; PINs hashed with a suitable algorithm; every protected endpoint enforces authorization; no insecure direct object references or cross-tenant access.

## 4. Confirmed decisions (CONFIRMED)

| # | Decision |
|---|---|
| D1 | `Product` key is the composite `(TenantId, InternalBarcode)`. Preserve the existing URL structure (routes still use only the barcode). |
| D2 | A device has a public `DeviceCode` and a separate high-entropy secret. Only a secure hash of the secret is stored. The device barcode is **never** authentication by itself. |
| D3 | PIN policy is a per-tenant `RequirePin` setting. If on, every employee must use a PIN. PIN verification is enforced server-side. |
| D4 | Sessions: 30-minute idle timeout, 12-hour absolute lifetime, revocable immediately. |
| D5 | The Azure SQL database holds no relevant application data (the user checked it). The old schema is disposable; no backfill/data-preservation logic; the database is initialised by the new EF Core migrations; the existing integration test setup is kept; the complete migration process must be tested against SQL Server before deployment. |
| D6 | Separate **Platform Admin** and **Tenant Admin** roles, both authenticating through Microsoft Entra ID. Platform Admins manage the platform and tenants; Tenant Admins manage only their own tenant. |
| D7 | Entra: a single directory for the platform; external Tenant Admins are invited as B2B guest users. A multi-tenant app registration may be considered later. |
| D8 | Platform Admins may manage devices, employees and sessions inside tenants (support). They must **never** access inventory data (products, stock). **Narrowed by D19 (2026-12-06):** the support clause no longer applies; a Platform Admin no longer manages devices, employees or sessions. |
| D9 | One active employee session per device; a new badge login revokes the previous session on that device. |
| D10 | The PDA client is a browser React app. A DeviceSecret must **not** be stored in browser-accessible storage or exposed in client-side code. Device identification and employee authentication stay separate concerns. (Claude was asked to propose the mechanism; see A3.) |
| D11 | PINs are six digits. A Tenant Admin sets the initial PIN; employees can change their own later. Only a secure hash is stored; protect against repeated failed attempts. |
| D12 | Every new tenant gets three default roles: **TenantAdmin** (full administrative control of the tenant: employee management, role assignments, permissions, tenant settings), **WarehouseManager** (manages products, storage locations, inventory, stock adjustments; cannot manage employees, roles or permissions), **WarehouseEmployee** (day-to-day warehouse operations according to assigned permissions). **Only TenantAdmin may manage employees, roles and permissions.** PlatformAdmin is a separate platform-wide role. |
| D13 | Do not manually delete or reset the Azure database. Assess whether the migration history needs re-baselining; prefer a controlled, migration-based approach. If a manual Azure operation ever becomes absolutely necessary, explain why and wait for approval. |
| D14 | Branching: `refactor/use-dtos` was to be inspected and verified (done: DTOs complete, tests pass), then **the user** merges it into `main`, then a new feature branch is created from the updated `main`. Nothing is merged or pushed without approval. (See A12 and O1 for what actually happened; the user has since put everything on `main` themselves.) |
| D15 | Swagger is disabled in Production and enabled in Development. It never replaces authentication and authorization. **Implemented in Phase 4b** (`Program.cs`; tested for Development, Production and Staging). |
| D16 | The MAUI client is gone (removed 2026-11-23); keep the API frontend-agnostic; ask before assuming the React stack or location. |
| D17 | Two separate authentication schemes: `EmployeeJwt` (badge and PIN) and `Entra` (Platform Admins and Tenant Admins). An employee token never grants admin access and an Entra token never grants employee access. (Stated by the user for Phase 4a; the former scheme name `Employee` was renamed.) |
| D18 | TenantAdmin authorization is "Option 2": a database mapping links the Entra identity to one tenant and references the existing Admin-scope `TenantAdmin` role; admin permissions come from the existing permission catalog and role-permission rows; the mapping has `IsActive`, which is checked on every request. The identity key is `(tid, oid)`, never `sub`. Platform Admin has a separate, explicit permission set and never reaches inventory data (D8), enforced technically. |
| D19 | **Platform Admins have no operational access, not even indirectly** (stated by the user 2026-12-06). They create and manage tenants and assign or revoke Tenant Admins; they have no access to employee, device, enrollment, PIN, session or inventory management. Tenant Admins manage those within their mapped tenant. Supersedes the support clause of D8 and assumption A2. |
| D20 | **An identity is never Platform Admin and Tenant Admin at once.** If both are detected (the Platform Admin role plus an *active* Tenant Admin mapping), the API answers 403; the mapping is not silently ignored. Inactive mappings do not trigger it. Self-mapping and self-activation answer 409. (User, 2026-12-06.) |
| D21 | A Platform Admin can restore a tenant's administrative access by assigning a new Tenant Admin, and by nothing operational. (User, 2026-12-06.) |

## 5. Assumptions adopted under delegation (ASSUMPTION)

Claude made or proposed these; the user said to use best practices and proceed. "Impl." says whether the code reflects it today.

| # | Assumption | Impl. |
|---|---|---|
| A1 | The `TenantAdmin` role has **admin scope** and is held by Entra identities only, never by badge employees. Admin-scope permissions are never usable with a badge login. It holds all admin permissions and no inventory permissions. | Role and DB constraints: yes. Entra side: yes since Phase 4a (the `TenantAdmin` mapping references the role; executed tests only with a locally signed token, O5) |
| A2 | **Superseded by D19 (Phase 4c).** Was: reading of D8 against D12 where a Platform Admin may manage employees (including role assignment and PIN reset) but not edit role definitions. Now a Platform Admin manages no employees at all. | Removed in 4c. History: yes since 4b: `PlatformPermissions` has no role-definition permission and `/api/platform/tenants/{id}/…` has no role endpoint (tested); a Platform Admin manages employees, roles of employees and PINs |
| A3 | Device authentication for a browser PDA: the device credential is a server-issued random 256-bit token delivered **only as an HttpOnly, Secure, SameSite=Strict cookie** (`inv_device`, Path `/api/auth`, 400 days). Only its SHA-256 is stored. Enrollment is a one-time 130-bit code (24 h) redeemed at `POST /api/auth/enroll`. | Yes |
| A4 | **The React app and the API are served from the same site** (preferably same origin), because A3 needs it; this also removes the need for CORS. | Not decided. See O2 |
| A5 | The employee access token is kept **in memory only** by the client (a page reload means scanning the badge again). | Client does not exist |
| A6 | Default permission sets: WarehouseManager has all inventory permissions; WarehouseEmployee has `Products.Read`, `Locations.Read`, `Stock.Read`, `Stock.Adjust`. Consequence: a WarehouseEmployee **cannot create products**, so "create a product when a scanned barcode is unknown" is manager-only. | Yes |
| A7 | An admin-set PIN is flagged `MustChangePin`; until replaced, an employee can only call `logout` and `change-pin`. Changing the PIN ends the employee's other sessions. | Yes |
| A8 | PIN rules: 5 wrong attempts lock the employee for 15 minutes; a locked-out employee gets HTTP 423 with `Retry-After` (disclosed on purpose, since the caller already holds an enrolled device); BCrypt work factor 12; a supplied PIN is ignored if the tenant does not require one; an employee without a PIN cannot log in where a PIN is required; `change-pin` needs the current PIN only if one exists and counts wrong attempts like a login. | Yes |
| A9 | All refusals at login look identical (401), except `pin_required` and the lockout. A dummy BCrypt check equalises timing for unknown badges. | Yes |
| A10 | Rate limits per client IP (fixed window): login and change-pin 30/min, enroll 5/min. They are flood control; the lockout is the real PIN defence. The IP comes from `X-Forwarded-For` (all proxies trusted, as on App Service). | Yes |
| A11 | Token design: HS256 with a symmetric key from `Auth:SigningKey` (min. 32 characters, app refuses to start otherwise); claims `sub`, `inv_tenant`, `sid`, `did`; `exp` equals the session's absolute end; no refresh tokens; permissions are read from the database on every request, never stored in the token; `LastSeenAt` is updated at most once a minute. The tenant claim is named `inv_tenant` to avoid confusion with Entra's `tid`. | Yes |
| A12 | **Deviation from D14:** `ft/multi-tenancy` was created from the **tip of `refactor/use-dtos`**, not from an updated `main`, because the merge had not happened. | Done; `main` now equals the tip of `ft/multi-tenancy` (O1 resolved) |
| A13 | One feature branch (`ft/multi-tenancy`) with one commit per phase; merged to `main` only at the end. | Yes; merged (the user brought the work onto `main`) |
| A14 | Migration strategy: keep the existing migration history (no re-baseline, no squash) and add one explicit **reset migration** (`MultiTenantSchema`) that drops the four old tables and creates the new schema; `Down` is deliberately unsupported; no row-count guard. Later phases add normal additive migrations. No manual Azure operation is needed. | Yes |
| A15 | Employees are deactivated, never deleted (composite FKs to `Employee` use `NoAction`, because SQL Server cannot null one column of a composite FK). A role that is in use cannot be deleted. | Yes |
| A16 | Planned Entra design (Phase 4/5): Entra app role `Platform.Admin` (a `Tenant.Admin` app role was planned and dropped, see A18); a `TenantAdmin` table `(TenantId, EntraObjectId, ...)` links a Tenant Admin to a tenant; admin endpoints under `/api/admin`; for tenant-scoped admin routes the route's tenant id is a *selector* that is authorized first and only then bound to `TenantContext`; enabling `RequirePin` is rejected while active employees lack a PIN; the first Platform Admin is assigned in the Entra portal (no database seed). | Yes since 4b: scheme, mapping table, management endpoints, route-tenant selector bound only after authorization (A21), `RequirePin` guard (A23); Platform Admin via app role (the `Tenant.Admin` app role is not used, see A18) |
| A17 | Employee creation was closed behind the placeholder policy `AdminOnly` until the Entra scheme existed. | Resolved in 4b: `POST /api/employees` and `EmployeesController` are gone; employees are created at `POST /api/admin/employees` (Tenant Admin) or `POST /api/platform/tenants/{id}/employees` (Platform Admin). `AdminOnly` was removed. |
| A18 | **Phase 4a choices.** (a) A Platform Admin is a validated token carrying the app role `Entra:PlatformAdminRole` (default `Platform.Admin`); there is no database row, so removing the app role in Entra applies when the token expires (about an hour). A Tenant Admin never relies on a claim: the mapping row is the only authority, so the `Tenant.Admin` app role is **not** required. (b) The token must carry the delegated scope `Entra:RequiredScope` (default `access_as_user`), which rejects app-only tokens. (c) Invalid token, wrong directory or malformed `tid`/`oid` is 401; a valid Entra user without an active mapping or tenant is signed in but unauthorized, 403; a database failure is 503 with `Retry-After`. (d) D8 is enforced with `TenantContext.RestrictToAdministration()` plus `IInventoryData` query filters and a write guard, not with a second DbContext (two contexts would make every `dotnet ef` command ambiguous without `--context`, including the CI/CD ones). (e) With no `Entra` settings the app starts and rejects every Entra token; partial or malformed settings stop startup. | Yes |
| A19 | Platform permissions (`PlatformPermissions`): since Phase 4c only `Platform.Tenants.Read` and `Platform.Tenants.Manage`. `Platform.Devices.Manage`, `Platform.Employees.Manage` and `Platform.Sessions.Revoke` existed in 4a/4b and were removed (D19). No inventory and no role-definition permission. Tenant Admin permissions are the Admin-scope catalog. | Yes |
| A20 | Read-only admin endpoints exist so the policies can be exercised: `GET /api/admin/me`, `GET /api/admin/tenant` (`Tenant.Settings`), `GET /api/platform/tenants`. (Phase 4a also kept `POST /api/employees` on a deny-all `AdminOnly` policy; both were removed in 4b, see A17.) | Yes |
| A21 | **Routes (Phase 4b, narrowed by Phase 4c).** Tenant Admin: `/api/admin/…` (tenant from the Entra mapping). Platform Admin: `/api/platform/tenants` (list, create, rename, activate, deactivate) and `/api/platform/tenants/{tenantId}` (tenant summary) with `…/administrators` (list, add, activate, deactivate). Since 4c a Platform Admin has no route for devices, employees, sessions or the PIN setting; those paths were removed, not denied, so a request to one is answered 401 by the fallback policy (A26). The route's `tenantId` is only a *selector*: the action filter `BindRouteTenantAttribute` runs after the Platform policy has authorized the caller, checks that the tenant exists (404) and only then binds it. It binds nothing for a non-administrator request and, as a fail-closed guard, refuses (403) a request that already has a tenant. Actions never take a `tenantId` parameter (guardrail test). The 4b rule that a dual identity is bound to its mapped tenant (409 elsewhere) is **replaced by D20**: such an identity gets 403 everywhere. | Yes |
| A22 | **The roles API manages Inventory roles only** (`/api/admin/roles`, `/permissions`; TenantAdmin permission `Roles.Manage`). Admin roles, including the system role `TenantAdmin`, are listed but read-only (409). Reason: an administrator holding only `Roles.Manage` could otherwise grant itself more admin permissions. Deleting a role in use by employees is 409. A Platform Admin has no role endpoint (A2). | Yes |
| A23 | **Invariant: `RequirePin` implies every active employee has a PIN.** Enforced when switching the requirement on (409 with the number of employees without a PIN), when creating an employee (an initial PIN is required, 400) and when activating one (409). Not race-free: an employee created in the same instant as the switch can slip through; that employee then simply cannot log in until given a PIN (`pin_required`). | Yes |
| A24 | A PIN set by a Tenant Admin (at creation or `PUT /api/admin/employees/{id}/pin`; no longer by a Platform Admin since 4c) is a `MustChangePin` PIN, clears a lockout and ends every session of the employee. Deactivating an employee or a device, and re-issuing an enrollment code, also revoke the affected sessions at once (reasons are stored). Deactivating a tenant needs no revocation: every request already checks the tenant. | Yes |
| A25 | **How the first Tenant Admin comes to exist:** a Platform Admin maps an Entra object id to the tenant's `TenantAdmin` role (`POST /api/platform/tenants/{id}/administrators`, list, activate, deactivate; permission `Platform.Tenants.Manage`). The directory is the configured `Entra:TenantId` (D7); the endpoint refuses (409) when Entra is not configured and when the identity already administers any tenant (checked across tenants without saying which). The invite-then-claim flow is not built. Since 4c the target may not be the caller's own object id (409), and a caller can't activate their own row (409); this recovery path is D21. | Yes |
| A26 | Conflicts are 409 (duplicate badge, tenant name, role name, administrator identity, concurrent change via row version), bad input 400, an object of another tenant 404 (indistinguishable from a missing one). Problem responses carry no secrets: neither a badge, a PIN, a hash nor an enrollment code is ever returned except the plain enrollment code once, when it is issued. A route that matches no endpoint answers 401 (fallback policy, fail closed), not 404. | Yes |
| A27 | **Phase 4c: dual identity is decided per request, not at write time.** The Platform Admin role lives only in the token, so the server can't know when mapping an object id whether that person holds it (that would need Microsoft Graph). The 403 in `ResolveAdministratorAsync` is therefore the authority; the 409 on self-mapping and self-activation only closes the direct path. A row that exists before the role is granted needs no migration or cleanup: the identity is refused from its next request. | Yes |
| A28 | **An inactive mapping does not count as a dual identity** (user decision 2026-12-06), so a Platform Admin who was once mapped can still sign in after the mapping is deactivated. An active mapping counts even when its tenant is inactive. | Yes |
| A29 | The refusal of a dual identity is a 403 with no claims, not a 401 or 409; the log line names the mapping's tenant id, never the object id. | Yes |

## 6. Open issues (OPEN)

| # | Issue |
|---|---|
| O1 | **Resolved (2026-11-23).** `main`, `origin/main` and `origin/ft/multi-tenancy` all point at `0c4ef27`; the DTO work and the refactor are on `main`. How the merge was done (PR or direct) was not observed. Stale branches remain (`refactor/use-dtos`, `ft/multi-tenancy`, `ft/unit-tests`, `ft/sql-server-integration-tests`, `refactor/unit-tests`, `refactor/encapsulation`); cleaning them up is the user's call. |
| O2 | **Same-site hosting for the React app (A4) is not decided.** If React must live on another site, SameSite=Strict cookies will not be sent and the device-authentication design (A3) has to change. Custom domain, same App Service, or a proxy are the options. |
| O3 | **Largely resolved.** The user reports that the pipeline on `main` succeeded (build, tests on SQL Server 2022, "Verify EF Core migrations", migration, deploy). Claude did not see the run (`gh` is not installed locally), so the test count and per-step results are unverified. CI for the intermediate pushes was never checked. |
| O4 | The successful pipeline implies that CD applied all migrations (including the irreversible reset `MultiTenantSchema`) to Azure SQL and deployed. Claude has no Azure access and did not verify the database state, the migration history or that the app starts there. The deployed app needs `Auth:SigningKey` (O6) and a connection string; whether they are set in Azure is unverified. The window between migration and deployment (old API on the new schema) was accepted for a PoC with no clients; not explicitly confirmed. |
| O5 | Entra, remaining after Phase 4a: the **app registration itself** (client id, exposed API with scope `access_as_user`, `accessTokenAcceptedVersion` = 2, app role `Platform.Admin`, assigning it, inviting B2B guests), and the invite-then-claim flow for Tenant Admins (rows are created by a Platform Admin with the object id, A25). **Verified 2026-12-10:** the user created the app registration (v2 tokens, scope `access_as_user`, app role `Platform.Admin`, role assigned, Azure CLI pre-authorized). A real token from the directory, fetched with `az account get-access-token`, was accepted by the API running locally: `GET /api/platform/tenants` returned 200 (claims `ver` 2.0, `scp` access_as_user, `roles` Platform.Admin). Method: `az login --tenant <directory id> --allow-no-subscriptions`, then `az account get-access-token --scope api://<client id>/access_as_user` and a curl call with the bearer token (the IDs are in the Azure portal, not in the repo). **Not verified:** the deployed App Service (whether `Entra__TenantId`, `Entra__ClientId`, `Auth__SigningKey` and the connection string are set there), a Tenant Admin sign-in, a signed-in user without the role (403), B2B guests. |
| O6 | Signing-key management in Azure (Key Vault reference vs app setting) and rotation (a key change ends all sessions). |
| O7 | `Program.cs` runs `Migrate()` at startup, so the app's database login needs DDL rights. Whether to separate a migration identity is undecided. |
| O8 | A1, A6 (A2 is superseded by D19) (the exact meaning of the TenantAdmin role, Platform Admin's reach over role definitions, and the default permission sets) have not been confirmed individually. |
| O9 | The API still lacks endpoints for storage locations and stock (the permissions exist in the catalog; the old "stock +/-" feature has no endpoint). Devices, employees, roles, sessions and administrators have endpoints since 4b. |
| O10 | Residual risks: a burst of parallel PIN guesses before the lockout lands is bounded only by the rate limit; the in-process rate limiter is per instance; `EmployeeSession` rows are never purged. |
| O11 | The React frontend does not exist (stack and location unknown). The MAUI client was removed because it no longer matched the API. |
| O12 | `README.md` and `CLAUDE.md` were updated on 2026-11-23 for the merge into `main`. They must be updated again after Phase 5. |
| O13 | Production role values were never inspected (no access); treated as moot under D5. If real roles existed, nothing carries over: the old `Employee.Role` column was dropped. |
| O14 | **Two accounts of one person.** D20 only sees one identity. A person holding a Platform Admin account and a separate Tenant Admin account in the same directory is not detected; closing it needs an organizational rule or a Graph check. |
| O15 | **Platform Admin revocation lag.** The role lives only in the token (A18), so removing the app role applies when the token expires (about an hour). A Tenant Admin can be cut off at once by deactivating the mapping. |
| O16 | **Package warnings.** `System.Security.Cryptography.Pkcs` 9.0.11 (a transitive package) has known vulnerabilities (NU1902 moderate, NU1903 high) in both projects. Not assessed or fixed. |
| O17 | The two fail-closed guards added in 4c (`BindRouteTenantAttribute` and `PlatformController.CreateTenant` refuse a request that already has a tenant) are unreachable through the pipeline; no test covers them (a mutation check removing either one changed no result). |

## 7. Target architecture and what exists

### 7.1 Data model (implemented, migrations 4 to 6)

Every tenant-owned entity implements `ITenantOwned` (has `TenantId`). Every key and foreign key includes `TenantId`, so the **database itself** rejects cross-tenant references. `Employee`, `StorageLocation`, `Role` and `Device` expose `(TenantId, Id)` as alternate key for this.

| Entity | Notes |
|---|---|
| `Tenant` | Id, Name (unique), IsActive, RequirePin. Not tenant-filtered. |
| `Employee` | Unique `(TenantId, BadgeBarcode)`; IsActive; PinHash (BCrypt), MustChangePin, FailedPinAttempts, LockoutEnd; `RowVersion` (concurrency-safe PIN failure counting). |
| `Role`, `RolePermission`, `EmployeeRole` | Per tenant. A role has an immutable **scope** (Inventory or Admin) and may only hold permissions of that scope. `EmployeeRole` references `(TenantId, RoleId, RoleScope)` and a check constraint fixes `RoleScope = 0` (Inventory): the database refuses admin roles for employees. Unique role name per tenant. |
| `Device` | Public `DeviceCode` (globally unique, 10 chars), `CredentialHash`, enrollment code hash and expiry, IsActive, `RowVersion`. |
| `EmployeeSession` | Guid Id; employee, device, CreatedAt, LastSeenAt, ExpiresAt, RevokedAt/RevokedReason. **Unique filtered index** on `DeviceId` where `RevokedAt IS NULL`: one active session per device. |
| `Product` | Composite PK `(TenantId, InternalBarcode)`; `RowVersion` concurrency token (unchanged behaviour). |
| `StorageLocation`, `ProductStock` | Unique `(TenantId, Barcode)` and `(TenantId, ProductInternalBarcode, StorageLocationId)`. |

### 7.2 Tenant isolation at the API level

`TenantContext` (scoped) holds the request's tenant. It is set only from validated credentials: the device at login/enroll, or the stored session during token validation. `InventoryDbContext` applies a global query filter on every tenant-owned entity (no tenant set means no rows, fail closed) and a `SaveChanges` guard that refuses writes for any other tenant and any change of an entity's tenant. `IgnoreQueryFilters()` is used only on the pre-tenant lookups (device by code, enrollment code, session by id).

### 7.3 Warehouse employee authentication (implemented)

1. **Enroll.** An admin creates a `Device` and a one-time enrollment code. `POST /api/auth/enroll` redeems it and sets the credential cookie (A3). Issuing a new code immediately invalidates the old cookie.
2. **Login.** `POST /api/auth/login` `{deviceCode, badgeBarcode, pin?}` plus the cookie. Order: device (code plus cookie) then tenant (from the device) then employee (badge, PIN if required, lockout) then session (previous session on the device revoked, in a transaction) then JWT.
3. **Every request.** `EmployeeAuthentication.ValidateSessionAsync` loads the session and checks: not revoked, within idle and absolute limits, employee/device/tenant active, token claims match the stored session. It then sets `TenantContext` and adds the employee's permissions from the database as claims. A revocation, deactivation or role change applies on the next request.
4. **Authorization.** One policy per inventory permission (`[Authorize(Policy = Permissions.X)]`), `Policies.EmployeeSession`, `Policies.AdminOnly` (placeholder), `[AllowAnonymous]` only on `enroll` and `login`, plus a default-deny fallback policy. `EndpointGuardrailTests` fails on unmarked actions or new anonymous endpoints.
5. Other endpoints: `POST /api/auth/logout`, `POST /api/auth/change-pin`.

### 7.4 Administrator authentication (Phase 4a: implemented and tested with a locally signed Entra-style token; a real Platform Admin token was accepted by the local API on 2026-12-10, see O5)

Implemented: `Security/EntraAuthentication.cs`, `EntraOptions`, `AdminPolicies`, `PlatformPermissions`, `Models/TenantAdmin.cs` (migration `AddTenantAdmins`), `AdminController`, `PlatformController`; see `CLAUDE.md` for the flow. Phase 4b added the management endpoints (A21 to A26). Shared logic for devices, employees, sessions and the PIN setting is in the abstract `TenantManagementController` (not an endpoint; it works on the tenant of the request scope and never sees a tenant id) and is used only by `AdminController` (Tenant Admin, plus roles). Since Phase 4c `PlatformTenantController` (Platform Admin inside a tenant: the summary and the tenant administrators) no longer derives from it, and `PlatformController` holds the tenant-level endpoints. Phase 4c also added the dual-identity refusal (D20) to `ResolveAdministratorAsync`.

### 7.5 Other design facts

Controllers take `InventoryDbContext` directly (no service/repository layer); DTOs are records in `Dtos/`; responses never contain `BadgeBarcode`; requests never contain `EmployeeId` or `TenantId`; the employee of a write is `User.GetEmployeeId()`.

## 8. Role definitions (D12 plus A1/A6)

Permission catalog (`Security/Permissions.cs`). **Inventory scope** (badge employees): `Products.Read`, `Products.Write`, `Locations.Read`, `Locations.Manage`, `Stock.Read`, `Stock.Adjust`. **Admin scope** (Entra only): `Employees.Manage`, `Roles.Manage`, `Devices.Manage`, `Sessions.Revoke`, `Tenant.Settings`.

| Role (per tenant) | Scope | Permissions | Notes |
|---|---|---|---|
| `TenantAdmin` | Admin | all admin permissions | System role: not editable, not deletable (D12, A1). |
| `WarehouseManager` | Inventory | all inventory permissions | Editable. |
| `WarehouseEmployee` | Inventory | `Products.Read`, `Locations.Read`, `Stock.Read`, `Stock.Adjust` | Editable (A6). |
| Platform Admin | n/a | not a database role; Entra app role `Platform.Admin`; permissions `Platform.Tenants.Read` and `Platform.Tenants.Manage` only | Reach per D8 and D19: tenants and Tenant Admin mappings, nothing operational. |

## 9. Security requirements and where they are met

| Requirement | Status |
|---|---|
| Never trust client TenantId/EmployeeId | Implemented and tested (tenant from device/session; employee from session; extra fields in bodies ignored). |
| Derive identity from validated session token | Implemented. |
| Validate device identity | Implemented (cookie credential, hashed; public code only identifies). |
| Session expiry and immediate revocation | Implemented (per-request database check). |
| PIN brute-force protection | Implemented (lockout, concurrency-safe counter, rate limit); residual risk in O10. |
| PIN hashing | Implemented (BCrypt). |
| All protected endpoints enforce authorization | Implemented for both schemes (employee policies and fallback, administrator policies, guardrail tests). Executed locally and, per the user, green in CI on `main` (O3). |
| No IDOR / cross-tenant access | Implemented at query, write and database-constraint level; tests cover each. |
| Entra ID for privileged operations | **Implemented (4a, 4b, 4c):** token validation, mapping, policies and the management endpoints; since 4c Platform Admin has no operational permission and nobody is both Platform and Tenant Admin (D19, D20); tested with locally signed tokens, and since 2026-12-10 a real Platform Admin token from the registered app was accepted by the local API (O5). Not yet checked on the deployed App Service. |
| Swagger off in Production | Implemented (4b) and tested. |

## 10. Database and migration strategy

- Migrations in order: `InitialCreate`, `UpdateInventoryModel`, `AdjustProductPricePrecision` (all pre-existing), then this work's `MultiTenantSchema` (the **reset**: drops the old tables, creates the multi-tenant schema, no `Down`), `AddRolesAndPins`, `AddDevicesAndSessions`, `AddTenantAdmins` (additive; Phase 4b changed no model, so it has no migration).
- Production (Azure): before the merge the database had only `InitialCreate`. CD runs `dotnet ef database update --connection …` before deploying; the successful run implies the six newer migrations were applied (not verified directly, O4).
- A design-time factory (`InventoryDbContextFactory`) means the EF tools never execute `Program.cs` (which would run `Migrate()` against whatever connection the machine resolves). **Always pass `--connection` to `database update`.**
- Testing of the migration path (D5): `MigrationTests` migrate an empty database and each older schema state (with rows) to the latest and assert no pending model changes; the CI step "Verify EF Core migrations" runs the same command as CD on a scratch database; `dotnet ef migrations has-pending-model-changes` runs in CI. Each phase that changes the model must ship its migration.

## 11. Testing strategy and environment

- **Phase 4c (2026-12-06): 462 tests exist** (141 of them unit tests). **Executed** locally against SQL Server 2019 in Docker: all 462 passed, and `dotnet ef migrations has-pending-model-changes` (dotnet-ef 10.0.11) reported no pending model changes. Eight mutation checks (Phase 4c): removing the dual-identity check, widening it to inactive mappings, removing the self-mapping check, removing the self-activation check, re-adding an operational Platform permission and re-adding an operational Platform route each made tests fail; removing the two fail-closed guards (O17) did not. **Not executed:** GitHub Actions on this branch, the CI step "Verify EF Core migrations" as such (the `MigrationTests` ran inside the 462), anything against a real Entra directory or Azure. Phase 4c removed the Platform tests for devices, employees, sessions and the PIN setting from `AdministrationTests` and rewrote two dual-identity tests; it added `PlatformSeparationTests` (HTTP) and `Unit/PlatformSeparationGuardrailTests` (permissions, policies, exact Platform route list, no shared base controller).
- **Earlier counts:** 411 tests existed at Phase 4b (313 at `3ad849e`, 223 at `f0d071d`). **Executed** locally on 2026-11-12 against SQL Server 2019 in Docker: all 411 passed. **GitHub Actions** (SQL Server 2022) on `main`: the user reports the pipeline succeeded; Claude did not see the run (O3). **Not executed:** against a real Entra directory; Azure SQL only through CD (O4). Phase 4b added 102 and removed the 4 direct `EmployeesControllerTests` (replaced by HTTP tests): `AdministrationTests` (every admin and platform endpoint refuses no token, an employee token, an administrator without the permission and, for tenant endpoints, a Platform Admin; effects on devices, employees, PINs, roles, sessions, tenants and administrators; other-tenant objects are 404 and untouched; the dual-identity case), Swagger tests in `ApiStartupTests`, two new guardrail tests (`BindRouteTenant` on every platform tenant route, no action takes a `tenantId` parameter). Mutation checks confirmed in earlier phases that tests fail when session revocation, the device-cookie check, the PIN-failure retry or an `[Authorize]` attribute is removed; for Phase 4a also when `RestrictToAdministration`, the mapping `IsActive` check, the `tid` check, the claim stripping, the inventory read filter, the inventory write guard or the scope check is removed; for Phase 4b, they confirmed that tests fail when the `RequirePin` guard, the session revocation on a PIN reset, the Inventory-only restriction of role changes, the refusal of a dual identity outside its tenant or the Development-only Swagger condition is removed. Removing the application-level duplicate check for a tenant administrator identity does not fail a test because the unique index and the `DbUpdateException` handler give the same 409 (defence in depth).
- Layers: unit tests (domain, hashing, credentials, guardrail); direct controller tests (`.AsEmployee(id)` supplies the user); tenant-isolation tests (queries, write guard, controllers, raw SQL against database constraints, each with a positive control); HTTP tests through the real pipeline (`ApiTestBase`, `ApiFactory`, `FakeTimeProvider`) for enrollment, login, PIN, sessions, forged tokens, authorization, rate limits.
- Integration tests need SQL Server: local Docker container `mssql_db` (SQL Server 2019, `localhost,1433`; start it with `docker start mssql_db`); connection comes from `InventoryApp.Tests/local.runsettings` (gitignored; **never print its password**). CI uses SQL Server 2022.
- `dotnet-ef`: the global tool on this machine is an 11.0 preview; CD pins 10.0.11. Use 10.0.11, e.g. `dotnet tool install dotnet-ef --version 10.0.11 --tool-path <dir>`.
- Test scratch databases (`MigrationTest_*`, `MigrationScratch`) must not be left behind; the migration tests delete theirs.
- To run the API itself: set `Auth:SigningKey` (`dotnet user-secrets set "Auth:SigningKey" "<32+ chars>" --project ./InventoryApp.Api`) and a connection string.

## 12. Git status (as of 2026-12-06)

- Current branch: `main`, in sync with `origin/main` (`0c4ef27`), clean. `origin/ft/multi-tenancy` is at the same commit. Everything up to the README/comment cleanup is pushed.
- Commits on this work, in order: `6904479` Phase 0 (test infrastructure), `c22eaf4` (user's commit removing `backend-pipeline.yml.save`), `b6c4ca0` Phase 1 (tenant schema), `afc57f1` Phase 2 (roles, PINs), `f0d071d` Phase 3 (device enrollment, login, sessions), `d2fbc2f` this document, `3ad849e` Phase 4a (Entra administrator authentication and authorization), `6005e09` Phase 4b (administration endpoints).
- After Phase 4b: `4621063` docs for 4b, `e292fdc` README rationale (MAUI to React), `ab45a31`, `0c4ef27` removal of redundant code comments.
- Phase 4c: branch `ft/platform-admin-separation` from `main` (`0c4ef27`), one local commit, **not pushed, not merged**. The CD pipeline deploys only from `main`; it has run on `0c4ef27`, not on this branch. The working tree also held unrelated uncommitted edits of the user (`EmployeeAuthentication.cs`, `PinHasher.cs`) that are deliberately not part of the 4c commit.

## 13. Implementation status

| Phase | Scope | Status |
|---|---|---|
| 0 | Branch, `Microsoft.AspNetCore.Mvc.Testing`, `public partial class Program`, `TimeProvider`, startup smoke test | Done (`6904479`) |
| 1 | Tenant schema, composite keys/FKs, query filters, write guard, design-time factory, reset migration, migration tests, CI migration step | Done (`b6c4ca0`) |
| 2 | Permission catalog, roles, default roles, `EmployeeRole` DB constraints, PIN hashing and lockout logic, `RequirePin`, `IsActive` | Done (`afc57f1`) |
| 3 | Devices, enrollment cookie, sessions, login/logout/change-pin, JWT with per-request validation, policies and fallback, rate limiting, DTO changes, HTTP tests, guardrail test | Done (`f0d071d`) |
| 4a | Entra scheme, `TenantAdmin` mapping, administrator policies, D8 restriction, tests | **Done, on `main` (`3ad849e`).** 313 tests passed locally on SQL Server 2019 at the time. |
| 4b | Administration endpoints (tenants, devices, employees, roles, sessions, tenant administrators), Swagger only in Development | **Done, on `main` (`6005e09`).** 411 tests passed locally on SQL Server 2019; CI/CD on `main` succeeded (user-reported). A real Entra directory is unverified. |
| 4c | Separation of Platform Admin from operational management (D19 to D21): operational permissions and routes removed, dual identity refused, self-mapping blocked | **Done, committed locally on `ft/platform-admin-separation`, not pushed.** 462 tests passed locally on SQL Server 2019; no migration needed. CI/CD not run. |
| 5 | Deployment hardening (below). The merge and first deployment already happened. | **Not started** |

### Phase 4a scope (DONE, `3ad849e`; assumptions A18 to A20)

- Entra JWT scheme (`Entra`), `TenantAdmin` mapping table (`AddTenantAdmins`), administrator policies, `PlatformPermissions`, the D8 restriction (`TenantContext.RestrictToAdministration`, `IInventoryData`), read-only `/api/admin/me`, `/api/admin/tenant`, `/api/platform/tenants`, tests with a locally signed Entra-style token. The employee scheme was renamed `EmployeeJwt`. Nothing was run against a real Entra directory (O5).

### Phase 4b scope (DONE; assumptions A21 to A26)

- Tenant Admin (`/api/admin`): `tenant/require-pin`; devices (list, create, new enrollment code, activate, deactivate); employees (list, create with optional initial PIN, rename, set roles, set PIN, activate, deactivate); sessions (list, revoke); roles and permission catalog (Inventory roles only, A22).
- Platform Admin (`/api/platform`): tenants (list, create with default roles, rename, activate, deactivate) and, inside a tenant, `/api/platform/tenants/{tenantId}/…` with tenant, require-pin, devices, employees, sessions and tenant administrators (A25). No role endpoint (A2), no inventory (D8).
- `POST /api/employees` and `AdminOnly` removed; Swagger only in Development (D15). No model change, so no migration.
- Not done (still open, by design): administrator invitation flow (O5), endpoints for storage locations and stock (O9).

### Phase 4c scope (DONE locally; decisions D19 to D21, assumptions A27 to A29)

- `PlatformPermissions` reduced to `Tenants.Read` and `Tenants.Manage`; three policies removed from `AdminPolicies`.
- 15 routes removed from `PlatformTenantController` (devices 5, employees 7, sessions 2, require-pin 1); `GET {tenantId}` returns `TenantSummaryDto` (no `RequirePin`). The controller no longer derives from `TenantManagementController`, which stays separate and is used by `AdminController` only (not merged, by decision).
- `ResolveAdministratorAsync` refuses a Platform Admin with an active Tenant Admin mapping (403, no claims, warning). `AddAdministrator` refuses the caller's own object id and `SetAdministratorActive` the caller's own row (409). `BindRouteTenantAttribute` and `CreateTenant` fail closed on a request that already has a tenant.
- No model change and no migration. Tenant Admin functionality is unchanged (`AdminController`, `TenantManagementController` and the Tenant Admin policies were not touched).

### Phase 5 scope (planned)

Entra app registration and app roles (done by the user in the Azure portal; Claude supplies exact steps), signing key in Key Vault or app settings (confirm `Auth:SigningKey` and the `Entra` settings are set in Azure, O4/O6), update `CLAUDE.md` and `README.md`, real Entra integration tests, final review. MFA/Conditional Access is out of scope (decided 2026-12-09, to keep the setup simple), and so is the React hosting decision (O2) until the frontend is built. Merging is no longer part of this phase: the refactor is already on `main` and deployed by CD.

### Not in scope of this refactor

The React frontend, new storage-location/stock endpoints (O9).

## 14. Where things are

- Entities: `InventoryApp.Api/Models/`. DbContext, mapping, filters, guard, `TenantContext`, design-time factory: `InventoryApp.Api/Data/`.
- Security: `InventoryApp.Api/Security/` (`Permissions`, `DefaultRoles`, `PinHasher`, `DeviceCredentials`, `EmployeeAuthentication` for scheme/policies/rate limits/session validation, `JwtTokenService`, `AuthOptions`, `InventoryClaims`, `Policies`; Phase 4a: `EntraAuthentication`, `EntraOptions`, `AdminPolicies`, `PlatformPermissions`). `Models/TenantAdmin.cs` is the Entra mapping.
- Controllers: `AuthController`, `ProductsController`, `AdminController` (`api/admin`), `PlatformController` (`api/platform/tenants`), `PlatformTenantController` (`api/platform/tenants/{tenantId}/…`), abstract `TenantManagementController` (shared logic). The route-tenant binding is `Security/BindRouteTenantAttribute.cs`. DTOs: `Dtos/`.
- Tests: `ApiFactory`, `ApiTestBase`, `IntegrationTestBase`, `DatabaseFixture`; HTTP tests in `LoginTests`, `SessionTests`, `DeviceEnrollmentTests`, `ChangePinTests`, `AuthorizationHttpTests`, `RateLimitTests`; isolation and schema tests in `TenantIsolationTests`, `RolesAndPinsTests`, `MigrationTests`; Phase 4b: `AdministrationTests`; Phase 4a: `EntraAuthenticationTests`, `AdminAuthorizationTests`, `TenantAdminPersistenceTests` (helpers `EntraTestBase`, `EntraTestTokens`, test-only `InventoryProbeController`); `Unit/` for domain and guardrail tests.
- CI/CD: `.github/workflows/backend-pipeline.yml` (build, migration rehearsal, tests; deploy only on `main`).

## 15. Starting a new session

1. Read this file and `CLAUDE.md`. Run `git status -sb` and `git log --oneline -5`; confirm you are on `main` at or after `0c4ef27` (or on a new feature branch from it).
2. Start SQL Server (`docker start mssql_db`) and run `dotnet test ./InventoryApp.Tests` to confirm the baseline (462 passing on `ft/platform-admin-separation`; 411 on `main` until 4c is merged).
3. Ask the user which of these they want next: start Phase 5 (Entra app registration, hosting decision O2, Azure app settings O4/O6); build the storage-location and stock endpoints (O9); or decide O2. Do not start Phase 5 without the user's go-ahead, and state the phase scope first (section 2).
4. Do not merge or push without explicit approval. Commit locally at the end of a phase.
5. Raise unresolved items from section 6 only when they become relevant to the work in hand.
