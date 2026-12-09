# Technology and Architecture Recommendation

> **Decision for the proof of concept (2026-12-09, project owner).** The proof of concept in `src/` does not use the TypeScript and PostgreSQL recommendation below. It uses a .NET desktop client (Avalonia), an ASP.NET Core minimal API, SQLite through EF Core in WAL mode, and SignalR for live updates. Only the server opens the database. The rest of this file and of the plan is unchanged: the schema names (04), the laser endpoints (05), the screen (06) and the laser rules (07) still apply. `SELECT ... FOR UPDATE` becomes `BEGIN IMMEDIATE`, and the partial unique indexes stay.

Every choice in this file is a **product decision**. No stakeholder has set weights, named a team stack or stated hosting constraints yet (D-27 to D-31, D-57 to D-62 are `unavailable`). The candidates below are ranked only by hard gates and by what the objects show. Revisit this file once D-03, D-04 and D-58 are answered.

## Decision basis

| Constraint/requirement | Weight / hard gate | Evidence | Primary fit | Alternative fit |
|---|---|---|---|---|
| Existing repository compatibility | n/a. No target repository exists: the repo holds only `.gitignore` and `filemaker-source/` (D-57) | repository | n/a | n/a |
| Team/delivery fit | weight not set (D-58) | none | TypeScript is one language for UI and server, and it is widely staffed (inference) | Server-rendered MVC (for example Rails or Django) fits a small team just as well |
| Authorization coverage | gate: server-side default-deny for 14 policies, plus state guards that apply to every role (08 AP-01..AP-14; 07 BR-LASER-03, BR-STATION-04, BR-JOB-07) | `08_auth_roles.md`, `07_business_logic.md` | Server route middleware plus transactional command handlers | Same |
| Client/offline/accessibility needs | gate unknown: devices are unknown (D-04, D-51). Queues need near-live refresh (D-62) | `06_ui_spec.md` UI-07, UI-08 | Browser app, responsive, polling with optional SSE (05) | Same |
| Data/reporting/integration needs | relational, 36 tables and 8 views in 04, transactional state changes; no integrations (05 EXT-01 unresolved only); one printed job sheet | `04_database_schema.sql`, `05_api_design.md` | PostgreSQL | SQLite on one node, if the shop stays at one site with a few writers (D-32) |
| Deployment/operations/compliance | unknown (D-59 to D-61). Today the file appears to run locally with no network access (no `fmapp`, `objects/Bad_Idea_New.fmp12/extended-privileges/3-fmapp.txt`) | 00 | One container on a small cloud VM or an on-premises box, with managed backups | Same, on-premises |
| Reversal/migration cost | low: a single file of 30 tables with no integrations, and the data may be test data (D-01) | 00, screenshots | Either | Either |

Without stakeholder weights, the weights are blank and only hard gates rank the options.

## Recommendation

`04` chose PostgreSQL 16, and its DDL was applied cleanly to a throwaway PostgreSQL 16.12 database. `05` chose REST/JSON under `/api/v1`, pending this file (OD-05-02). This file confirms both.

| Layer | Primary | Alternative | Evidence-based rationale / tradeoff |
|---|---|---|---|
| Architecture/deployment unit | Modular monolith: one deployable web app with modules JOB, PROD/CUT, LASER/STATION, SCHED/TIME, REF, SYS (the 07 domains) | Server-rendered monolith | One small team and one site. Services would add cost and no benefit. |
| Runtime/framework | TypeScript on Node.js LTS, with a full-stack framework that serves both the UI and `/api/v1` | Rails / Django | Shared types between the REST contract (05) and the UI. |
| UI/rendering/client | Browser UI with 14 screens (06 UI-01..UI-14). Station queues and scheduling are each one screen with a `process` parameter (OD-06-01, OD-06-02) | Server-rendered pages with small client islands | The queues need frequent refresh and dense lists (screenshots). |
| Database/data access | PostgreSQL 16, with migrations taken from `04_database_schema.sql`. Use a query builder or ORM that allows explicit transactions and `SELECT ... FOR UPDATE` | SQLite, only if D-32 confirms one site with low concurrency | 07's guards need row locks and partial unique indexes (05 OD-05-05). |
| API/server-operation style | REST/JSON: resource reads, plus command endpoints for state transitions (release, start, pause, resume, complete) | Server actions/functions, if the API never gets a second client | Commands map one-to-one to 07 OP ids (05 appendix). REST keeps a future integration option open (D-09). |
| Background jobs/events | none. The DDR has no server schedules or triggers that need one (05). Live refresh uses polling with ETag, and SSE is optional (05) | | |
| File/container storage | S3-compatible object storage behind `stored_file` (04), with signed read URLs (05) | Local disk volume, for an on-premises install | Six container fields (D-10). |
| Authentication/identity provider | Built-in email and password for office users. Floor operators use a station-device login plus a personal PIN (08) | External IdP with OIDC, if the shop has one (D-33) | Today one shared Admin with an empty password signs in automatically (`objects/Bad_Idea_New.fmp12/file/0-options.txt`). |
| Hosting/compliance | One container plus managed PostgreSQL, or an on-premises box at the shop (D-04, D-59) | | No compliance requirement is known (D-61). |
| Document/PDF generation | Browser print view of the job sheet, UI-11 (05, D-13) | Server-side PDF, if sheets must be archived or emailed | Today printing goes to layout 162 (`objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt`). |
| Integrations and secrets | None to build. EXT-01 (Content Management) waits on D-09. Secrets live in environment or secret-manager variables | | No outbound or inbound integrations appear in the DDR. |
| Authorization enforcement | Policy checks (AP-*) in server middleware for each route, plus guards inside the command transactions (07). The UI only hides what the server would refuse anyway | | See the next table. |
| Testing/observability/deployment | Unit tests for rules (T-07-*), API tests (T-05-*), negative authorization tests (T-08-*), UI flows (T-06-*). Structured logs, an `audit_event` table (04), CI with migrations applied to a clean database | | |

Built-in authentication establishes who the user is; it does not implement the policies. Each enforcement layer is handled separately below.

## Existing-stack decision

No target repository exists yet, so this section does not apply.

## Authorization architecture

| Source dimension | Target owner/mechanism | Default deny | Negative-test strategy |
|---|---|---|---|
| Roles/capabilities | `app_user.role_code` → policy map in server code (08 AP-01..AP-14). Source: three default privilege sets, only Admin used | yes | T-08-* covers every role × policy cell |
| Record predicates | none in the source. Target: operators edit only their own time entries (AP-06, `recorded_by_user_id`), with an optional station scope (`user_station`, OD-08-09) | yes | edit another user's entry → 403 |
| Field read/write | none in the source. Target: cost and price fields are omitted without AP-10 (05) | yes | the response omits the cost fields |
| Operations/scripts/value lists | command endpoints, one per 07 OP id, each with its AP- policy. State guards (07) apply to every role | yes | out-of-state transition → 409; wrong role → 403 |
| Routes/layouts | screen routes gated by the same policies (06) | yes | direct URL access without the policy → 403 |
| Extended privileges/access channels | only the web UI and `/api/v1`. No ODBC, OData or Data API today (`objects/Bad_Idea_New.fmp12/extended-privileges/`) | yes | no other listener |
| Service principals | none, unless D-09 confirms Content Management needs one | yes | n/a |
| UI visibility | server-supplied `allowed_actions` (06) replace the FileMaker hide rules | n/a | Secondary only |

## Interface style

REST/JSON with command endpoints. 07 defines transactional operations (release, start, pause, resume, complete) whose guards must run on the server in one transaction. These map cleanly to `POST /…/{id}:action`-style commands, and the reads (queues, schedules) map to query endpoints over the 04 views. There is no generic CRUD per base table: the reference tables have one shared endpoint guarded by AP-03 or AP-14 (05 appendix).

## Migration strategy

Big bang by workflow. All six stations share the job, sub-job and task tables, and nothing will write back to FileMaker, so a split go-live would create two systems of record (03). Increments set the build order; go-live is a single cutover after a rehearsal. If D-01 says the current data is test data, cutover loads only master and reference data.

## Current external evidence

| Claim affecting choice | Primary source/version | Access date | Fact or inference |
|---|---|---|---|
| The schema DDL runs on PostgreSQL 16 | 04 writer applied `04_database_schema.sql` to PostgreSQL 16.12 with `ON_ERROR_STOP` | 2026-12-09 | fact (local execution) |
| No other external claims were checked | n/a | n/a | n/a: no framework or vendor versions were checked online for this plan. Check them when the stack is confirmed. |

## Risks, spikes, and decisions

| Risk/unknown | Impact | Proof/spike | Owner | Decision deadline |
|---|---|---|---|---|
| Shop-floor devices and network (D-04, D-51) | screen layout; offline need | site visit; test UI-08 on a target device | shop owner | before I3 |
| Station sign-in model (OD-08-03) | operator speed vs accountability | prototype a PIN confirmation on UI-07 | shop owner | before I3 |
| Status and sequence data (D-02) | queue definitions | export OrderStatus, ProcessStatus, ProcessID | shop owner | before I2 |
| Concurrency token (OD-05-01) | lost updates | resolved in the reconcile pass: 04 adds `row_version` on every mutable table, bumped by trigger | dev lead | I1 |
| Hosting choice (D-59) | ops cost | none | shop owner | before I1 |

## Rejected alternative

Server-rendered MVC (Rails or Django) with HTMX-style partial updates would serve 14 screens and one database equally well, and it is the better choice if the team already knows it (D-58). It lost here only because the plan has no team input, and a typed REST contract (05) keeps a second client or integration possible (D-09). If D-58 names a Python or Ruby team, switch: the schema (04), rules (07) and policies (08) carry over unchanged, and 05 becomes internal controller actions. In exchange, the primary accepts a client/server boundary and a larger JavaScript bundle.
