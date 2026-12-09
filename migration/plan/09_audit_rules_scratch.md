# 09 Audit of 07_business_logic.md rules (scratch)

Independent re-read of every BR- rule and every OP- operation's source description against `objects/Bad_Idea_New.fmp12/...`. Paths below are relative to `objects/Bad_Idea_New.fmp12/`. Script-step semantics were checked against the local FileMaker Pro 26 Help (filemaker-help skill); the DDR was produced by FileMaker 26.1.2 (`file/0-options.txt`).

Verdicts: **correct** (matches the object files), **fixed** (07 edited in place, marked `[audit fix: …]`), **partly-correct** (left as is, minor caveat noted here).

## Rules

| Id | Verdict | Evidence | Note |
|---|---|---|---|
| BR-JOB-01 | correct | tables/148-Job.txt #6, #11, #25, #27; layouts/33-Job_Entry.txt key 173 | serial next 1018, numeric/not empty/unique strict; Entry constant; vlStatus strict; CreationDate; Ready |
| BR-JOB-02 | correct | scripts/27-1_ResetCutSheetID.txt s1-s7; tables/148-Job.txt #19; layout 33 key 4 | ProductOnSheet reached through JobProduct (rel 45) by ProductID |
| BR-JOB-03 | correct | tables/148-Job.txt #18; relationships/41 (ProductID + CutSheetID) | |
| BR-JOB-04 | fixed | scripts/50-24_RefreshLaser.txt s1-s2; relationships/167 (CutSheetID only); layout 33 keys 56, 202; layout 44 keys 187, 197; value-lists/39 | compares with the first related file only; no file → laser cleared |
| BR-JOB-05 | correct | scripts/8-2_Copy_SubJobs.txt s1-s21, s88-s92 | s8 has no `==` (word-prefix) |
| BR-JOB-06 | correct | scripts/8 s22-s86; tables/176-SubJobTask.txt #12 (lookup, copy empty off), #13 (lookup, copy empty on) | `"=" & $ProductID` whole-word, first record |
| BR-JOB-07 | fixed | layouts/33-Job_Entry.txt key 78; relationships/48; tables/152-SubJob.txt #14 (global constant "Ready") | "job already has lines" relabelled inference; Count over a related global unverified (new OD-07-18) |
| BR-JOB-08 | correct | scripts/46 s7; scripts/59 (no JobStatusID write) | |
| BR-JOB-09 | partly-correct | scripts/43 s3-s21; tables/148-Job.txt #29 | condition quoted correctly; whether ExecuteSQL in `cMinProcessID` sees the uncommitted s17 change is not shown (see "not understood") |
| BR-JOB-10 | fixed | value-lists/35, 41; layouts using vl 41 (87, 117, 128, 133, 140, 146, 155-161) | added 128 and 140 to "started by" |
| BR-JOB-11 | correct | scripts/32-16_Remove_Subjobs.txt s1-s7 | Delete All Records with dialog (NoInteract False); s4 no `==` |
| BR-JOB-12 | fixed | scripts/60-29_GetLaserQueue.txt s3-s9; scripts/6-FilterJobEntry.txt s5-s21; layout 33 (no OnLayoutEnter) | sort field is JobQueue::JobID (unrelated to Job); no layout-enter trigger |
| BR-JOB-13 | correct | scripts/42-22_GetQueue.txt s2-s10; scripts/31-FIlterJobQueue.txt; layout 75 OnLayoutEnter, keys 185, 186, 189, 288 | "any status" = StatusQueue::StatusID `*` |
| BR-LASER-01 | fixed | scripts/40 s3-s10; scripts/45 s6-s28; tables/148-Job.txt #30; layout 87 keys 182, 183, 187, 276 | show-completed finds jobs via related task criteria, other filters ignored |
| BR-LASER-02 | correct | layouts/87-Laser_Queue.txt keys 120, 150, 151, 119 | hide calcs quoted correctly |
| BR-LASER-03 | correct | scripts/46 s8, 59 s6, 41 s6; relationships/163; tables/181 #7 | |
| BR-LASER-04 | correct | scripts/46 s1-s27; tables/184 #6 | |
| BR-LASER-05 | fixed | scripts/59-21_PauseLaser.txt s9-s11; Help "Specify Find Requests…" notes on variables | variables in stored requests ARE evaluated; first open run is stamped |
| BR-LASER-06 | fixed | scripts/41-21_CompleteLaser.txt s9-s29 | same correction; rest (first Completed, next Ready, print) correct |
| BR-LASER-07 | fixed | scripts/41, 46, 59 s3-s4, s13-s27; Help "Finding text" word separators | separator list per Help; later lines skipped; zero-line endless loop confirmed |
| BR-LASER-08 | correct | tables/148-Job.txt #27; relationships/150 (LaserStatus = LaserStatus::StatusID) | |
| BR-STATION-01 | correct | scripts/61-30_GetTaskQueue.txt s2-s12; tables/152 #8; OnLayoutEnter on 133, 146, 155-157, 128, 158-161 | |
| BR-STATION-02 | correct | tables/152 #8, #9, #23 | inference, labelled so |
| BR-STATION-03 | correct | scripts/48 s6-s28; layouts 133 (param 2), 146/155/156/157 (param 3) keys 182, 183, 187, 355 | |
| BR-STATION-04 | correct | layouts/133 keys 120, 150, 151, 119; 146/155-157 keys 415 Start, 414 Resume, 418 Pause, 417 Complete | |
| BR-STATION-05 | partly-correct | scripts/62-31_StartBrake.txt s3-s29 | "current portal row": the buttons sit on the layout body; the record is the current QueueSubJob record; `Go to Object "QueueSubJob"` names no object on 133 |
| BR-STATION-06 | fixed | scripts/63-31_PauseBrake.txt s9-s11 | saved find evaluates $JobID/$ProcessID/$ProductID |
| BR-STATION-07 | fixed | scripts/65-31_CompleteBrake.txt s9-s24 | same correction; s15 `seq..7`, s18 sort on SubJobTask fields on QueueSubJobTask layout confirmed |
| BR-STATION-08 | correct | scripts/8 s81-s86; layouts/162 and 75 portal filters `ProcessID ≠ "Completed"` | |
| BR-STATION-09 | correct | layouts/33 key 266, 133 key 381 → Finishing Scheduling; no Go to Layout targets 157 | |
| BR-STATION-10 | correct | scripts/43 s11 | |
| BR-TIME-01 | correct | tables/184 #10 (stored), #14, #20, #21, #16 | |
| BR-TIME-02 | correct | tables/148 #47; layout 87 key 269 | |
| BR-TIME-03 | correct | tables/182 #14, #16, #17, #18; tables/148 #34, #48; tables/184 #17, #18 | |
| BR-TIME-04 | fixed | tables/148 #43, #50; layout 87 key 84 (average field), key 152 (estimate, no hide) | hide rule applies to the average |
| BR-TIME-05 | correct | tables/185 #10, #29 | |
| BR-TIME-06 | fixed | tables/149 #44, #46-#49; scripts/62 s15-s16 | wording: quantity counted once per task |
| BR-TIME-07 | correct | tables/176 #31; relationships/188 | note: rel 188 also cascade-deletes TaskTimes when a SubJobTask is deleted (not in 07) |
| BR-TIME-08 | correct | tables/176 #33, #34, #37 | |
| BR-TIME-09 | correct | tables/184 #6, 185 #6; scripts 41/59/63/65 s11 | |
| BR-TIME-10 | fixed | scripts 41, 59, 63, 65 s9-s11 | stop times are stamped; LaserTaskTimes elapsed values are real |
| BR-TIME-11 | correct | scripts/71; layouts 133 key 345, 146 key 421, 155-157 key 426; 87 key 154 | |
| BR-SCHED-01 | fixed | tables/148 #41, #52; layouts/117 keys 402, 404, 502; disabled FilterCalc on 117 | completed jobs count because the SQL has no status filter |
| BR-SCHED-02 | fixed | tables/176 #25, #29, #38; relationships/183; layouts/128 portal 341, key 531, portal 604/key 605; 158 portal 601, key 718; Help "Working with portals" | list portal date-restricted by rel 183; daily total covers all processes on the date (summary ignores portal filter) |
| BR-SCHED-03 | correct | tables/152 #25-#36 | |
| BR-SCHED-04 | correct | layouts 128, 158-161 keys 227, 228, 232 → script 45; layout TO QueueSubJob | |
| BR-PROD-01 | correct | tables/149 #6 | |
| BR-PROD-02 | correct | tables/149 #32, #36-#41 (stored); value-lists/37; scripts/8 s36-s72 | |
| BR-PROD-03 | correct | scripts/28, 29 s1-s5, 76, 77, 78; layouts/42 keys 232, 256, 277, 278; 59 key 5; 49 key 11 | label swap and blast Done → script 29 confirmed |
| BR-PROD-04 | correct | scripts/23 s1, 19 s1; layouts/42 keys 110, 155; tables/163 #6 | |
| BR-PROD-05 | correct | relationships/68, 69 | cascadeDelete on TapToolingForProduct and TapToolingDetail sides |
| BR-PROD-06 | fixed | tables/158, 161, 171, 159, 167 | none strict: all user-overridable |
| BR-CUT-01 | correct | tables/151 #6, 156 #6 | |
| BR-CUT-02 | correct | tables/150 #6, #7, #8 | |
| BR-CUT-03 | correct | tables/182 #6, #7, #10 | |
| BR-CUT-04 | correct | relationships/166 | |
| BR-REF-01 | correct | tables/154 #7, #8 | |
| BR-REF-02 | correct | tables/175, 177, 176 #12, #13; scripts 43 s11, 45 s26, 48 s26 | |
| BR-REF-03 | correct | tables/181 #6 | |
| BR-REF-04 | correct | scripts listed; tables 148, 152, 176 | |
| BR-REF-05 | correct | value-lists/8; tables/148 #13 | |
| BR-SYS-01 | fixed | file/0-options.txt; scripts/30 s1-s4; scripts 42 s2, 80 s2; JobStatus TO related only to Job | embedded find cannot narrow non-Job layouts |
| BR-SYS-02 | fixed | scripts/41 s28-s29, 65 s23-s24, 75 s1; layouts/162 OnLayoutEnter | added: printed record is the current JobQueue record, not set to the completed job |
| BR-SYS-03 | correct | layouts/162 portal FilterCalc | |
| BR-SYS-04 | correct | custom-menus/26; custom-menu-sets/2; scripts/73; all layouts use set id 0 | |

## Operations

All 29 operations (OP-JOB-01..07, OP-LASER-01..04, OP-STATION-01..04, OP-TIME-01..02, OP-SCHED-01..03, OP-PROD-01..04, OP-CUT-01..02, OP-REF-01..02, OP-SYS-01) cite the scripts/tables re-read above; their source-behavior pointers are **correct**. Their content is target design (product decision), not audited for merit.

## Other edits in 07 (not rule ids)

- Script dispositions rows for scripts 41, 59, 63, 65: "stop time (literal find)" corrected.
- OD-07-03 and OD-07-14 corrected to match BR-TIME-10 and BR-SCHED-02.
- OD-07-18 added (Count over a related global in the BR-JOB-07 hide rule).

## Totals

| | Count |
|---|---:|
| BR rules checked | 65 |
| correct | 45 |
| fixed | 18 |
| partly-correct (left, noted) | 2 |
| Operations checked | 29 (all correct as pointers) |
