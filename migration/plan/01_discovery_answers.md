# Discovery Record

First stakeholder answers recorded 2026-12-09 for D-01, D-02, D-03, D-05 and D-10 (none settles a decision yet). Every other answer is `unavailable`, with the default the plan assumes. The full list of 318 signals the questions come from is `01_discovery_signals.tsv` (columns: explorer, source_id, kind, id, name, signal, detail).

## Evidence basis

| Artifact | What it establishes |
|---|---|
| `00_app_summary.md` | Inventory: 1 file, 30 tables, 88 occurrences, 82 relationships, 67 layouts, 59 scripts, 24 value lists, 3 privilege sets, 2 accounts, 0 custom functions |
| Explorer CSVs (`explorers/*/csv/`) | One classified row per object (402), all verified by `catalog_contract.py verify` |
| Screenshots/recordings | 16 screenshots `filemaker-source/screenshots/SCR-20261209-*.png` (Master Job Queue, Job Entry, Cut Sheet Entry, Parts Entry, queues and scheduling screens). They show test data ("Test Entry from Brent", jobs 1006–1009, products BRENT, BRENT2, KC0012, KC0016, lasers "Ventis 1/2"). |

Use these labels throughout: `source fact` (cite the object file), `stakeholder statement`, `inference`, `product decision`, `unavailable`, and `conflict`.

## Questions from the objects

Ranked by what the answer changes in the plan. Answer from the top; stop at any point.

| ID | Question | Raised by (object file / catalog row) | What the answer changes | Answer | Label |
|---|---|---|---|---|---|
| D-01 | Is this file in production use, and is the data in it real? The screenshots show test data ("Test Entry from Brent"), and many screens look unfinished. | screenshots; `objects/Bad_Idea_New.fmp12/layouts/140-Weld_Queue_Partial.txt`, copies 163/164 | Whether we migrate data at all (03), or rebuild from the design and load reference data only. Default: treat as a pilot; migrate reference/master data, and jobs only if the owner asks. Owner: shop owner. Waits: I5 (data migration). | Stakeholder (2026-12-09): "this is a public repo, I don't know if it's real." Provenance of the data is unknown. Plan keeps the default (pilot: migrate master/reference data; jobs only on request) and treats the source as non-production until shown otherwise. | unavailable (stakeholder statement) |
| D-02 | What do the status sequences mean? Scripts filter jobs by OrderStatus `Sequence` 0..1 (Job Entry), 1..3 (active queue), 5 (completed), and tasks by ProcessID `Sequence` (laser = 1) and ProcessStatus. The values are data, not in the DDR. Please export OrderStatus (7 rows), ProcessStatus and ProcessID (7 rows). | `objects/Bad_Idea_New.fmp12/scripts/6-FilterJobEntry.txt`, `objects/Bad_Idea_New.fmp12/scripts/42-22_GetQueue.txt`, `objects/Bad_Idea_New.fmp12/scripts/40-20_GetLaserQueue.txt`, `objects/Bad_Idea_New.fmp12/scripts/45-FilterLaserQueue.txt`, `objects/Bad_Idea_New.fmp12/scripts/60-29_GetLaserQueue.txt` | Queue definitions and status enums (07 BR-QUEUE-*, 04 seed data). Default: seed the status tables from an export; until then use the names seen in value lists and screenshots (Entry, In Queue, In Progress, On Hold, Pending, Canceled, Completed; tasks Waiting, Ready, In Work, Paused, Completed). Waits: I2. | Stakeholder (2026-12-09): does not know; is exporting the status tables now. Default stays until the export arrives. | unavailable (stakeholder statement) |
| D-03 | Who uses the system, in which roles? Today the file signs in automatically as one Admin account with an empty password, so everybody has full access. Are there office staff (job entry, scheduling), station operators (laser, brake, weld, blast, tap, finishing) and a manager? | `objects/Bad_Idea_New.fmp12/file/0-options.txt`, `objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt`, `objects/Bad_Idea_New.fmp12/privilege-sets/` | Roles and policies (08), login design. Default: roles ADMIN, OFFICE, OPERATOR, VIEWER (product decision). Waits: I1. | Stakeholder (2026-12-09): users are "a company; look them up". A web search for "Bad Idea Supply Co" (the name on the screens) found no matching business, so no user groups could be inferred. Default roles stand (product decision). | stakeholder statement |
| D-04 | How is the file deployed today: one local Mac, shared via peer-to-peer, or hosted? No privilege set holds `fmapp`. Are shop-floor stations on tablets/PCs? | `objects/Bad_Idea_New.fmp12/extended-privileges/3-fmapp.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/4-fmreauthenticate10.txt` | Hosting, device layout of queue screens (02, 06). Default: web app on shop-floor PCs/tablets, one server. | | unavailable |
| D-05 | Job completion: only the old "23 MoveToNextProcess" (called from the "Old" queue layouts only) ever sets a job to "Completed". The current Complete scripts do not. How should a job become Completed? | `objects/Bad_Idea_New.fmp12/scripts/43-23_MoveToNextProcess.txt`, `objects/Bad_Idea_New.fmp12/scripts/65-31_CompleteBrake.txt` | Job lifecycle rule (07). Default: job is Completed when its last routing task completes (product decision, marked). | Stakeholder (2026-12-09): does not know. Default stands: job Completed when its last routing task completes (product decision). | unavailable (stakeholder statement) |
| D-06 | Time capture: Pause/Complete scripts restore saved finds with `==$JobID` (and `==$ProcessID`, `==$ProductID` at stations) plus an empty stop time. FileMaker evaluates the variables, so the stop time is stamped on the first open row found; if more than one row is open for the same job or task, only one is closed (07 BR-TIME-10, corrected by the rule audit). TaskTimes elapsed-time calculations reference deleted fields (`<Field Missing>`). Do station times and averages work today, and are they needed (estimates, scheduling totals)? | `objects/Bad_Idea_New.fmp12/scripts/41-21_CompleteLaser.txt`, `objects/Bad_Idea_New.fmp12/scripts/63-31_PauseBrake.txt`, `objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt`, `objects/unresolved.tsv` | Time tracking and estimate rules (07 BR-TIME-*). Default: rebuild time capture as intended (start/stop per task, elapsed = stop − start), and do not migrate existing elapsed values. | | unavailable |
| D-07 | Station queue parameters: Weld, Blast, Tap and Finishing queues all pass process sequence 3 to the queue filter (Brake passes 2); the "Queues > Finishing" nav button opens Finishing Scheduling, so Finishing Queue is unreachable. Bugs or intent? | `objects/Bad_Idea_New.fmp12/scripts/48-FilterQueueJobs.txt`, `objects/Bad_Idea_New.fmp12/layouts/146-Weld_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` | Queue rules and navigation (07, 06). Default: each station queue shows tasks of its own process. | | unavailable |
| D-08 | Profiles: closing a Blast profile card runs the Brake close script (sets the product's brake profile). "Edit" scripts open whatever profile is in the found set. Should Parts Entry edit exactly the product's brake and blast profiles? Are BrakeProfilesForProduct (6 rows) and BlastProfileForProduct (4 rows), which nothing uses, needed (many profiles per product)? | `objects/Bad_Idea_New.fmp12/scripts/29-15_CloseNewBrakeProfile.txt`, `objects/Bad_Idea_New.fmp12/layouts/49-BlastProfile.txt`, `objects/Bad_Idea_New.fmp12/tables/157-BrakeProfilesForProduct.txt`, `objects/Bad_Idea_New.fmp12/tables/173-BlastProfileForProduct.txt` | Product model (04), profile operations (07). Default: one brake and one blast profile per product; drop the two unused tables. | | unavailable |
| D-09 | Are the external FileMaker files "Content Management" (authorized to read this file) and "Laser Parts Finale Setup Converted" still used? Nothing in this file uses them. | `objects/Bad_Idea_New.fmp12/data-sources/`, `objects/Bad_Idea_New.fmp12/auth-files/` | Scope and integrations (05 EXT-*). Default: out of scope; confirm Content Management does not read this file. | | unavailable |
| D-10 | Container files (part images, cut sheet images, brake/weld/tap/finishing step images): how many and how large; which are stored externally in `Content Management/`? | `objects/Bad_Idea_New.fmp12/base-directories/0-BaseDirectory.txt`, container fields in tables 149, 151, 158, 162, 165, 172 | File storage design and migration (03, 04). Default: object storage, migrate all. | Stakeholder (2026-12-09): does not know; is exporting what they can. Default stands until the export arrives. | unavailable (stakeholder statement) |
| D-11 | Keys: several key fields have no unique rule (ShippingID, BlastProfileID, WeldProfileID, TapToolingID, ProcessID, ProcessStatus StatusID, Welder) and composite keys are unchecked (ProductOnSheet, SubJob, SubJobTask, WeldProfilesForProduct). Can we profile the data for duplicates and orphans? Which table owns TapToolingID? | graph rows 69, 73, 75, 80, 92, 100, 111, 118, 136, 141; tables 150, 152, 161, 164, 171, 176 | Primary/foreign keys and constraints (04). Default: surrogate ids; natural keys unique; migration rejects duplicates for review. | | unavailable |
| D-12 | Cascade deletes: deleting a Product deletes its tap tooling links, and each link deletes its TapToolingDetail (shared tooling could be lost); deleting one ProductOnSheet row deletes all laser files of that cut sheet; deleting a task deletes its time entries. Keep any of these? | `objects/Bad_Idea_New.fmp12/relationships/68-TapToolingForProduct_ProductEntry.txt`, `objects/Bad_Idea_New.fmp12/relationships/69-TapToolingForProduct_TapToolingDetail.txt`, `objects/Bad_Idea_New.fmp12/relationships/166-QuantitySheetEntry_CutSheetFilesForSheetEntry.txt`, `objects/Bad_Idea_New.fmp12/relationships/188-TaskTimes_QueueSubJobTask.txt` | FK `ON DELETE` (04). Default: keep 188 (task → times) and product → tap links; do not delete shared TapToolingDetail or sheet files. | | unavailable |
| D-13 | Printing: completing a task goes to the Master Job Print Layout and prints, and the layout's own OnLayoutEnter also prints (possible double print). What must the printed job sheet show, and should it print on every completion? | `objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt`, `objects/Bad_Idea_New.fmp12/scripts/75-PrintDetailSheet.txt` | Print/report (05, 06). Default: printable job sheet on demand, offered after completion. | | unavailable |
| D-14 | One job per laser: only button hide rules (Laser::JobInWork) stop a second job starting on a busy laser; scripts do not check. Should the target enforce it? Same for stations: no check that a task is Ready before Start. | `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt`, `objects/Bad_Idea_New.fmp12/scripts/46-21_StartLaser.txt`, `objects/Bad_Idea_New.fmp12/scripts/62-31_StartBrake.txt` | Server-side guards (07). Default: enforce both on the server. | | unavailable |
| D-15 | Un-releasing a job: "16 Remove Subjobs" deletes job lines but not their tasks and has no caller. Is un-release needed? | `objects/Bad_Idea_New.fmp12/scripts/32-16_Remove_Subjobs.txt` | Job operations (07). Default: allow cancel of a released job (status Canceled), no delete. | | unavailable |
| D-16 | Are the 41 drop-candidate layouts (no caller) still used (raw "Table Views", the five "Old" queues, "Weld Queue Partial", "CutSheet Entry Copy", "Parts Entry Copy", layout 64 with missing table)? Layout 163 has extra fields (Material Usage/Cost, Cut Time, LaserCost, Notes): are these wanted? | `explorers/layouts/csv/` rows with target `drop-candidate` | UI scope (06). Default: drop; carry layout 163's extra CutSheet fields in the schema only. | | unavailable |
| D-17 | Are the 11 scripts with no caller dead (2, 3, 11, 14, 22, 25, 26, 32, 37, 39, 66), including "Sort by Status" whose field and value list are deleted? | `explorers/scripts/csv/` owner `drop-candidate`; `objects/unresolved.tsv` | Business logic scope (07). Default: drop. | | unavailable |
| D-18 | Scheduling menu: items pass "Laser Schedule" etc., but layouts are named "Laser Scheduling", and the menu set is never installed. Drop? | `objects/Bad_Idea_New.fmp12/custom-menus/26-Scheduling.txt`, `objects/Bad_Idea_New.fmp12/scripts/73-GoToLayoutMenu.txt` | Navigation (06). Default: drop; the nav bar covers it. | | unavailable |
| D-19 | Status lists differ by screen: Job Entry offers Canceled/In Queue/Entry/On Hold/Pending; Master Queue offers Canceled/In Queue/In Progress/On Hold/Pending. Are these the allowed manual transitions per screen? | `objects/Bad_Idea_New.fmp12/value-lists/35-vlJobEntryQueueStatus.txt`, `objects/Bad_Idea_New.fmp12/value-lists/41-vlMasterQueueStatusLaser.txt` | Job status state machine (07). Default: yes. | | unavailable |
| D-20 | Product routing: the product's process checkbox (Brake, Weld, Blast, Tap, Finishing) defines its routing; Laser always comes first and "Completed" last. Can a product skip laser? Can the order change? | `objects/Bad_Idea_New.fmp12/tables/149-Product.txt`, `objects/Bad_Idea_New.fmp12/scripts/8-2_Copy_SubJobs.txt` | Routing model (04 product_process, 07). Default: fixed order by ProcessID sequence. | | unavailable |
| D-21 | Laser status on Job: `Job::LaserStatus` defaults to "Ready" and also looks itself up through relationship 150 (keyed on the same field). Intended? | `objects/Bad_Idea_New.fmp12/tables/148-Job.txt`, `objects/Bad_Idea_New.fmp12/relationships/150-Job_LaserStatus.txt` | Job laser state (04). Default: laser state derived from the laser task status. | | unavailable |
| D-22 | Unused value lists (22 vlCutSheetDropDown Copy, 34 vlJobQueueProductID) and missing value list 17 (inactive validation on ProductID): drop? | `explorers/value-lists/csv/`; `objects/unresolved.tsv` | none beyond cleanup. Default: drop. | | unavailable |
| D-23 | Six table occurrences appear only on the graph (MaterialOnPartEntry, ShippingJobQueue, QueueWelder, CutSheetFilesForTasks, LaserForDropDown, CutSheetFilesForJobEntry). Drop? | `explorers/graph/csv/table-occurrences/` use `unused` | none (no target equivalent). Default: drop. | | unavailable |
| D-24 | Is serial numbering on for Job.JobID, and what is the next value? JobID is Text validated as numeric: keep as text or integer? | `objects/Bad_Idea_New.fmp12/tables/148-Job.txt` | Job number generation (04). Default: integer job number from a sequence started above the current max. | | unavailable |
| D-25 | The re-authenticate-after-10-minutes privilege (FileMaker Go) is set: what idle timeout should the target use? Do floor stations stay signed in all day? | `objects/Bad_Idea_New.fmp12/extended-privileges/4-fmreauthenticate10.txt` | Session policy (08). Default: long-lived station sessions; 12-hour office sessions. | | unavailable |
| D-26 | Laser program files: can a cut sheet have several files per laser, or exactly one per (cut sheet, laser)? | `objects/Bad_Idea_New.fmp12/tables/182-CutSheetFilesForSheets.txt` | Unique constraint (04). Default: one per (cut sheet, laser). | | unavailable |

## Goals and scope

| ID | Question | Answer | Label | Consequence / open issue |
|---|---|---|---|---|
| D-27 | Migration driver and success measure | | unavailable | Default: replace an unfinished FileMaker app with a maintainable web app usable on the shop floor |
| D-28 | In-scope offices/files/workflows | | unavailable | Default: this one file; all six stations |
| D-29 | Explicitly retire/simplify/preserve | | unavailable | See D-16, D-17, D-18 |
| D-30 | Deadline/budget/parallel operation | | unavailable | Default: no parallel run beyond one week |
| D-31 | Rollback and acceptable outage/data loss | | unavailable | Default: keep FileMaker file read-only for 30 days |

## Users, identity, and authorization

| ID | Question | Answer | Label | Consequence / open issue |
|---|---|---|---|---|
| D-32 | Current/projected users and concurrency | | unavailable | Default: under 25 users, under 15 concurrent |
| D-33 | Identity provider and MFA | | unavailable | Default: built-in email/password for office, PIN or shared station login for floor (product decision) |
| D-34 | Account invite/reset/mapping plan | | unavailable | DDR has no password/hash; only Admin exists, so all users are new |
| D-35 | Disabled accounts and service principals | | unavailable | [Guest] inactive; none needed |
| D-36 | Role/capability ownership and approvers | | unavailable | See D-03 |
| D-37 | Record/field/operation exceptions | | unavailable | No record or field rules exist today |
| D-38 | API/export/admin access channels | | unavailable | No Data API, OData, ODBC or WebDirect today |

## Workflows and business invariants

| ID | Domain/workflow | Current purpose | Must preserve/change | Failure/exception behavior | Object files | Decision owner |
|---|---|---|---|---|---|---|
| D-39 | Job release ("Move To Job Queue") | Create job lines and routing tasks | preserve; see D-20 | Error capture off; empty finds show FileMaker dialogs | `objects/Bad_Idea_New.fmp12/scripts/8-2_Copy_SubJobs.txt` | shop owner |
| D-40 | Laser start/pause/complete | Track laser runs per job | preserve; fix time capture (D-06) | Zero-product loop risk | `objects/Bad_Idea_New.fmp12/scripts/46-21_StartLaser.txt`, `objects/Bad_Idea_New.fmp12/scripts/59-21_PauseLaser.txt`, `objects/Bad_Idea_New.fmp12/scripts/41-21_CompleteLaser.txt` | shop owner |
| D-41 | Station start/pause/complete | Track tasks per station, advance routing | preserve; see D-05, D-07 | none shown | `objects/Bad_Idea_New.fmp12/scripts/62-31_StartBrake.txt`, `objects/Bad_Idea_New.fmp12/scripts/63-31_PauseBrake.txt`, `objects/Bad_Idea_New.fmp12/scripts/65-31_CompleteBrake.txt` | shop owner |
| D-42 | Scheduling | Assign tasks/jobs to dates (and lasers); daily total ≥ 8:00 shown dark red | preserve | none | layouts 117, 128, 158–161 | scheduler |

## Data migration

| ID | Topic | Answer/decision | Evidence needed |
|---|---|---|---|
| D-43 | Source record/container volumes | unavailable | record counts, container export |
| D-44 | Candidate keys/duplicates/orphans | unavailable (D-11) | column profiles |
| D-45 | Historical/audit retention | unavailable | policy |
| D-46 | Source timezone and DST policy | unavailable | office location |
| D-47 | Empty/null/encoding/decimal handling | unavailable | profiles |
| D-48 | Calculated/summary value treatment | Default: recompute, do not migrate (product decision) | rule decision |
| D-49 | Rejected-row correction ownership | unavailable | runbook |
| D-50 | Parallel-write reconciliation | Default: no parallel writes; freeze FileMaker at cutover | cutover design |

## UI and access patterns

| ID | Topic | Answer | Evidence/status |
|---|---|---|---|
| D-51 | Desktop/mobile/tablet/offline | unavailable (D-04) | |
| D-52 | Most-used and highest-risk screens | inference: Master Job Queue, station queues, Job Entry | screenshots |
| D-53 | Data density/navigation preferences | inference: dense lists with a top nav bar | screenshots |
| D-54 | Accessibility requirements | unavailable | |
| D-55 | Print/report/device workflows | job sheet print (D-13) | layout 162 |
| D-56 | Current pain points worth redesigning | unavailable | |

Screenshots supplied (16), covering: Master Job Queue (`SCR-20261209-gmik.png`), Cut Sheet Entry (`SCR-20261209-gmtw.png`), and the Job Entry, Parts Entry, queue and scheduling screens in the remaining files. Screens without a screenshot (dialogs 49/59, print layout 162) stay behavior-ready only.

## Existing technology and operations

| ID | Topic | Answer/fact | Hard constraint? | Evidence |
|---|---|---|---|---|
| D-57 | Existing repository stack | source fact: the repository holds only `.gitignore` and `filemaker-source/`; no stack chosen | no | repo |
| D-58 | Team languages/frameworks | unavailable | | |
| D-59 | Hosting/network/data residency | unavailable | | |
| D-60 | CI/CD, observability, backup/restore | unavailable | | |
| D-61 | Security/compliance requirements | unavailable | | |
| D-62 | Native/offline/real-time clients | unavailable; queues likely need live refresh | | |

## Integrations and reports

| ID | Integration/report | Direction | Contract/data | Auth/secrets owner | Retry/audit | Must preserve? |
|---|---|---|---|---|---|---|
| D-63 | Content Management FileMaker file | inbound (authorized to open this file) | unknown | unknown | n/a | unavailable (D-09) |
| D-64 | Printed job sheet | outbound (paper) | layout 162 | n/a | n/a | inference: yes (D-13) |

No `Insert from URL`, mail, import or export steps exist.

## Conflicts and open decisions

| ID | Source evidence | Stakeholder statement | Risk | Required resolution | Owner |
|---|---|---|---|---|---|
| D-65 | Security is off in practice (auto-login as Admin) vs three defined privilege sets | none | Role design without evidence | D-03 | shop owner |

## Approved requirements

| Requirement | Acceptance evidence | Priority | Owner |
|---|---|---|---|
| none yet | | | |
