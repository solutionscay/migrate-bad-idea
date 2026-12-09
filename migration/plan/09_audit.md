# Plan Audit

This audit checks that the plan rests on what the object files say, not on what the catalogs guessed. It also lists every gap that remains. The operator decides which gaps matter. A gap the operator accepts stays on this list and does not block the plan.

## 1. Rules re-read against the object files

A reader who did not write `07_business_logic.md` re-opened the object file behind every BR- rule labelled fact or inference: all 65 rules, plus the source pointers of all 29 operations. The scripts were read step by step, and FileMaker Help was used for exact step behaviour. The full table (rule id, verdict, evidence, note) is in `09_audit_rules_scratch.md`.

| Result | Count |
|---|---:|
| Rules checked | 65 |
| Correct | 45 |
| Fixed in place in 07 (id kept, marked `[audit fix: …]`) | 18 (28%) |
| Partly correct, left with a note | 2 (BR-JOB-09, BR-STATION-05) |
| Operations checked (source pointers) | 29, all correct |

Fixed rules: BR-JOB-04, BR-JOB-07, BR-JOB-10, BR-JOB-12, BR-LASER-01, BR-LASER-05, BR-LASER-06, BR-LASER-07, BR-STATION-06, BR-STATION-07, BR-TIME-04, BR-TIME-06, BR-TIME-10, BR-SCHED-01, BR-SCHED-02, BR-PROD-06, BR-SYS-01, BR-SYS-02.

The fix that changes the plan most: the Pause and Complete scripts (`objects/Bad_Idea_New.fmp12/scripts/41-21_CompleteLaser.txt`, `objects/Bad_Idea_New.fmp12/scripts/59-21_PauseLaser.txt`, `objects/Bad_Idea_New.fmp12/scripts/63-31_PauseBrake.txt`, `objects/Bad_Idea_New.fmp12/scripts/65-31_CompleteBrake.txt`, step 9) restore saved find requests such as `==$JobID`. FileMaker evaluates `$variables` in saved find requests, so these scripts do record stop times. They close the first open row they find. Three consequences:
- the laser elapsed times stored today are real data and can be migrated;
- legacy data can hold several open rows for one job or task, and the new unique indexes in 04 will reject them at load (OD-04-26, OD-03-06);
- station elapsed time is still unusable, because its formula refers to deleted fields (BR-TIME-05).

After the audit, a reconcile pass carried each fix into 00, 01, 03, 05, 06 and 01_discovery_signals.tsv. It also checked every cited `objects/` path, every cross-artifact id, every table and column cited against 04, and the rule and policy coverage in 03. The checker went from 95 findings to 0. `04_database_schema.sql` was applied to a fresh PostgreSQL 16.12 database with `ON_ERROR_STOP` and exited 0: 36 tables and 8 views. Test rows confirmed the new indexes and the rel-188 cascade.

## 2. What the plan still does not understand

### 2a. Behaviour the DDR alone cannot settle (from the audit)

| Gap | Evidence | Plan part affected |
|---|---|---|
| Whether `Job::cMinProcessID` (an ExecuteSQL calculation) sees a task status that script 43 set but has not yet committed. If it does not, the legacy "job Completed" rule may never fire. | `objects/Bad_Idea_New.fmp12/scripts/43-23_MoveToNextProcess.txt`, `objects/Bad_Idea_New.fmp12/tables/148-Job.txt` | 07 BR-JOB-09; D-05 |
| Whether `Count(SubJob::gFilterReady)` is 0 for a job with no lines, which decides whether the release button ever shows | `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` | 07 BR-JOB-07, OD-07-18; 06 UI-02 |
| What the startup find (ScreenSetup → script 60) does on Master Job Queue, where its criterion is on an unrelated occurrence | `objects/Bad_Idea_New.fmp12/scripts/30-ScreenSetup.txt`, `objects/Bad_Idea_New.fmp12/scripts/60-29_GetLaserQueue.txt` | 07 BR-SYS-01; 06 UI-01 default list |
| Which job prints after a Complete (the current JobQueue record), and whether script 65's sort takes effect on its layout | `objects/Bad_Idea_New.fmp12/scripts/65-31_CompleteBrake.txt`, `objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt` | 07 BR-SYS-02, BR-STATION-07; 06 UI-11; D-13 |
| The station Start buttons sit on the layout body, and `Go to Object "QueueSubJob"` names no object on Brake Queue | `objects/Bad_Idea_New.fmp12/scripts/62-31_StartBrake.txt`, `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt` | 07 BR-STATION-05 |

Opening the live `.fmp12` with test data would settle all five. Nobody did that in this run.

### 2b. Unanswered discovery questions

All 65 D- items in `01_discovery_answers.md` are `unavailable`. The plan runs on stated defaults. The ones that change the plan most:

| D- id | Question | Plan part affected | Increment that waits |
|---|---|---|---|
| D-01 | Is the data real or test data? | 03 data migration scope | I6 / cutover |
| D-02 | Status and sequence meanings (OrderStatus, ProcessStatus, ProcessID data) | 07 queue rules BR-JOB-12/13, BR-LASER-01, BR-STATION-01/03; 04 seeds and index literals | I1 |
| D-03 | Real users and roles (today everyone is Admin) | 08 all roles and policies; 02 auth | I1 |
| D-04 / D-51 | Devices and deployment | 06 layout; 02 hosting | I3 |
| D-05 | How a job becomes Completed | 07 BR-JOB-09, BR-STATION-07 | I5 |
| D-06 | Time capture and averages | 07 BR-TIME-*; 03 transform | I4 |
| D-07 | Station filter parameters, Finishing nav | 07 BR-STATION-03/09; 06 UI-08 | I5 |
| D-08 | Profile handling, unused profile link tables | 04 product model; 07 BR-PROD-03 | I2 |
| D-09 | External files Content Management / Laser Parts Finale Setup Converted | 05 EXT-01; scope | before I1 |
| D-10 | Container volume and storage | 04 `stored_file`; 03 runbook | I2 |
| D-11 | Key uniqueness and orphans (data profile) | 04 unique constraints; 03 rejects | I2 / I6 |
| D-12 | Cascade deletes | 04 ON DELETE | I2 |
| D-13 | Job sheet content and print trigger | 06 UI-11; 05 print | I6 |
| D-14 | Server guards (one job per laser, task must be Ready) | 07 BR-LASER-03, BR-STATION-04 | I4 |
| D-19 / D-20 | Status transitions per screen; routing order | 04 `order_status_transition`, `product_process`; 07 BR-JOB-10, BR-PROD-02 | I2 / I3 |
| D-46 | Source timezone | 04 timestamptz load; 03 transform | I6 |
| D-58 / D-59 | Team stack and hosting | 02 entire recommendation | I1 |

D-15 to D-18 and D-21 to D-26 are lower-impact cleanup decisions (drop-candidates, menus, value lists, unused occurrences, job number, idle timeout, program files per laser). They affect only the parts named in 01.

### 2c. Unresolved targets and references in the catalogs

| Source | Count | Gap | Plan part affected |
|---|---:|---|---|
| `objects/unresolved.tsv` `marker` rows | 6 | `<Field Missing>` ×6 in `objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt` (cTimeElapsed, cTimeElapsedTime). The fields they referred to are gone. | 07 BR-TIME-05, BR-TIME-06/07 (product averages and task actual time depend on them); 03 do-not-migrate elapsed |
| `objects/unresolved.tsv` `missing` ValueList 17 | 2 | inactive validation on Product::ProductID and ProductOnSheet::ProductID | none beyond cleanup (D-22) |
| `objects/unresolved.tsv` `missing` fields on layout 108 | 8 | `objects/Bad_Idea_New.fmp12/layouts/108-QueueSubJobTask.txt`, a script-context layout for the station scripts | 07 STATION scripts' context only; no target screen (06 retires it) |
| `objects/unresolved.tsv` `missing` table + 2 fields on layout 64 | 3 | `objects/Bad_Idea_New.fmp12/layouts/64-BlastProfileForProduct.txt` | none (drop-candidate, D-16) |
| `objects/unresolved.tsv` `missing` field + value list in script 3 | 2 | `objects/Bad_Idea_New.fmp12/scripts/3-Sort_by_Status.txt` | none (drop-candidate, D-17) |
| Data sources not in the DDR set | 2 | "Content Management", "Laser Parts Finale Setup Converted" | 05 EXT-01; scope (D-09) |
| Catalog `drop-candidate` targets | 41 layouts, 11 scripts, 3 tables, 2 value lists, 6 unused occurrences, 1 menu set + 24 bracketed menus | retirement relies on D-16, D-17, D-18, D-22, D-23 and D-08 | 06 appendix, 07 appendix, 04 appendix |
| Catalog `unresolved` cells / open questions | 217 open_question signals | grouped into D-01..D-26 | see `01_discovery_signals.tsv` |

### 2d. Open decisions recorded per artifact

| Artifact | Open decisions | Note |
|---|---|---|
| 03 | OD-03-01..08 | risk register |
| 04 | OD-04-01..26 | OD-04-26 covers the reconcile additions |
| 05 | OD-05-01..16 | 01, 04, 05, 06, 07, 09 and 12 resolved by the reconcile pass |
| 06 | OD-06-01..19 | |
| 07 | OD-07-01..18 | |
| 08 | OD-08-01..15 | |

### 2e. Evidence not used

- The Save-as-XML export (`filemaker-source/saxml/Bad Idea New.xml`) was not used. The DDR covered every object, and the skill's extractor reads only the DDR. It could corroborate the 2a items for layout and script detail. Live behaviour still needs the running file.
- No data export was available, so counts, key profiles and status values (D-02, D-11, D-43) are unknown.
- No screenshots exist for Finishing Queue (157), the two profile dialogs (49, 59), the print layout (162) or any popover. Those screens are behavior-ready at most (06).

## 3. Skill problems reported by the agents (for fixing the skill, not this plan)

- Menus: the menu workflow does not cover FileMaker's bracketed standard menus or set-level menubar removal.
- Graph: the workflow does not separate editable auto-enter defaults from fixed filter values, and has no rule for sibling joins or calculated join keys.
- Tables: there is no notation for composite FKs or value-list-only FKs, and no guidance for tables that no occurrence points to.
- Scripts: no notation for record creation without fields, `Print` in `external`, or a global Set Field in find mode.
- Layouts: duplicate object keys within one layout make key citations ambiguous.
- Templates 05–08: no sections for open decisions, tests, policy catalog, session policy, live refresh or print contracts. Writers added them.
- Template 04 conflicts with the conventions on whether to enforce D-11 constraints.
