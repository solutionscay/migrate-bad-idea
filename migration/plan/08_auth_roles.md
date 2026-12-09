# Identity and Authorization Contract

Solution: `Bad Idea New.fmp12` (one file). Evidence is cited as `objects/<path>` (the `path` column of `objects/index.tsv`). Labels: **fact** (read in an object file), **inference**, **product decision** (target design, not in the source), **unavailable** (no evidence; a `D-` question is open).

## Summary of the measured model

- **fact**: The file defines the three FileMaker default privilege sets, unchanged: `[Full Access]`, `[Data Entry Only]`, `[Read-Only Access]` (`objects/Bad_Idea_New.fmp12/privilege-sets/1-Full_Access.txt`, `objects/Bad_Idea_New.fmp12/privilege-sets/2-Data_Entry_Only.txt`, `objects/Bad_Idea_New.fmp12/privilege-sets/3-Read-Only_Access.txt`). None has a record rule, field rule, layout, value-list or script restriction beyond the defaults.
- **fact**: Two accounts. `Admin` uses `[Full Access]`, is active and has `emptyPassword=True`. `[Guest]` uses `[Read-Only Access]` and is inactive (`objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt`, `objects/Bad_Idea_New.fmp12/accounts/1-Guest.txt`). No account uses `[Data Entry Only]`.
- **fact**: The file signs in automatically as `Admin` and does not show sign-in fields (`OnOpen Account name=Admin`, `ShowSignInFields state=False`), then opens layout 75 "Master Job Queue" and runs script 30 ScreenSetup (`objects/Bad_Idea_New.fmp12/file/0-options.txt`).
- **fact**: Of the ten extended privileges, only `fmreauthenticate10` is held (by all three sets). `fmapp`, `fmwebdirect`, `fmrest`, `fmodata`, `fmxdbc`, `fmxml`, `fmphp`, `fmextscriptaccess`, `fmurlscript` are held by no set (`objects/Bad_Idea_New.fmp12/extended-privileges/`).
- **fact**: No script, calculation or layout reads `Get(AccountName)` or `Get(PrivilegeSetName)`, and no script step manages accounts or re-logs in (grep over `objects/Bad_Idea_New.fmp12/`, zero hits). No script runs with `runFullAccess=True` (all 59 script headers show `runFullAccess=False`).
- **fact**: The file uses the standard FileMaker menus (default menu set `[Standard FileMaker Menus]`, every layout `[File Default]`). The only custom menu set, BadIdeaMenuSet, is installed nowhere (`objects/Bad_Idea_New.fmp12/custom-menu-sets/1-Standard_FileMaker_Menus.txt`, `objects/Bad_Idea_New.fmp12/custom-menu-sets/2-BadIdeaMenuSet.txt`). So New/Delete Record, Delete All, Import, Export, Save As and Manage menus are all available.

**Measured authorization: everyone who opens the file has full access** (create, edit and delete of every record, export, print, schema and account management). There are no individual identities, so no record of who did what.

All target roles and policies below are **product decisions** that rest on D-03 (who uses the system, in which roles), D-33 (identity provider and MFA) and D-65 (security is off in practice). They are proposals for the shop owner to approve, not a translation of source rules.

## Authority and evidence

| Source | Count | Authority/use | Gaps |
|---|---|---|---|
| `accounts`, `privilege-sets` object files | 2 accounts, 3 privilege sets | Primary identity/authorization catalog. Shows the defaults only and one shared, password-less `Admin`. | Password hashes absent (the DDR never contains them). No real users can be read from the file. |
| Record/field/layout privileges in privilege-set files | 0 record rules, 0 field rules; layouts `Modifiable` (Full Access) or `ViewOnly` (others) | Primary enforcement evidence: "all records" for every set. | Nothing to translate; the target model is new. |
| Script/value-list privileges in privilege-set files | Full Access `Modifiable`; others `ExecutableOnly` / `ViewOnly` | Operation/lookup evidence: every script is runnable by every set. | No per-script restriction exists. |
| `extended-privileges` object files | 10 (1 held) | Access-channel evidence: only `fmreauthenticate10` (session rule). | Whether `[Full Access]` can still open the file over the network without `fmapp` is not shown in the DDR (D-04). |
| Layout explorer (hide and format rules) | 33 hide rules on 8 live layouts; 6 conditional formats | Secondary UI/exception evidence: state guards on Start/Pause/Resume/Complete, Move To Job Queue. | They are workflow-state guards, not identity guards. |
| Menu explorer (removed or gated commands) | 2 menu sets, 26 menus; nothing removed | Secondary UI evidence: no command is gated. | BadIdeaMenuSet (Scheduling menu only) was perhaps meant for floor users; it is never installed (D-18). |
| File explorer (file options, auth-files) | 1 options, 4 auth-files | Auto sign-in as Admin; file access protection on; "Content Management" authorized inbound. | "Content Management" is not in this DDR set (D-09). |
| Discovery/IdP policy | D-03, D-04, D-25, D-32..D-38, D-65 | Target product decision. | All `unavailable`; defaults used. |

Never use hide-object formulas as a replacement for the privilege catalog. Never infer an ownership column/predicate from a role name; cite the exact source predicate and target schema field.

## Identity provisioning

| Source account/category | Status/auth type | Target identity/IdP mapping | Invite/reset/cutover | Role assignment owner | Audit/exception |
|---|---|---|---|---|---|
| `Admin` (`objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt`) | active, FileMaker auth, `[Full Access]`, empty-password flag set, auto sign-in | **Not migrated as a login.** It is a shared account, so it maps to no person. Each real person who uses it today gets a new named account (product decision, D-03, D-34). | Admin creates each user and sends an invite link; the user sets their own credential on first use. Invite links are single-use and expire (product decision: 72 h). | Shop owner names the people and their roles (D-36); ROLE-ADMIN assigns them (AP-08). | Log user creation, invite, first sign-in and role assignment (see Audit). |
| `[Guest]` (`objects/Bad_Idea_New.fmp12/accounts/1-Guest.txt`) | inactive, `[Read-Only Access]` | **Retire.** No anonymous access in the target (product decision, D-35). | none | n/a | none |
| Office staff, managers (category from D-03 default) | n/a (new) | Named user, built-in email + password sign-in (D-33 default) or the shop's IdP if D-33 names one (OIDC). | Invite before cutover; sign-in test in the cutover rehearsal (03). | Shop owner | MFA required for ROLE-ADMIN (product decision); optional for ROLE-OFFICE (OD-08-02). |
| Station operators (laser, brake, weld, blast, tap, finishing) | n/a (new) | Named user with a personal PIN for the station screens; the station device itself signs in once with a device login (D-33 default, OD-08-03). | Admin creates operator users and sets a first PIN that the operator must change on first use. | Shop owner / shop lead | Every station action records the operator user, not only the device (needed by AP-06 and audit). |
| Station devices (shop-floor PCs/tablets) | n/a (new) | Device principal, bound to one device, limited to station routes (ROLE-OPERATOR screens) and unable to act without an operator PIN (product decision, OD-08-03). | Admin registers each device; revoke on loss. | ROLE-ADMIN | Device registration and revocation logged. |
| Break-glass administrator | n/a (new) | One named emergency ROLE-ADMIN account, MFA, credential kept sealed by the owner (product decision). | Created at install. Never shared for daily work. | Shop owner | Every sign-in raises an alert and an audit event. |
| Service principals | none in the source | None needed (D-35 default). If "Content Management" turns out to read this data (D-09, D-63), add a read-only service principal (see Service principals). | n/a | ROLE-ADMIN | n/a |

The DDR contains no password or hash; no password is migrated or promised. All users are new (D-34). Rules (product decisions):

- Duplicate identities: one account per email (office) or per person (operator); the user list is reviewed by the owner before invites go out.
- Disabled users: deactivate, never delete, so time entries and audit rows keep their author. A deactivated user cannot sign in or use a PIN; existing sessions end at once.
- Deprovisioning: ROLE-ADMIN deactivates; a role change takes effect on the next request (roles are read server-side per request, not cached in the session token).
- At least one active ROLE-ADMIN must always exist; the server refuses to deactivate or demote the last one.

## Roles and capabilities

| Source privilege set/rule | Target role/capability | Permission boundary | Explicit denies | Source evidence | Approval owner |
|---|---|---|---|---|---|
| `[Full Access]` (used by the only active account, so by everyone today) | **ROLE-ADMIN**: everything, plus user/role/device management, audit log, workflow configuration, hard delete. Who: shop owner and one deputy (D-03 default). | All policies AP-01..AP-14. | none (but every admin action is audited; no schema/DDL rights through the app). | `objects/Bad_Idea_New.fmp12/privilege-sets/1-Full_Access.txt`, `objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt` | Shop owner |
| none (no source set; `[Data Entry Only]` is the closest default and is unused) | **ROLE-OFFICE**: job entry and release, job status, scheduling, master data (products, profiles, cut sheets, materials, lasers, shipping, welders), time-entry correction, can also operate stations. Who: office staff, scheduler, production manager. | AP-02, AP-03, AP-04, AP-05, AP-06 (all entries), AP-07, AP-09, AP-10, AP-12. | No user management (AP-08), no audit log (AP-13), no workflow configuration (AP-14), no hard delete (AP-11). | `objects/Bad_Idea_New.fmp12/privilege-sets/2-Data_Entry_Only.txt` (unused default; shown for comparison only) | Shop owner |
| none | **ROLE-OPERATOR**: station queues (laser, brake, weld, blast, tap, finishing): view, start, pause, resume, complete tasks; edit own time entries; print job sheet; read jobs, products, profiles and images needed at the station. Who: floor operators. | AP-05, AP-06 (own entries only), AP-07 (except AP-10 fields), AP-09. | No job create/edit/release (AP-02), no master data (AP-03), no scheduling (AP-04), no export (AP-12), no commercial fields (AP-10), no delete. | none (product decision, D-03) | Shop owner |
| `[Read-Only Access]` (used only by inactive `[Guest]`) | **ROLE-VIEWER**: read-only on everything except commercial fields; may print. Who: anyone who needs to look (e.g. sales, a wall display). | AP-07 (except AP-10 fields), AP-09. | Every create, update, delete, operation, export. | `objects/Bad_Idea_New.fmp12/privilege-sets/3-Read-Only_Access.txt` | Shop owner |

Default deny. Roles are additive only through these four definitions; one user has exactly one role (product decision, OD-08-01). A target role may combine/decompose source privilege sets only as an explicit, reviewed decision; here no source set maps to a real group, so all four roles are new decisions resting on D-03.

### Policies

| Policy id | Name | Roles allowed | Scope | Label |
|---|---|---|---|---|
| AP-01 | Admin full access | ADMIN | Every operation and table, including those below. | product decision |
| AP-02 | Manage jobs (create, edit, release, cancel, set job status) | ADMIN, OFFICE | JOB domain: `job`, `sub_job`, release-created `sub_job_task` rows; job status changes from Job Entry and Master Job Queue. | product decision |
| AP-03 | Manage master data | ADMIN, OFFICE | PROD and CUT domains and REF tables `material`, `laser`, `shipping`, `welder`: create/edit, upload/replace container files. Status and process tables are excluded (AP-14). Removal is deactivate, not delete (AP-11). | product decision (refined: status/process tables moved to AP-14) |
| AP-04 | Schedule tasks and jobs | ADMIN, OFFICE | SCHED domain: set `sub_job_task.schedule_date`, `job.laser_schedule_date`, `job.laser_id` on the scheduling screens. | product decision |
| AP-05 | Operate station tasks | ADMIN, OFFICE, OPERATOR | LASER and STATION domains: start, pause, resume, complete. Workflow-state guards (task Ready, laser idle) are business rules owned by 07 (D-14) and apply to every role. Optional station scoping for OPERATOR: OD-08-09. | product decision |
| AP-06 | Edit time entries | ADMIN, OFFICE (any entry); OPERATOR (own entries only) | TIME domain: update `task_times.time_start`, `time_stop`, `quantity`; `laser_task_times.time_start`, `time_stop`. "Own" needs a new author column (see Record-level policies). | product decision |
| AP-07 | Read everything | ADMIN, OFFICE, OPERATOR, VIEWER | View/query every target table, minus fields under AP-10 for OPERATOR and VIEWER. | product decision |
| AP-08 | Manage users, roles and devices | ADMIN | Create, deactivate, assign role, reset PIN/credential, register/revoke station devices. | product decision |
| AP-09 | Print job sheet | ADMIN, OFFICE, OPERATOR, VIEWER | SYS domain: render the printable job sheet (source layout 162). Decided: all roles, because printing is a read of data each role may already view, and a browser can print any page it shows (product decision; OD-08-13 to confirm). | product decision |
| AP-10 | Read commercial fields | ADMIN, OFFICE | `product.unit_price`, `product.unit_cost`, `material.cost`, `cut_sheet.laser_cost`, `brake_profiles.brake_cost`, `blast_profile.blast_cost`. Omitted from responses for OPERATOR and VIEWER (OD-08-06). | product decision (new) |
| AP-11 | Hard delete | ADMIN | Physical delete of any row. Others cancel (jobs) or deactivate (master data). Today anyone can delete any record from the Records menu. | product decision (new) |
| AP-12 | Export and bulk operations | ADMIN, OFFICE | CSV export, bulk status change, bulk import (none exists in the source; all three sets have `exporting=True`). | product decision (new) |
| AP-13 | Read audit log | ADMIN | Audit events (see Audit). | product decision (new) |
| AP-14 | Manage workflow configuration | ADMIN | REF tables that drive queue logic: `order_status`, `process_status`, `process_id` (their `Sequence` values select queues, D-02). Edits change which jobs appear in which queue. | product decision (new; split from AP-03) |

07 cites these ids per operation. Operations by domain: JOB → AP-02; PROD, CUT → AP-03; LASER, STATION → AP-05 (print after complete → AP-09); SCHED → AP-04; TIME → AP-06 (read AP-07); REF → AP-03 or AP-14; SYS → AP-07 (navigation, queues), AP-09 (print), AP-08 (users).

## Entity operation matrix

Enforcement owner for every row: the API service layer (policy check before every read and mutation); the database role used by the app has DML only, no DDL (product decision). `allow` = allowed; `deny` = refused with 403; `cond` = conditional, condition in brackets; `ops` = only through the named domain operations, not generic CRUD. Delete is AP-11 (ADMIN only) for every table, so the Delete column below shows the non-admin roles only; ADMIN is `allow` on every cell (AP-01).

The source has one file, no record rules and no field rules, so no parent rule limits a child table. Child tables follow the policy of their domain operation.

### By domain

| Entity/domain | Role/capability | Create | View/query | Edit | Delete | Bulk/export/admin | Enforcement owner |
|---|---|---|---|---|---|---|---|
| JOB (`job`, `sub_job`) | OFFICE | allow (AP-02) | allow | allow (AP-02) | deny (cancel instead) | allow (AP-12) | API |
| JOB | OPERATOR | deny | allow (AP-07) | ops (AP-05 writes `job.job_status_id` during start/complete; the laser state is derived from the Laser `sub_job_task` rows, `v_job_production.laser_status`, D-21) | deny | deny | API |
| JOB | VIEWER | deny | allow | deny | deny | deny | API |
| PROD (`product`, profiles, containers) / CUT (`cut_sheet`, `product_on_sheet`, `cut_sheet_files_for_sheets`, `material`) | OFFICE | allow (AP-03) | allow | allow (AP-03) | deny (deactivate) | allow (AP-12) | API |
| PROD / CUT | OPERATOR, VIEWER | deny | allow minus AP-10 fields | deny | deny | deny | API |
| LASER / STATION (`sub_job_task`, `laser`) | OFFICE, OPERATOR | ops (release creates tasks, AP-02, OFFICE only) | allow | ops (AP-05 start/pause/resume/complete) | deny | deny | API |
| LASER / STATION | VIEWER | deny | allow | deny | deny | deny | API |
| SCHED (`sub_job_task.schedule_date`, `job.laser_schedule_date`, `job.laser_id`) | OFFICE | n/a | allow | allow (AP-04) | n/a | allow (AP-12) | API |
| SCHED | OPERATOR, VIEWER | n/a | allow | deny | n/a | deny | API |
| TIME (`task_times`, `laser_task_times`) | OFFICE | ops (AP-05) | allow | allow (AP-06) | deny | allow (AP-12) | API |
| TIME | OPERATOR | ops (AP-05) | allow | cond (AP-06: own entries) | deny | deny | API |
| TIME | VIEWER | deny | allow | deny | deny | deny | API |
| REF workflow (`order_status`, `process_status`, `process_id`) | OFFICE, OPERATOR, VIEWER | deny (AP-14) | allow | deny | deny | deny | API |
| REF other (`shipping`, `welder`, `laser`, `material`) | OFFICE | allow (AP-03) | allow | allow | deny | allow | API |
| REF other | OPERATOR, VIEWER | deny | allow | deny | deny | deny | API |
| SYS (users, roles, devices, audit) | OFFICE, OPERATOR, VIEWER | deny (AP-08) | own profile only; audit deny (AP-13) | own PIN/credential only | deny | deny | API |

### Table-by-role matrix (27 target tables)

Target tables are the tables explorer rows whose `target` is not `drop-candidate` (`explorers/tables/csv/tables/Bad_Idea_New.fmp12--9d509f43/_root-001.csv`); BrakeProfilesForProduct, BlastProfileForProduct and globalCompleted are dropped. Cells: C create, R read, U update, D delete; `o` = only through domain operations; `own` = own rows; `-` = deny. ADMIN is CRUD on every table and is not repeated.

| Target table | Source table | Domain | OFFICE | OPERATOR | VIEWER | Policies |
|---|---|---|---|---|---|---|
| job | Job | JOB | CRU | R, Uo | R | AP-02, AP-04, AP-05 |
| sub_job | SubJob | JOB | CRU (release) | R | R | AP-02 |
| sub_job_task | SubJobTask | JOB/LASER/STATION/SCHED | Co (release), R, U (schedule), Uo | R, Uo | R | AP-02, AP-04, AP-05 |
| order_status | OrderStatus | REF | R | R | R | AP-14 |
| process_status | ProcessStatus | REF | R | R | R | AP-14 |
| process_id | ProcessID | REF | R | R | R | AP-14 |
| shipping | Shipping | REF | CRU | R | R | AP-03 |
| welder | Welder | REF | CRU | R | R | AP-03 |
| laser | Laser | CUT/LASER | CRU | R, Uo (`job_in_work` via start/pause/complete) | R | AP-03, AP-05 |
| material | Material | CUT | CRU | R (no `cost`) | R (no `cost`) | AP-03, AP-10 |
| cut_sheet | CutSheet | CUT | CRU | R (no `laser_cost`) | R (no `laser_cost`) | AP-03, AP-10 |
| product_on_sheet | ProductOnSheet | CUT | CRU | R | R | AP-03 |
| cut_sheet_files_for_sheets | CutSheetFilesForSheets | CUT | CRU | R | R | AP-03 |
| product | Product | PROD | CRU | R (no `unit_price`, `unit_cost`) | R (same) | AP-03, AP-10 |
| brake_profiles | BrakeProfiles | PROD | CRU | R (no `brake_cost`) | R (same) | AP-03, AP-10 |
| brake_containers | BrakeContainers | PROD | CRU | R | R | AP-03 |
| blast_profile | BlastProfile | PROD | CRU | R (no `blast_cost`) | R (same) | AP-03, AP-10 |
| weld_profile | WeldProfile | PROD | CRU | R | R | AP-03 |
| weld_profile_specs | WeldProfileSpecs | PROD | CRU | R | R | AP-03 |
| weld_profiles_for_product | WeldProfilesForProduct | PROD | CRU | R | R | AP-03 |
| weld_containers | WeldContainers | PROD | CRU | R | R | AP-03 |
| tap_tooling_profile | TapToolingProfile | PROD | CRU | R | R | AP-03 |
| tap_tooling_detail | TapToolingDetail | PROD | CRU | R | R | AP-03 |
| tap_tooling_containers | TapToolingContainers | PROD | CRU | R | R | AP-03 |
| finishing_containers | FinishingContainers | PROD | CRU | R | R | AP-03 |
| task_times | TaskTimes | TIME | Co, R, U | Co, R, U own | R | AP-05, AP-06 |
| laser_task_times | LaserTaskTimes | TIME | Co, R, U | Co, R, U own | R | AP-05, AP-06 |

New target tables for identity (names owned by `04_database_schema.sql`; proposed): `app_user` (with `role`, `active`, PIN hash), `station_device`, `audit_event`, sessions. ADMIN only for writes (AP-08); `audit_event` is append-only for everyone, read by ADMIN (AP-13).

## Record-level policies

The source has no record-level rule in any privilege set (`objects/Bad_Idea_New.fmp12/privilege-sets/`: `Records value=CreateEditDelete` or `ViewOnly`, no calculation). Every predicate below is a product decision.

| Policy id | Entity/operation | Exact source predicate | Target predicate and fields | Null/edge semantics | Enforcement owner | Tests |
|---|---|---|---|---|---|---|
| AP-06 | `task_times`, `laser_task_times` update by OPERATOR | none. Source tables have no author column: TaskTimes fields are JobID, ProcessID, ProductID, timeStart, timeStop, Quantity (`objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt`); LaserTaskTimes has JobID, timeStart, timeStop (`objects/Bad_Idea_New.fmp12/tables/184-LaserTaskTimes.txt`). Today any user edits any row in the TaskTimes portal on the station queues (script 71 UpdateEditTimeWorksheet, `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt`). | `row.recorded_by_user_id = current_user.id`. **New column** `recorded_by_user_id` (FK `app_user`) on both tables, set by the server from the operator PIN identity at start/resume, never from the client. 04 must add it. | Migrated rows have NULL author: OPERATOR may not edit them; OFFICE/ADMIN may. Rows of a deactivated user: OFFICE/ADMIN only. Optional time window (e.g. same shift) in OD-08-05. | API | T-08-05, T-08-06 |
| AP-05 (station scope, optional) | `sub_job_task` start/pause/resume/complete by OPERATOR | none. Today a queue screen's process comes from the global `SubJob::gCurrentProcess`, set by script 61 "30 GetTaskQueue" from a button parameter (`objects/Bad_Idea_New.fmp12/scripts/61-30_GetTaskQueue.txt`); it is a UI filter, not a permission. | Off by default. If OD-08-09 turns it on: `sub_job_task.process_id IN (SELECT process_id FROM user_station WHERE user_id = current_user.id)`; laser tasks also by `job.laser_id`. `user_station` is a new table. | User with no stations: may operate none. | API | T-08-09 |
| AP-02 (closed jobs, optional) | `job` update after Completed/Canceled | none | If OD-08-11 says so: OFFICE may not edit a job whose `order_status` is Completed or Canceled; ADMIN may. | Status names are data (D-02); predicate keys on the status row, not on a literal. | API | T-08-11 |
| AP-07 | all reads | none (all records visible to all sets) | No row filter. All roles see all rows. | n/a | API | T-08-07 |

Workflow-state checks (task must be Ready to start; only one job in work per laser; job must be In Progress for station buttons) are business rules owned by `07_business_logic.md` (D-14), not authorization. They apply to every role, ADMIN included.

## Field-level policies

The source has no field restriction. The cost/price fields appear only on office screens: `ProductEntry::UnitCost` and `ProductEntry::UnitPrice` on Parts Entry (`objects/Bad_Idea_New.fmp12/layouts/42-Parts_Entry.txt`), `BrakeProfiles::BrakeCost` on the brake profile card (`objects/Bad_Idea_New.fmp12/layouts/59-BrakeProfiles.txt`); `Material::Cost` and `CutSheetEntry::LaserCost` appear only on drop-candidate layouts 43, 45, 163. No live queue layout shows them (inference: they were not meant for the floor).

| Entity/field | Role/capability | Read | Create/write | Update | Masking/omission behavior | Source restriction | Tests |
|---|---|---|---|---|---|---|---|
| `product.unit_price`, `product.unit_cost` | OPERATOR, VIEWER | deny (AP-10) | deny | deny | Field omitted from API responses and exports (not sent as null or masked text) | none | T-08-10 |
| `material.cost`, `cut_sheet.laser_cost`, `brake_profiles.brake_cost`, `blast_profile.blast_cost` | OPERATOR, VIEWER | deny (AP-10) | deny | deny | Omitted | none | T-08-10 |
| same fields | ADMIN, OFFICE | allow | allow (AP-03) | allow | n/a | none | T-08-10 |
| `task_times.recorded_by_user_id`, `laser_task_times.recorded_by_user_id` (new) | all | allow | server only | server only (ADMIN may reassign, audited) | Client-supplied value ignored and rejected | none (new column) | T-08-06 |
| `job.customer`, `product.customer` | all | allow | per AP-02 / AP-03 | per AP-02 / AP-03 | none (shown on queue screens today) | none | n/a |
| `app_user` PIN/credential hashes | all | never serialized | server only | server only | Never returned by any endpoint | n/a | T-08-14 |

Apply restrictions before serialization and mutation, not only in forms.

## Operation, script, and value-list access

Every source script is runnable by every privilege set (`Scripts value=Modifiable` or `ExecutableOnly`, no per-script list). Operation ids are owned by 07; this table maps domains.

| Target operation/lookup | Source script/value-list evidence | Allowed capabilities | Record/field dependency | Deny behavior | Tests |
|---|---|---|---|---|---|
| JOB: create/edit job, change product/cut sheet, release ("Move To Job Queue"), set job status, cancel | scripts 8 "2 Copy SubJobs", 27 "1 ResetCutSheetID", 50 "24 RefreshLaser"; value lists 35 vlJobEntryQueueStatus, 41 vlMasterQueueStatusLaser | AP-02 | Release creates `sub_job` and `sub_job_task` rows | 403, no rows written | T-08-01 |
| JOB/SYS: job lists and filters | scripts 6, 31, 42, 60 | AP-07 | none | n/a | T-08-07 |
| PROD: product, brake/blast/weld/tap/finishing profiles, container images | scripts 9, 12, 14, 16–19, 23, 28, 29, 76–78, 81 | AP-03 (write), AP-07 (read) | AP-10 fields | 403 | T-08-02 |
| CUT: cut sheets, parts on sheet, laser program files, material | scripts 10, 80 | AP-03 / AP-07 | AP-10 fields | 403 | T-08-02 |
| LASER: start/resume, pause, complete | scripts 46 "21 StartLaser", 59 "21 PauseLaser", 41 "21 CompleteLaser"; queue 40, 45 | AP-05 | Writes `job`, `laser.job_in_work`, `laser_task_times`, `sub_job_task`; 07 guards | 403; state-guard failures are 409 (07) | T-08-03 |
| STATION: start/resume, pause, complete (brake, weld, blast, tap, finishing) | scripts 62 "31 StartBrake", 63 "31 PauseBrake", 65 "31 CompleteBrake"; queue 48, 61 | AP-05 | Writes `sub_job_task`, `task_times` | 403 / 409 | T-08-03 |
| SCHED: set schedule date, assign laser, move date filter | scripts 51, 52, 53, 67, 72 | AP-04 (write), AP-07 (read) | `sub_job_task.schedule_date`, `job.laser_schedule_date`, `job.laser_id` | 403 | T-08-04 |
| TIME: edit time entry | script 71 UpdateEditTimeWorksheet (TaskTimes portal on layouts 133, 146, 155, 156, 157) | AP-06 | `recorded_by_user_id` | 403 | T-08-05 |
| SYS: print job sheet | scripts 75 PrintDetailSheet, print steps in 41 and 65; layout 162 | AP-09 | none | n/a (all roles) | T-08-08 |
| SYS: navigation, startup | scripts 30 ScreenSetup, 73 GoToLayoutMenu, 74 Show All On Screen | signed-in only | none | Redirect to sign-in | T-08-12 |
| REF: status/process tables | none (only raw table-view layouts, drop-candidates) | AP-14 | queue definitions (D-02) | 403 | T-08-15 |
| SYS: users, roles, devices | none in source | AP-08 | `app_user` | 403 | T-08-13 |
| Value lists (lookups for status, laser, product, cut sheet, shipping, welder) | `objects/Bad_Idea_New.fmp12/value-lists/` (all `ViewOnly` or `Modifiable` for every set) | AP-07 | Lookups never expose AP-10 fields | n/a | T-08-10 |

## Route/layout and access-channel matrix

Screen ids are owned by `06_ui_spec.md`; routes are named here by source layout.

| Route/page/channel | Source layout/extended privilege | Allowed capabilities | Underlying operations/data rules | Direct-access test |
|---|---|---|---|---|
| Master Job Queue (landing for ADMIN/OFFICE/VIEWER) | `objects/Bad_Idea_New.fmp12/layouts/75-Master_Job_Queue.txt` | view: all; status edit: AP-02 | JOB | T-08-01 |
| Job Entry | `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` | view: all; edit/release: AP-02 | JOB | T-08-01 |
| Parts Entry and profile cards | `objects/Bad_Idea_New.fmp12/layouts/42-Parts_Entry.txt`, `objects/Bad_Idea_New.fmp12/layouts/59-BrakeProfiles.txt`, `objects/Bad_Idea_New.fmp12/layouts/49-BlastProfile.txt` | view: all (AP-10 fields hidden); edit: AP-03 | PROD | T-08-02 |
| Cut Sheet Entry | `objects/Bad_Idea_New.fmp12/layouts/44-CutSheet_Entry.txt` | view: all; edit: AP-03 | CUT | T-08-02 |
| Laser Queue (landing for OPERATOR on a laser station) | `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | view: all; actions: AP-05; time edit: AP-06 | LASER, TIME | T-08-03 |
| Brake, Weld, Blast, Tap, Finishing Queues | `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/146-Weld_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/155-Blast_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/156-Tap_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/157-Finishing_Queue.txt` | view: all; actions: AP-05; time edit: AP-06 | STATION, TIME | T-08-03 |
| Laser, Brake, Weld, Blast, Tap, Finishing Scheduling | `objects/Bad_Idea_New.fmp12/layouts/117-Laser_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/128-Brake_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/158-Weld_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/159-Blast_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/160-Finishing_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/161-Tap_Scheduling.txt` | view: all; edit: AP-04 | SCHED | T-08-04 |
| Job sheet print view | `objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt` | AP-09 (all roles) | read only | T-08-08 |
| Admin: users, devices, audit, workflow config | none | AP-08, AP-13, AP-14 | SYS, REF | T-08-13 |
| Station device (kiosk) channel | none | station routes only; actions need operator PIN | AP-05, AP-06 | T-08-16 |
| Web app (browser) | replaces desktop FileMaker; `fmapp` held by no set (`objects/Bad_Idea_New.fmp12/extended-privileges/3-fmapp.txt`) | all roles | all | n/a |
| REST/JSON API | replaces nothing: `fmrest`, `fmodata`, `fmxdbc`, `fmxml`, `fmphp` held by no set (`objects/Bad_Idea_New.fmp12/extended-privileges/9-fmrest.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/10-fmodata.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/2-fmxdbc.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/5-fmxml.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/6-fmphp.txt`) | Same session auth as the web app; no public or token API (D-38) | same policies | T-08-17 |
| WebDirect, URL scripts, Apple events/ActiveX | `objects/Bad_Idea_New.fmp12/extended-privileges/1-fmwebdirect.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/8-fmurlscript.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/7-fmextscriptaccess.txt` | retire (held by no set) | none | n/a |
| Session rule | `objects/Bad_Idea_New.fmp12/extended-privileges/4-fmreauthenticate10.txt` (all three sets) | replaced by the session policy below | n/a | T-08-18 |
| File-to-file access ("Content Management" inbound) | `objects/Bad_Idea_New.fmp12/auth-files/2-InboundAuthorization.txt`, `objects/Bad_Idea_New.fmp12/auth-files/catalog-AuthFileCatalog.txt` | none unless D-09 says the file reads this data; then a read-only service principal | see Service principals | OD-08-10 |

Route guards and hidden navigation supplement the underlying operation/row/field policies.

## UI visibility and exceptions

All hide rules on live layouts are workflow-state guards (status of the job, laser or task). None tests identity. They are UI evidence only; the server rules that replace them belong to 07 (D-14). Full list: layouts explorer `hide_rules` column.

| Layout file | Object key | Condition | Related server policy | Target UI behavior | Unresolved risk |
|---|---|---|---|---|---|
| `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | 120 button Start | hidden when `JobStatusID ≠ "In Queue" or LaserStatus ≠ "Ready" or (JobID ≠ Laser::JobInWork and Laser::JobInWork ≠ "") or LaserID = ""` | AP-05 + 07 one-job-per-laser rule (D-14) | Show Start only to AP-05 roles and only when the server says the action is valid | Today only this hide rule stops a second job on a busy laser; script 46 does not check (D-14). A direct API call must be refused by the server. |
| `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | 150 button Resume | hidden when `LaserStatus ≠ "Paused" or (JobID ≠ Laser::JobInWork and Laser::JobInWork ≠ "") or LaserID = ""` | AP-05 + 07 | same | same |
| `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | 151 Pause, 119 Complete | hidden when `LaserStatus ≠ "In Work" or JobID ≠ Laser::JobInWork` | AP-05 + 07 | same | same |
| `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | 269, 268, 270, 154 (actual laser time) | hidden until `LaserStatus = "Completed"` | AP-07 | Show after completion | none (display only) |
| `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt` (and same keys 414/415/417/418 on 146, 155, 156, 157) | 120 Start, 150 Resume, 151 Pause, 119 Complete | hidden unless `JobStatusID = "In Progress"` and `cProcessID = gCurrentProcess` and the task status is Ready / Paused / In Work | AP-05 + 07 (task must be Ready, D-14) | Show only to AP-05 roles when valid | Scripts 62, 63, 65 do not check status (D-14); `gCurrentProcess` is client state and must not select the process on the server. |
| `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` | 78 button Move To Job Queue | hidden when `Count(SubJob::gFilterReady) ≠ 0` (job already has sub-jobs) | AP-02 + 07 (release only once) | Show only to AP-02 roles on unreleased jobs | Script 8 does not check; double release must be refused by the server (07). |
| `objects/Bad_Idea_New.fmp12/layouts/155-Blast_Queue.txt` | 253 text | hidden always | none | drop | none |
| `objects/Bad_Idea_New.fmp12/layouts/117-Laser_Scheduling.txt`, 128, 158–161 | conditional formats 502, 605, 718, 679, 602, 682 | daily total ≥ 8:00 → dark red | none (display) | keep as display rule (06) | none |

No hide rule is the only control on confidential data: no field is shown to one account or group. The cost/price fields (AP-10) had no control at all.

## Session and global state

**fact**: `fmreauthenticate10` is held by all three sets: on FileMaker Go, re-enter credentials after 10 minutes in sleep or background. `idleDisconnect=False` on `[Full Access]` (the only active set), `True` on the two unused sets. Because the file auto-signs in as Admin with no password, re-authentication today asks for nothing real (inference).

Target session policy (product decisions, D-25 defaults, OD-08-04):

| Principal | Session lifetime | Idle timeout | Re-authentication | Notes |
|---|---|---|---|---|
| ADMIN | 12 h absolute | 30 min | Step-up (re-enter credential + MFA) for AP-08, AP-11, AP-14 if the last check is older than 10 min (echoes `fmreauthenticate10`) | Audit every step-up |
| OFFICE, VIEWER | 12 h absolute | 60 min | none beyond sign-in | D-25 default "12-hour office sessions" |
| Station device | long-lived (re-sign-in after 7 days or on revoke) | none | n/a | D-25 default "floor stations stay signed in" |
| Operator PIN context on a station device | ends after each action, or 5 min idle | 5 min | PIN for every start/pause/resume/complete and time edit | So the right person is recorded when stations are shared |

Session cookies: HttpOnly, Secure, SameSite=Lax; CSRF protection on mutations; session id rotated at sign-in and role change; server-side session store so deactivation ends sessions at once.

| FM global/`$$` value | Observed initialization/read/write | Target scope | Trusted for authorization? | Server recomputation/validation |
|---|---|---|---|---|
| `SubJob::gCurrentProcess` | Set by script 61 "30 GetTaskQueue" from the queue button parameter; read by queue filters and hide rules (`objects/Bad_Idea_New.fmp12/tables/152-SubJob.txt`) | per-request (route parameter) | no | Server takes the process from the route, checks AP-05 (and station scope if OD-08-09) |
| `Job::gSelectedLaser`, `Job::gFilterLaserJobDate`, `SubJobTask::gFilterScheduleDate` | Set on scheduling/laser screens; drive self-join portals (`objects/Bad_Idea_New.fmp12/tables/148-Job.txt`, `objects/Bad_Idea_New.fmp12/tables/176-SubJobTask.txt`) | per-session UI preference | no | Query parameters, validated |
| `gFilter*` on Job, Product, CutSheet, SubJob, SubJobTask, BlastProfile, TapToolingDetail; `BrakeProfiles::gBrakeFilterProfileID`; `SubJob::gFilterReady`, `gFilterInProgressStatus` | Set by filter scripts and portal triggers | per-request query parameters | no | Server-side filtering under AP-07 |
| `Job::LaserLockout` | Global text, shown only on drop-candidate layouts 102 and 110; no script reads it | drop | no | none. Name suggests a lock, but nothing enforces it (inference). |
| `$$ProductID`, `$$BrakeProfileID` | Set by profile card scripts 28, 29, 76, 77, 78 to carry the product between windows | per-request (form state) | no | Server checks AP-03 on the product being changed |
| `globalCompleted::gCompletedTaskStatus` | unused | drop | no | none |

Hosted FileMaker globals default to per-client/session scope. Client/session claims must not become authoritative without server validation.

## Privilege bypass and application-level permissions

| Source | Evidence | What it bypasses or adds | Target policy |
|---|---|---|---|
| Scripts with `runFullAccess=True` | none: every header in `objects/Bad_Idea_New.fmp12/scripts/` shows `runFullAccess=False` | nothing | Server operations run as the caller; no elevated operation exists. |
| Permission flags stored as data | none: no table holds users, roles or flags | nothing | Roles live in `app_user` (new), managed by AP-08. |
| Commands removed by custom menus | none: standard menus everywhere; BadIdeaMenuSet installed nowhere (`objects/Bad_Idea_New.fmp12/custom-menu-sets/2-BadIdeaMenuSet.txt`) | nothing removed: Delete Record, Delete All, Export, Import available to everyone | Delete: AP-11; export/bulk: AP-12. |
| Auto sign-in as a full-access account | `objects/Bad_Idea_New.fmp12/file/0-options.txt`, `objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt` | All security: every user is Admin | Retired. Every user signs in as themselves (Identity provisioning). |
| File access authorization (`auth-files`) | `objects/Bad_Idea_New.fmp12/auth-files/catalog-AuthFileCatalog.txt` (`requireAuthorization=True`), inbound "Content Management", outbound "Content Management" and "Laser Parts Finale Setup Converted" | Lets "Content Management" open this file with its own accounts | Retire unless D-09 confirms a consumer (OD-08-10). |

## Service principals and integrations

| Principal/integration | Direction | Allowed operations/data | Secret owner/rotation | Network/access channel | Audit/tests |
|---|---|---|---|---|---|
| none required (D-35 default) | n/a | n/a | n/a | n/a | n/a |
| Conditional: "Content Management" consumer (D-09, D-63, EXT in 05) | outbound from target (it reads) | read-only on the tables it needs, no AP-10 fields unless approved | managed secret reference, owner ROLE-ADMIN, rotate every 90 days | server-to-server API, allow-listed network | every call audited; T-08-17 |
| Backup/migration jobs (03, 05) | internal | database role, not an app user | managed secret reference | private network | not an app principal; no API access |

## Audit

**fact**: The source records no author or modification account anywhere (no field auto-enters an account name; grep finds no `Get(AccountName)`). TaskTimes and LaserTaskTimes hold start/stop timestamps only.

Target audit events (product decisions; retention OD-08-14, D-45). Table `audit_event` (append-only; name owned by 04): time, user id, device id, role, action, entity, entity id, before/after for changed fields, request id, result (allowed/denied).

| Event | Why |
|---|---|
| Sign-in success/failure, PIN failure, sign-out, session expiry, step-up | Account misuse; brute force on PINs (lock after 5 failures, product decision) |
| User created/deactivated, role changed, PIN/credential reset, device registered/revoked (AP-08) | Who granted access |
| Job created, released, status changed, canceled (AP-02) | Job history |
| Task start/pause/resume/complete with operator and device (AP-05) | Replaces anonymous FileMaker actions; source of truth for time capture |
| Time entry edited, with before/after (AP-06) | Payroll/estimate integrity |
| Schedule date or laser assignment changed (AP-04) | Scheduling history |
| Master data and workflow configuration changes (AP-03, AP-14) | Queue behavior changes |
| Hard delete (AP-11), export (AP-12) | Data loss and data leaving the system |
| Every 403 denial | Detect probing |

## Negative authorization tests

All tests call the API directly (no UI), with a fresh session per identity.

| Test id | Identity/role | Attempt | Expected denial/filter/masking | Layer exercised | Evidence |
|---|---|---|---|---|---|
| T-08-01 | OPERATOR, VIEWER | Create a job, edit a job, release a job, change job status | 403; no `job`/`sub_job`/`sub_job_task` rows written | API policy AP-02 | layout 33 hide rule key 78 is UI only |
| T-08-02 | OPERATOR, VIEWER | Create/update product, profile, cut sheet, container file, material, laser | 403 | AP-03 | none in source |
| T-08-03 | VIEWER | Start/pause/resume/complete a laser or station task | 403; no `task_times`/`laser_task_times` row | AP-05 | layouts 87, 133 |
| T-08-04 | OPERATOR, VIEWER | Change `sub_job_task.schedule_date`, `job.laser_id`, `job.laser_schedule_date` | 403 | AP-04 | scheduling layouts |
| T-08-05 | OPERATOR A | Edit a time entry recorded by OPERATOR B | 403 | AP-06 record predicate | script 71 |
| T-08-06 | OPERATOR | Edit a migrated time entry with NULL author; send `recorded_by_user_id` in a create or update body | 403; supplied author ignored/rejected | AP-06, field rule | new column |
| T-08-07 | each role | List jobs, tasks, products | All rows returned (no row filter) | AP-07 | positive control |
| T-08-08 | VIEWER | Open the job sheet print view | 200 (allowed, AP-09) | AP-09 | layout 162 |
| T-08-09 | OPERATOR without station assignment (only if OD-08-09 enables scope) | Start a task of another process | 403 | AP-05 scope | script 61 |
| T-08-10 | OPERATOR, VIEWER | Read product, material, cut sheet, brake/blast profile by id, by list, by lookup/value-list endpoint, and by export | `unit_price`, `unit_cost`, `cost`, `laser_cost`, `brake_cost`, `blast_cost` absent from every payload | AP-10 serialization | layout 42 |
| T-08-11 | OFFICE (only if OD-08-11 locks closed jobs) | Edit a Completed or Canceled job | 403 | AP-02 record predicate | none |
| T-08-12 | anonymous | Any route or API call without a session | 401 / redirect to sign-in; no data | session | auto sign-in retired |
| T-08-13 | OFFICE, OPERATOR, VIEWER | Create user, change own or another user's role, register device, read audit log | 403 | AP-08, AP-13 | none |
| T-08-14 | ADMIN | Fetch a user record | PIN/credential hash never in payload | field rule | n/a |
| T-08-15 | OFFICE | Edit `order_status`, `process_status`, `process_id` rows | 403 | AP-14 | D-02 |
| T-08-16 | Station device session, no operator PIN | Start a task; open Job Entry or admin routes | 403 for the action (PIN required); 403 for non-station routes | device principal | OD-08-03 |
| T-08-17 | OFFICE, OPERATOR, VIEWER; service principal if any | Delete any row; bulk export as OPERATOR/VIEWER; service principal write | 403 (AP-11, AP-12; service principal read-only) | AP-11, AP-12 | Records menu delete today |
| T-08-18 | deactivated user; user whose role was just lowered | Use an existing session; use a PIN | 401 at once; next request uses the new role | session store, role read per request | provisioning rules |
| T-08-19 | any | 6 wrong PINs / passwords in a row | Lockout and audit event | auth | n/a |
| T-08-20 | ADMIN | Deactivate or demote the last active ADMIN | 409 refused | AP-08 | n/a |

## Open decisions and unavailable evidence

| ID | Missing/conflicting evidence | Security impact | Required proof/owner | Status |
|---|---|---|---|---|
| OD-08-01 | Real user groups unknown: one shared Admin today (D-03, D-36, D-65). | The whole role model is a proposal. | Shop owner lists people and confirms ROLE-ADMIN/OFFICE/OPERATOR/VIEWER and one role per user. | open (default: four roles as above) |
| OD-08-02 | Identity provider and MFA (D-33). | Sign-in design; MFA scope. | Shop owner / IT. | open (default: built-in email + password, MFA for ADMIN) |
| OD-08-03 | Station sign-in model: shared device login + personal PIN, or personal login on each device (D-33, D-04, D-25). | Attribution of task actions and time entries; AP-06 "own" depends on it. | Shop owner, after seeing floor devices. | open (default: device login + PIN per action) |
| OD-08-04 | Session timeouts (D-25); source only shows `fmreauthenticate10` (10 min, FileMaker Go) and `idleDisconnect=False` for the used set. | Exposure of unattended office screens. | Shop owner. | open (defaults in Session policy) |
| OD-08-05 | Operator may edit own time entries: any time, or same shift only? Source lets anyone edit any entry (script 71) and records no author (D-06, D-37). | Integrity of times and estimates. Column `recorded_by_user_id` exists in 04 on `task_times` and `laser_task_times` (OD-04-16). | Shop owner. | open (default: own entries, no time window) |
| OD-08-06 | Should OPERATOR/VIEWER see cost and price fields (AP-10)? No source restriction; fields appear only on office screens. | Commercial data exposure. | Shop owner. | open (default: hidden) |
| OD-08-07 | Hard delete (AP-11): ADMIN only, others cancel/deactivate. Source allows delete by anyone; cascade deletes exist (D-12, D-15). | Data loss. | Shop owner; 07 for cancel/deactivate rules. | open (default: ADMIN only) |
| OD-08-08 | Export rights (AP-12): all source sets have `exporting=True`, but no export script exists (D-38). | Data leaving the system. | Shop owner. | open (default: ADMIN, OFFICE) |
| OD-08-09 | Restrict operators to their own stations? No source evidence; `gCurrentProcess` is a UI filter. | Wrong-station actions. | Shop owner. | open (default: off) |
| OD-08-10 | Does "Content Management" read this data (inbound file authorization) (D-09, D-63)? | Need for a service principal and an API contract. | Owner of the Content Management file. | open (default: no principal) |
| OD-08-11 | Lock Completed/Canceled jobs against edits by OFFICE? (D-05, D-19). | Changes to closed history. | Shop owner. | open (default: not locked; audited) |
| OD-08-12 | Was the file ever opened over the network? No set holds `fmapp`, but the DDR does not show whether `[Full Access]` is exempt (D-04). | Whether other FileMaker clients must be cut off at cutover (03). | IT / file owner. | open |
| OD-08-13 | Is ROLE-VIEWER needed, and may it print (AP-09)? | Minor. | Shop owner. | open (default: yes, may print) |
| OD-08-14 | Audit retention period (D-45). | Storage, compliance. | Shop owner. | open (default: keep 2 years) |
| OD-08-15 | Status and process tables restricted to ADMIN (AP-14) instead of OFFICE (AP-03, as pre-assigned in CONVENTIONS). | A wrong `Sequence` hides jobs from queues (D-02). | Shop owner; 07 must cite AP-14 for any operation on these tables. | open (default: ADMIN only) |

## Completion gate

- [x] Every privilege-set dimension maps to target enforcement. (Records, layouts, value lists, scripts, export, print, manage accounts, extended privileges: all mapped above; the source has only defaults.)
- [x] Every extended privilege has a target access channel or a retirement decision. (`fmreauthenticate10` → session policy; the other nine → retire.)
- [x] Every entity operation defaults deny and has conditional rules where needed. (27-table matrix; AP-06 own entries; optional AP-05 scope and AP-02 lock.)
- [x] Every field restriction is enforced before read/write serialization. (AP-10, `recorded_by_user_id`, credential hashes.)
- [ ] Every record predicate references real target columns with equivalent meaning. **Blocked**: AP-06 needs the new column `recorded_by_user_id` on `task_times` and `laser_task_times`, and the optional scope needs `user_station`; 04 must add them (OD-08-05, OD-08-09).
- [x] Hide/CF rules are secondary UI evidence only.
- [x] Identity provisioning covers resets/IdP, disabled users, and service principals.
- [ ] Negative tests pass through non-UI entry points. (Defined as T-08-01..T-08-20; to run once the API exists.)
