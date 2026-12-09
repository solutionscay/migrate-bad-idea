# UI Evidence and Target Specification

Scope: the 19 live layouts of `Bad Idea New.fmp12` (16 pages, 2 card dialogs, 1 print layout) and the screens the target needs that have no live layout (reference data, administration, sign-in). All paths are relative to the output folder; object files are cited as `objects/<path>` (the `path` column of `objects/index.tsv`) and objects inside them by `key`. The disposition of all 67 layouts is `06_ui_spec_appendix.md`, generated from the layouts explorer CSVs.

Labels: **fact** (the object file or a screenshot shows it), **inference** (follows from FileMaker behavior or several facts; reason given), **product decision** (target behavior chosen here, resting on the cited D- question in `01_discovery_answers.md` or OD- below; nobody has answered yet, so each is a default), **unavailable** (no evidence).

Ownership: business rules (BR-*) and operations (OP-*) belong to `07_business_logic.md`; roles (ROLE-*) and policies (AP-*) belong to `08_auth_roles.md`. This file cites them and does not restate them. Endpoints are left as OP ids (`05_api_design.md` maps them). Tables are named as in `04_database_schema.sql` (`job`, `sub_job`, `sub_job_task`, `task_times`, `laser_task_times`, `product`, `cut_sheet`, ...). 07 sometimes says "job line", "time entry" and "laser run"; here these mean `sub_job`, `task_times` and `laser_task_times` rows.

## Evidence

| Source | Coverage | Missing |
|---|---|---|
| Layout object files (`objects/<file>/layouts/`) | objects, keys, bounds, labels, fields, value lists, tabs, popovers, portals (filter, sort), buttons, triggers, hide rules, conditional formats. All 19 live layouts read: 33, 42, 44, 49, 59, 75, 87, 117, 128, 133, 146, 155, 156, 157, 158, 159, 160, 161, 162. | theme styling, how the screen looks; field entry/browse options are not decoded (Object `flags=8` appears on display fields such as Job::JobID and on every container field, so it cannot be read as "no entry"; **unavailable**) |
| Layout explorer CSVs (`explorers/layouts/csv/layouts/Bad_Idea_New.fmp12--9d509f43/*.csv`) | one row per layout (67): purpose, context, hide_rules, conditional_formats, triggers (with script summary), buttons, tooltips, portals, value_lists, target, open_question | no field list per layout (fields come from the object files) |
| Script explorer CSVs / `07_business_logic.md` | what buttons and triggers do (via 07's BR/OP ids and its script appendix) | scripts that build a layout name at run time: only 73 GoToLayoutMenu (D-18) |
| Menu explorer CSVs | menu 26 "Scheduling" is the only custom menu with items; its set BadIdeaMenuSet is installed nowhere (BR-SYS-04) | none |
| Screenshots | 16 PNGs, 15 distinct layouts (see "Screenshot map"); test data, desktop window about 1900 pt wide | no screenshot of Finishing Queue (157), the two profile dialogs (49, 59), the print layout (162) or any popover ("Edit Time Worked"); no screenshot of a running/paused task (Pause/Complete/Resume states) |
| Discovery/design decisions | D-03, D-04, D-07, D-13, D-14, D-16, D-18, D-19, D-42, D-51..D-56 (all unanswered; defaults used) | stakeholder answers |

Overall readiness: **behavior-ready**. Not implementation-ready: devices and breakpoints are unknown (D-04, D-51), the role model is a proposal (D-03), job-completion and queue sequence rules are open (D-02, D-05, D-07), and four screens have no screenshot.

Do not claim implementation-ready while a required screen lacks labels/hierarchy/controls/actions/triggers/authorization/states.

Give each target page a `UI-<nn>` id. Put the full layout inventory and per-object maps in `06_ui_spec_appendix.md`, generated from the layout catalog; this file keeps the main screens.

### Screenshot map

Files are `filemaker-source/screenshots/SCR-20261209-<name>.png`. Identified by title text and layout objects (**fact**).

| Screenshot | Layout | Target | What it shows (test data; no personal data copied) |
|---|---|---|---|
| gmik | 75 Master Job Queue | UI-01 | job list with Min Task/Status columns; Job Detail; Items on Order; Task Detail portal (all products, Completed pseudo-task hidden); Item Detail empty (no product picked) |
| gmjl | 33 Job Entry | UI-02 | new job 1017 in status Entry; empty item and cut sheet panels; "Move To Job Queue" visible (job has no lines); label "Avg Cut Time" with no field next to it |
| gmkg | 117 Laser Scheduling | UI-09 | date picker "Wed, Apr 10, 2024", laser "Ventis 2", schedule rows all "Completed", total label reads "Total Time for 4/16/2024 for Ventis 2" (date differs from the picker, OD-06-08) |
| gmlc | 128 Brake Scheduling | UI-10 brake | schedule portal; "Product Description" column shows the job description (field QueueJobForSchedule::Description); brake profile and step image |
| gmlw | 158 Weld Scheduling | UI-10 weld | "Product Description" column shows "Weld" (field is QueueSubJobTaskForSchedule::ProcessID, key 603); weld profiles, specs (two "Welder" headers), image |
| gmms | 159 Blast Scheduling | UI-10 blast | empty list; blast profile fields |
| gmnp | 161 Tap Scheduling | UI-10 tap | empty list; two empty tooling portals |
| gmoj | 160 Finishing Scheduling | UI-10 finishing | finishing notes and image; total field empty |
| gmte | 160 Finishing Scheduling | UI-10 finishing | same screen as gmoj. **inference**: captured from the "Queues > Finishing" button, which opens layout 160 (D-07) |
| gmpp | 87 Laser Queue | UI-07 | empty queue; "Task Complete" checkbox (vlShowCompleted); no action buttons (all hidden with no record) |
| gmqg | 133 Brake Queue | UI-08 brake | task Ready → only "Start" shown; Items on Order with current process per line ("Completed", "Brake", "Finishing") |
| gmra | 146 Weld Queue | UI-08 weld | "Start" shown; detail label reads "Brake Date" on the weld queue (key 309 text) |
| gmrr | 155 Blast Queue | UI-08 blast | empty queue; image panel empty |
| gmsj | 156 Tap Queue | UI-08 tap | empty queue; "Tap Detail" and "Tap Specs" portals |
| gmtw | 44 CutSheet Entry | UI-06 | parts on sheet with quantities; laser program files per laser; cut sheet image |
| gmvd | 42 Parts Entry | UI-03 | Laser tab: cut sheets that carry the part, with quantity; process checkboxes; Cost/Price |

## Source screen inventory

| Layout file | TO → base table | Purpose | Fields/portals/buttons | Hide/CF rules | Screenshot | Readiness | Disposition |
|---|---|---|---|---|---|---|---|
| `objects/Bad_Idea_New.fmp12/layouts/75-Master_Job_Queue.txt` | JobQueue → Job | job list and job/task overview; file opens here (BR-SYS-01) | job list portal 327; Job Detail; Items on Order portal 247; Task Detail portal 152; Item Detail portal 280; filters 185, 186, 189; Reset 288; Show All 286; 10 sort headers | none | gmik | behavior-ready | keep → UI-01 |
| `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` | Job → Job | create and release jobs | job list portal 305; Job Detail; Item Detail; Cut Sheet Detail; parts-on-sheet portal 48; job lines portal 73; New Job 173; Move To Job Queue 78; Reset 247; filters 122, 123, 126 | hide 78 | gmjl | behavior-ready | keep → UI-02 |
| `objects/Bad_Idea_New.fmp12/layouts/42-Parts_Entry.txt` | ProductEntry → Product | product master with routing and per-process profiles | product list portal 324; tab control 55 (Laser, Brake, Weld, Blast, Tap, Finishing); 11 portals; New Part 335; brake/blast profile buttons 232, 256, 277, 278 | none | gmvd | behavior-ready | keep → UI-03 |
| `objects/Bad_Idea_New.fmp12/layouts/59-BrakeProfiles.txt` | BrakeProfiles → BrakeProfiles | card dialog: brake profile | ID 1, Description 2, BrakeCost 57, Done 5 | none | none | behavior-ready | keep → UI-04 |
| `objects/Bad_Idea_New.fmp12/layouts/49-BlastProfile.txt` | BlastProfile → BlastProfile | card dialog: blast profile | ID 9 (placeholder "Brake Profile ID"), Description 10, Done 11 (runs the brake close script) | none | none | behavior-ready | keep → UI-05 (fixed per D-08) |
| `objects/Bad_Idea_New.fmp12/layouts/44-CutSheet_Entry.txt` | CutSheetEntry → CutSheet | cut sheet master | list portal 94; detail; parts on sheet portal 25; laser files portal 52; image 191; filters 83, 84, 175; Reset 90 | none | gmtw | behavior-ready | keep → UI-06 |
| `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | LaserQueueJob → Job | laser station queue | list portal 333; Job Detail; Items on Order 234; Laser Detail; Start 120, Resume 150, Pause 151, Complete 119; popover 154 "Edit Time Worked" (portal 156) | hide 120, 150, 151, 119, 269, 268, 270, 154, 84 | gmpp | behavior-ready | keep → UI-07 |
| `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt` | QueueSubJob → SubJob | brake station queue | list portal 420; Job Detail; Items on Order 234; station detail portal 298; brake profile 268, 270; images 274; Start 120, Resume 150, Pause 151, Complete 119; popover 343 (portal 345) | hide 120, 150, 151, 119 | gmqg | behavior-ready | merge → UI-08 |
| `objects/Bad_Idea_New.fmp12/layouts/146-Weld_Queue.txt` | QueueSubJob → SubJob | weld station queue | as 133 with weld profiles 356, images 365, specs 360; buttons 415, 414, 418, 417; popover portal 421 | hide 414, 415, 417, 418 | gmra | behavior-ready | merge → UI-08 |
| `objects/Bad_Idea_New.fmp12/layouts/155-Blast_Queue.txt` | QueueSubJob → SubJob | blast station queue | as 133 with blast profile ID/description; popover portal 426 | hide 414, 415, 417, 418, 253 (always) | gmrr | behavior-ready | merge → UI-08 |
| `objects/Bad_Idea_New.fmp12/layouts/156-Tap_Queue.txt` | QueueSubJob → SubJob | tap station queue | as 133 with tooling 434, tooling images 439; popover portal 426 | hide 414, 415, 417, 418 | gmsj | behavior-ready | merge → UI-08 |
| `objects/Bad_Idea_New.fmp12/layouts/157-Finishing_Queue.txt` | QueueSubJob → SubJob | finishing station queue; unreachable (D-07) | as 133 with finishing notes and images 442; popover portal 426 | hide 414, 415, 417, 418 | none | behavior-ready (no screenshot) | merge → UI-08 |
| `objects/Bad_Idea_New.fmp12/layouts/117-Laser_Scheduling.txt` | LaserQueueJob → Job | assign laser and laser date per job; daily load | list 457; Job Detail; Items on Order 321; schedule portal 341; date steppers 349, 350; date 340; laser picker 351; Laser Details (402, 404); total 502; portal 491 (no fields) | hide 394, 395; CF 502 | gmkg | behavior-ready | keep → UI-09 |
| `objects/Bad_Idea_New.fmp12/layouts/128-Brake_Scheduling.txt` | QueueSubJob → SubJob | set brake task dates; daily load | list 428; Job Detail; Items 321; schedule portal 341 (date-limited by relationship 183, filter ProcessID = "Brake"); steppers 349, 350; date 340; detail portal 526 (ScheduleDate 531); profile 522, 524; images 552; total 605 | CF 605 | gmlc | behavior-ready | merge → UI-10 |
| `objects/Bad_Idea_New.fmp12/layouts/158-Weld_Scheduling.txt` | QueueSubJob → SubJob | weld dates | as 128 with schedule portal 601, weld profiles 559, images 563, specs 566; total 718 | CF 718 | gmlw | behavior-ready | merge → UI-10 |
| `objects/Bad_Idea_New.fmp12/layouts/159-Blast_Scheduling.txt` | QueueSubJob → SubJob | blast dates | as 128 with schedule portal 341; total 679 | CF 679 | gmms | behavior-ready | merge → UI-10 |
| `objects/Bad_Idea_New.fmp12/layouts/161-Tap_Scheduling.txt` | QueueSubJob → SubJob | tap dates | as 128 with tooling 584, images 589; total 682 | CF 682 | gmnp | behavior-ready | merge → UI-10 |
| `objects/Bad_Idea_New.fmp12/layouts/160-Finishing_Scheduling.txt` | QueueSubJob → SubJob | finishing dates; also opened by "Queues > Finishing" | as 128 with images 592; total 602 | CF 602 | gmoj, gmte | behavior-ready | merge → UI-10 |
| `objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt` | JobQueue → Job | printed job sheet (D-13) | Job Detail 211-227; Items on Order 247; Task Detail 152 (task, status, schedule date); product image 346; OnLayoutEnter prints | none | none | behavior-ready (no screenshot) | keep → UI-11 |

The 7 script-context layouts (30, 34, 80, 81, 108, 126, 154) and the 41 drop-candidates are listed under "Retired layouts" below and in the appendix.

## Object map

Action-bearing objects only (buttons, triggers, hide rules, conditional formats, popovers, filtered portals). Display fields are in the per-page field tables below. The nav bar (a group of buttons and two button bars, identical on every page layout: e.g. 33 keys 249-269, 44 keys 57-79) is mapped once under "Navigation and workflows".

| Layout file | Object key | Type/bounds/panel | Label/control/value list | Action/trigger | Hide/CF rule | Target component |
|---|---|---|---|---|---|---|
| `objects/Bad_Idea_New.fmp12/layouts/75-Master_Job_Queue.txt` | layout | — | — | OnLayoutEnter script 42 (BR-JOB-13); OnRecordLoad script 34 (clears product selection) | — | UI-01 load: OP-JOB-07 view=master; reset product selection on job change (client state) |
| same | 185, 186, 189 | fields, header | Job ID text; Product (vlProductID); Status (vlStatus) | OnObjectExit/OnObjectModify script 31 | — | UI-01 filter bar → OP-JOB-07 query params |
| same | 288 | button | Reset | script 42 | — | UI-01 "Reset filters" |
| same | 247 | portal SubJobQueue | Items on Order (product, qty, description, shipped) | OnObjectEnter script 33 with product ID | — | UI-01 line list; selecting a row filters Task Detail and Item Detail (client state) |
| same | 152 | portal SubJobTask, filter `ProductID = selected or all, ProcessID ≠ "Completed"` | Task Detail (product, process, task status, description) | OnObjectEnter script 55 | — | UI-01 task list (BR-STATION-08) |
| same | 286 | button | Show All | script 33 (empty parameter) | — | UI-01 "Show all lines" (clears selection) |
| same | 280 | portal SubJobProduct (1 row) | Item Detail: product ID, description, image | — | — | UI-01 product preview |
| same | 214 | pop-up | Job status, vlJobEntryQueueStatus | field edit | — | UI-01 status select → OP-JOB-04 (AP-02) |
| same | 325-354 | sort header buttons | Status, Job ID, Job Description, Product, Job Status, Start Date, Due, Priority, Min Task, Customer | Sort Records; "Job Status" sorts JobQueue::ProductID, "Customer" sorts JobQueue::LaserID | — | UI-01 sortable columns, sorted by the labelled column (product decision, OD-06-07) |
| `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` | 173 | button | New Job | New Record/Request | — | UI-02 "New job" → OP-JOB-01 (AP-02) |
| same | 78 | button | Move To Job Queue | script 8 (BR-JOB-05, -06) | hidden when `Count(SubJob::gFilterReady) ≠ 0` | UI-02 "Release to queue" → OP-JOB-03 (AP-02); visible only when the server lists `release` in allowed actions (BR-JOB-07) |
| same | 4 | drop-down, vlProductID | ProductID | OnObjectModify script 27 (BR-JOB-02) | — | UI-02 product select → OP-JOB-02; server applies BR-JOB-02 |
| same | 56, 202 | pop-ups, vlCutSheetDropDownJobforJob | Cut Sheet Variant (Job::CutSheetID); Description (CutSheetOnJob::Description) | OnObjectModify script 50 (BR-JOB-04) | — | UI-02 cut sheet select → OP-JOB-02; Description becomes read-only display (OD-06-18) |
| same | 174 | drop-down, vlLaserAvailable | Laser | — | — | UI-02 laser select limited to lasers with a program file (BR-JOB-04) |
| same | 94 | pop-up, vlJobEntryQueueStatus | Status | — | — | UI-02 status select → OP-JOB-04 (BR-JOB-10) |
| same | 122, 123, 126 | fields | Job ID; Product; Status (vlStatus) | script 6 (BR-JOB-12) | — | UI-02 filter bar → OP-JOB-07 view=entry |
| same | 247 | button | Reset | script 60 (BR-JOB-12) | — | UI-02 "Reset filters" |
| same | 303-332 | sort headers | as UI-01 (same "Job Status"/"Customer" mismatch) | Sort Records | — | sortable columns (OD-06-07) |
| same | 336, 335 | group buttons, no step | "Item Detail", "Cut Sheet Detail" panel frames | none | — | panel headings only |
| `objects/Bad_Idea_New.fmp12/layouts/42-Parts_Entry.txt` | layout | — | — | OnRecordLoad script 81 (Show All) | — | not carried (client state) |
| same | 319, 332 | fields (vlProductID) | Description filter; Product ID filter | script 9 | — | UI-03 filter bar → OP-PROD-01 list |
| same | 323 | button | Reset | script 9 (not 81) | — | UI-03 "Reset filters" (clears filters) |
| same | 335 | button | New Part | New Record/Request | — | UI-03 "New part" → OP-PROD-01 (AP-03) |
| same | 75 | portal QuantityOnPartEntry, Laser tab | cut sheet (vlCutSheetDropDownJobAll) + qty, "Add Part to Cut Sheet" | OnObjectEnter script 16 (select sheet) | — | UI-03 Laser tab: product_on_sheet rows → OP-CUT-01 |
| same | 204, 336 | portals filtered by selected sheet | parts on that sheet; sheet image | — | — | UI-03 Laser tab preview of selected sheet |
| same | 110 | portal BrakeContainers, Brake tab | step, image, description | OnObjectEnter script 23 (BR-PROD-04) | — | UI-03 Brake tab step images → OP-PROD-02; rows created with explicit profile id |
| same | 232, 256 | buttons | "Edit Brake Profile" runs 28 NewBrakeProfile; "New Brake Profile" runs 76 Edit | scripts 28, 76 (BR-PROD-03) | — | UI-03 "New brake profile" / "Edit brake profile" (labels match actions, D-08) → UI-04 |
| same | 267 | field, vlBrakeProfile | Brake Profile | — | — | UI-03 brake profile select → OP-PROD-01 |
| same | 133, 155, 169 | portals, Weld tab | weld profiles for product (vlWeldProfile, seq); images and specs of selected profile | OnObjectEnter scripts 12, 19 (BR-PROD-04) | — | UI-03 Weld tab → OP-PROD-04 |
| same | 269, 277, 278 | field vlBlastProfiles; buttons | Blast profile; New/Edit Blast Profile | scripts 77, 78 | — | UI-03 Blast tab → UI-05 |
| same | 193, 199 | portals, Tap tab | tap tooling (vlTapTooling, seq, notes); images of selected tooling | OnObjectEnter script 17 | — | UI-03 Tap tab → OP-PROD-04 |
| same | 189, 190 | field, portal, Finishing tab | finishing notes; finishing images | — | — | UI-03 Finishing tab → OP-PROD-04 |
| same | 261 | checkbox, vlProcessIDPartEntry | Processes (Brake, Weld, Blast, Tap, Finishing) | — | — | UI-03 routing checkboxes → product_process (BR-PROD-02) |
| `objects/Bad_Idea_New.fmp12/layouts/59-BrakeProfiles.txt` | 5 | button | Done | script 29 (BR-PROD-03) | — | UI-04 "Save" → OP-PROD-02 |
| `objects/Bad_Idea_New.fmp12/layouts/49-BlastProfile.txt` | 11 | button | Done | script 29 (writes the brake profile; BR-PROD-03) | — | UI-05 "Save" → OP-PROD-03, sets the product's blast profile (D-08) |
| `objects/Bad_Idea_New.fmp12/layouts/44-CutSheet_Entry.txt` | layout | — | — | OnLayoutEnter script 80 | — | UI-06 load: OP-CUT-01 list |
| same | 83, 84, 175 | fields | Cut Sheet ID; Description (vlProductID); Product ID | script 10 | — | UI-06 filter bar |
| same | 90 | button | Reset | script 80 | — | UI-06 "Reset filters" |
| same | 187, 197 | pop-ups, vlCutSheetDropDownJobforJob | Cut Sheet Variant (CutSheetID); Description | OnObjectModify script 50 (BR-JOB-04) | — | UI-06: ID text input on create, read-only after (OD-06-18); script 50 not carried here |
| same | 25 | portal QuantitySheetEntry | product (vlProductID), qty, description; "Add Product To Cut Sheet" | — | — | UI-06 parts on sheet → OP-CUT-01 (BR-CUT-02) |
| same | 52 | portal CutSheetFilesForSheetEntry | laser (vlLaserAll), file ID | — | — | UI-06 laser program files → OP-CUT-02 (BR-CUT-03) |
| `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` | layout | — | — | OnLayoutEnter script 40 (BR-LASER-01) | — | UI-07 load: OP-LASER-01 |
| same | 182, 183, 187, 276 | fields | Job ID; Product; Status; "Task Complete" checkbox (vlShowCompleted) | script 45 (BR-LASER-01) | — | UI-07 filter bar incl. "Show completed" |
| same | 210 | button | Reset | script 40 | — | UI-07 "Reset filters" |
| same | 120 | button | Start | script 46 (BR-LASER-04) | hidden unless job "In Queue", laser status "Ready", laser assigned, laser idle or on this job | UI-07 "Start" → OP-LASER-02 mode=start (AP-05); visible per BR-LASER-02, -03 |
| same | 150 | button | Resume | script 46 | hidden unless laser status "Paused", laser assigned, laser idle or on this job | UI-07 "Resume" → OP-LASER-02 mode=resume (BR-LASER-02) |
| same | 151 | button | Pause | script 59 (BR-LASER-05) | hidden unless "In Work" and laser's job in work = this job | UI-07 "Pause" → OP-LASER-03 (BR-LASER-02) |
| same | 119 | button | Complete | script 41 (BR-LASER-06, BR-SYS-02) | same as Pause | UI-07 "Complete" → OP-LASER-04, then offer UI-11 once (D-13) |
| same | 269, 268, 270 | field, group, label | Actual Laser Time (cTotalLaserTime) | — | hidden until laser status "Completed" | UI-07 actual time shown when the laser task is Completed (BR-TIME-02) |
| same | 154 / 155 / 156 | popover button / popover "Edit Time Worked" / portal LaserTaskTimes (start, stop, elapsed, total) | — | — | button hidden until "Completed" | UI-07 time-entry drawer → OP-TIME-01 (AP-06) (BR-TIME-11); visibility OD-06-06 |
| same | 84 | field | Avg. Laser Time (CutSheetFilesForSheets::cLaserAverageTime) | — | hidden when cLaserTimePerSheet < 0 | UI-07 average shown only when not null (BR-TIME-03) |
| same | 244 | button | Show All | script 33, no parameter | — | not carried (no line selection on this screen; inference: copied from UI-01) |
| same | 331-361 | sort headers | Laser Status, Job ID, Product ID, Description, Job Status, Laser Date (sorts QueueSubJob::cBrakeDate), Due, Priority, Task, Laser | Sort Records | — | sortable columns (OD-06-07) |
| `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt` (and 146, 155, 156, 157) | layout | — | — | OnLayoutEnter script 61 with process name (BR-STATION-01) | — | UI-08 load: OP-STATION-01 with route process |
| same | 182, 183, 187, 355 | fields | Job ID; Product; Status; "Task Complete" | script 48 with parameter 2 (Brake) or 3 (others) (BR-STATION-03) | — | UI-08 filter bar using the route's own process (D-07) |
| same | 210 | button | Reset | script 61 with process name | — | UI-08 "Reset filters" |
| 133 keys 120/150/151/119; 146-157 keys 415/414/418/417 | buttons | Start / Resume / Pause / Complete | scripts 62 ("Start"/"Resume"), 63, 65 | hidden unless job "In Progress", line's current process = this station, task status Ready / Paused / In Work | UI-08 actions → OP-STATION-02 (start/resume), OP-STATION-03, OP-STATION-04 (AP-05); visibility per BR-STATION-04; Complete then offers UI-11 (D-13) |
| 133 key 343/345; 146 key 419/421; 155-157 key 424/426 | popover / portal TaskTimes filtered by process | "Edit Time Worked": start, stop, elapsed | portal OnObjectModify script 71 (BR-TIME-11) | — | UI-08 time-entry drawer → OP-TIME-01 (AP-06) |
| 133 key 298 (146-157 key 403) | portal QueueSubJobTask filtered by process | Average time, Part Quantity, station date ("Brake Date" on all), Est. Time, Actual time | — | — | UI-08 station task panel; date edit → OP-SCHED-02 (AP-04) |
| 155 key 253 | text "<<gCurrentProcess>> Specs" | — | — | hidden always (`True`) | not carried |
| `objects/Bad_Idea_New.fmp12/layouts/117-Laser_Scheduling.txt` | layout | — | — | OnLayoutEnter script 40 | — | UI-09 load: OP-LASER-01 |
| same | 227, 228, 232 | fields | Job ID, Product, Status | script 45 | — | UI-09 filter bar |
| same | 255 | button | Reset | script 40 | — | UI-09 "Reset filters" |
| same | 340, 349, 350 | date field; icon buttons | schedule date; previous/next day | script 51 with -1 / 1 | — | UI-09 date picker with prev/next (client state, query param) |
| same | 351 | drop-down, vlLaserAll | Laser (schedule filter) | OnObjectModify script 52 | — | UI-09 laser filter (query param) |
| same | 341 | portal LaserQueueJobSchedule; filter `LaserStatus ≠ "Completed"` disabled | Job ID, Laser Status, Description, Due, Priority, Est. Time | row button 347 script 53 (select job) | — | UI-09 day schedule list; clicking a row selects the job (OD-06-08 on completed jobs) |
| same | 402, 404 | drop-down vlLaserAvailable; date | Laser; Laser Date | — | — | UI-09 assign laser/date → OP-SCHED-01 (AP-04) |
| same | 394, 395 | field, label | Average Cut Time | hidden when cLaserTimePerSheet < 0 or empty | UI-09 average shown only when not null (BR-TIME-03) |
| same | 502 | field LaserQueueJobSchedule::cTotalTimeSQL (outside any portal) | daily total | — | CF `Self ≥ Time(8;0;0)` → dark red background, bold white text | UI-09 overloaded-day style (BR-SCHED-01) |
| same | 491 | portal QueueSubJobTaskForSchedule filtered by gCurrentProcess, no fields | — | — | — | not carried (empty portal) |
| `objects/Bad_Idea_New.fmp12/layouts/128-Brake_Scheduling.txt` (and 158, 159, 160, 161) | layout | — | — | OnLayoutEnter script 61 with process name | — | UI-10 load: OP-STATION-01 |
| same | 227, 228, 232 | fields | Job ID, Product, Status | script 45 FilterLaserQueue (wrong context, BR-SCHED-04) | — | UI-10 filter bar → OP-STATION-01 for the route process |
| same | 349, 350, 340 | icons; date | prev/next day; schedule date | script 67 with -1 / 1 | — | UI-10 date picker with prev/next |
| 128 key 341; 158 key 601; 159/160/161 key 341 | schedule portal QueueSubJobTaskForSchedule | Job ID, Product ID, "Product Description" (job description on 128, ProcessID on 158-161), Due, Priority, Est. Time | — | all five: the portal relationship 183 (`QueueSubJobTask::gFilterScheduleDate = ScheduleDate`) limits rows to the picked date (fact, 07 BR-SCHED-02); portal filter 128: ProcessID = "Brake"; 158: ProcessID = "Weld" and date (repeats the date test); 159-161: current process and date | UI-10 day schedule list for the route process and picked date |
| 128-161 key 531 | date field in portal 526 | station date | — | — | UI-10 task date → OP-SCHED-02 (AP-04) |
| 128 key 605; 158 key 718; 159 key 679; 160 key 602; 161 key 682 | total field cWorkdayMinutesSumAsTime in a process-filtered portal | daily total; **inference** (07 BR-SCHED-02): the summary ignores the portal filter, so it sums the estimates of every process's tasks on the date, not only this station's (OD-06-09) | — | CF `Self ≥ Time(8;0;0)` → dark red background, bold white text | UI-10 overloaded-day style (BR-SCHED-02) |
| `objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt` | layout | — | — | OnLayoutEnter script 75 (Print) (BR-SYS-02) | — | UI-11 print view; one print per user request (D-13) |
| same | 152 | portal SubJobTask filter `ProductID = job's product and ProcessID ≠ "Completed"` | product, task, task status, schedule date | — | — | UI-11 task table (BR-SYS-03) |

Identify each object by its layout file and `key`.

Several layouts often show one record in different views (a detail screen per workflow stage). Map them to one target page with views, and list every source layout under it. Note navigation that a script builds from a computed layout name; the layout catalog cannot see it.

Computed navigation: only script 73 GoToLayoutMenu (from custom menu 26) builds a layout name ("Laser Schedule", ...); the names match no layout and the menu set is installed nowhere (BR-SYS-04, D-18). Retired.

## Navigation and workflows

### Navigation bar (all page layouts)

**fact**: every page layout carries the same bar: "Master Job Queue" (→ 75), "Job Entry" (→ 33), "Scheduling" button bar Laser/Brake/Weld/Blast/Tap/Finishing (→ 117, 128, 158, 159, 161, 160), "Queues" button bar Laser/Brake/Weld/Blast/Tap/Finishing (→ 87, 133, 146, 155, 156, and **160 Finishing Scheduling** instead of 157), "Cut Sheet Entry" (→ 44), "Part Entry" (→ 42). Evidence: `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` keys 250-269 (key 266 is the Finishing queue segment); `objects/Bad_Idea_New.fmp12/layouts/44-CutSheet_Entry.txt` key 73.

| Target nav item | Route (name only; 05 owns paths) | Shown to | Source | Note |
|---|---|---|---|---|
| Master Job Queue | UI-01 | all roles | nav key 250 | landing for ADMIN, OFFICE, VIEWER (08) |
| Job Entry | UI-02 | all roles (read); edit AP-02 | key 251 | |
| Scheduling > Laser | UI-09 | all roles (read); edit AP-04 | key 253 | |
| Scheduling > Brake/Weld/Blast/Tap/Finishing | UI-10 `process=<name>` | all roles (read); edit AP-04 | keys 254-258 | parameterized (OD-06-02) |
| Queues > Laser | UI-07 | all roles; actions AP-05 | key 261 | landing for OPERATOR on a laser station device (08) |
| Queues > Brake/Weld/Blast/Tap/Finishing | UI-08 `process=<name>` | all roles; actions AP-05 | keys 262-266 | **product decision (D-07, BR-STATION-09)**: "Finishing" opens the finishing queue, not Finishing Scheduling; Finishing Queue becomes reachable (OD-06-03) |
| Cut Sheet Entry | UI-06 | all roles (read); edit AP-03 | key 269 | |
| Part Entry | UI-03 | all roles (read); edit AP-03 | key 268 | |
| Reference data | UI-12 | ADMIN, OFFICE | none (new) | product decision (OD-06-11) |
| Administration | UI-13 | ADMIN | none (new) | AP-08, AP-13, AP-14 |
| Sign out / switch operator | UI-14 | all | none (new) | 08 OD-08-03 |

The "Scheduling" custom menu (menu 26, script 73) is not carried (D-18, BR-SYS-04): the nav bar covers it. Station devices see only the Queues group and the job sheet (08: device channel limited to station routes).

### Workflows

| User workflow | Entry/route | Steps and states | Server operations | Role/record/field access | Source trace | Acceptance evidence |
|---|---|---|---|---|---|---|
| Enter a job | UI-02 "New job" | new job (status Entry, BR-JOB-01) → pick product (cut sheet reset/auto-fill, BR-JOB-02) → pick cut sheet (laser cleared if no file, BR-JOB-04) → laser, quantity, dates, priority, shipping, customer, description → saved | OP-JOB-01, OP-JOB-02 | AP-02; VIEWER/OPERATOR read only | layout 33 keys 173, 4, 56, 202, 174; scripts 27, 50 | T-06-03, T-07-01..03 |
| Release a job | UI-02 "Release to queue" | Entry, no lines → release → lines and tasks created, status In Queue (BR-JOB-05, -06); button disappears (BR-JOB-07) | OP-JOB-03 | AP-02; 409 if already released | key 78; script 8 | T-06-02, T-07-04..07 |
| Watch production | UI-01 | filter jobs (status sequence 1..3 default, BR-JOB-13) → pick job → pick line → see its tasks and product | OP-JOB-07, OP-TIME-02 | AP-07 | layout 75 | T-06-01 |
| Change job status by hand | UI-01, UI-02 (vlJobEntryQueueStatus); UI-07..UI-10 (vlMasterQueueStatusLaser) | pick status from the screen's list (D-19) | OP-JOB-04 | AP-02 only (OPERATOR sees read-only; OD-06-15) | value lists 35, 41 | T-06-08 |
| Run the laser | UI-07 | pick job → assign laser (if none) → Start → (Pause → Resume)* → Complete → offer job sheet (UI-11) | OP-LASER-02, -03, -04; OP-SYS-01 | AP-05; state guards BR-LASER-02, -03 for all roles | layout 87 keys 120, 150, 151, 119 | T-06-04, T-06-10, T-07-13..18 |
| Run a station task | UI-08 `process` | pick line (current process = station, task Ready) → Start → (Pause → Resume)* → Complete → next task Ready (or line done) → offer job sheet | OP-STATION-02, -03, -04; OP-SYS-01 | AP-05 (+ optional station scope OD-08-09) | layouts 133-157 keys 120/150/151/119, 414/415/417/418 | T-06-05, T-06-10, T-07-21..25 |
| Correct worked time | UI-07 / UI-08 time-entry drawer | open entries list → edit start/stop (quantity on station entries) → save | OP-TIME-01 | AP-06: OPERATOR own entries only | popovers 154, 343, 419, 424; script 71 | T-06-09, T-08-05 |
| Schedule the laser | UI-09 | pick day (prev/next) and laser → see day load (dark red ≥ 8:00) → pick job → set laser and laser date | OP-SCHED-01, OP-SCHED-03 | AP-04 | layout 117 | T-06-06, T-06-13 |
| Schedule a station | UI-10 `process` | pick day → see day load → pick line → set task date | OP-SCHED-02, OP-SCHED-03 | AP-04 | layouts 128, 158-161 | T-06-06, T-06-12 |
| Maintain parts | UI-03 (+ UI-04, UI-05) | new/edit part → routing checkboxes → sheets carrying the part → brake/weld/blast/tap/finishing data and images | OP-PROD-01..04, OP-CUT-01 | AP-03; cost/price AP-10 | layout 42, 59, 49 | T-06-11, T-06-14 |
| Maintain cut sheets | UI-06 | new/edit sheet → material → parts on sheet with qty → program file per laser → image | OP-CUT-01, OP-CUT-02 | AP-03 | layout 44 | T-06-15 |
| Print job sheet | UI-11 from UI-01 "Print job sheet", or the prompt after Complete | render → browser print | OP-SYS-01 | AP-09 (all roles) | layout 162, script 75 | T-06-10, T-08-08 |

A trigger may invoke a server-owned domain operation. Client visibility and route guards never replace operation/data authorization.

## Target page specifications

Shared conventions for all pages (product decision unless marked):

- **Action visibility.** Every record resource returned by a domain query carries `allowed_actions` computed by the server from the caller's policy (08) and the record state (07). A button is shown only when its action is in that list; this replaces every FileMaker hide rule on a live layout. The server still enforces the same rule (07 BR-JOB-07, BR-LASER-02, BR-STATION-04): a hidden button is never the control.
- **Field write rule.** A field is editable when the caller holds the write policy for its operation; otherwise it renders read-only. Fields under AP-10 are omitted from the response for OPERATOR and VIEWER and the UI hides their label too.
- **Conflict.** Every write sends the row version; a 409 shows "This record changed. Reload to see the latest values." with a Reload action and keeps unsaved input visible.
- **Layout pattern (fact, all page layouts)**: header band with title, filter fields and Reset at left, the record list in the middle, logo at right; three bordered panels below (detail, collection, detail/image). The target keeps this master-detail pattern: list on top, selected record's panels below.
- **States**: loading (skeleton rows), empty (message naming the filter, e.g. "No brake tasks ready." with a Reset filters action; screenshots gmpp, gmrr, gmsj show empty queues with blank panels), populated, validation (inline message per field from the server 422 body), forbidden (403 page with nav still available), error (retry), conflict (above). Offline: not supported (D-51, D-62); the client shows a banner and disables actions when the server is unreachable.
- **Live data**: queue and scheduling lists refresh after each action and on a timer (default 30 s; OD-06-14, D-62).

### UI-01 Master Job Queue

- Readiness: behavior-ready (screenshot gmik).
- Use case and users: see all active jobs, their lines and task progress. All roles view (AP-07); ADMIN and OFFICE change status and header fields (AP-02). Landing page for ADMIN, OFFICE, VIEWER (08).
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/75-Master_Job_Queue.txt` (portals 327, 247, 152, 280; fields 211-227; filters 185, 186, 189; buttons 286, 288); scripts 31, 33, 34, 42, 55.
- Data queries and authorized projection: OP-JOB-07 (view=master; default statuses with sequence 1..3, BR-JOB-13, D-02); lines and tasks via OP-TIME-02 projections of `sub_job`, `sub_job_task`; product image from `product.image_file_id`.
- Commands and persistent invariant owner: OP-JOB-04 (status, BR-JOB-10), OP-JOB-02 (customer, shipping, description, dates, priority), OP-JOB-05 (cancel, product decision: new "Cancel job" action, D-15) — all server-owned (07).
- Hierarchy/layout/breakpoints: header (title, filters Job ID / Product / Status, Reset, job list) → panels Job Detail | Task Detail | Item Detail, Items on Order under Job Detail (fact, gmik). Desktop first (OD-06-10).
- States: as shared. Empty task list when the job has no lines: "Not released yet."
- Keyboard/focus/labels/screen reader/contrast requirements: job list is a table with row selection by arrow keys and Enter; each filter has a visible label (fact: labels exist); WCAG 2.2 AA (product decision; D-54 unavailable).
- Destructive action confirmation/recovery: "Cancel job" asks for a reason and confirms; no delete (AP-11 is ADMIN only and not offered here).

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Job ID (filter) | query `q` | text | contains | — | all | key 185 |
| Product (filter) | query `product` | combo, products | contains | — | all | key 186, vlProductID |
| Status (filter) | query `status` | select, all job statuses (vlStatus) | exact; empty = default set | — | all | key 189 |
| Job ID | `job.job_id` | read-only | integer | server (BR-JOB-01) | read | key 211 |
| Customer | `job.customer` | text | | — | write AP-02 | key 219 |
| Job Description | `job.description` | text | | — | write AP-02 | key 223 |
| Status | `job.job_status_id` | select, vlJobEntryQueueStatus (Canceled, In Queue, Entry, On Hold, Pending) | status code | server transition table (BR-JOB-10) | write AP-02 via OP-JOB-04 | key 214, value list 35 |
| ShippingID | `job.shipping_id` | select, shipping | | FK | write AP-02 | key 221, vlShipping |
| Priority | `job.priority` | select 1, 2, 3 | | check 1..3 (BR-REF-05) | write AP-02 | key 218, vlPriority |
| Due Date | `job.due_date` | date picker | | — | write AP-02 | key 215 |
| Start Date | `job.start_date` | date picker | default creation date | BR-JOB-01 | write AP-02 | key 217 |
| Product ID | `job.product_id` | read-only | | — | read | key 294 |
| Quantity | `job.quantity_ordered` | read-only | | — | read | key 7 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Job list | OP-JOB-07 view=master | Job ID, Job Description, Product, Priority, Min Task (`cMinProcessID`: lowest open process), Status (status of that task), Job Status, Customer, Start Date, Due | default job_id asc (script 42); each header sorts by its own column (OD-06-07); 50 per page, scroll | none | "No jobs match." + Reset | portal 327, keys 325-354 |
| Items on Order | `sub_job` of job | Qty (`part_quantity`), Product ID, Product Description, Shipped (`parts_shipped`, read-only here; no operation owns updates, OD-06-19); row click selects product | product_id asc | none (created by OP-JOB-03) | "Not released yet." | portal 247 |
| Task Detail | `sub_job_task` of job, for the selected product or all; excludes the "Completed" pseudo-process (BR-STATION-08) | Product ID, Product Description, Task (process), Task Status | product, process sequence, status sequence asc | none | empty when no lines | portal 152 |
| Item Detail | `product` of selected line | Product ID, Description, Image | one row | none | blank until a line is picked (fact, gmik) | portal 280 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Status select, header inputs | caller lacks AP-02 | read-only | AP-02 | 08 route matrix |
| "Cancel job" | `cancel` not in allowed_actions | hidden | OP-JOB-05, BR-JOB-11 | product decision (D-15) |

Keep each distinct `Format:` even when conditions match.

### UI-02 Job Entry

- Readiness: behavior-ready (screenshot gmjl).
- Use case and users: office creates jobs and releases them to production. Edit: ADMIN, OFFICE (AP-02). Others read.
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/33-Job_Entry.txt` (keys 2-245, portals 305, 48, 73, buttons 173, 78, 247); scripts 6, 8, 27, 50, 60.
- Data queries and authorized projection: OP-JOB-07 view=entry (default: status sequence 0..1, BR-JOB-12; OD-06-13); cut sheet, parts-on-sheet, sheets needed (BR-JOB-03), estimated cut time (BR-TIME-04) via OP-TIME-02.
- Commands and persistent invariant owner: OP-JOB-01 create; OP-JOB-02 update (BR-JOB-02, BR-JOB-04 applied by the server; the client re-reads the job after a product or cut sheet change); OP-JOB-03 release; OP-JOB-04 status.
- Hierarchy/layout/breakpoints: header (title, "New Job", filters, Reset, job list) → left column Job Detail, Item Detail (product, description, order quantity, product image), Job Queue (lines after release) → right panel Cut Sheet Detail (cut sheet, description, laser, parts per sheet, sheets needed, avg/estimated cut time, parts on sheet list, "Move To Job Queue", cut sheet image) (fact, gmjl).
- States: as shared; validation errors from OP-JOB-03 (422 "sheets needed cannot be computed: the product is not on this cut sheet", BR-JOB-03).
- Keyboard/focus/labels/screen reader/contrast requirements: after "New job", focus moves to Customer; after a product change with several cut sheets, focus moves to the Cut Sheet select (fact: script 27 moves the cursor, BR-JOB-02).
- Destructive action confirmation/recovery: "Release to queue" confirms ("Create N job lines and their tasks?") because it cannot be undone (D-15: no un-release).

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| JobID | `job.job_id` | read-only | from sequence | server (BR-JOB-01, D-24) | read | key 2 |
| Customer | `job.customer` | text | | — | AP-02 | key 155 |
| Job Description | `job.description` | text | | — | AP-02 | key 167 |
| Status | `job.job_status_id` | select, vlJobEntryQueueStatus | default "Entry" | server (BR-JOB-01, BR-JOB-10) | AP-02 via OP-JOB-04 | key 94 |
| ShippingID | `job.shipping_id` | select | | FK | AP-02 | key 163 |
| Priority | `job.priority` | select 1-3 | | BR-REF-05 | AP-02 | key 243 |
| Due Date | `job.due_date` | date picker | | — | AP-02 | key 240 |
| Start Date | `job.start_date` | read-only (fact: drop-down calendar with flags=8; inference read-only) | creation date | BR-JOB-01 | read | key 242 |
| ProductID | `job.product_id` | combo, products | | server applies BR-JOB-02 | AP-02 | key 4, vlProductID |
| Description | `product.description` | read-only | | — | read | key 14 |
| Order Quantity | `job.quantity_ordered` | number | set to 1 on product change (BR-JOB-02) | numeric | AP-02 | key 7 |
| Image | `product.image_file_id` | image | | — | read | key 138 |
| Cut Sheet Variant | `job.cut_sheet_id` | select, cut sheets carrying the job's product (vlCutSheetDropDownJobforJob) | | server applies BR-JOB-04 | AP-02 | key 56 |
| Description (cut sheet) | `cut_sheet.description` | read-only (product decision; source is an editable pop-up, OD-06-18) | | — | read | key 202 |
| Laser | `job.laser_id` | select, lasers with a program file for the sheet (vlLaserAvailable) | | server rejects others (BR-JOB-04, D-26) | AP-02 | key 174 |
| Parts Per Sheet | `product_on_sheet.quantity` | read-only | | — | read | key 200 |
| Sheets Needed | derived (BR-JOB-03) | read-only | null shows "—" | server | read | key 60 |
| Avg Cut Time | laser time per sheet (BR-TIME-03) | read-only | | server | read | label key 209 has no field (fact; product decision to show the value, OD-06-17) |
| Estimated Cut Time | derived (BR-TIME-04) | read-only | | server | read | key 210 |
| Cut Sheet Image | `cut_sheet.image_file_id` | image | | — | read | key 128 |
| Filters: Job ID, Product, Status | query params | text, combo, select (vlStatus) | | — | all | keys 122, 123, 126 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Job list | OP-JOB-07 view=entry | same columns as UI-01 | job_id asc; header sorts by own column (OD-06-07) | "New job" (AP-02) | "No jobs match." | portal 305, keys 302-333 |
| Parts on this cut sheet | `product_on_sheet` of `job.cut_sheet_id` | Qty, Product ID, Product Description | product_id asc | none (maintained on UI-06) | empty until a sheet is picked | portal 48 |
| Job Queue (lines) | `sub_job` of job | Qty, Product ID, Product Description | product_id asc | created only by release | empty before release | portal 73 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| key 78 "Move To Job Queue" → "Release to queue" | `release` not in allowed_actions (job has lines, or status not releasable, or caller lacks AP-02) | hidden | BR-JOB-07, OP-JOB-03, AP-02 | hide rule `Count(SubJob::gFilterReady) ≠ 0` |
| "New job" | caller lacks AP-02 | hidden | AP-02 | product decision |

### UI-03 Parts Entry

- Readiness: behavior-ready (screenshot gmvd shows the Laser tab only; other tabs from the object file).
- Use case and users: maintain products, their routing and per-process data. Edit ADMIN, OFFICE (AP-03); cost/price ADMIN, OFFICE only (AP-10); others read.
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/42-Parts_Entry.txt` (keys 4-26, 46, 261, tab control 55 with panels 57-61 and 159, portals 75, 204, 336, 110, 133, 155, 169, 193, 199, 190, 324); scripts 9, 12, 16, 17, 19, 23, 28, 76, 77, 78, 81.
- Data queries and authorized projection: OP-PROD-01 list/search (filters description, product id); product with `product_process`, `product_on_sheet`, `brake_containers`, `weld_profiles_for_product`, `weld_containers`, `weld_profile_specs`, `blast_profile`, `tap_tooling_profile`, `tap_tooling_containers`, `finishing_containers`. `unit_cost`, `unit_price` only under AP-10.
- Commands and persistent invariant owner: OP-PROD-01..04, OP-CUT-01 (parts on sheet from the part side). BR-PROD-02..06.
- Hierarchy/layout/breakpoints: header (title, "New Part", filters, Reset, product list) → left Part Detail (ProductID, Cost, Price, Processes, Description) and Part Image → right tabbed panel Laser | Brake | Weld | Blast | Tap | Finishing (fact, gmvd).
- States: as shared; selecting a weld profile or tap tooling row filters its images/specs (client state replacing globals `gFilterWeldProfileID`, `gFilterTapToolingID`, `gFilterSheet`).
- Keyboard/focus/labels/screen reader/contrast requirements: tabs are an ARIA tablist; image fields have alt text from the step description.
- Destructive action confirmation/recovery: removing a row from a child list (step image, weld profile link, tap tooling link, sheet link) confirms; deactivate product instead of delete (AP-11 ADMIN only; BR-PROD-05).

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| ProductID | `product.product_id` | text | unique | server (BR-PROD-01) | AP-03 | key 4 |
| Description | `product.description` | multiline | | — | AP-03 | key 6 |
| Cost | `product.unit_cost` | money | | — | read/write AP-10 + AP-03; omitted otherwise | key 23 |
| Price | `product.unit_price` | money | | — | read/write AP-10 + AP-03; omitted otherwise | key 25 |
| Processes | `product_process` rows | checkboxes Brake, Weld, Blast, Tap, Finishing (vlProcessIDPartEntry) | Laser is implicit (BR-JOB-06) | server (BR-PROD-02, D-20) | AP-03 | key 261 |
| Part Image | `product.image_file_id` | image upload | | object storage (D-10) | AP-03 | key 46 |
| Laser tab: cut sheet + Qty | `product_on_sheet.cut_sheet_id`, `.quantity` | select (vlCutSheetDropDownJobAll) + number; "Add Part to Cut Sheet" row | | BR-CUT-02 | AP-03 | portal 75 keys 76, 77 |
| Brake Profile | `product.brake_profile_id` | select (vlBrakeProfile) + "New brake profile" / "Edit brake profile" | | BR-PROD-03 | AP-03 | keys 267, 232, 256 |
| Brake step images | `brake_containers` step, image, description | list with add | Step and Description not empty (BR-PROD-06) | server | AP-03 | portal 110 |
| Weld profiles | `weld_profiles_for_product` profile, sequence | list (vlWeldProfile), "New Weld Profile" row | Sequence not empty (BR-PROD-06) | server | AP-03 | portal 133 |
| Weld diagrams / specs | `weld_containers` image; `weld_profile_specs` welder (vlWelderID), amperage, wire, gas | lists for the selected weld profile | | BR-PROD-04 | AP-03 | portals 155, 169 |
| Blast profile | `product.blast_profile_id` + `blast_profile.description` | select (vlBlastProfiles) + "New blast profile" / "Edit blast profile" | | BR-PROD-03 | AP-03 | keys 269, 270, 277, 278 |
| Tap tooling | `tap_tooling_profile` tooling, sequence (label "Qty"), `tap_tooling_detail` description, notes | list (vlTapTooling) | TapToolingID, Sequence required (BR-PROD-06) | server | AP-03 | portal 193 |
| Tap tooling images | `tap_tooling_containers` image | list for selected tooling | | — | AP-03 | portal 199 |
| Finishing notes / images | `product.finishing_notes`; `finishing_containers` | multiline; image list | | — | AP-03 | keys 189, 190 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Product list | OP-PROD-01 | Product ID, Description | header sorts (keys 328, 330) | "New part" (AP-03) | "No parts match." | portal 324 |
| Sheets carrying the part / parts on selected sheet / sheet image | `product_on_sheet` by product; by selected sheet | qty, sheet; qty, product, description; image | unsorted (fact) | add/remove link AP-03 | empty list | portals 75, 204, 336 |
| Brake steps | `brake_containers` of product's brake profile | step, image, description | step asc | AP-03 | "No steps." | portal 110 |
| Weld profiles → images, specs | as above | | sequence asc | AP-03 | | portals 133, 155, 169 |
| Tap tooling → images | as above | | sequence asc | AP-03 | | portals 193, 199 |
| Finishing images | `finishing_containers` | image | unsorted | AP-03 | | portal 190 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Cost, Price | caller lacks AP-10 | field and label not rendered | AP-10 | 08 field-level policies |
| All inputs | caller lacks AP-03 | read-only | AP-03 | 08 |

### UI-04 Brake profile dialog

- Readiness: behavior-ready (no screenshot).
- Use case and users: create or edit the product's brake profile from UI-03. ADMIN, OFFICE (AP-03); Brake Cost under AP-10.
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/59-BrakeProfiles.txt` keys 1, 2, 57, 5; scripts 28, 76, 29.
- Data queries and authorized projection: `brake_profiles` row of the product (D-08), `brake_cost` only under AP-10.
- Commands and persistent invariant owner: OP-PROD-02 (sets `product.brake_profile_id` on save; BR-PROD-03).
- Hierarchy/layout/breakpoints: modal dialog over UI-03 (fact: card window).
- States: validation (BrakeProfileID unique, BR-PROD-06), conflict.
- Keyboard/focus/labels/screen reader/contrast requirements: focus trapped in the dialog; Esc cancels; focus returns to the opening button.
- Destructive action confirmation/recovery: Cancel discards unsaved input after confirm when dirty.

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Brake Profile ID | `brake_profiles.brake_profile_id` | text | unique | server (BR-PROD-06) | AP-03 | key 1 |
| Description | `brake_profiles.description` | text | | — | AP-03 | key 2 |
| Brake Cost | `brake_profiles.brake_cost` | money | | numeric | AP-10 + AP-03 | key 57 |
| Save | — | button ("Done" in source) | | | AP-03 | key 5 |

The global `BrakeProfiles::gBrakeFilterProfileID` (key 58) is not carried (session state, 08).

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| none | | | | | | layout 59 has no portal |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Brake Cost | caller lacks AP-10 | not rendered | AP-10 | 08 |

### UI-05 Blast profile dialog

- Readiness: behavior-ready (no screenshot).
- Use case and users: create or edit the product's blast profile. ADMIN, OFFICE (AP-03).
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/49-BlastProfile.txt` keys 9, 10, 11; scripts 77, 78, 29. **fact**: Done runs the brake close script, so the blast profile is never written to the product and the brake profile may be overwritten; the ID placeholder reads "Brake Profile ID" (BR-PROD-03).
- Data queries and authorized projection: `blast_profile` of the product.
- Commands and persistent invariant owner: OP-PROD-03, which sets `product.blast_profile_id` (product decision, D-08).
- Hierarchy/layout/breakpoints: modal dialog over UI-03.
- States, keyboard, destructive actions: as UI-04.

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Blast Profile ID | `blast_profile.blast_profile_id` | text (label corrected from "Brake Profile ID") | | server | AP-03 | key 9 |
| Description | `blast_profile.description` | text | | — | AP-03 | key 10 |
| Blast Cost | `blast_profile.blast_cost` | money (not on the source layout; product decision to add, OD-06-11) | numeric | BR-PROD-06 | AP-10 + AP-03 | not on layout 49 |
| Save | — | button | | | AP-03 | key 11 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| none | | | | | | layout 49 has no portal |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Blast Cost | caller lacks AP-10 | not rendered | AP-10 | 08 |

### UI-06 Cut Sheet Entry

- Readiness: behavior-ready (screenshot gmtw).
- Use case and users: maintain cut sheets: material, parts nested on the sheet with parts-per-sheet, laser program file per laser, sheet image. Edit ADMIN, OFFICE (AP-03).
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/44-CutSheet_Entry.txt` (keys 13, 15, 25, 52, 94, 187, 191, 197; filters 83, 84, 175; Reset 90); scripts 10, 50, 80.
- Data queries and authorized projection: OP-CUT-01 list/search (cut sheet id, description, product); `cut_sheet`, `material`, `product_on_sheet`, `cut_sheet_files_for_sheets`. `cut_sheet.laser_cost`, `cut_time`, `notes` are not shown (D-16; OD-06-12).
- Commands and persistent invariant owner: OP-CUT-01, OP-CUT-02 (BR-CUT-01..04).
- Hierarchy/layout/breakpoints: header (title, filters, Reset, sheet list) → left Cut Sheet Detail, Part Detail (parts on sheet), Laser Detail (files) → right sheet image (fact, gmtw).
- States: as shared; 409 on duplicate (cut sheet, laser) file (D-26).
- Keyboard/focus/labels/screen reader/contrast requirements: as shared.
- Destructive action confirmation/recovery: removing a part from the sheet confirms and states that program files are kept (BR-CUT-04, D-12).

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Cut Sheet Variant | `cut_sheet.cut_sheet_id` | text on create; read-only after (product decision; source is a pop-up on a related value list, OD-06-18) | unique, not empty | server (BR-CUT-01) | AP-03 | key 187 |
| Description | `cut_sheet.description` | text (source: pop-up, vlCutSheetDropDownJobforJob) | | — | AP-03 | key 197 |
| Material ID | `cut_sheet.material_id` | select (vlMaterial) | | FK | AP-03 | key 13 |
| Description (material) | `material.description` | read-only | | — | read | key 15 |
| Parts On Sheet | `product_on_sheet` product, quantity | list with "Add Product To Cut Sheet" row (vlProductID) | quantity > 0 | server (BR-CUT-02) | AP-03 | portal 25 |
| Laser / file | `cut_sheet_files_for_sheets.laser_id`, `.cut_sheet_file_id` | list (vlLaserAll) | one per (sheet, laser) | server (BR-CUT-03, D-26) | AP-03 | portal 52 |
| Image | `cut_sheet.image_file_id` | image upload | | object storage | AP-03 | key 191 |
| Filters | query params | text, text, combo | | — | all | keys 83, 84, 175 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Cut sheet list | OP-CUT-01 | Cut Sheet ID, Description | header sorts keys 171, 173 | "New cut sheet" (product decision: source has no New button on layout 44; layout 163 had one) | "No cut sheets match." | portal 94 |
| Parts on sheet | `product_on_sheet` | Qty, Product, Description | unsorted (fact) | AP-03 | "No parts on this sheet." | portal 25 |
| Laser program files | `cut_sheet_files_for_sheets` of sheet | Laser, File ID | unsorted | AP-03 | "No program files." | portal 52 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| All inputs | caller lacks AP-03 | read-only | AP-03 | 08 |

### UI-07 Laser Queue

- Readiness: behavior-ready (screenshot gmpp shows the empty state only; button states from hide rules).
- Use case and users: laser operator picks the next laser job, starts, pauses, resumes and completes it; corrects worked time. View: all (AP-07). Actions: ADMIN, OFFICE, OPERATOR (AP-05). Time edit: AP-06. Landing for OPERATOR on a laser station device (08).
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/87-Laser_Queue.txt` (list 333; job detail 214-230, 263, 265; items 234; laser detail 76-96, 121, 136, 140, 248; buttons 120, 150, 151, 119; popover 154/155/156; filters 182, 183, 187, 276); scripts 40, 41, 45, 46, 59.
- Data queries and authorized projection: OP-LASER-01 (BR-LASER-01; "Show completed" switches to completed laser tasks); laser state is derived (BR-LASER-08); times via OP-TIME-02.
- Commands and persistent invariant owner: OP-LASER-02 (start/resume), OP-LASER-03, OP-LASER-04 (then OP-SYS-01 offer), OP-TIME-01; header edits by ADMIN/OFFICE only: status OP-JOB-04, laser and laser date OP-SCHED-01 (AP-04), due date/priority/shipping OP-JOB-02 (product decision, OD-06-15).
- Hierarchy/layout/breakpoints: header (title, "Task Complete" checkbox, filters, Reset, list) → Job Detail + Items on Order | Laser Detail (status, laser, cut sheet, description, cut file, material, sheet quantity, avg laser time, est. time, laser date, notes, actual laser time, action buttons, "Edit Time Worked") | Cut Sheet Image (fact, gmpp and object file). Action buttons are large touch targets (fact: gmqg shows a large Start button on station queues; product decision for laser too).
- States: as shared; while the laser runs another job, Start/Resume are absent and a note "Laser <id> is running job <n>" is shown (product decision explaining the hide rule).
- Keyboard/focus/labels/screen reader/contrast requirements: action buttons reachable by Tab, labelled by verb; after an action the result is announced (live region) and focus stays on the job.
- Destructive action confirmation/recovery: Complete asks for confirmation (it advances every line of the job and cannot be undone by the operator).

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Task Complete (filter) | query `show_completed` | checkbox (vlShowCompleted "Task Complete") | | — | all | key 276 |
| Job ID / Product / Status (filters) | query params | text, combo, select (vlStatus) | | — | all | keys 182, 183, 187 |
| JobID, Customer, Job Description, Start Date, Product ID, Quantity | `job.*` | read-only | | — | read | keys 214, 222, 226, 220, 265, 263 |
| Status | `job.job_status_id` | select vlMasterQueueStatusLaser (Canceled, In Queue, In Progress, On Hold, Pending) | | BR-JOB-10 | AP-02 via OP-JOB-04, else read-only | key 217 |
| Due Date, Priority, ShippingID | `job.due_date`, `.priority`, `.shipping_id` | date, select, select | | — | AP-02, else read-only | keys 218, 221, 224 |
| Laser Status | derived laser state (BR-LASER-08) | read-only | Ready / In Work / Paused / Completed | server | read | key 121 |
| Laser | `job.laser_id` | select, lasers with a file (vlLaserAvailable) | | BR-JOB-04 | AP-04 via OP-SCHED-01, else read-only | key 136 |
| Cut Sheet, Description, Material, Notes | `job.cut_sheet_id`, `cut_sheet.description`, `.material_id`, `.notes` | read-only (source Notes key 86 is editable; product decision read-only here, OD-06-12) | | — | read | keys 76, 78, 80, 86 |
| Cut File | file of (sheet, laser) | read-only | | — | read | key 248 |
| Sheet Quantity | sheets needed (BR-JOB-03) | read-only | | server | read | key 95 |
| Avg. Laser Time | BR-TIME-03 | read-only | | server | read | key 84 |
| Est. Time | BR-TIME-04 | read-only | | server | read | key 152 |
| Laser Date | `job.laser_schedule_date` | date | | — | AP-04 via OP-SCHED-01, else read-only | key 140 |
| Actual Laser Time | BR-TIME-02 | read-only | | server | read | key 269 |
| Start / Resume / Pause / Complete | — | buttons | | 07 | AP-05 + allowed_actions | keys 120, 150, 151, 119 |
| Cut Sheet Image | `cut_sheet.image_file_id` | image | | — | read | key 82 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Laser queue list | OP-LASER-01 | Job ID, Product ID, Description, Priority, Task, Laser Status, Job Status, Laser, Laser Date, Due | default from script 40; header sorts by own column ("Laser Date" sorts cBrakeDate today, OD-06-07) | none | "No laser jobs ready." (gmpp) | portal 333, keys 331-361 |
| Items on Order | `sub_job` of job | Qty, Product ID, Product Description, Shipped | product_id asc | none | | portal 234 |
| Edit Time Worked | `laser_task_times` of job | Start Time, Stop Time, Difference; total | time_start asc | edit AP-06 (own entries for OPERATOR, needs `recorded_by_user_id`, 08); no add/delete (product decision) | "No time recorded." | popover 155, portal 156 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Start (120) | `laser_start` not in allowed_actions: job not In Queue, or laser state not Ready, or no laser, or laser busy with another job, or caller lacks AP-05 | hidden | BR-LASER-02, BR-LASER-03, AP-05 | hide rule key 120 |
| Resume (150) | `laser_resume` not allowed: laser state not Paused, no laser, laser busy with another job | hidden | BR-LASER-02 | hide rule key 150 |
| Pause (151), Complete (119) | `laser_pause` / `laser_complete` not allowed: laser state not In Work or laser's job in work is another job | hidden | BR-LASER-02 | hide rules keys 151, 119 |
| Actual Laser Time (269, 268, 270) | laser state ≠ Completed | hidden | BR-TIME-02 | hide rules |
| Edit Time Worked button (154) | laser state ≠ Completed (as source) or caller lacks AP-06 | hidden | BR-TIME-11, AP-06 | hide rule key 154; OD-06-06 |
| Avg. Laser Time (84) | average null (source: < 0) | hidden | BR-TIME-03 | hide rule key 84 |
| Difference label (166) | laser state ≠ Completed | hidden | BR-TIME-01 | hide rule key 166 |

### UI-08 Station Queue (parameterized: brake, weld, blast, tap, finishing)

- Readiness: behavior-ready (screenshots gmqg, gmra, gmrr, gmsj; none for finishing).
- **Product decision (OD-06-01, D-07)**: the five station queue layouts become one screen with a `process` route parameter. They share layout structure, keys, hide rules and scripts (07 BR-STATION-09); only the station detail panel differs (table below).
- Use case and users: station operator picks a ready line, starts, pauses, resumes, completes the station task; corrects time. View all (AP-07); actions AP-05 (optional own-station scope OD-08-09); time edit AP-06. Landing for OPERATOR on a station device for that process (product decision, extends 08).
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/133-Brake_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/146-Weld_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/155-Blast_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/156-Tap_Queue.txt`, `objects/Bad_Idea_New.fmp12/layouts/157-Finishing_Queue.txt`; scripts 48, 61, 62, 63, 65, 71.
- Data queries and authorized projection: OP-STATION-01 for the route process (BR-STATION-01; filters and "Show completed" use the route process, not a sequence number: BR-STATION-03, D-07); task estimate/average/actual via OP-TIME-02 (BR-TIME-06..08).
- Commands and persistent invariant owner: OP-STATION-02 (start/resume), OP-STATION-03, OP-STATION-04 (then offer OP-SYS-01), OP-TIME-01; station date OP-SCHED-02 (AP-04); job header edits as UI-07.
- Hierarchy/layout/breakpoints: header (title "<Process> Queue", "Task Complete", filters, Reset, list) → Job Detail + Items on Order (with each line's current process) | <Process> Detail (station data, Part Quantity, Average time, Est. Time, <Process> Date, Actual time, action buttons, Edit Time Worked) | <Process> Image / Specs (fact, gmqg, gmra).
- States: as shared. When the selected line's current process is another station, no action is offered and the detail shows "Line is at <process>" (product decision explaining BR-STATION-04).
- Keyboard/focus/labels/screen reader/contrast requirements: as UI-07; the date label shows the route's process (source shows "Brake Date" on every station, key 309; product decision to correct).
- Destructive action confirmation/recovery: Complete confirms ("Complete <process> for <product>? The next step becomes ready.").

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Task Complete, Job ID, Product, Status (filters) | query params | checkbox, text, combo, select | | — | all | keys 355, 182, 183, 187 |
| JobID, Customer, Job Description, Start Date, Quantity | `sub_job.job_id`, `job.*` | read-only | | — | read | keys 214, 222, 226, 220, 212 |
| Status, Due Date, Priority, ShippingID | `job.*` | select vlMasterQueueStatusLaser, date, select, select | | BR-JOB-10 | AP-02, else read-only | keys 217, 218, 221, 224 |
| Part Quantity | `sub_job.part_quantity` | read-only | | — | read | key 303 |
| Average <process> Time | BR-TIME-06 | read-only | | server | read | key 301 |
| Est. Time | BR-TIME-08 | read-only | | server | read | key 300 |
| <Process> Date | `sub_job_task.schedule_date` of the station task | date | | 409 if task Completed (OP-SCHED-02) | AP-04, else read-only | key 308 |
| Actual <process> Time | BR-TIME-07 | read-only | | server | read | key 342 |
| Start / Resume / Pause / Complete | — | buttons | | 07 | AP-05 + allowed_actions | 133 keys 120, 150, 151, 119; others 415, 414, 418, 417 |

Station detail panel by `process` (fact, per layout):

| process | Panel content | Tables | Source |
|---|---|---|---|
| brake | Brake Profile ID, Description; brake step images | `brake_profiles`, `brake_containers` | 133 keys 268, 270, portal 274 |
| weld | weld profiles for product (seq, profile, description); selecting one shows its images and specs (Welder, Amperage, Wire, Gas; source header reads "Welder" over Wire) | `weld_profiles_for_product`, `weld_profile`, `weld_containers`, `weld_profile_specs` | 146 portals 356, 365, 360 |
| blast | Blast Profile ID, Description | `blast_profile` | 155 BlastQueueProfile fields |
| tap | tap tooling for product (seq, tooling, description, notes); selecting one shows its images | `tap_tooling_profile`, `tap_tooling_detail`, `tap_tooling_containers` | 156 portals 434, 439 |
| finishing | product finishing notes; finishing images | `product.finishing_notes`, `finishing_containers` | 157 QueueProduct::FinishingNotes, portal 442 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Station queue list | OP-STATION-01 process | Job ID, Product ID, Description, Priority, Task, <Process> Status, Job Status, <Process> Date, Due | header sorts by own column (source "<Process> Date" sorts and shows cBrakeDate on every station, OD-06-07) | none | "No <process> tasks ready." (gmrr, gmsj) | portal 420 (133) / 455, 460, 467, 471 |
| Items on Order | `sub_job` of job | Qty, Product ID, Product Description, Status (line's current process) | unsorted | none | | portal 234 |
| Edit Time Worked | `task_times` of the task (job, product, process) | Start Time, Stop Time, Elapsed | time_start asc (source sorts by a LaserTaskTimes field, inference: no effect) | edit AP-06; no add/delete | "No time recorded." | popover portals 345, 421, 426 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Start | `task_start` not allowed: job not In Progress, or line's current process ≠ route process, or task not Ready, or caller lacks AP-05 | hidden | BR-STATION-04, AP-05 | hide 120 / 415 |
| Resume | task not Paused (same other conditions) | hidden | BR-STATION-04 | hide 150 / 414 |
| Pause, Complete | task not In Work (same other conditions) | hidden | BR-STATION-04 | hide 151, 119 / 418, 417 |
| Edit Time Worked | caller lacks AP-06 | hidden (source: always visible) | AP-06 | popover 343 / 419 / 424 has no hide rule |
| "<process> Specs" text (155 key 253) | always | not carried | none | hide `True` |

### UI-09 Laser Scheduling

- Readiness: behavior-ready (screenshot gmkg).
- Use case and users: scheduler assigns a laser and a laser date to each job and checks the day's load per laser. Edit ADMIN, OFFICE (AP-04); view all.
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/117-Laser_Scheduling.txt` (list 457; job detail 303-319; items 321; schedule 337-384; laser details 386-428; total 493/502); scripts 40, 45, 51, 52, 53.
- Data queries and authorized projection: OP-LASER-01 (job list); OP-SCHED-03 (day list and total for date + laser); estimates BR-TIME-04.
- Commands and persistent invariant owner: OP-SCHED-01 (laser and laser date; laser must have a program file, BR-JOB-04); job header status OP-JOB-04 (AP-02).
- Hierarchy/layout/breakpoints: header (list) → Job Detail + Items on Order | Laser Schedule (date picker with prev/next, laser select, day list, total) | Laser Details (laser status, laser, cut sheet, description, cut file, material, sheet quantity, average cut time, laser date, est. laser time, notes, image) (fact, gmkg).
- States: as shared; empty day: "Nothing scheduled on <date> for <laser>."
- Keyboard/focus/labels/screen reader/contrast requirements: prev/next buttons have accessible names "Previous day", "Next day" (source icons have no text); the overloaded total is also announced as text ("over 8 hours"), not color only.
- Destructive action confirmation/recovery: none (date edits are reversible).

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Schedule date | query `date` | date picker + prev/next | | — | all | keys 340, 349, 350 |
| Laser (schedule) | query `laser` | select (vlLaserAll) | | — | all | key 351 |
| Laser | `job.laser_id` | select (vlLaserAvailable) | | BR-JOB-04 | AP-04 | key 402 |
| Laser Date | `job.laser_schedule_date` | date | | — | AP-04 | key 404 |
| Laser Status, Cut Sheet, Description, Cut File, Material, Sheet Quantity, Est. Laser Time, Image | as UI-07 | read-only | | — | read | keys 400, 388, 390, 420, 392, 398, 408, 423 |
| Average Cut Time | BR-TIME-03 | read-only | | server | read | key 394 |
| Notes | `cut_sheet.notes` | read-only (source editable, OD-06-12) | | — | read | key 396 |
| Total Time for <date> for <laser> | OP-SCHED-03 total | read-only | h:mm | server | read | keys 493, 502 |
| Job Detail fields | `job.*` | as UI-07 | | | | keys 303-319 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Job list | OP-LASER-01 | Job ID, Product ID, Description, Priority, Task, Laser Status, Job Status, Laser, Laser Date, Due | as UI-07 | none | "No laser jobs." | portal 457 |
| Day schedule | OP-SCHED-03 (jobs with laser = picked laser and laser date = picked date) | Job ID, Laser Status, Description, Due, Priority, Est. Time; row click selects the job | job_id asc (fact) | none | as above | portal 341, button 347 |
| Items on Order | `sub_job` | Qty, Product ID, Description, Shipped | | none | | portal 321 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Total (502) | total ≥ 8:00 (28 800 s) | `background-color: rgba(64.3137%,3.13726%,0%,1); font-weight: bold; color: rgba(100%,100%,100%,1)` (dark red #A40800, bold white text; contrast 8.0:1) plus text "over 8 h" | BR-SCHED-01 | CF key 502 |
| Average Cut Time (394, 395) | average null (source: < 0 or empty) | hidden | BR-TIME-03 | hide rules |
| Laser, Laser Date | caller lacks AP-04 | read-only | AP-04 | 08 |

### UI-10 Station Scheduling (parameterized: brake, weld, blast, tap, finishing)

- Readiness: behavior-ready (screenshots gmlc, gmlw, gmms, gmnp, gmoj/gmte).
- **Product decision (OD-06-02)**: the five station scheduling layouts become one screen with a `process` parameter; Laser Scheduling stays separate because it schedules jobs (job laser date) rather than tasks.
- Use case and users: set each line's station task date and check the day's load. Edit AP-04; view all.
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/128-Brake_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/158-Weld_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/159-Blast_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/161-Tap_Scheduling.txt`, `objects/Bad_Idea_New.fmp12/layouts/160-Finishing_Scheduling.txt`; scripts 45 (wrong filter, BR-SCHED-04), 61, 67.
- Data queries and authorized projection: OP-STATION-01 (list), OP-SCHED-03 (day list and total for process + date; the source total covers all processes on the date, the target total covers the route process only, OD-06-09).
- Commands and persistent invariant owner: OP-SCHED-02.
- Hierarchy/layout/breakpoints: header (list) → Job Detail + Items on Order | <Process> Schedule (date picker with prev/next, day list, total) | <Process> Details (station detail panel as UI-08, Part Quantity, <Process> Date, Average and Est. time) (fact).
- States, keyboard: as UI-09.
- Destructive action confirmation/recovery: none.

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Schedule date | query `date` | date picker + prev/next | | — | all | keys 340, 349, 350 |
| <Process> Date | `sub_job_task.schedule_date` | date | | OP-SCHED-02 | AP-04 | key 531 |
| Part Quantity, Average / Est. <process> Time | as UI-08 | read-only | | server | read | keys 529, 554, 533 |
| Station detail panel | as UI-08 by process | read-only | | | read | 128 keys 522, 524, 552; 158 portals 559, 563, 566; 161 portals 584, 589; 160 portal 592 |
| Total Time for <date> | OP-SCHED-03 | read-only | h:mm | server | read | 128 key 605 (158: 718, 159: 679, 160: 602, 161: 682) |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Line list | OP-STATION-01 process | as UI-08 list | as UI-08 | none | "No <process> tasks." (gmms, gmnp) | portal 428 (128), 687, 653, 656, 660 |
| Day schedule | OP-SCHED-03 (tasks of process with schedule_date = date) | Job ID, Product ID, Product Description (product description, product decision; source shows job description on 128 and process name on 158-161), Due, Priority, Est. Time | unsorted (fact) | none | "Nothing scheduled on <date>." | 128 portal 341, 158 portal 601, 159-161 portal 341 |
| Items on Order | `sub_job` | Qty, Product ID, Description, Shipped | | none | | portal 321 |

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| Total (605, 718, 679, 602, 682) | total ≥ 8:00 | same format as UI-09 key 502 (dark red, bold white) plus text "over 8 h" | BR-SCHED-02 | CF keys 605, 718, 679, 602, 682 |
| <Process> Date | caller lacks AP-04 or task Completed | read-only | AP-04, OP-SCHED-02 | product decision |

### UI-11 Job sheet (print view)

- Readiness: behavior-ready (no screenshot; content from the object file).
- Use case and users: printable job sheet for the floor. All roles (AP-09).
- Source layouts/objects/scripts: `objects/Bad_Idea_New.fmp12/layouts/162-Master_Job_Print_Layout.txt` (keys 7-227, 247-260, 152-156, 337, 328, 346); script 75; print steps in scripts 41 and 65 (BR-SYS-02).
- Data queries and authorized projection: OP-SYS-01 (BR-SYS-03). No AP-10 fields on the sheet.
- Commands and persistent invariant owner: none (read only).
- Hierarchy/layout/breakpoints: title "<product id>: <product description>" (key 328), Job Detail (Job ID, status, due, start, priority, customer, shipping, description, quantity), Items on Order (qty, product, description, shipped), Task Detail (product, task, task status, schedule date), product image (key 346). Print stylesheet, Letter/A4 portrait (product decision; paper size unavailable).
- States: loading; 404 "Job not found".
- **Print behavior (product decision, D-13, OD-06-05)**: the sheet is printed only when a user asks: "Print job sheet" on UI-01 (and on UI-07/UI-08 job detail), and one prompt "Print the job sheet?" after a successful Complete (OP-LASER-04, OP-STATION-04). One browser print dialog per request; the source's double print (script plus OnLayoutEnter) is not carried.
- Keyboard/focus: the print button is a normal button; the page is readable on screen.
- Destructive action confirmation/recovery: none.

#### Fields and controls

| Label | Data field | Control | Stored/display values | Required/validation owner | Read/write rule | Source evidence |
|---|---|---|---|---|---|---|
| Job Detail fields | `job.*` | text | | — | read | keys 7, 211-227 |
| Product heading | `job.product_id`, `product.description` | text | | — | read | key 328 |
| Image | `product.image_file_id` | image | | — | read | key 346 |

#### Collections/portals

| Collection | Relationship/query | Columns/actions | Sort/filter/page | Create/delete rule | Empty/error behavior | Source evidence |
|---|---|---|---|---|---|---|
| Items on Order | `sub_job` of job | Qty, Product ID, Product Description, Shipped | product_id asc | none | "No lines" | portal 247 |
| Task Detail | `sub_job_task` of the job's own product (source filter) excluding the Completed pseudo-task | Product ID, Task, Task Status, Schedule Date | product, process sequence, status sequence | none | | portal 152 (BR-SYS-03) |

Whether the sheet lists tasks of every line or only of the ordered product is open (source: only the job's product; OD-06-05).

#### Conditional presentation

| Object key/component | Condition | Effect (style or hide) | Server rule cross-reference | Evidence |
|---|---|---|---|---|
| none | | | | layout 162 has no hide rule or conditional format |

### UI-12 Reference and profile data (new, no live layout)

- Readiness: inventory-only (no live source screen; product decision, OD-06-11).
- Use case and users: maintain lasers, materials, shipping methods, welders, weld profiles, tap tooling details. ADMIN, OFFICE (AP-03); costs under AP-10; delete AP-11.
- Source layouts/objects/scripts: only drop-candidate raw table views: `objects/Bad_Idea_New.fmp12/layouts/114-Laser.txt`, `objects/Bad_Idea_New.fmp12/layouts/43-Material.txt`, `objects/Bad_Idea_New.fmp12/layouts/45-Material.txt`, `objects/Bad_Idea_New.fmp12/layouts/85-Shipping.txt`, `objects/Bad_Idea_New.fmp12/layouts/60-Welder.txt`, `objects/Bad_Idea_New.fmp12/layouts/53-WeldProfiles.txt`, `objects/Bad_Idea_New.fmp12/layouts/54-TapToolingDetail.txt`. **fact**: today these rows are reachable only through value lists and developer table views.
- Data queries and authorized projection, commands: OP-REF-01 (lasers, materials, shipping, welders); OP-PROD-04 (weld profiles, tap tooling detail).
- Hierarchy/layout/breakpoints: one page with a list per table (tabs), inline edit; standard table pattern.
- States: as shared; 409 "in use" on deactivate/delete.
- Destructive action confirmation/recovery: deactivate confirms; delete only ADMIN (AP-11).

Fields come from 04 for each table (`laser.laser_id`, `material.material_id`, `.description`, `.cost` (AP-10), `shipping.*`, `welder.*`, `weld_profile.*`, `tap_tooling_detail.*`); no layout gives labels or order.

### UI-13 Administration (new, no live layout)

- Readiness: inventory-only.
- Use case and users: users, roles, PINs and station devices (AP-08); audit log (AP-13); workflow reference tables `order_status`, `process_status`, `process_id` with their sequences (AP-14, OD-08-15). ADMIN only.
- Source layouts/objects/scripts: none; drop-candidate table views `objects/Bad_Idea_New.fmp12/layouts/38-JobStatus.txt`, `objects/Bad_Idea_New.fmp12/layouts/78-ProcessID.txt`, `objects/Bad_Idea_New.fmp12/layouts/109-ProcessStatus.txt` show the workflow tables raw.
- Commands: OP-REF-02; user and device operations from 08 (05 maps them).
- Destructive action confirmation/recovery: changing a status/process `Sequence` warns that it changes which jobs appear in which queue (D-02); codes used by BR-REF-04 cannot be renamed or deleted.

### UI-14 Sign-in and operator PIN (new, no live layout)

- Readiness: inventory-only (08 owns the identity model; OD-08-02, OD-08-03).
- Use case and users: office users sign in with email and password; a station device signs in once and each operator enters a personal PIN before an action (default from 08). **fact**: today the file signs in automatically as Admin (`objects/Bad_Idea_New.fmp12/file/0-options.txt`).
- Components: sign-in page; PIN pad dialog on UI-07/UI-08 shown before Start/Pause/Resume/Complete/time edit when the session has no current operator; "Switch operator" in the header.
- States: wrong PIN (generic message), locked account, expired session (D-25, OD-08-04).

## Design system and responsive decisions

| Decision | Value | Source fact or product decision | Acceptance check |
|---|---|---|---|
| Typography/color/spacing | Neutral slate palette close to the source theme (blue-grey header band, light panels with titled borders); one accent for primary actions; panel titles right-aligned as in the source is not required | fact: theme "Cool", screenshots; values product decision | design review against screenshots |
| Breakpoints/input devices | Office screens (UI-01..UI-06, UI-09, UI-10, UI-12, UI-13): desktop ≥ 1280 px, three panels side by side; below 1280 px panels stack. Station screens (UI-07, UI-08): usable on a 1024 × 768 landscape touch screen; action buttons ≥ 48 px high | fact: source layouts are about 1900 pt wide desktop windows; devices unavailable (D-04, D-51) → product decision (OD-06-10) | T-06-16 |
| Data-density/table behavior | Dense tables (row height ~ 32 px), sortable headers, sticky header, 50 rows per page with scroll; the selected row is highlighted (fact: blue selection in screenshots) | D-53 inference: dense lists with top nav | visual check |
| Modal/tab/navigation behavior | Top nav bar with two segmented groups (Scheduling, Queues) as the source; dialogs (UI-04, UI-05, PIN) are modal with focus trap; Parts Entry keeps tabs; popovers ("Edit Time Worked") become a side drawer | fact: nav bar, card windows, tab control 55, popovers 154/343 | T-06-01, T-06-17 |
| Print/PDF behavior | UI-11 print stylesheet; print on demand, one prompt after Complete (D-13) | BR-SYS-02, OD-06-05 | T-06-10 |
| Accessibility target | WCAG 2.2 AA: labels on every input, keyboard operation of lists and actions, color never the only signal (overload state also as text), contrast ≥ 4.5:1 (CF style measured 8.0:1) | D-54 unavailable → product decision | T-06-18 |

## Missing evidence

| Layout/object | Missing evidence | Implementation risk | Required screenshot/decision | Owner/status |
|---|---|---|---|---|
| 157 Finishing Queue | no screenshot; unreachable today | finishing panel layout guessed from object file | screenshot after making it reachable, or accept object-file layout | shop owner / open (D-07) |
| 49, 59 profile dialogs | no screenshot | dialog layout | accept simple form | product decision |
| 162 print layout | no screenshot or printed sample | sheet content and paper size | a printed sample and D-13 answer | shop owner / open |
| Popovers 154, 343, 419, 424 | no screenshot | time drawer layout | accept drawer | product decision |
| Running/paused task states on 87, 133-157 | screenshots show Ready/empty only | Pause/Resume/Complete placement | screenshot of an In Work task | shop owner |
| Field entry options (all layouts) | catalog does not decode entry/browse permissions | which source fields users could edit | none needed: target write rules come from 08 policies | resolved by product decision |
| Status, process data (OrderStatus, ProcessStatus, ProcessID) | values and sequences not in DDR | queue defaults and status lists (UI-01, UI-02, UI-07..UI-10) | data export (D-02) | shop owner / open |
| Floor devices | device type, size, touch | station screen sizing | D-04, D-51 | shop owner / open |
| UI-12, UI-13, UI-14 | no source screen | scope | OD-06-11; 08 OD-08-02/03 | open |

## Retired layouts (drop-candidates and script-context)

Full table with counts and object paths: `06_ui_spec_appendix.md`. All drop-candidate retirements rest on **D-16** (default: drop; owner to confirm). Script-context retirements rest on 07 (the server operation replaces the layout switch).

| Layout ids | Names | Kind | Why retired | Decision |
|---|---|---|---|---|
| 83, 88, 89, 91, 92 | Old Brake / Blast / FinishQueue / Weld / Tap Queue | drop-candidate | superseded queues; only callers of script 43 (BR-STATION-10, BR-JOB-09); hold 10 hide rules (2 each, per the layouts CSV) | D-16, D-05 |
| 140 | Weld Queue Partial | drop-candidate | unfinished copy with laser buttons and 4 hide rules (CSV; 07 counts 12 rules on 83, 88, 89, 91, 92, 140 together, the CSV 14) | D-16 |
| 163 | CutSheet Entry Copy | drop-candidate | copy of 44 with Material Usage/Cost, Cut Time, LaserCost, Notes and New/Copy buttons; fields kept in schema only | D-16, OD-06-12 |
| 164 | Parts Entry Copy | drop-candidate | earlier copy of 42 | D-16 |
| 64 | BlastProfileForProduct | drop-candidate | table occurrence and fields missing | D-16, D-08 |
| 53 | WeldProfiles | drop-candidate (form) | weld profile maintenance form with no caller; function moves to UI-12 | D-16, OD-06-11 |
| 38, 43, 45, 54, 60, 78, 85, 109, 114 | JobStatus, Material ×2, TapToolingDetail, Welder, ProcessID, Shipping, ProcessStatus, Laser | drop-candidate | raw table views; data maintained on UI-12 / UI-13 | D-16, OD-06-11 |
| 29, 31, 41, 48, 50, 51, 52, 55, 61, 63, 90, 96, 101, 102, 103, 110, 111, 116, 124, 127, 141, 144 | raw table views of Job, ProductOnSheet, CutSheet, BrakeContainers, WeldProfilesForProduct, TapToolingForProduct, FinishingContainers, WeldContainers, WeldProfileSpecs, TapToolingContainers, QueueSubJob, SubJobQueue, SubJobTaskReady, LaserQueueJob, LaserSubJobQueue, QueueJob, JobQueue, CutSheetFilesForSheets, LaserQueueJobSchedule, CutSheetFilesforSheetsForSchedule, LaserQueueSubJobTask, QueueSubJobTaskForSchedule | drop-candidate | developer views with no caller | D-16 |
| 30, 34, 80, 81, 108, 126, 154 | Product, Quantity, SubJob, SubJobTask, QueueSubJobTask, LaserTaskTimes, TaskTimes | script-context | layouts scripts 8, 32, 41, 43, 46, 59, 62, 63, 65 switch to for finds and record creation | 07 (OP-JOB-03, OP-LASER-*, OP-STATION-*) |

Totals: 9 keep, 10 merge (into UI-08 and UI-10), 48 retire (41 drop-candidate + 7 script-context) = 67.

## Open decisions

| ID | Decision | Evidence | Default (product decision) | Depends on | Owner |
|---|---|---|---|---|---|
| OD-06-01 | One parameterized Station Queue screen (UI-08) instead of five | layouts 133, 146, 155, 156, 157 share keys, hide rules and scripts | yes, `process` route parameter; per-process detail panel | D-07 | shop owner |
| OD-06-02 | One parameterized Station Scheduling screen (UI-10); Laser Scheduling separate | layouts 128, 158-161 vs 117 | yes | D-42 | scheduler |
| OD-06-03 | "Queues > Finishing" target | nav key 266 (33), 73 (44) open layout 160; 157 unreachable | opens finishing queue (UI-08 process=finishing) | D-07 | shop owner |
| OD-06-04 | Drop the "Scheduling" custom menu | menu 26, script 73 | drop; nav bar covers it | D-18 | shop owner |
| OD-06-05 | Job sheet printing and content | BR-SYS-02, BR-SYS-03, layout 162 | print on demand + one prompt after Complete; tasks of the job's product only, as source | D-13 | shop owner |
| OD-06-06 | When the time-entry drawer is available | Laser popover 154 hidden until laser Completed; station popovers always visible | as source for laser (after completion), always for stations; AP-06 decides who | D-06, OD-08-05 | shop owner |
| OD-06-07 | Sort headers and date columns that use the wrong field | "Job Status" sorts ProductID, "Customer" sorts LaserID (33, 75); "Laser Date" sorts cBrakeDate (87, 117); every station list shows cBrakeDate and label "Brake Date" | each header sorts by and each date column shows its own labelled field | none (presentation) | product |
| OD-06-08 | Laser Scheduling total and day list | total label merges `QueueSubJobTask::gFilterScheduleDate` while the picker sets `gFilterLaserJobDate` (gmkg: picker Apr 10, total 4/16); filter "LaserStatus ≠ Completed" disabled; portal 491 empty | total and list for the picked date and laser; whether completed jobs count follows OD-07-14 | D-42 | scheduler |
| OD-06-09 | Station daily total covers every process on the date [reconcile: earlier text said the Brake day schedule has no date filter; relationship 183 date-limits it, 07 BR-SCHED-02 audit fix] | 128 key 605, 158 key 718, 159 key 679, 160 key 602, 161 key 682: summary `cWorkdayMinutesSumAsTime` over relationship 183 ignores the ProcessID portal filter (inference, 07 BR-SCHED-02) | total for the route process and date (`v_task_daily_load`, product decision); show the all-process total only if the scheduler asks | D-42, OD-07-14 | scheduler |
| OD-06-10 | Devices and breakpoints | layouts ~1900 pt wide; no device info | desktop office; 1024 px landscape touch for stations | D-04, D-51 | shop owner |
| OD-06-11 | Screens for reference/profile data and blast cost (UI-12; blast cost on UI-05) | no live layout; only table views 43, 45, 53, 54, 60, 85, 114 | build UI-12; add blast cost to UI-05 under AP-10 | D-16 | shop owner |
| OD-06-12 | Where cut sheet notes, cut time, laser cost are edited | Notes editable on 87 key 86 and 117 key 396 (a station screen); the others only on drop-candidate 163 | show `cut_sheet.notes` read-only on UI-07/UI-09 and editable on UI-06; cut time and laser cost not shown | D-16 | shop owner |
| OD-06-13 | Job Entry default list | Reset runs script 60 (sequence 0..1) while the filter with no status uses 1..3 (BR-JOB-12) | default list = unreleased jobs (0..1); filter "any status" = all | D-02, OD-07-01 | shop owner |
| OD-06-14 | Queue refresh | no refresh in source (finds on enter/filter) | refresh after each action + every 30 s | D-62 | IT |
| OD-06-15 | Job header edits on station and scheduling screens | queue layouts expose status, due date, priority, shipping, laser, laser date as fields | read-only unless the caller holds AP-02 (status, header) / AP-04 (laser, dates) | D-03, D-19 | shop owner |
| OD-06-16 | Brake profile button labels | 42 key 232 "Edit" runs New, key 256 "New" runs Edit | labels match actions; both open the product's own profile | D-08 | product |
| OD-06-17 | "Avg Cut Time" on Job Entry has no field | 33 key 209 label only | show laser time per sheet (BR-TIME-03) read-only | D-06 | product |
| OD-06-18 | Cut sheet pop-ups on related description and on the key | 33 key 202 and 44 keys 187, 197 are pop-ups on vlCutSheetDropDownJobforJob (shows CutSheetID only). **inference**: choosing a value in key 202 writes a cut sheet ID into the cut sheet's Description; on key 187 it rewrites the cut sheet key | Job Entry: cut sheet description read-only; Cut Sheet Entry: ID entered on create, immutable after (rename via ADMIN) | D-11 | shop owner |
| OD-06-19 | Who updates "Shipped" (`sub_job.parts_shipped`) | shown on 75, 87, 117, 128-161, 162; no script writes it; 07 has no operation for it | read-only everywhere until an operation is defined (07/05) | none | shop owner, 07 |

## Tests

| ID | Screen | Test | Expected | Cross-reference |
|---|---|---|---|---|
| T-06-01 | nav | Click every nav item, incl. Queues > Finishing | each opens its UI id; Finishing opens UI-08 process=finishing (not UI-10) | OD-06-03, BR-STATION-09 |
| T-06-02 | UI-02 | Release an Entry job with no lines; reload; call OP-JOB-03 again directly | button gone after release; direct call 409 | BR-JOB-07, T-07-05 |
| T-06-03 | UI-02 | Change product (one sheet / several sheets), then cut sheet to one without a file for the job's laser | sheet auto-filled or focus on sheet select; quantity 1; laser cleared; laser list shows only lasers with a file | BR-JOB-02, BR-JOB-04 |
| T-06-04 | UI-07 | For each laser state (Ready/In Work/Paused/Completed) × laser idle/busy with another job/no laser × role, render buttons | buttons exactly as the Conditional presentation table; VIEWER sees none; forged call 409/403 | BR-LASER-02, -03, AP-05, T-07-14 |
| T-06-05 | UI-08 | For each process, task Ready/In Work/Paused, line at another station, job not In Progress | buttons per BR-STATION-04; no button when line is at another station | BR-STATION-04, T-07-22 |
| T-06-06 | UI-09, UI-10 | Day total 7:59 and 8:00 for each of the six screens | 8:00 shows dark red/bold white + "over 8 h"; 7:59 normal | BR-SCHED-01, -02, CF 502/605/718/679/602/682 |
| T-06-07 | all | OPERATOR and VIEWER open UI-02, UI-03, UI-06, UI-09, UI-10 | inputs read-only, create/release/save absent; direct writes 403 | AP-02, AP-03, AP-04, T-08-01, T-08-02 |
| T-06-08 | UI-01, UI-07 | Status select lists per screen | UI-01/UI-02 offer vlJobEntryQueueStatus values; UI-07..UI-10 offer vlMasterQueueStatusLaser values; forbidden transition 422 | BR-JOB-10, D-19 |
| T-06-09 | UI-07, UI-08 | OPERATOR edits own and another operator's time entry | own saves; other 403 with message | AP-06, T-08-05 |
| T-06-10 | UI-07, UI-08, UI-11 | Complete a task | exactly one "Print the job sheet?" prompt; accepting opens one print dialog | D-13, BR-SYS-02 |
| T-06-11 | UI-08 | Use the filters and "Task Complete" on Blast, Tap, Finishing | results only for the route process | BR-STATION-03, D-07 |
| T-06-12 | UI-10 | Use the filters on each station scheduling screen | results filtered for that process | BR-SCHED-04 |
| T-06-13 | UI-09 | Pick date D and laser L | day list and total label both use D and L | OD-06-08 |
| T-06-14 | UI-03, UI-05 | Create a blast profile from Parts Entry | product's blast profile set; brake profile unchanged | BR-PROD-03, D-08 |
| T-06-15 | UI-06 | Add the same laser twice to a sheet; remove a part from a sheet | 409 on duplicate; program files remain after part removal | BR-CUT-03, BR-CUT-04 |
| T-06-16 | UI-07, UI-08 | Render at 1024 × 768 touch | no horizontal scroll; action buttons ≥ 48 px | OD-06-10 |
| T-06-17 | all | Edit a record in two sessions | second save shows conflict message and Reload | shared conventions |
| T-06-18 | all | Keyboard-only run of release, start, complete, schedule; axe scan | all reachable; no AA violations | accessibility target |
| T-06-19 | UI-03, UI-04, UI-05, UI-12 | OPERATOR/VIEWER view parts and profiles | cost/price fields and labels absent; not in API payload | AP-10, T-08-10 |
| T-06-20 | station device | Device session opens UI-01, UI-02, UI-13 by URL | redirected/403; only queue routes and UI-11 allowed | 08 device channel, T-08-16 |

## Verification

- [x] Every in-scope layout file has a target disposition. (67/67 in `06_ui_spec_appendix.md`: 9 keep, 10 merge, 48 retire.)
- [x] Every in-scope target page has an evidence readiness level. (UI-01..UI-11 behavior-ready; UI-12..UI-14 inventory-only.)
- [x] Every hide rule, conditional format, trigger and button in the layout explorer has a target behavior. (Live layouts: Object map and Conditional presentation tables; Old/Partial hide rules retire with their layouts under D-16; nav buttons under Navigation.)
- [x] Server authorization negative tests exist for hidden/restricted operations and fields. (T-06-02, -04, -05, -07, -09, -19, -20; 07 and 08 tests cited.)
- [ ] Critical workflows were walked against the current app/screenshots/recordings, or this item is marked blocked with its D- id when none exist. **Partly blocked**: static screenshots cover 15 layouts; no recording of start/pause/complete or printing, and no screenshot of 157, 49, 59, 162 (D-07, D-13, D-04).
