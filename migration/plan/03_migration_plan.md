# Migration Plan

The FileMaker solution `Bad Idea New.fmp12` becomes a web application. The stack is the one recommended in 02 (product decision): a TypeScript modular monolith with a REST/JSON API, PostgreSQL 16 and object storage. 07 owns every rule and 08 owns every policy; this file cites their ids and does not restate them.

## Scope and evidence baseline

| Item | Value/status |
|---|---|
| Source implementations/files | One file, `Bad Idea New.fmp12`. Two referenced external files, "Content Management" and "Laser Parts Finale Setup Converted", are out of scope until D-09 is answered. |
| DDR export and `objects/index.tsv` | DDR from FileMaker 26.1.2 dated 12/9/2026; 402 object files; `catalog_contract.py verify` passes for all 8 explorers (00). |
| In-scope workflows/data/history | Job entry and release, the laser and five station queues, scheduling, time capture, master data (parts, profiles, cut sheets, lasers) and the printed job sheet. History: all jobs and time entries if D-01 says the data is real; otherwise only master and reference data. |
| Target stack/architecture decision | 02 (product decision, pending D-58 and D-59) |
| Parallel-operation/cutover model | Big-bang cutover after a rehearsal. No parallel writes, no write-back to FileMaker (D-30, D-50 defaults). |
| Unavailable evidence/open decisions | All D- answers are `unavailable` (01). The most consequential are D-01 (is the data real), D-02 (status and sequence data), D-03 (users and roles), D-05 (job completion), D-06 (time capture), D-07 (station filters) and D-10 (containers). |

A new DDR export needs a new explode and new catalogs. `catalog_contract.py verify` fails on a catalog made from the old one.

## Release increments

The increments set the build order. Go-live is a single cutover after I6, because all stations share `job`, `sub_job` and `sub_job_task`, and splitting go-live would leave two systems of record (02 "Migration strategy", D-30).

| Increment | User/business outcome | Object files | Schema/operations/UI | Authorization | Dependencies | Size | Exit evidence | Rollback |
|---|---|---|---|---|---|---|---|---|
| I1 Foundation and access | Users sign in. Admins manage users, roles, station devices and reference data. | `objects/Bad_Idea_New.fmp12/file/0-options.txt`, `objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt`, `objects/Bad_Idea_New.fmp12/privilege-sets/1-Full_Access.txt`, tables 154, 174, 175, 177, 181, 168 | 04 identity tables (`app_role`, `app_user`, `station_device`, `audit_event`, `user_station`), `idempotency_key`, and reference tables (`order_status`, `process_status`, `process_id`, `shipping`, `welder`, `laser`, `material`) with `active`, `is_system` and `row_version`; OP-REF-01, OP-REF-02; UI-12, UI-13, UI-14 | AP-01, AP-07, AP-08, AP-13, AP-14 | D-02, D-03, D-33 | M | default-deny tests T-08-*; status seeds match the D-02 export | drop the environment |
| I2 Master data | Office staff maintain parts with their routing, process profiles, images, cut sheets, parts on sheet and laser program files. | tables 149, 150, 151, 156, 158–167, 171, 172, 182; layouts 42, 44, 49, 59; scripts 9, 10, 19, 23, 28, 29, 76–81 | `product`, `product_process`, the profile and container tables, `stored_file`, `cut_sheet`, `product_on_sheet`, `cut_sheet_files_for_sheets`; OP-PROD-01..04, OP-CUT-01..02; UI-03, UI-04, UI-05, UI-06 | AP-03, AP-10, AP-11 | I1; D-08, D-10, D-12, D-20, D-26 | L | T-07 PROD/CUT tests; container upload and download | revert the migration |
| I3 Job entry and release | Office staff create jobs and release them into a routing of tasks. The Master Job Queue shows active jobs. | tables 148, 152, 176; layouts 33, 75; scripts 6, 8, 27, 50, 60 | `job`, `sub_job`, `sub_job_task`, `order_status_transition`, `v_job_production`, `v_sub_job_progress`; OP-JOB-01..05, OP-JOB-07; UI-01, UI-02 | AP-02, AP-07 | I2; D-02, D-15, D-19, D-20, D-24 | L | release test fixtures (T-07 JOB) equal FileMaker results on the sample jobs from the screenshots | revert |
| I4 Laser station | Laser operators work the laser queue: start, pause, resume, complete, with time capture. One job per laser is enforced. | tables 181, 184; layouts 87; scripts 40, 41, 45, 46, 59 | `laser_task_times`, `laser.job_in_work`; OP-LASER-01..04, OP-JOB-06 (internal); UI-07 | AP-05, AP-06 | I3; D-06, D-14 | M | T-07 LASER, T-05 command and concurrency tests | revert |
| I5 Other stations | Brake, weld, blast, tap and finishing operators work their queues; completion advances the routing and completes the job. | tables 176, 185; layouts 133, 146, 155, 156, 157; scripts 42, 48, 61, 62, 63, 65 | `task_times`, `v_sub_job_task_estimate`; OP-STATION-01..04, OP-TIME-01, OP-TIME-02; UI-08 | AP-05, AP-06 | I4; D-05, D-07, D-14 | M | T-07 STATION/TIME tests; job reaches Completed (D-05) | revert |
| I6 Scheduling, print and data migration rehearsal | Schedulers assign dates and lasers and see daily load. Job sheet prints. A full migration rehearsal is validated. | layouts 117, 128, 158–161, 162; scripts 51, 52, 53, 67, 72, 75 | `v_laser_daily_load`, `v_task_daily_load`; OP-SCHED-01..03, OP-SYS-01; UI-09, UI-10, UI-11; migration scripts | AP-04, AP-09, AP-12 | I5; D-13, D-42, D-43..D-49 | M | validation matrix below all green on the rehearsal | rerun the load |
| Cutover | FileMaker frozen and made read-only; final load; users invited | all | | | I6 | S | sign-off checklist below | switch users back to the FileMaker file, which stays unchanged for 30 days (D-31) |

Every increment builds its server-side guards and negative authorization tests before it exposes the workflow. A policy that spans increments is owned by the first increment that needs it and retested by the later ones (AP-07 from I1, AP-05 from I4).

## Foundation gates

- [ ] Repository/runtime versions and CI quality gates are reproducible (I1).
- [ ] Database schema decisions resolve source keys, TO aliases, compound relationships, validation changes, containers, and timezone policy (04; open: OD-04-02 text-key FKs, OD-04-04 timezone, D-11 profiles).
- [ ] Identity provisioning and default-deny authorization skeleton exist before user data operations (08, I1).
- [ ] Audit actor/time/reason and sensitive-field logging/masking rules are defined (`audit_event` in 04, AP-13; no sensitive personal data found in the DDR).
- [ ] Backup, restore, observability, secret management, and environment promotion are tested.
- [ ] Source-to-target traceability identifiers are retained (FileMaker keys kept as unique columns, `fm_record_id` on keyless tables, 04).

## Rules and policies by increment

| Increment | Business rule ids (`07`) | Authorization policy ids (`08`) | Discovery answers (`D-`) |
|---|---|---|---|
| I1 | BR-REF-01, BR-REF-02, BR-REF-03, BR-REF-04, BR-REF-05, BR-SYS-04 | AP-01, AP-07, AP-08, AP-13, AP-14 | D-02, D-03, D-18, D-25, D-33 |
| I2 | BR-PROD-01, BR-PROD-02, BR-PROD-03, BR-PROD-04, BR-PROD-05, BR-PROD-06, BR-CUT-01, BR-CUT-02, BR-CUT-03, BR-CUT-04 | AP-03, AP-10, AP-11 | D-08, D-10, D-11, D-12, D-20, D-26 |
| I3 | BR-JOB-01, BR-JOB-02, BR-JOB-03, BR-JOB-04, BR-JOB-05, BR-JOB-06, BR-JOB-07, BR-JOB-10, BR-JOB-11, BR-JOB-12, BR-JOB-13, BR-SYS-01 | AP-02 | D-15, D-19, D-24, D-39 |
| I4 | BR-JOB-08, BR-LASER-01, BR-LASER-02, BR-LASER-03, BR-LASER-04, BR-LASER-05, BR-LASER-06, BR-LASER-07, BR-LASER-08, BR-TIME-01, BR-TIME-02, BR-TIME-03, BR-TIME-04 | AP-05, AP-06 | D-06, D-14, D-21 |
| I5 | BR-JOB-09, BR-STATION-01, BR-STATION-02, BR-STATION-03, BR-STATION-04, BR-STATION-05, BR-STATION-06, BR-STATION-07, BR-STATION-08, BR-STATION-09, BR-STATION-10, BR-TIME-05, BR-TIME-06, BR-TIME-07, BR-TIME-08, BR-TIME-09, BR-TIME-10, BR-TIME-11 | (AP-05, AP-06 retested) | D-05, D-07, D-46 |
| I6 | BR-SCHED-01, BR-SCHED-02, BR-SCHED-03, BR-SCHED-04, BR-SYS-02, BR-SYS-03 | AP-04, AP-09, AP-12 | D-13, D-42 |

Every rule (65) and every policy (14) lands in exactly one increment.

## UI implementation

| Screen/flow | Evidence readiness | Data/operations | States/errors/accessibility | Source trace | Acceptance test |
|---|---|---|---|---|---|
| UI-01 Master Job Queue | behavior-ready (screenshot `SCR-20261209-gmik.png`) | OP-JOB-04, OP-JOB-07 | 06 | layout 75 | T-06-* |
| UI-02 Job Entry | behavior-ready (`gmjl`) | OP-JOB-01..05 | 06 | layout 33 | T-06-* |
| UI-03 Parts Entry | behavior-ready (`gmvd`) | OP-PROD-01..04 | 06 | layout 42 | T-06-* |
| UI-04 / UI-05 profile dialogs | behavior-ready only (no screenshot) | OP-PROD-03 | 06 | layouts 59, 49 | T-06-* |
| UI-06 Cut Sheet Entry | behavior-ready (`gmtw`) | OP-CUT-01..02 | 06 | layout 44 | T-06-* |
| UI-07 Laser Queue | behavior-ready (`gmpp`, empty list) | OP-LASER-01..04, OP-TIME-01 | 06 | layout 87 | T-06-* |
| UI-08 Station Queue | behavior-ready (`gmqg`, `gmra`, `gmrr`, `gmsj`; none for Finishing 157) | OP-STATION-01..04, OP-TIME-01 | 06 | layouts 133, 146, 155, 156, 157 | T-06-* |
| UI-09 / UI-10 Scheduling | behavior-ready (`gmkg`, `gmlc`, `gmlw`, `gmms`, `gmnp`, `gmoj`, `gmte`) | OP-SCHED-01..03 | 06 | layouts 117, 128, 158–161 | T-06-* |
| UI-11 Job sheet print | behavior-ready only (no screenshot) | OP-SYS-01 | 06 | layout 162 | T-06-* |
| UI-12, UI-13, UI-14 (new screens) | inventory-only: product design needed | OP-REF-01/02, 08 | 06 | none | design task first |

No screen is implementation-ready until devices (D-04) and roles (D-03) are confirmed.

## Integration and reporting plan

| Boundary/report | Direction | Contract | Auth/secrets | Retry/idempotency/audit | Reconciliation test |
|---|---|---|---|---|---|
| Printed job sheet (UI-11) | outbound (paper) | 05 job-sheet projection of the fields on layout 162 | AP-09 | n/a | compare against a FileMaker printout of the same job |
| EXT-01 Content Management | inbound read today (authorization only) | unknown | unknown | n/a | none until D-09 confirms it |

There is no `Insert from URL`, mail, import or export in the DDR.

## Data migration runbook

### Extract and stage

- [ ] Freeze/version each source export with hashes, counts, encoding, timezone, and export criteria (export each base table to CSV or through FileMaker's Save-as-XML/ODBC; record the office timezone, D-46).
- [ ] Export stable source identifiers and relationship keys (all key fields named in 04 appendix, plus FileMaker record id for keyless tables).
- [ ] Inventory container files with size/content hash and missing/corrupt status (6 container fields; external directory `Content Management/`, D-10).
- [ ] Raw DDR XML, Save-as-XML and `*.fmp12` stay ignored through `.gitignore`, and `migration/objects/` and `filemaker-source/exports/` are tracked because the user says the source and its data are public.
- [ ] Record rejected source rows without silently dropping them.

### Transform and load

| Source field/table | Target | Transformation/decision | Null/empty/timezone/encoding rule | Reject handling | Reversible mapping |
|---|---|---|---|---|---|
| Job::JobID (text, numeric) | `job.job_id` integer | cast; sequence starts above source max (04 starts at 1018, D-24) | non-numeric → reject | reject file | keep source value |
| Product::chkSubProcesses (checkbox) | `product_process` rows | split return-delimited values (BR-PROD-02) | unknown process name → reject | reject file | rebuild checkbox text |
| SubJob, SubJobTask composite keys | surrogate `id` + unique natural key | dedupe check (D-11) | duplicates → reject both for review | reject file | natural keys kept |
| TaskTimes / LaserTaskTimes timestamps | `timestamptz` | interpret in office timezone (OD-04-04, D-46) | empty stop → open entry. The source stamps the stop time on the first open row only (07 BR-TIME-10), so a task or job can have several open rows; the 04 partial unique indexes allow one, so the extra open rows are rejected for review (OD-04-26) | reject file | source text kept in staging |
| TaskTimes elapsed calcs (`<Field Missing>`) | not migrated; recomputed from start/stop (BR-TIME-05) | | | | |
| Job::LaserStatus | not stored; derived (D-21, OD-04-05) | | | | |
| LaserTaskTimes → `laser_task_times.laser_id`, `cut_sheet_id`, `cut_sheet_file_id` | snapshot columns (04, OD-04-06) | copied from the job's current values at load (inference: no historic value exists) | job without laser or file → NULL | flagged in the load report | source job values kept in staging |
| SubJobTask "Completed" pseudo-tasks | `sub_job.completed_at` (BR-STATION-08) | a line whose pseudo-task is Ready or Completed gets `completed_at` (inference: time of its last Completed task's last stop, else load time); whether the pseudo-task rows load is open (D-05) | — | flagged | pseudo-task rows kept in staging |
| Container fields | `stored_file` + object storage | export files, hash, upload | missing file → reject row reference | reject file | file name kept |
| Globals (26) | not migrated (UI session state) | | | | |
| Tables 157, 173, 179 | not migrated (D-08, OD-04-23) | | | | |

- Load in dependency order: reference tables (`order_status` before `order_status_transition`) → material, laser, shipping, welder → profiles → product, product_process → cut_sheet → product_on_sheet, cut_sheet_files_for_sheets → containers → job → sub_job → sub_job_task → task_times, laser_task_times. One cycle: `laser.job_in_work` → `job` and `job.laser_id` → `laser`. Load `laser` without `job_in_work`, then set it after jobs load.
- Reconcile parallel writes or enforce an explicit freeze window: freeze (D-50).
- Make reruns idempotent (truncate the staging and target schemas per run) and record batch and version lineage.
- Seed the job-number sequence from the source maximum at cutover.

### Validation matrix

| Check | Source baseline | Target result | Tolerance | Status/evidence |
|---|---|---|---|---|
| Row count by defined export scope | per table export count | per table count | exact/explained | pending rehearsal |
| Per-column null/distinct/min/max/length/domain | profile of the export | same profile | exact | pending |
| Stable-value hashes/canonical checksums | hash of the key and text columns | same | exact | pending |
| Candidate-key duplicates and relationship orphans | D-11 profile | 0 after rejects | rejects explained | pending |
| Containers: count/bytes/content hashes | container inventory | object storage listing | exact | pending |
| Encoding/decimal/timezone/DST edge cases | sample rows around DST | same instants | exact | pending |
| Ownership/authorization attributes | none in source (single Admin) | `recorded_by_user_id` NULL for legacy rows | exact | pending |
| Business totals/calculated invariants | sheets needed, laser elapsed sums per job, part quantities per job | recomputed views | exact, except TaskTimes elapsed (broken in source, BR-TIME-05) | pending |
| Rejected/changed rows with reasons | reject files | reviewed by the owner | all explained | pending |
| Target constraint/negative cases | n/a | constraint tests | all pass | pending |

Random samples of migrated rows add to this matrix; they never replace it.

## Test strategy

- Semantic fixtures for tier1 rules, built from the object files and the non-secret test data visible in the screenshots (jobs 1006–1009). T-07-01..35.
- Unit tests for calculations and transitions (sheets needed, routing creation, next-task advance, elapsed time) and FileMaker coercion edge cases (text keys compared without case, empty versus NULL; OD-04-20, OD-04-21).
- Integration tests for command transactions, concurrent Start on the same laser, idempotent retries (T-05-*).
- Authorization tests for every forbidden path (T-08-01..20).
- UI workflow and accessibility tests only at the readiness claimed above (T-06-*).
- Migration rehearsal on production-shaped data with restore and rerun tests (I6).
- Parallel-run business reconciliation: none planned (no parallel run); the rehearsal replaces it.

## Cutover and rollback

| Decision/check | Owner | Deadline | Evidence |
|---|---|---|---|
| Final source freeze or delta strategy | shop owner | cutover day −1 | FileMaker set read-only; final export hashes |
| Account invitation/IdP mapping | admin | cutover day −3 | all users invited (no FileMaker accounts to map; only Admin exists) |
| Final migration validation sign-off | shop owner | cutover day | validation matrix green |
| Monitoring/support/training | dev lead | cutover day −5 | station operators trained on UI-07/UI-08 |
| Rollback trigger and decision authority | shop owner | defined before cutover | blocking defect in release or station actions within the first week |
| Target-to-FileMaker write-back capability/limit | dev lead | n/a | none: no write-back is built |

After the first job is released or a task is completed in the new system, rollback means re-entering those changes in FileMaker by hand. Before that point, rollback only means pointing users back to the unchanged FileMaker file.

## Risk and decision register

| ID | Risk/open decision | Evidence | Likelihood/impact | Mitigation/proof | Owner/status |
|---|---|---|---|---|---|
| OD-03-01 | The source data may be test data | screenshots; D-01 | high / scope | ask before I6; load reference data only if so | shop owner / open |
| OD-03-02 | Status and sequence values unknown | D-02; OD-07-01 | certain / queue definitions wrong | export three tables before I1 | shop owner / open |
| OD-03-03 | Roles invented, not measured | D-03; OD-08-01 | certain / access design | confirm user groups before I1 | shop owner / open |
| OD-03-04 | Job completion rule not in current scripts | D-05; OD-07-02 | certain / job lifecycle | product decision before I5 | shop owner / open |
| OD-03-05 | Station elapsed time broken in source (deleted fields) | D-06; BR-TIME-05 | certain / historic averages unusable | recompute from start/stop; do not migrate elapsed | dev lead / open |
| OD-03-06 | Concurrency and guard indexes (were missing in 04) | OD-05-01, OD-05-05, OD-04-26 | medium / double starts; legacy rows with several open tasks or time rows fail the new indexes | 04 now has `row_version` and the four partial unique indexes; the load rejects violating legacy rows for review | dev lead / resolved in 04; load report open |
| OD-03-07 | Container volume unknown | D-10 | medium / storage, load time | inventory in I2 | IT / open |
| OD-03-08 | Devices unknown | D-04 | medium / UI layout | site visit before I3 | shop owner / open |

## Completion gate

- [x] `catalog_contract.py verify` passes for every explorer (8 of 8; no custom functions exist).
- [x] Every logic-bearing catalog has a disposition (scripts: 07 appendix; tables and fields: 04 appendix; layouts: 06 appendix; value lists and relationships: 04 appendix; security: 08).
- [x] Every source security dimension has an enforcement owner and negative test (02 "Authorization architecture", 08).
- [ ] Every relationship predicate and target key is resolved or explicitly open (open: D-11 profiles, OD-04-02, OD-04-12, OD-04-14).
- [ ] Data validation exceeds counts/samples and all rejects are accounted for (pending rehearsal, I6).
- [ ] Rollback, restore, and cutover rehearsal evidence is recorded (pending I6).
