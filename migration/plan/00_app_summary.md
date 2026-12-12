# Application Summary

Cite evidence as object file paths: the `path` column of `objects/index.tsv` prefixed with `objects/`. All paths below are relative to this repository: `migration/objects/`, `migration/explorers/` and `migration/plan/`.

## Source

| Item | Value |
|---|---|
| DDR export (folder, date, FileMaker version) | `filemaker-source/ddr/` (`Bad Idea New_fmp12.xml`, `Summary.xml`), DDR created 12/9/2026 6:42:52 AM by FileMaker 26.1.2. The host path in the DDR is omitted. Also supplied: the Save-as-XML export `filemaker-source/saxml/Bad Idea New.xml` (not used by the extractor; available to corroborate) and 16 layout screenshots `filemaker-source/screenshots/SCR-20261209-*.png`. |
| Object files (`objects/index.tsv` rows) | 402 |
| Separators skipped (`-` layouts and scripts, no object file) | 5 (Summary.xml counts 72 layouts; index has 67) |
| Extraction errors | none. 1040 calculations in raw XML, 1040 shown. 21 unresolved references (6 `marker`, 15 `missing`), 0 markers in commented-out code. |

## Application profile

| Attribute | Value | Evidence |
|---|---|---|
| Name and purpose | "Bad Idea New": production tracking for a sheet-metal fabrication shop ("Bad Idea Supply Co." logo on every screen). Jobs (customer orders for a product on a cut sheet) are released into a routing of process tasks (Laser → Brake → Weld → Blast → Tap → Finishing → Completed). Each station has a queue with Start / Pause / Resume / Complete and time capture, plus a per-day scheduling screen. Master data: products (parts) with process profiles and images, cut sheets with material and laser program files, lasers. (inference from object names, scripts and screenshots) | `objects/Bad_Idea_New.fmp12/scripts/8-2_Copy_SubJobs.txt`, `objects/Bad_Idea_New.fmp12/layouts/75-Master_Job_Queue.txt`, screenshots `SCR-20261209-gmik.png`, `SCR-20261209-gmtw.png` |
| FileMaker files | 1 (`Bad Idea New.fmp12`). Two data sources name files outside this DDR set; nothing uses them. | `objects/Bad_Idea_New.fmp12/data-sources/` |
| Tables / table occurrences / relationships | 30 / 88 / 82. Three tables have no occurrence (BrakeProfilesForProduct, BlastProfileForProduct, globalCompleted). Six occurrences are unused. | `objects/Bad_Idea_New.fmp12/tables/`, `explorers/graph/csv/` |
| Layouts | 67 (+5 separators). 19 live screens (16 pages: 4 entry/master screens, 6 queues, 6 scheduling screens; 2 card dialogs; 1 print layout), 7 script-context layouts, 41 drop-candidates (raw table views, "Old" queues, copies). Counts are the layouts CSV `target` column (page 16, modal 2, print 1, script-context 7, drop-candidate 41). | `explorers/layouts/csv/` |
| Scripts | 59. 17 tier1, 5 tier2, 37 tier3; 11 drop-candidates. | `explorers/scripts/csv/` |
| Custom functions | 0 | Summary.xml `CustomFunctions count=0` |
| Value lists | 24 (5 custom, 13 field-based, 6 related/lookup; 2 unused) | `explorers/value-lists/csv/` |
| Privilege sets / accounts / extended privileges | 3 (the FileMaker defaults, unchanged) / 2 (Admin active with empty password; [Guest] inactive) / 10 (only `fmreauthenticate10` held) | `objects/Bad_Idea_New.fmp12/privilege-sets/`, `objects/Bad_Idea_New.fmp12/accounts/` |
| Custom menus / menu sets | 26 / 2. Only menu 26 "Scheduling" has custom items; its set (BadIdeaMenuSet) is installed nowhere. | `explorers/menus/csv/` |

## Files and references

| File | References these files (data sources) | Unresolved data sources | Evidence |
|---|---|---|---|
| Bad Idea New.fmp12 | "Laser Parts Finale Setup Converted" (`file:Laser Parts Finale Setup Converted`), "Content Management" (`file:Content Management`). No table occurrence, script or value list uses either. File access: Content Management is authorized inbound and outbound; Laser Parts Finale Setup Converted outbound only. | both (files not in this DDR set) | `objects/Bad_Idea_New.fmp12/data-sources/1-Laser_Parts_Finale_Setup_Converted.txt`, `objects/Bad_Idea_New.fmp12/data-sources/2-Content_Management.txt`, `objects/Bad_Idea_New.fmp12/auth-files/` |

## Explorer coverage

| Explorer | Kinds | Objects | `catalog_contract.py verify` |
|---|---|---:|---|
| Scripts | scripts | 59 | pass (59 exactly once) |
| Custom functions | custom-functions | 0 | n/a: kind not in index (no custom functions) |
| Tables | tables | 30 | pass (30) |
| Layouts | layouts | 67 | pass (67) |
| Graph | table-occurrences, relationships | 170 | pass (170) |
| Security | privilege-sets, accounts, extended-privileges | 15 | pass (15) |
| Value lists | value-lists | 24 | pass (24) |
| Menus | custom-menus, custom-menu-sets | 28 | pass (28) |
| File | file, data-sources, auth-files, base-directories | 9 | pass (9) |

Every kind in `objects/index.tsv` appears in one row. Total 402.

## Data model

| File | Base table | Role | Regular | Calculated | Summary | Globals | Containers | Key status | Evidence |
|---|---|---|---:|---:|---:|---:|---:|---|---|
| Bad Idea New | Job | entity | 14 | 13 | 0 | 7 | 0 | shown (JobID serial, unique, numeric) | `objects/Bad_Idea_New.fmp12/tables/148-Job.txt` |
| Bad Idea New | Product | entity | 12 | 11 | 0 | 4 | 1 | shown (ProductID unique, data entry only) | `objects/Bad_Idea_New.fmp12/tables/149-Product.txt` |
| Bad Idea New | ProductOnSheet | join | 3 | 0 | 0 | 0 | 0 | needs-profile (CutSheetID, ProductID) | `objects/Bad_Idea_New.fmp12/tables/150-ProductOnSheet.txt` |
| Bad Idea New | CutSheet | entity | 7 | 0 | 0 | 3 | 1 | shown (CutSheetID unique) | `objects/Bad_Idea_New.fmp12/tables/151-CutSheet.txt` |
| Bad Idea New | SubJob | join | 5 | 14 | 0 | 6 | 0 | needs-profile (JobID, ProductID) | `objects/Bad_Idea_New.fmp12/tables/152-SubJob.txt` |
| Bad Idea New | OrderStatus | lookup | 2 | 0 | 0 | 0 | 0 | shown (StatusID unique) | `objects/Bad_Idea_New.fmp12/tables/154-OrderStatus.txt` |
| Bad Idea New | Material | lookup | 4 | 0 | 0 | 0 | 0 | shown (MaterialID unique) | `objects/Bad_Idea_New.fmp12/tables/156-Material.txt` |
| Bad Idea New | BrakeProfilesForProduct | join | 2 | 0 | 0 | 0 | 0 | unresolved (no occurrence; drop-candidate) | `objects/Bad_Idea_New.fmp12/tables/157-BrakeProfilesForProduct.txt` |
| Bad Idea New | BrakeContainers | entity | 4 | 0 | 0 | 0 | 1 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/158-BrakeContainers.txt` |
| Bad Idea New | BlastProfile | lookup | 4 | 0 | 0 | 1 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/159-BlastProfile.txt` |
| Bad Idea New | WeldProfile | lookup | 2 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/160-WeldProfile.txt` |
| Bad Idea New | TapToolingProfile | join | 3 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/161-TapToolingProfile.txt` |
| Bad Idea New | FinishingContainers | entity | 2 | 0 | 0 | 0 | 1 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/162-FinishingContainers.txt` |
| Bad Idea New | WeldProfileSpecs | entity | 5 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/163-WeldProfileSpecs.txt` |
| Bad Idea New | TapToolingDetail | lookup | 3 | 0 | 0 | 1 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/164-TapToolingDetail.txt` |
| Bad Idea New | WeldContainers | entity | 2 | 0 | 0 | 0 | 1 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/165-WeldContainers.txt` |
| Bad Idea New | BrakeProfiles | lookup | 3 | 0 | 0 | 1 | 0 | shown (unique, not strict) | `objects/Bad_Idea_New.fmp12/tables/167-BrakeProfiles.txt` |
| Bad Idea New | Welder | lookup | 1 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/168-Welder.txt` |
| Bad Idea New | WeldProfilesForProduct | join | 3 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/171-WeldProfilesForProduct.txt` |
| Bad Idea New | TapToolingContainers | entity | 2 | 0 | 0 | 0 | 1 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/172-TapToolingContainers.txt` |
| Bad Idea New | BlastProfileForProduct | join | 2 | 0 | 0 | 0 | 0 | unresolved (no occurrence; drop-candidate) | `objects/Bad_Idea_New.fmp12/tables/173-BlastProfileForProduct.txt` |
| Bad Idea New | Shipping | lookup | 2 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/174-Shipping.txt` |
| Bad Idea New | ProcessID | lookup | 4 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/175-ProcessID.txt` |
| Bad Idea New | SubJobTask | entity | 7 | 5 | 2 | 2 | 0 | needs-profile (JobID, ProductID, ProcessID) | `objects/Bad_Idea_New.fmp12/tables/176-SubJobTask.txt` |
| Bad Idea New | ProcessStatus | lookup | 2 | 0 | 0 | 0 | 0 | needs-profile | `objects/Bad_Idea_New.fmp12/tables/177-ProcessStatus.txt` |
| Bad Idea New | globalCompleted | settings-globals | 0 | 0 | 0 | 1 | 0 | none (drop-candidate) | `objects/Bad_Idea_New.fmp12/tables/179-globalCompleted.txt` |
| Bad Idea New | Laser | entity | 2 | 0 | 0 | 0 | 0 | shown (LaserID unique, always) | `objects/Bad_Idea_New.fmp12/tables/181-Laser.txt` |
| Bad Idea New | CutSheetFilesForSheets | entity | 3 | 4 | 0 | 0 | 0 | needs-profile (CutSheetFileID not empty; no unique) | `objects/Bad_Idea_New.fmp12/tables/182-CutSheetFilesForSheets.txt` |
| Bad Idea New | LaserTaskTimes | log-audit | 3 | 9 | 0 | 0 | 0 | none (no key) | `objects/Bad_Idea_New.fmp12/tables/184-LaserTaskTimes.txt` |
| Bad Idea New | TaskTimes | log-audit | 6 | 2 | 0 | 0 | 0 | none (no key) | `objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt` |

### Relationship semantics

| Relationship | Left occurrence → base | Predicates | Right occurrence → base | Meaning | Evidence |
|---|---|---|---|---|---|
| 48 (also 90, 105, 114) | SubJob-side → SubJob | JobID = JobID | Job → Job | A job's lines (one SubJob per product) | `objects/Bad_Idea_New.fmp12/relationships/48-SubJob_Job.txt` |
| 99 (also 106, 152, 158) | SubJob → SubJob | JobID = JobID AND ProductID = ProductID | SubJobTask → SubJobTask | The process tasks of one job line (composite key) | `objects/Bad_Idea_New.fmp12/relationships/99-SubJobQueue_SubJobTask.txt` |
| 188 | TaskTimes → TaskTimes | JobID, ProductID, ProcessID | QueueSubJobTask → SubJobTask | Time entries of one task; cascade delete on TaskTimes | `objects/Bad_Idea_New.fmp12/relationships/188-TaskTimes_QueueSubJobTask.txt` |
| 176 | LaserTaskTimes → LaserTaskTimes | JobID = JobID | Job | Laser run time entries of a job | `objects/Bad_Idea_New.fmp12/relationships/176-LaserQueueJob_LaserTaskTimes.txt` |
| 41 | Job → Job | ProductID, CutSheetID | QuantityPerSheet → ProductOnSheet | Parts-per-sheet for the job's product on its cut sheet | `objects/Bad_Idea_New.fmp12/relationships/41-Job_QuantityPerSheet.txt` |
| 35/37 family | ProductOnSheet | ProductID / CutSheetID | Product / CutSheet | ProductOnSheet is the Product × CutSheet junction with Quantity | `explorers/graph/csv/relationships/` |
| 164, 171, 173 | Job | CutSheetID, LaserID (+CutSheetFileID) | CutSheetFilesForSheets | The laser program file for the job's sheet on its laser | `objects/Bad_Idea_New.fmp12/relationships/164-LaserQueueJob_CutSheetFilesForSheets.txt` |
| 166 | QuantitySheetEntry → ProductOnSheet | CutSheetID = CutSheetID | CutSheetFilesForSheetEntry → CutSheetFilesForSheets | Sibling link; right side cascade delete (deleting one ProductOnSheet row deletes all files of the sheet) | `objects/Bad_Idea_New.fmp12/relationships/166-QuantitySheetEntry_CutSheetFilesForSheetEntry.txt` |
| 68, 69 | TapToolingProfile ↔ Product / TapToolingDetail | ProductID / TapToolingID | | Product tap tooling; cascade deletes on both | `explorers/graph/csv/relationships/` |
| 170, 183 | Job / SubJobTask self-joins | globals = LaserScheduleDate, LaserID / ScheduleDate | | Scheduling portals for a chosen date and laser | `explorers/graph/csv/relationships/` |

Full list: `explorers/graph/csv/relationships/`. 69 identity, 8 filter, 4 global-match, 1 self-join; 45 FK candidates `yes`, 18 `needs-profile`, 19 `no`. Do not call an equality relationship a foreign key until the referenced key is shown to be unique.

### Globals, containers, time, and validation

- Globals by purpose: 26 globals (sum of the data-model table above and of the tables CSV `global` column), all UI/session state (list filters `gFilter*`, selected laser and schedule date, current process, show-completed toggle). One table (globalCompleted) holds only an unused global. No shared configuration globals found.
- Container fields: 6 (Product image, CutSheet image, BrakeContainers, FinishingContainers, WeldContainers, TapToolingContainers). One external base directory `Content Management/` with temporary thumbnails; which fields store externally is not shown (`objects/Bad_Idea_New.fmp12/base-directories/`).
- Source timezone for Date/Time/TimeStamp values: unresolved (no evidence in the DDR). TaskTimes and LaserTaskTimes use creation timestamps.
- Fields with validation or auto-enter: see `explorers/tables/csv/` `logic` column. Key ones: Job.JobID (serial, unique, numeric, always), Job.JobStatusID default "Entry" in vlStatus (strict), Job.LaserStatus default "Ready", SubJobTask.ProcessID / TaskStatusID in value lists (always, strict), Laser.LaserID unique (always).

## Functional and logic map

| Domain | Objects (scripts, fields, functions, layouts) | Reads/writes | Specialized rules | Open questions |
|---|---|---|---|---|
| Job entry and release (JOB) | scripts 6, 8, 27, 50, 60; layout 33 Job Entry; Job calcs | Job, SubJob, SubJobTask, ProductOnSheet | Release creates SubJobs (qty = sheets needed × parts per sheet) and a routing of tasks from the product's process checkboxes | status meanings are data (OrderStatus) |
| Laser station (LASER) | scripts 40, 41, 45, 46, 59; layouts 87, 117 | Job.LaserStatus, Laser.JobInWork, LaserTaskTimes, SubJobTask | Start/Pause/Complete; one job per laser enforced only by hide rules | saved finds with `==$JobID` evaluate the variable and stamp the stop time on the first open run only; a second open run would stay open (07 BR-LASER-05, BR-TIME-10) |
| Other stations (STATION) | scripts 42, 43, 48, 61, 62, 63, 65; layouts 133, 146, 155, 156, 157 and schedules 128, 158–161 | SubJobTask, TaskTimes | Advance to next task in sequence; Complete prints job sheet | Weld/Blast/Tap/Finishing pass the same sequence 3 |
| Parts, profiles, cut sheets (PROD, CUT) | scripts 9, 10, 18, 19, 23, 28, 29, 76–81; layouts 42, 44, 49, 59 | Product, profile and container tables, CutSheet, ProductOnSheet, CutSheetFilesForSheets | Product routing checkbox; one brake and one blast profile per product | blast card writes brake profile |
| Time and estimates (TIME) | TaskTimes, LaserTaskTimes, Product cAvg*, SubJobTask cEstimatedTime, Job laser time calcs | | Averages via ExecuteSQL | TaskTimes cTimeElapsed refers to deleted fields |
| Navigation / startup (SYS) | scripts 30, 73, 74; file options; menus | | Opens on Master Job Queue, runs ScreenSetup | Scheduling menu names do not match layouts |

`ExecuteSQL()` calculation uses: 5 tables (Job, Product, SubJob, SubJobTask, CutSheetFilesForSheets). `Execute SQL` script steps: none. No `Insert from URL`, `Send Mail`, import or export steps.

## Security model

| Dimension | Count | Evidence | Notes |
|---|---:|---|---|
| Accounts and provisioning | 2 | `objects/Bad_Idea_New.fmp12/accounts/` | Admin (Full Access, empty password, active); [Guest] (Read-Only, inactive). File auto-signs in as Admin. The DDR has no passwords or hashes. |
| Privilege sets | 3 | `objects/Bad_Idea_New.fmp12/privilege-sets/` | FileMaker defaults, unchanged |
| Record-level rules | 0 | security explorer | none |
| Field restrictions | 0 | security explorer | none |
| Layout / script / value-list access | defaults only | security explorer | |
| Extended privileges (access channels) | 1 held (`fmreauthenticate10`) | `objects/Bad_Idea_New.fmp12/extended-privileges/` | no `fmapp`: no network access, suggests local use |
| Hide and conditional-format rules | many hide rules on queue buttons; 6 conditional formats (schedule total ≥ 8:00) | layout explorer | UI evidence only |

No script reads `Get(AccountName)` or `Get(PrivilegeSetName)`. In practice everyone runs with full access.

## Open decisions

| Decision | Evidence | Impact | Owner |
|---|---|---|---|
| Who uses the system and in which roles (one shared Admin today) | `objects/Bad_Idea_New.fmp12/file/0-options.txt` | 08 roles, 03 cutover | shop owner |
| Are the external files "Content Management" and "Laser Parts Finale Setup Converted" in scope | `objects/Bad_Idea_New.fmp12/data-sources/` | scope, integrations | shop owner |
| Meaning of status sequences (OrderStatus, ProcessStatus, ProcessID data) | scripts 6, 40, 42, 45, 60 | queue definitions (07) | shop owner / data export |
| Container storage and volumes | base directory, 6 container fields | data migration (03) | IT / file owner |

See `01_discovery_answers.md` for the full ranked question list.
