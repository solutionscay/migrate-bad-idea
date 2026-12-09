# 04 Database Schema Appendix: source-to-target mapping

Generated from all table object files in `objects/Bad_Idea_New.fmp12/tables/` (each cited per table below; field ids, types, auto-enter, validation, storage) and the explorer CSVs (`explorers/tables/csv/`, `explorers/graph/csv/`, `explorers/value-lists/csv/`). Target names refer to `04_database_schema.sql`. Labels: a target column is a source fact mapping; "dropped" rows give the reason; product-decision columns are listed in section 5.

Totals: 200 fields in 30 base tables. Mapped to a column or child table: 113; to a view column: 50; dropped: 37 (25 globals in created tables, 6 chk* stored calcs, 1 derived laser status, 5 fields of the 3 tables not created; 26 globals in all).

Logic column: `global`, `calc-stored`/`calc-unstored`, `summary`, auto-enter (`auto-serial`, `auto-constant`, `auto-lookup`, `auto-calc`, `auto-creation-date/timestamp`), validation timing (`always` / `data-entry`) and rules; `strict` = user cannot override. Inactive options are noted only when they are the only logic.

## 1. Tables

| FileMaker table (id) | Records (DDR) | Object file | Target |
|---|---:|---|---|
| Job (148) | 11 | `objects/Bad_Idea_New.fmp12/tables/148-Job.txt` | `job` |
| Product (149) | 169 | `objects/Bad_Idea_New.fmp12/tables/149-Product.txt` | `product` |
| ProductOnSheet (150) | 72 | `objects/Bad_Idea_New.fmp12/tables/150-ProductOnSheet.txt` | `product_on_sheet` |
| CutSheet (151) | 44 | `objects/Bad_Idea_New.fmp12/tables/151-CutSheet.txt` | `cut_sheet` |
| SubJob (152) | 31 | `objects/Bad_Idea_New.fmp12/tables/152-SubJob.txt` | `sub_job` |
| OrderStatus (154) | 7 | `objects/Bad_Idea_New.fmp12/tables/154-OrderStatus.txt` | `order_status` |
| Material (156) | 2 | `objects/Bad_Idea_New.fmp12/tables/156-Material.txt` | `material` |
| BrakeProfilesForProduct (157) | 6 | `objects/Bad_Idea_New.fmp12/tables/157-BrakeProfilesForProduct.txt` | dropped: table not created (no occurrence; D-08 default) |
| BrakeContainers (158) | 7 | `objects/Bad_Idea_New.fmp12/tables/158-BrakeContainers.txt` | `brake_containers` |
| BlastProfile (159) | 6 | `objects/Bad_Idea_New.fmp12/tables/159-BlastProfile.txt` | `blast_profile` |
| WeldProfile (160) | 4 | `objects/Bad_Idea_New.fmp12/tables/160-WeldProfile.txt` | `weld_profile` |
| TapToolingProfile (161) | 2 | `objects/Bad_Idea_New.fmp12/tables/161-TapToolingProfile.txt` | `tap_tooling_profile` |
| FinishingContainers (162) | 3 | `objects/Bad_Idea_New.fmp12/tables/162-FinishingContainers.txt` | `finishing_containers` |
| WeldProfileSpecs (163) | 9 | `objects/Bad_Idea_New.fmp12/tables/163-WeldProfileSpecs.txt` | `weld_profile_specs` |
| TapToolingDetail (164) | 1 | `objects/Bad_Idea_New.fmp12/tables/164-TapToolingDetail.txt` | `tap_tooling_detail` |
| WeldContainers (165) | 6 | `objects/Bad_Idea_New.fmp12/tables/165-WeldContainers.txt` | `weld_containers` |
| BrakeProfiles (167) | 21 | `objects/Bad_Idea_New.fmp12/tables/167-BrakeProfiles.txt` | `brake_profiles` |
| Welder (168) | 2 | `objects/Bad_Idea_New.fmp12/tables/168-Welder.txt` | `welder` |
| WeldProfilesForProduct (171) | 6 | `objects/Bad_Idea_New.fmp12/tables/171-WeldProfilesForProduct.txt` | `weld_profiles_for_product` |
| TapToolingContainers (172) | 4 | `objects/Bad_Idea_New.fmp12/tables/172-TapToolingContainers.txt` | `tap_tooling_containers` |
| BlastProfileForProduct (173) | 4 | `objects/Bad_Idea_New.fmp12/tables/173-BlastProfileForProduct.txt` | dropped: table not created (no occurrence; D-08 default) |
| Shipping (174) | 3 | `objects/Bad_Idea_New.fmp12/tables/174-Shipping.txt` | `shipping` |
| ProcessID (175) | 7 | `objects/Bad_Idea_New.fmp12/tables/175-ProcessID.txt` | `process_id` |
| SubJobTask (176) | 151 | `objects/Bad_Idea_New.fmp12/tables/176-SubJobTask.txt` | `sub_job_task` |
| ProcessStatus (177) | 5 | `objects/Bad_Idea_New.fmp12/tables/177-ProcessStatus.txt` | `process_status` |
| globalCompleted (179) | 1 | `objects/Bad_Idea_New.fmp12/tables/179-globalCompleted.txt` | dropped: table not created (unused global; OD-04-23) |
| Laser (181) | 2 | `objects/Bad_Idea_New.fmp12/tables/181-Laser.txt` | `laser` |
| CutSheetFilesForSheets (182) | 6 | `objects/Bad_Idea_New.fmp12/tables/182-CutSheetFilesForSheets.txt` | `cut_sheet_files_for_sheets` |
| LaserTaskTimes (184) | 13 | `objects/Bad_Idea_New.fmp12/tables/184-LaserTaskTimes.txt` | `laser_task_times` |
| TaskTimes (185) | 50 | `objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt` | `task_times` |

Product-decision tables with no FileMaker source: `app_role`, `app_user`, `station_device`, `audit_event`, `user_station` (08_auth_roles.md: AP-05/OD-08-09, AP-06, AP-08, AP-13), `stored_file` (D-10), `product_process` (D-20, replaces Product::chkSubProcesses#32), `order_status_transition` (07 BR-JOB-10, D-19; OD-05-09), `idempotency_key` (05 idempotency; OD-05-04). Totals: 36 tables, 8 views.

## 2. Fields


### Job (148) — `objects/Bad_Idea_New.fmp12/tables/148-Job.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| Job::JobID#6 | Text | Normal | auto-serial; validate always: not-empty, unique, numeric strict | job.job_id (INTEGER, sequence job_number_seq START 1018; D-24) |
| Job::ProductID#7 | Text | Normal | - | job.product_id |
| Job::QuantityOrdered#8 | Number | Normal | validate data-entry: numeric | job.quantity_ordered |
| Job::Customer#9 | Text | Normal | - | job.customer |
| Job::Description#10 | Text | Normal | - | job.description |
| Job::JobStatusID#11 | Text | Normal | auto-constant "Entry"; inactive auto-enter; validate always: in vlStatus strict | job.job_status_id DEFAULT 'Entry', FK order_status |
| Job::DueDate#12 | Date | Normal | - | job.due_date |
| Job::StartDate#25 | Date | Normal | auto-creation-date | job.start_date DEFAULT CURRENT_DATE |
| Job::Priority#13 | Number | Normal | - | job.priority |
| Job::ShippingID#14 | Text | Normal | - | job.shipping_id |
| Job::CutSheetID#17 | Text | Normal | - | job.cut_sheet_id |
| Job::LaserStatus#27 | Text | Normal | auto-constant "Ready"; auto-lookup | dropped as column: derived v_job_production.laser_status (D-21 default, OD-04-05) |
| Job::LaserID#36 | Text | Normal | validate always: in vlLaserAll strict | job.laser_id |
| Job::LaserLockout#35 | Text | Normal (global) | global | dropped: global (UI session state) |
| Job::LaserScheduleDate#41 | Date | Normal | - | job.laser_schedule_date |
| Job::gFilterProductID#23 | Text | Normal (global) | global | dropped: global (UI session state) |
| Job::gFilterJobID#22 | Text | Normal (global) | global | dropped: global (UI session state) |
| Job::gFilterStatus#21 | Text | Normal (global) | global | dropped: global (UI session state) |
| Job::gFilterShowCompleted#51 | Text | Normal (global) | global | dropped: global (UI session state) |
| Job::gFilterLaserJobDate#42 | Date | Normal (global) | global; validate always: fourdigityear strict | dropped: global (UI session state); rel 170 match key -> v_laser_daily_load parameter |
| Job::gSelectedLaser#45 | Text | Normal (global) | global; validate always: in vlLaserAll strict | dropped: global (UI session state); rel 170 match key -> v_laser_daily_load parameter |
| Job::cTotalLaserTime#47 | Time | Calculated | calc-unstored | view v_job_production.total_laser_time |
| Job::cLaserTimePerSheet#34 | Number | Calculated | calc-unstored | view v_job_production.laser_time_per_sheet_seconds |
| Job::cLaserTimePerSheetInTime#48 | Time | Calculated | calc-unstored | view v_job_production.laser_time_per_sheet_seconds (Time twin; formatting in app) |
| Job::cCutSheetFileID#38 | Text | Calculated | calc-unstored | view v_job_production.cut_sheet_file_id |
| Job::cMinProcessSequenceStatus#31 | Text | Calculated | calc-unstored | view v_job_production.min_process_sequence_status (as written, D-02) |
| Job::cMinProcessSequence#30 | Text | Calculated | calc-unstored | view v_job_production.min_process_sequence |
| Job::cMinProcessID#29 | Text | Calculated | calc-unstored | view v_job_production.min_process_id |
| Job::cSheetsWithThisPart#19 | Number | Calculated | calc-unstored | view v_job_production.sheets_with_this_part |
| Job::cSheetsNeededForJob#18 | Number | Calculated | calc-unstored | view v_job_production.sheets_needed_for_job |
| Job::cWorkdayMinutesSum#44 | Number | Calculated | calc-unstored | view v_laser_daily_load.total_estimated_seconds |
| Job::cTotalEstimatedJobTime#43 | Time | Calculated | calc-unstored | view v_job_production.total_estimated_job_seconds |
| Job::cTotalEstimatedJobTimeNumber#50 | Number | Calculated | calc-unstored | view v_job_production.total_estimated_job_seconds (Number twin) |
| Job::cTotalTimeSQL#52 | Time | Calculated | calc-unstored | view v_laser_daily_load.total_estimated_seconds (globals -> WHERE parameters) |

### Product (149) — `objects/Bad_Idea_New.fmp12/tables/149-Product.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| Product::ProductID#6 | Text | Normal | validate data-entry: unique strict | product.product_id |
| Product::Description#7 | Text | Normal | - | product.description |
| Product::Customer#35 | Text | Normal | - | product.customer |
| Product::UnitPrice#20 | Number | Normal | - | product.unit_price |
| Product::UnitCost#29 | Number | Normal | - | product.unit_cost |
| Product::image#24 | Binary | Normal | - | product.image_file_id -> stored_file (container, D-10) |
| Product::TapTime#18 | Number | Normal | - | product.tap_time |
| Product::FinishingStatus#17 | Text | Normal | - | product.finishing_status |
| Product::FinishingNotes#19 | Text | Normal | - | product.finishing_notes |
| Product::BrakeProfileID#42 | Text | Normal | - | product.brake_profile_id |
| Product::gFilterSheet#30 | Text | Normal (global) | global | dropped: global (UI session state) |
| Product::gFilterWeldProfileID#12 | Text | Normal (global) | global | dropped: global (UI session state); auto-enter source of WeldProfileSpecs#6 -> API parameter |
| Product::gFilterProduct#22 | Text | Normal (global) | global | dropped: global (UI session state) |
| Product::gFilterDescription#23 | Text | Normal (global) | global | dropped: global (UI session state) |
| Product::chkSubProcesses#32 | Text | Normal | - | product_process rows (one per checked value; D-20) |
| Product::chkLaser#41 | Text | Calculated | calc-stored | dropped: stored FilterValues of chkSubProcesses; replaced by product_process rows |
| Product::chkBrake#36 | Text | Calculated | calc-stored | dropped: stored FilterValues of chkSubProcesses; replaced by product_process rows |
| Product::chkWeld#37 | Text | Calculated | calc-stored | dropped: stored FilterValues of chkSubProcesses; replaced by product_process rows |
| Product::chkBlast#38 | Text | Calculated | calc-stored | dropped: stored FilterValues of chkSubProcesses; replaced by product_process rows |
| Product::chkTap#39 | Text | Calculated | calc-stored | dropped: stored FilterValues of chkSubProcesses; replaced by product_process rows |
| Product::chkFinishing#40 | Text | Calculated | calc-stored | dropped: stored FilterValues of chkSubProcesses; replaced by product_process rows |
| Product::BlastProfileID#43 | Text | Normal | - | product.blast_profile_id |
| Product::cAvgBrake#44 | Time | Calculated | calc-unstored | view v_product_process_average.avg_seconds_per_part (process_id = 'Brake') |
| Product::cAvgWeld#46 | Time | Calculated | calc-unstored | view v_product_process_average.avg_seconds_per_part (process_id = 'Weld') |
| Product::cAvgBlast#47 | Time | Calculated | calc-unstored | view v_product_process_average.avg_seconds_per_part (process_id = 'Blast') |
| Product::cAvgTap#48 | Time | Calculated | calc-unstored | view v_product_process_average.avg_seconds_per_part (process_id = 'Tap') |
| Product::cAvgFinishing#49 | Time | Calculated | calc-unstored | view v_product_process_average.avg_seconds_per_part (process_id = 'Finishing') |

### ProductOnSheet (150) — `objects/Bad_Idea_New.fmp12/tables/150-ProductOnSheet.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| ProductOnSheet::CutSheetID#6 | Text | Normal | validate data-entry: not-empty strict | product_on_sheet.cut_sheet_id |
| ProductOnSheet::ProductID#7 | Text | Normal | validate data-entry: not-empty strict | product_on_sheet.product_id |
| ProductOnSheet::Quantity#8 | Number | Normal | validate data-entry: not-empty, numeric strict | product_on_sheet.quantity |

### CutSheet (151) — `objects/Bad_Idea_New.fmp12/tables/151-CutSheet.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| CutSheet::CutSheetID#6 | Text | Normal | validate data-entry: not-empty, unique strict | cut_sheet.cut_sheet_id |
| CutSheet::Description#8 | Text | Normal | - | cut_sheet.description |
| CutSheet::MaterialID#9 | Text | Normal | - | cut_sheet.material_id |
| CutSheet::Image#12 | Binary | Normal | - | cut_sheet.image_file_id -> stored_file (container, D-10) |
| CutSheet::Cut Time#15 | Time | Normal | - | cut_sheet.cut_time (INTERVAL) |
| CutSheet::LaserCost#16 | Number | Normal | - | cut_sheet.laser_cost |
| CutSheet::Notes#17 | Text | Normal | - | cut_sheet.notes |
| CutSheet::gFilterCutSheetID#13 | Text | Normal (global) | global | dropped: global (UI session state) |
| CutSheet::gFilterDescription#14 | Text | Normal (global) | global | dropped: global (UI session state) |
| CutSheet::gFilterProduct#18 | Text | Normal (global) | global | dropped: global (UI session state) |

### SubJob (152) — `objects/Bad_Idea_New.fmp12/tables/152-SubJob.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| SubJob::JobID#6 | Text | Normal | - | sub_job.job_id |
| SubJob::ProductID#7 | Text | Normal | - | sub_job.product_id |
| SubJob::PartQuantity#10 | Number | Normal | - | sub_job.part_quantity |
| SubJob::SheetQuantity#12 | Number | Normal | - | sub_job.sheet_quantity |
| SubJob::gFilterReady#14 | Text | Normal (global) | global; auto-constant "Ready" | dropped: global (UI session state); rel 152/158 match key -> literal 'Ready' filter |
| SubJob::gFilterInProgressStatus#15 | Text | Normal (global) | global; inactive auto-enter | dropped: global (UI session state) |
| SubJob::PartsShipped#16 | Number | Normal | auto-calc; validate data-entry: numeric strict | sub_job.parts_shipped DEFAULT 0 |
| SubJob::cMinProcessSequenceStatus#17 | Text | Calculated | calc-unstored | view v_sub_job_progress.min_process_sequence_status |
| SubJob::gFilterProductID#11 | Text | Normal (global) | global | dropped: global (UI session state) |
| SubJob::gFilterJobID#19 | Text | Normal (global) | global | dropped: global (UI session state) |
| SubJob::gFilterStatus#20 | Text | Normal (global) | global | dropped: global (UI session state) |
| SubJob::gCurrentProcess#29 | Text | Normal (global) | global; validate data-entry: in vlProcessID | dropped: global (UI session state); lookup source of TaskTimes#26 -> station from request |
| SubJob::cProcessID#8 | Text | Calculated | calc-unstored | view v_sub_job_progress.current_process_id |
| SubJob::cProcessStatusID#9 | Text | Calculated | calc-unstored | view v_sub_job_progress.current_process_status_id |
| SubJob::cProcessIDSequence#23 | Text | Calculated | calc-unstored | view v_sub_job_progress.current_process_sequence |
| SubJob::cBrakeDate#25 | Date | Calculated | calc-unstored | view v_sub_job_progress.brake_date |
| SubJob::cBrakeStatus#26 | Text | Calculated | calc-unstored | view v_sub_job_progress.brake_status |
| SubJob::cWeldDate#30 | Date | Calculated | calc-unstored | view v_sub_job_progress.weld_date |
| SubJob::cWeldStatus#28 | Text | Calculated | calc-unstored | view v_sub_job_progress.weld_status |
| SubJob::cBlastDate#32 | Date | Calculated | calc-unstored | view v_sub_job_progress.blast_date |
| SubJob::cBlastStatus#31 | Text | Calculated | calc-unstored | view v_sub_job_progress.blast_status |
| SubJob::cTapDate#34 | Date | Calculated | calc-unstored | view v_sub_job_progress.tap_date |
| SubJob::cTapStatus#33 | Text | Calculated | calc-unstored | view v_sub_job_progress.tap_status |
| SubJob::cFinishingDate#36 | Date | Calculated | calc-unstored | view v_sub_job_progress.finishing_date |
| SubJob::cFinishingStatus#35 | Text | Calculated | calc-unstored | view v_sub_job_progress.finishing_status |

### OrderStatus (154) — `objects/Bad_Idea_New.fmp12/tables/154-OrderStatus.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| OrderStatus::StatusID#7 | Text | Normal | validate data-entry: not-empty, unique strict | order_status.status_id |
| OrderStatus::Sequence#8 | Number | Normal | - | order_status.sequence |

### Material (156) — `objects/Bad_Idea_New.fmp12/tables/156-Material.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| Material::MaterialID#6 | Text | Normal | validate data-entry: not-empty, unique strict | material.material_id |
| Material::Description#7 | Text | Normal | - | material.description |
| Material::Usage#8 | Text | Normal | - | material.usage |
| Material::Cost#9 | Number | Normal | - | material.cost |

### BrakeProfilesForProduct (157) — `objects/Bad_Idea_New.fmp12/tables/157-BrakeProfilesForProduct.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| BrakeProfilesForProduct::ProductID#9 | Text | Normal | validate data-entry: not-empty | dropped: table not created (no occurrence; D-08 default) |
| BrakeProfilesForProduct::BrakeProfileID#6 | Text | Normal | validate data-entry: not-empty | dropped: table not created (no occurrence; D-08 default) |

### BrakeContainers (158) — `objects/Bad_Idea_New.fmp12/tables/158-BrakeContainers.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| BrakeContainers::BrakeProfileID#6 | Text | Normal | - | brake_containers.brake_profile_id |
| BrakeContainers::Step#10 | Number | Normal | validate data-entry: not-empty | brake_containers.step |
| BrakeContainers::Description#11 | Text | Normal | validate data-entry: not-empty | brake_containers.description |
| BrakeContainers::BrakeContainer#7 | Binary | Normal | - | brake_containers.brake_container_file_id -> stored_file (D-10) |

### BlastProfile (159) — `objects/Bad_Idea_New.fmp12/tables/159-BlastProfile.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| BlastProfile::BlastProfileID#6 | Text | Normal | - | blast_profile.blast_profile_id |
| BlastProfile::Description#7 | Text | Normal | - | blast_profile.description |
| BlastProfile::BlastTime#8 | Time | Normal | - | blast_profile.blast_time (INTERVAL) |
| BlastProfile::BlastCost#9 | Number | Normal | validate data-entry: numeric | blast_profile.blast_cost |
| BlastProfile::gFilterBlastProfiles#10 | Text | Normal (global) | global | dropped: global (UI session state) |

### WeldProfile (160) — `objects/Bad_Idea_New.fmp12/tables/160-WeldProfile.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| WeldProfile::WeldProfileID#7 | Text | Normal | - | weld_profile.weld_profile_id |
| WeldProfile::Description#8 | Text | Normal | - | weld_profile.description |

### TapToolingProfile (161) — `objects/Bad_Idea_New.fmp12/tables/161-TapToolingProfile.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| TapToolingProfile::ProductID#6 | Text | Normal | validate data-entry: not-empty | tap_tooling_profile.product_id |
| TapToolingProfile::TapToolingID#7 | Text | Normal | validate data-entry: not-empty | tap_tooling_profile.tap_tooling_id |
| TapToolingProfile::Sequence#8 | Number | Normal | validate data-entry: not-empty, numeric | tap_tooling_profile.sequence |

### FinishingContainers (162) — `objects/Bad_Idea_New.fmp12/tables/162-FinishingContainers.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| FinishingContainers::ProductID#6 | Text | Normal | - | finishing_containers.product_id |
| FinishingContainers::Container#7 | Binary | Normal | - | finishing_containers.container_file_id -> stored_file (D-10) |

### WeldProfileSpecs (163) — `objects/Bad_Idea_New.fmp12/tables/163-WeldProfileSpecs.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| WeldProfileSpecs::WeldProfileID#6 | Text | Normal | auto-calc | weld_profile_specs.weld_profile_id (auto-enter from global -> API parameter) |
| WeldProfileSpecs::WelderID#7 | Text | Normal | - | weld_profile_specs.welder_id |
| WeldProfileSpecs::Amperage#15 | Number | Normal | - | weld_profile_specs.amperage |
| WeldProfileSpecs::Wire#16 | Text | Normal | - | weld_profile_specs.wire |
| WeldProfileSpecs::Gas#17 | Text | Normal | - | weld_profile_specs.gas |

### TapToolingDetail (164) — `objects/Bad_Idea_New.fmp12/tables/164-TapToolingDetail.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| TapToolingDetail::TapToolingID#6 | Text | Normal | - | tap_tooling_detail.tap_tooling_id |
| TapToolingDetail::Description#7 | Text | Normal | - | tap_tooling_detail.description |
| TapToolingDetail::Notes#8 | Text | Normal | - | tap_tooling_detail.notes |
| TapToolingDetail::gFilterTapToolingID#9 | Text | Normal (global) | global | dropped: global (UI session state) |

### WeldContainers (165) — `objects/Bad_Idea_New.fmp12/tables/165-WeldContainers.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| WeldContainers::WeldProfileID#6 | Text | Normal | - | weld_containers.weld_profile_id |
| WeldContainers::Image#7 | Binary | Normal | - | weld_containers.image_file_id -> stored_file (D-10) |

### BrakeProfiles (167) — `objects/Bad_Idea_New.fmp12/tables/167-BrakeProfiles.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| BrakeProfiles::BrakeProfileID#6 | Text | Normal | validate data-entry: unique | brake_profiles.brake_profile_id |
| BrakeProfiles::Description#9 | Text | Normal | - | brake_profiles.description |
| BrakeProfiles::BrakeCost#8 | Number | Normal | - | brake_profiles.brake_cost |
| BrakeProfiles::gBrakeFilterProfileID#10 | Text | Normal (global) | global | dropped: global (UI session state) |

### Welder (168) — `objects/Bad_Idea_New.fmp12/tables/168-Welder.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| Welder::WelderID#6 | Text | Normal | - | welder.welder_id |

### WeldProfilesForProduct (171) — `objects/Bad_Idea_New.fmp12/tables/171-WeldProfilesForProduct.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| WeldProfilesForProduct::ProductID#6 | Text | Normal | - | weld_profiles_for_product.product_id |
| WeldProfilesForProduct::WeldProfileID#7 | Text | Normal | - | weld_profiles_for_product.weld_profile_id |
| WeldProfilesForProduct::Sequence#9 | Number | Normal | validate data-entry: not-empty | weld_profiles_for_product.sequence |

### TapToolingContainers (172) — `objects/Bad_Idea_New.fmp12/tables/172-TapToolingContainers.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| TapToolingContainers::TapToolingID#6 | Text | Normal | - | tap_tooling_containers.tap_tooling_id |
| TapToolingContainers::Image#7 | Binary | Normal | - | tap_tooling_containers.image_file_id -> stored_file (D-10) |

### BlastProfileForProduct (173) — `objects/Bad_Idea_New.fmp12/tables/173-BlastProfileForProduct.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| BlastProfileForProduct::ProductID#6 | Text | Normal | - | dropped: table not created (no occurrence; D-08 default) |
| BlastProfileForProduct::BlastProfileID#7 | Text | Normal | - | dropped: table not created (no occurrence; D-08 default) |

### Shipping (174) — `objects/Bad_Idea_New.fmp12/tables/174-Shipping.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| Shipping::ShippingID#6 | Text | Normal | - | shipping.shipping_id |
| Shipping::Description#8 | Text | Normal | - | shipping.description |

### ProcessID (175) — `objects/Bad_Idea_New.fmp12/tables/175-ProcessID.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| ProcessID::ProcessID#6 | Text | Normal | - | process_id.process_id |
| ProcessID::Sequence#7 | Number | Normal | - | process_id.sequence |
| ProcessID::KeyField#8 | Text | Normal | - | process_id.key_field |
| ProcessID::TimeTable#9 | Text | Normal | - | process_id.time_table |

### SubJobTask (176) — `objects/Bad_Idea_New.fmp12/tables/176-SubJobTask.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| SubJobTask::ProductID#6 | Text | Normal | - | sub_job_task.product_id |
| SubJobTask::JobID#7 | Text | Normal | - | sub_job_task.job_id |
| SubJobTask::ProcessID#8 | Text | Normal | validate always: in vlProcessID strict | sub_job_task.process_id |
| SubJobTask::ProcessSequence#12 | Number | Normal | auto-lookup | sub_job_task.process_sequence (lookup snapshot, set by service) |
| SubJobTask::TaskStatusID#9 | Text | Normal | validate always: in vlProcessStatus strict | sub_job_task.task_status_id |
| SubJobTask::StatusSequence#13 | Number | Normal | auto-lookup | sub_job_task.status_sequence (lookup, set by service) |
| SubJobTask::gFilterProductID#10 | Text | Normal (global) | global | dropped: global (UI session state) |
| SubJobTask::ScheduleDate#25 | Date | Normal | - | sub_job_task.schedule_date |
| SubJobTask::gFilterScheduleDate#27 | Date | Normal (global) | global | dropped: global (UI session state); rel 183 match key -> v_task_daily_load parameter |
| SubJobTask::cWorkdayMinutesSum#29 | Number | Summary | summary; inactive auto-enter | view v_task_daily_load.total_estimated_seconds (summary) |
| SubJobTask::cWorkdayMinutesSumAsTime#38 | Time | Summary | summary; inactive auto-enter | view v_task_daily_load.total_estimated_seconds (summary, Time twin) |
| SubJobTask::cActualTime#31 | Time | Calculated | calc-unstored | view v_sub_job_task_estimate.actual_time |
| SubJobTask::cAverage#33 | Time | Calculated | calc-unstored | view v_sub_job_task_estimate.average_seconds_per_part |
| SubJobTask::cEstimatedTime#34 | Number | Calculated | calc-unstored | view v_sub_job_task_estimate.estimated_seconds |
| SubJobTask::cEstimatedTimeAsTime#37 | Time | Calculated | calc-unstored | view v_sub_job_task_estimate.estimated_seconds (Time twin) |
| SubJobTask::cTotalTimeSQL#36 | Date | Calculated | calc-unstored | view v_task_daily_load.total_estimated_seconds |

### ProcessStatus (177) — `objects/Bad_Idea_New.fmp12/tables/177-ProcessStatus.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| ProcessStatus::StatusID#6 | Text | Normal | - | process_status.status_id |
| ProcessStatus::Sequence#7 | Number | Normal | - | process_status.sequence |

### globalCompleted (179) — `objects/Bad_Idea_New.fmp12/tables/179-globalCompleted.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| globalCompleted::gCompletedTaskStatus#7 | Text | Normal (global) | global; auto-constant "Ready" | dropped: table not created (unused global; OD-04-23) |

### Laser (181) — `objects/Bad_Idea_New.fmp12/tables/181-Laser.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| Laser::LaserID#6 | Text | Normal | validate always: not-empty, unique strict | laser.laser_id |
| Laser::JobInWork#7 | Text | Normal | validate data-entry: in vlJob strict | laser.job_in_work (INTEGER, FK job.job_id) |

### CutSheetFilesForSheets (182) — `objects/Bad_Idea_New.fmp12/tables/182-CutSheetFilesForSheets.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| CutSheetFilesForSheets::LaserID#6 | Text | Normal | validate always: not-empty, in vlLaserAll strict | cut_sheet_files_for_sheets.laser_id |
| CutSheetFilesForSheets::CutSheetID#10 | Text | Normal | validate always: not-empty, in vlCutSheetDropDownJobAll strict | cut_sheet_files_for_sheets.cut_sheet_id |
| CutSheetFilesForSheets::CutSheetFileID#7 | Text | Normal | validate always: not-empty strict | cut_sheet_files_for_sheets.cut_sheet_file_id |
| CutSheetFilesForSheets::cLaserSum#14 | Number | Calculated | calc-unstored | view v_cut_sheet_file_laser_stats.laser_sum_seconds |
| CutSheetFilesForSheets::cLaserSumTime#16 | Time | Calculated | calc-unstored | view v_cut_sheet_file_laser_stats.laser_sum_seconds (Time twin) |
| CutSheetFilesForSheets::cLaserAverage#17 | Number | Calculated | calc-unstored | view v_cut_sheet_file_laser_stats.laser_average_seconds |
| CutSheetFilesForSheets::cLaserAverageTime#18 | Time | Calculated | calc-unstored | view v_cut_sheet_file_laser_stats.laser_average_seconds (Time twin) |

### LaserTaskTimes (184) — `objects/Bad_Idea_New.fmp12/tables/184-LaserTaskTimes.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| LaserTaskTimes::JobID#8 | Text | Normal | inactive auto-enter; validate data-entry: not-empty, in vlJob | laser_task_times.job_id (INTEGER, FK job) |
| LaserTaskTimes::timeStart#6 | TimeStamp | Normal | auto-creation-timestamp; validate data-entry: not-empty strict | laser_task_times.time_start (TIMESTAMPTZ DEFAULT now()) |
| LaserTaskTimes::timeStop#7 | TimeStamp | Normal | - | laser_task_times.time_stop (TIMESTAMPTZ) |
| LaserTaskTimes::cSheetQuantity#16 | Number | Calculated | calc-unstored | view v_laser_task_times.sheet_quantity |
| LaserTaskTimes::cTotalTime#11 | Number | Calculated | calc-unstored | view v_laser_task_times.time_elapsed |
| LaserTaskTimes::cLaserID#19 | Number | Calculated | calc-unstored | snapshot column laser_task_times.laser_id written at start (OD-04-06); view v_laser_task_times.laser_id falls back to job.laser_id (TEXT, FM typed Number) |
| LaserTaskTimes::cCutSheetID#17 | Text | Calculated | calc-unstored | snapshot column laser_task_times.cut_sheet_id (OD-04-06); view v_laser_task_times.cut_sheet_id |
| LaserTaskTimes::cCutSheetFileID#18 | Text | Calculated | calc-unstored | snapshot column laser_task_times.cut_sheet_file_id (OD-04-06); view v_laser_task_times.cut_sheet_file_id |
| LaserTaskTimes::cTimeElapsed#10 | Time | Calculated | calc-stored | laser_task_times.time_elapsed (generated column) |
| LaserTaskTimes::cTimeElapsedNumber#14 | Number | Calculated | calc-stored | laser_task_times.time_elapsed (seconds in v_laser_task_times.time_elapsed_seconds) |
| LaserTaskTimes::cTimeElapsedAverage#20 | Time | Calculated | calc-unstored | view v_laser_task_times.time_elapsed_per_sheet_seconds |
| LaserTaskTimes::cTimeElapsedAverageNumber#21 | Number | Calculated | calc-unstored | view v_laser_task_times.time_elapsed_per_sheet_seconds (Number twin) |

### TaskTimes (185) — `objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt`

| FileMaker table::field#id | Type | Kind | Logic | Target |
|---|---|---|---|---|
| TaskTimes::JobID#25 | Text | Normal | validate data-entry: not-empty | task_times.job_id (INTEGER) |
| TaskTimes::ProcessID#26 | Text | Normal | auto-lookup; validate data-entry: not-empty, in vlProcessID | task_times.process_id (set by service from station) |
| TaskTimes::ProductID#27 | Text | Normal | validate data-entry: not-empty, in vlProductID | task_times.product_id |
| TaskTimes::timeStart#6 | TimeStamp | Normal | auto-creation-timestamp; validate data-entry: not-empty strict | task_times.time_start (TIMESTAMPTZ DEFAULT now()) |
| TaskTimes::timeStop#7 | TimeStamp | Normal | - | task_times.time_stop (TIMESTAMPTZ) |
| TaskTimes::cTimeElapsed#10 | Number | Calculated | calc-unstored | task_times.time_elapsed (generated, rebuilt per D-06; FM formula broken) |
| TaskTimes::cTimeElapsedTime#29 | Time | Calculated | calc-unstored | task_times.time_elapsed (Time twin; rebuilt per D-06) |
| TaskTimes::Quantity#28 | Number | Normal | inactive auto-enter | task_times.quantity |

## 3. Relationships (82)

Source: `explorers/graph/csv/relationships/`. Disposition: `FK <name>` = declared constraint; `join` = query/view join only; `n/a` = not a target object (global match, self-join, unstored key, or unused occurrence).

| Rel | Name | Predicates | Meaning | fk_candidate | Cascade (create/delete) | Target disposition |
|---|---|---|---|---|---|---|
| 35 | ProductsOnCutSheetOnJob = CutSheetProduct | ProductsOnCutSheetOnJob::ProductID#7 Equal CutSheetProduct::ProductID#6 | identity | yes | none/none | product_on_sheet_product_fk |
| 37 | ProductOnSheet = CutSheetReference | ProductOnSheet::CutSheetID#6 Equal CutSheetReference::CutSheetID#6 | identity | yes | none/none | product_on_sheet_cut_sheet_fk |
| 41 | Job = QuantityPerSheet | Job::ProductID#7 Equal QuantityPerSheet::ProductID#7 AND Job::CutSheetID#17 Equal QuantityPerSheet::CutSheetID#6 | filter | no | none/none | join: v_job_production, v_laser_task_times (FK commented, OD-04-12) |
| 44 | Job = JobProduct | Job::ProductID#7 Equal JobProduct::ProductID#6 | identity | yes | none/none | job_product_fk |
| 45 | JobProduct = ProductOnSheet | JobProduct::ProductID#6 Equal ProductOnSheet::ProductID#7 | identity | yes | none/none | product_on_sheet_product_fk |
| 46 | Job = CutSheetOnJob | Job::CutSheetID#17 Equal CutSheetOnJob::CutSheetID#6 | identity | yes | none/none | job_cut_sheet_fk |
| 47 | CutSheetOnJob = ProductsOnCutSheetOnJob | CutSheetOnJob::CutSheetID#6 Equal ProductsOnCutSheetOnJob::CutSheetID#6 | identity | yes | none/none | product_on_sheet_cut_sheet_fk |
| 48 | SubJob = Job | SubJob::JobID#6 Equal Job::JobID#6 | identity | yes | none/none | sub_job_job_fk |
| 50 | Job = JobStatus | Job::JobStatusID#11 Equal JobStatus::StatusID#7 | identity | yes | none/none | job_status_fk |
| 53 | QuantitySheetEntry = ProductsOnSheetEntry | QuantitySheetEntry::ProductID#7 Equal ProductsOnSheetEntry::ProductID#6 | identity | yes | none/none | product_on_sheet_product_fk |
| 56 | CutSheetEntry = QuantitySheetEntry | CutSheetEntry::CutSheetID#6 Equal QuantitySheetEntry::CutSheetID#6 | identity | yes | right/none | product_on_sheet_cut_sheet_fk |
| 57 | CutSheetEntry = Material | CutSheetEntry::MaterialID#9 Equal Material::MaterialID#6 | identity | yes | right/none | cut_sheet_material_fk |
| 58 | ProductEntry = QuantityOnPartEntry | ProductEntry::ProductID#6 Equal QuantityOnPartEntry::ProductID#7 | identity | yes | right/none | product_on_sheet_product_fk |
| 61 | QuantityOnPartEntry = CutSheetOnPartEntry | QuantityOnPartEntry::CutSheetID#6 Equal CutSheetOnPartEntry::CutSheetID#6 | identity | yes | none/none | product_on_sheet_cut_sheet_fk |
| 65 | ProductEntry = WeldProfilesForProduct | ProductEntry::ProductID#6 Equal WeldProfilesForProduct::ProductID#6 | identity | yes | right/none | weld_profiles_for_product_product_fk |
| 68 | TapToolingForProduct = ProductEntry | TapToolingForProduct::ProductID#6 Equal ProductEntry::ProductID#6 | identity | yes | left/left | tap_tooling_profile_product_fk (ON DELETE CASCADE kept, D-12) |
| 69 | TapToolingForProduct = TapToolingDetail | TapToolingForProduct::TapToolingID#7 Equal TapToolingDetail::TapToolingID#6 | identity | needs-profile | right/right | tap_tooling_profile_detail_fk (cascade to detail NOT kept, D-12) |
| 70 | FinishingContainers = ProductEntry | FinishingContainers::ProductID#6 Equal ProductEntry::ProductID#6 | identity | yes | left/none | finishing_containers_product_fk |
| 71 | CutSheetOnPartEntry = MaterialOnPartEntry | CutSheetOnPartEntry::MaterialID#9 Equal MaterialOnPartEntry::MaterialID#6 | identity | yes | none/none | n/a: occurrence MaterialOnPartEntry unused (D-23); same FK as rel 57 |
| 73 | WeldProfileSpecs = Welder | WeldProfileSpecs::WelderID#7 Equal Welder::WelderID#6 | identity | needs-profile | right/none | weld_profile_specs_welder_fk |
| 75 | WeldProfilesForProduct = WeldProfiles | WeldProfilesForProduct::WeldProfileID#7 Equal WeldProfiles::WeldProfileID#7 | identity | needs-profile | right/none | weld_profiles_for_product_profile_fk |
| 80 | TapToolingDetail = TapToolingContainers | TapToolingDetail::TapToolingID#6 Equal TapToolingContainers::TapToolingID#6 | identity | needs-profile | right/none | tap_tooling_containers_detail_fk |
| 81 | CutSheetOnPartEntry = ProductsOnCutSheetOnPartEntry | CutSheetOnPartEntry::CutSheetID#6 Equal ProductsOnCutSheetOnPartEntry::CutSheetID#6 | identity | yes | none/none | product_on_sheet_cut_sheet_fk |
| 82 | ProductsOnCutSheetOnPartEntry = ProductsForCutSheetEntry | ProductsOnCutSheetOnPartEntry::ProductID#7 Equal ProductsForCutSheetEntry::ProductID#6 | identity | yes | none/none | product_on_sheet_product_fk |
| 86 | WeldProfilesForProduct = WeldProfileSpecs | WeldProfilesForProduct::WeldProfileID#7 Equal WeldProfileSpecs::WeldProfileID#6 | identity | no | right/none | join: sibling link; FK weld_profile_specs_profile_fk targets weld_profile (OD-04-13) |
| 87 | WeldProfiles = WeldContainers | WeldProfiles::WeldProfileID#7 Equal WeldContainers::WeldProfileID#6 | identity | needs-profile | right/none | weld_containers_profile_fk |
| 90 | SubJobQueue = JobQueue | SubJobQueue::JobID#6 Equal JobQueue::JobID#6 | identity | yes | none/none | sub_job_job_fk |
| 91 | StatusQueue = JobQueue | StatusQueue::StatusID#7 Equal JobQueue::JobStatusID#11 | identity | yes | none/none | job_status_fk |
| 92 | JobQueue = ShippingJobQueue | JobQueue::ShippingID#14 Equal ShippingJobQueue::ShippingID#6 | identity | needs-profile | none/none | n/a: occurrence ShippingJobQueue unused (D-23); same FK as rel 111 |
| 93 | SubJobQueue = SubJobProduct | SubJobQueue::ProductID#7 Equal SubJobProduct::ProductID#6 | identity | yes | none/none | sub_job_product_fk |
| 98 | JobSubJobProduct = SubJob | JobSubJobProduct::ProductID#6 Equal SubJob::ProductID#7 | identity | yes | none/none | sub_job_product_fk |
| 99 | SubJobQueue = SubJobTask | SubJobQueue::ProductID#7 Equal SubJobTask::ProductID#6 AND SubJobQueue::JobID#6 Equal SubJobTask::JobID#7 | filter | no | none/none | sub_job_task_sub_job_fk (composite) |
| 100 | SubJobTask = ProcessID | SubJobTask::ProcessID#8 Equal ProcessID::ProcessID#6 | identity | needs-profile | none/none | sub_job_task_process_fk |
| 102 | QuantityPerSheet = ProductQuantity | QuantityPerSheet::ProductID#7 Equal ProductQuantity::ProductID#6 | identity | yes | none/none | product_on_sheet_product_fk |
| 104 | QueueSubJobTask = QueueProduct | QueueSubJobTask::ProductID#6 Equal QueueProduct::ProductID#6 | identity | yes | none/none | sub_job_task_product (transitive via sub_job_task_sub_job_fk) |
| 105 | QueueJob = QueueSubJob | QueueJob::JobID#6 Equal QueueSubJob::JobID#6 | identity | yes | none/none | sub_job_job_fk |
| 106 | QueueSubJob = QueueSubJobTask | QueueSubJob::JobID#6 Equal QueueSubJobTask::JobID#7 AND QueueSubJob::ProductID#7 Equal QueueSubJobTask::ProductID#6 | filter | no | none/none | sub_job_task_sub_job_fk (composite) |
| 111 | ShippingJob = Job | ShippingJob::ShippingID#6 Equal Job::ShippingID#14 | identity | needs-profile | none/none | job_shipping_fk |
| 113 | LaserQueueJob = LaserJobCutSheet | LaserQueueJob::CutSheetID#17 Equal LaserJobCutSheet::CutSheetID#6 | identity | yes | none/none | job_cut_sheet_fk |
| 114 | LaserQueueJob = LaserSubJobQueue | LaserQueueJob::JobID#6 Equal LaserSubJobQueue::JobID#6 | identity | yes | none/none | sub_job_job_fk |
| 116 | ProductEntry = BrakeProfiles | ProductEntry::BrakeProfileID#42 Equal BrakeProfiles::BrakeProfileID#6 | identity | yes | none/none | product_brake_profile_fk |
| 117 | BrakeProfiles = BrakeContainers | BrakeProfiles::BrakeProfileID#6 Equal BrakeContainers::BrakeProfileID#6 | identity | yes | right/none | brake_containers_profile_fk |
| 118 | ProductEntry = BlastProfile | ProductEntry::BlastProfileID#43 Equal BlastProfile::BlastProfileID#6 | identity | needs-profile | none/none | product_blast_profile_fk |
| 123 | QueueSubJob = QueueSubJobList | QueueSubJob::JobID#6 Equal QueueSubJobList::JobID#6 | self-join | no | none/none | n/a: SubJob self-join on JobID (query) |
| 124 | QueueSubJobList = QueueProductList | QueueSubJobList::ProductID#7 Equal QueueProductList::ProductID#6 | identity | yes | none/none | sub_job_product_fk |
| 125 | QueueProduct = BrakeQueueProfiles | QueueProduct::BrakeProfileID#42 Equal BrakeQueueProfiles::BrakeProfileID#6 | identity | yes | none/none | product_brake_profile_fk |
| 126 | BrakeQueueProfiles = BrakeQueueContainers | BrakeQueueProfiles::BrakeProfileID#6 Equal BrakeQueueContainers::BrakeProfileID#6 | identity | yes | none/none | brake_containers_profile_fk |
| 127 | QueueProduct = BlastQueueProfile | QueueProduct::BlastProfileID#43 Equal BlastQueueProfile::BlastProfileID#6 | identity | needs-profile | none/none | product_blast_profile_fk |
| 129 | QueueProduct = FinishingQueueContainers | QueueProduct::ProductID#6 Equal FinishingQueueContainers::ProductID#6 | identity | yes | none/none | finishing_containers_product_fk |
| 130 | WeldQueueProfilesForProduct = WeldQueueProfileSpecs | WeldQueueProfilesForProduct::WeldProfileID#7 Equal WeldQueueProfileSpecs::WeldProfileID#6 | identity | no | none/none | join: sibling link (OD-04-13) |
| 131 | WeldQueueProfilesForProduct = WeldQueueProfiles | WeldQueueProfilesForProduct::WeldProfileID#7 Equal WeldQueueProfiles::WeldProfileID#7 | identity | needs-profile | none/none | weld_profiles_for_product_profile_fk |
| 132 | WeldQueueProfileSpecs = QueueWelder | WeldQueueProfileSpecs::WelderID#7 Equal QueueWelder::WelderID#6 | identity | needs-profile | none/none | weld_profile_specs_welder_fk (occurrence QueueWelder unused, D-23) |
| 133 | WeldQueueProfiles = WeldQueueContainers | WeldQueueProfiles::WeldProfileID#7 Equal WeldQueueContainers::WeldProfileID#6 | identity | needs-profile | none/none | weld_containers_profile_fk |
| 135 | TapToolingQueueDetail = TapToolingQueueContainers | TapToolingQueueDetail::TapToolingID#6 Equal TapToolingQueueContainers::TapToolingID#6 | identity | needs-profile | none/none | tap_tooling_containers_detail_fk |
| 136 | TapToolingQueueForProduct = TapToolingQueueDetail | TapToolingQueueForProduct::TapToolingID#7 Equal TapToolingQueueDetail::TapToolingID#6 | identity | needs-profile | none/none | tap_tooling_profile_detail_fk |
| 138 | QueueProduct = WeldQueueProfilesForProduct | QueueProduct::ProductID#6 Equal WeldQueueProfilesForProduct::ProductID#6 | identity | yes | none/none | weld_profiles_for_product_product_fk |
| 139 | QueueProduct = TapToolingQueueForProduct | QueueProduct::ProductID#6 Equal TapToolingQueueForProduct::ProductID#6 | identity | yes | none/none | tap_tooling_profile_product_fk |
| 141 | SubJobTask = ProcessStatus | SubJobTask::TaskStatusID#9 Equal ProcessStatus::StatusID#6 | identity | needs-profile | none/none | sub_job_task_status_fk |
| 150 | Job = LaserStatus | Job::LaserStatus#27 Equal LaserStatus::StatusID#6 | identity | needs-profile | none/none | n/a: Job::LaserStatus derived (D-21) |
| 152 | LaserSubJobQueue = LaserQueueSubJobTask | LaserSubJobQueue::JobID#6 Equal LaserQueueSubJobTask::JobID#7 AND LaserSubJobQueue::ProductID#7 Equal LaserQueueSubJobTask::ProductID#6 AND LaserSubJobQueue::gFilterReady#14 Equal LaserQueueSubJobTask::TaskStatusID#9 | global-match | no | none/none | n/a: global 'Ready' match -> queue filter |
| 156 | LaserSubJobQueue = LaserProcessID | LaserSubJobQueue::cProcessID#8 Equal LaserProcessID::ProcessID#6 | identity | no | none/none | n/a: unstored key -> v_sub_job_progress |
| 157 | LaserProcessStatus = LaserSubJobQueue | LaserProcessStatus::StatusID#6 Equal LaserSubJobQueue::cProcessStatusID#9 | identity | no | none/none | n/a: unstored key -> v_sub_job_progress |
| 158 | SubJobQueue = SubJobTaskReady | SubJobQueue::gFilterReady#14 Equal SubJobTaskReady::TaskStatusID#9 AND SubJobQueue::ProductID#7 Equal SubJobTaskReady::ProductID#6 AND SubJobQueue::JobID#6 Equal SubJobTaskReady::JobID#7 | global-match | no | none/none | n/a: global 'Ready' match -> queue filter |
| 161 | JobQueueProduct = JobQueue | JobQueueProduct::ProductID#6 Equal JobQueue::ProductID#7 | identity | yes | none/none | job_product_fk |
| 162 | LaserProduct = LaserSubJobQueue | LaserProduct::ProductID#6 Equal LaserSubJobQueue::ProductID#7 | identity | yes | none/none | sub_job_product_fk |
| 163 | LaserQueueJob = Laser | LaserQueueJob::LaserID#36 Equal Laser::LaserID#6 | identity | yes | none/none | job_laser_fk |
| 164 | LaserQueueJob = CutSheetFilesForSheets | LaserQueueJob::CutSheetID#17 Equal CutSheetFilesForSheets::CutSheetID#10 AND LaserQueueJob::LaserID#36 Equal CutSheetFilesForSheets::LaserID#6 | filter | no | none/none | join: v_job_production, v_laser_task_times (FK commented, OD-04-12) |
| 166 | QuantitySheetEntry = CutSheetFilesForSheetEntry | QuantitySheetEntry::CutSheetID#6 Equal CutSheetFilesForSheetEntry::CutSheetID#10 | identity | no | right/right | n/a: sibling link; cascade delete NOT kept (D-12, OD-04-15) |
| 167 | Job = CutSheetFilesForJobs | Job::CutSheetID#17 Equal CutSheetFilesForJobs::CutSheetID#10 | identity | no | none/none | join: lasers with a file for the job sheet (vlLaserAvailable lookup) |
| 168 | JobQueue = CutSheetFilesForTasks | JobQueue::LaserID#36 Equal CutSheetFilesForTasks::LaserID#6 AND JobQueue::CutSheetID#17 Equal CutSheetFilesForTasks::CutSheetID#10 | filter | no | none/none | join (occurrence CutSheetFilesForTasks unused, D-23; OD-04-12) |
| 170 | LaserQueueJob = LaserQueueJobSchedule | LaserQueueJob::gFilterLaserJobDate#42 Equal LaserQueueJobSchedule::LaserScheduleDate#41 AND LaserQueueJob::gSelectedLaser#45 Equal LaserQueueJobSchedule::LaserID#36 | global-match | no | none/none | n/a: global laser/date -> v_laser_daily_load parameters |
| 171 | LaserQueueJobSchedule = CutSheetFilesForSheetsForSchedule | LaserQueueJobSchedule::CutSheetID#17 Equal CutSheetFilesForSheetsForSchedule::CutSheetID#10 AND LaserQueueJobSchedule::LaserID#36 Equal CutSheetFilesForSheetsForSchedule::LaserID#6 AND LaserQueueJobSchedule::cCutSheetFileID#38 Equal CutSheetFilesForSheetsForSchedule::CutSheetFileID#7 | filter | no | none/none | join: v_job_production (unstored key part) |
| 172 | LaserQueueJobSchedule = LaserForDropDown | LaserQueueJobSchedule::LaserID#36 Equal LaserForDropDown::LaserID#6 | identity | yes | none/none | job_laser_fk (occurrence LaserForDropDown unused, D-23) |
| 173 | Job = CutSheetFilesForJobEntry | Job::LaserID#36 Equal CutSheetFilesForJobEntry::LaserID#6 AND Job::CutSheetID#17 Equal CutSheetFilesForJobEntry::CutSheetID#10 | filter | no | none/none | join (occurrence CutSheetFilesForJobEntry unused, D-23; OD-04-12) |
| 175 | SubJobTaskProduct = SubJobTask | SubJobTaskProduct::ProductID#6 Equal SubJobTask::ProductID#6 | identity | yes | none/none | sub_job_task_product (transitive via sub_job_task_sub_job_fk) |
| 176 | LaserQueueJob = LaserTaskTimes | LaserQueueJob::JobID#6 Equal LaserTaskTimes::JobID#8 | identity | yes | none/none | laser_task_times_job_fk |
| 178 | LaserQueueStatus = LaserQueueJob | LaserQueueStatus::StatusID#6 Equal LaserQueueJob::LaserStatus#27 | identity | needs-profile | none/none | n/a: Job::LaserStatus derived (D-21) |
| 179 | LaserQueueJob = LaserJobStatus | LaserQueueJob::JobStatusID#11 Equal LaserJobStatus::StatusID#7 | identity | yes | none/none | job_status_fk |
| 183 | QueueSubJobTask = QueueSubJobTaskForSchedule | QueueSubJobTask::gFilterScheduleDate#27 Equal QueueSubJobTaskForSchedule::ScheduleDate#25 | global-match | no | none/none | n/a: global date -> v_task_daily_load parameter |
| 184 | QueueSubJobTaskForSchedule = QueueJobForSchedule | QueueSubJobTaskForSchedule::JobID#7 Equal QueueJobForSchedule::JobID#6 | identity | yes | none/none | sub_job_task_sub_job_fk -> sub_job_job_fk (transitive) |
| 188 | TaskTimes = QueueSubJobTask | TaskTimes::JobID#25 Equal QueueSubJobTask::JobID#7 AND TaskTimes::ProductID#27 Equal QueueSubJobTask::ProductID#6 AND TaskTimes::ProcessID#26 Equal QueueSubJobTask::ProcessID#8 | filter | no | left/left | task_times_task_fk (composite, ON DELETE CASCADE kept, D-12) |
| 189 | QueueJob = QueueJobStatus | QueueJob::JobStatusID#11 Equal QueueJobStatus::StatusID#7 | identity | yes | none/none | job_status_fk |

## 4. Value lists (24)

| Id | Name | Source | Values | Explorer target | Target disposition |
|---|---|---|---|---|---|
| 6 | vlProductID | field | JobProduct::ProductID#6 (base table Product) | lookup-query | lookup: product (product_id, description) |
| 8 | vlPriority | custom | 3: 1, 2, 3 (job priority) | enum | CHECK job.priority 1-3, commented (OD-04-08) |
| 18 | vlCutSheetDropDownRelated | field | CutSheetReference::CutSheetID#6 (base table CutSheet) | lookup-query | dropped: used only on copy layout 163 and inactive validation (D-16) |
| 20 | vlStatus | field | JobStatus::StatusID#7 (base table OrderStatus) | reference-table | FK job_status_fk -> order_status |
| 21 | vlMaterial | field | Material::MaterialID#6 | reference-table | lookup: material |
| 22 | vlCutSheetDropDown Copy | field | QuantityOnPartEntry::CutSheetID#6 (base table ProductOnSheet) | drop-candidate | dropped: unused (D-22) |
| 24 | vlCutSheetDropDownJobAll | field | CutSheetReference::CutSheetID#6 (base table CutSheet) | lookup-query | FK cut_sheet_files_for_sheets_cut_sheet_fk; lookup cut_sheet |
| 25 | vlBrakeProfile | field | BrakeProfiles::BrakeProfileID#6 | reference-table | lookup: brake_profiles |
| 26 | vlWeldProfile | field | WeldProfiles::WeldProfileID#7 (base table WeldProfile) | reference-table | lookup: weld_profile |
| 27 | vlWelderID | field | Welder::WelderID#6 | reference-table | lookup: welder |
| 28 | vlBlastProfiles | field | BlastProfile::BlastProfileID#6 | reference-table | lookup: blast_profile |
| 29 | vlTapTooling | field | TapToolingDetail::TapToolingID#6 | reference-table | lookup: tap_tooling_detail |
| 30 | vlCutSheetDropDownJobforJob | field | CutSheetReference::CutSheetID#6 (base table CutSheet) | lookup-query | query: cut sheets holding the job product (product_on_sheet) |
| 31 | vlShipping | field | ShippingJob::ShippingID#6 (base table Shipping) | reference-table | lookup: shipping |
| 32 | vlProcessID | field | ProcessID::ProcessID#6 / inactive: custom values Brake, Weld, Blast, Tap, Finishing | reference-table | FK sub_job_task_process_fk / task_times_task_fk -> process_id |
| 33 | vlProcessStatus | field | ProcessStatus::StatusID#6 (5 records; formulas use Ready, In Work, Paused) | reference-table | FK sub_job_task_status_fk -> process_status |
| 34 | vlJobQueueProductID | field | SubJobProduct::ProductID#6 (base table Product) | drop-candidate | dropped: unused (D-22) |
| 35 | vlJobEntryQueueStatus | custom | 5: Canceled, In Queue, Entry, On Hold, Pending (job status choices on job entry) / inactive: field JobStatus::StatusID#7 | enum | 07 rule BR-JOB-10: allowed manual targets on job entry and master queue (D-19); stored as `order_status_transition` rows, screens 'entry' and 'master' (OD-05-09) |
| 37 | vlProcessIDPartEntry | custom | 5: Brake, Weld, Blast, Tap, Finishing (secondary processes selectable for a part) / inactive: field ProcessID::ProcessID#6 | enum | app filter: process_id rows allowed in product_process picker (BR-PROD-02) |
| 38 | vlLaserAll | field | Laser::LaserID#6 / inactive: custom values Ventis 1, Ventis 2 | reference-table | FK job_laser_fk, cut_sheet_files_for_sheets_laser_fk -> laser |
| 39 | vlLaserAvailable | field | CutSheetFilesForJobs::LaserID#6 (base table CutSheetFilesForSheets) / inactive: custom values Ventis 1, Ventis 2 | lookup-query | query: lasers with a file for the job cut sheet (rel 167) |
| 40 | vlJob | field | Job::JobID#6 | lookup-query | FK laser_job_in_work_fk, laser_task_times_job_fk -> job |
| 41 | vlMasterQueueStatusLaser | custom | 5: Canceled, In Queue, In Progress, On Hold, Pending (job status choices on queue/scheduling layouts) / inactive: field JobStatus::StatusID#7 | enum | 07 rule BR-JOB-10: allowed manual targets on queue/scheduling screens (D-19); stored as `order_status_transition` rows, screen 'queue' (OD-05-09) |
| 42 | vlShowCompleted | custom | 1: Task Complete (checkbox toggle) | ui-only | UI toggle only (Job::gFilterShowCompleted dropped) |

## 5. Product-decision columns (no FileMaker field)

| Target | Columns | Decision |
|---|---|---|
| every table except idempotency_key (PK idempotency_key, principal) | `id` BIGINT identity PK | surrogate key (D-11 default, OD-04-02) |
| entity and reference tables | `created_at`, `updated_at`, `created_by`, `updated_by` (+ trigger `set_updated_at`) | audit columns (product decision) |
| brake_containers, finishing_containers, weld_profile_specs, weld_containers, tap_tooling_containers, task_times, laser_task_times | `fm_record_id` | reversible mapping for keyless source tables (03 loads FileMaker record id) |
| task_times, laser_task_times | `recorded_by_user_id` FK app_user | 08_auth_roles.md AP-06 (own entries), OD-04-16 |
| job | `job_id` INTEGER + `job_number_seq` | D-24 default (JobID Text -> integer) |
| app_role, app_user, station_device, audit_event, user_station | all | 08_auth_roles.md (AP-05/OD-08-09, AP-08, AP-13, OD-08-01, OD-08-03) |
| stored_file | all | D-10 default (object storage) |
| product_process | all | D-20 default (routing child table replacing Product::chkSubProcesses#32) |
| the 29 tables with the `set_updated_at` trigger (all tables with `updated_at`) | `row_version` INTEGER NOT NULL DEFAULT 1, incremented by `set_updated_at` on every UPDATE | optimistic-concurrency token sent as `version` by 05 (product decision; closes OD-05-01) |
| sub_job_task, task_times, laser_task_times | partial unique indexes `sub_job_task_one_open_per_line_uq`, `task_times_one_open_per_task_uq`, `laser_task_times_one_open_per_job_uq`, `laser_task_times_one_open_per_laser_uq` | 07 BR-STATION-02, BR-TIME-10, BR-LASER-03 (D-14); closes OD-05-05; legacy violations reported at load (OD-04-26) |
| laser_task_times | `laser_id` FK laser, `cut_sheet_id` FK cut_sheet, `cut_sheet_file_id` (text snapshot) | run snapshot at start (07 BR-LASER-03, BR-TIME-01, BR-TIME-03; closes OD-04-06 and the laser_id part of OD-05-05) |
| sub_job | `completed_at` TIMESTAMPTZ | line completion without the "Completed" pseudo-task (07 BR-STATION-08, D-05, D-20; closes OD-05-06) |
| order_status, process_status, process_id, shipping, material, welder, laser, brake_profiles, blast_profile, weld_profile, tap_tooling_detail, product, cut_sheet | `active` BOOLEAN NOT NULL DEFAULT TRUE | deactivate instead of delete (07 OP-PROD-01, OP-REF-01; 08 AP-03, AP-11; closes OD-05-07) |
| order_status, process_status, process_id | `is_system` BOOLEAN NOT NULL DEFAULT FALSE | codes the server refers to cannot be renamed or deleted (07 BR-REF-04, D-02; closes OD-05-09) |
| order_status_transition | all | allowed manual job status changes per screen, seeded from value lists 35 and 41 (07 BR-JOB-10, D-19; closes OD-05-09) |
| idempotency_key | all | stored command responses for `Idempotency-Key` retries, 24 h (05; closes OD-05-04) |
