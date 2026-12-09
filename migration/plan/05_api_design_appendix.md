# API Design Appendix: Endpoint Inventory

Companion to `05_api_design.md`. One row per method and path. Base path `/api/v1`. All paths need a signed-in session (08) except rows marked `public`. Table and view names are the ones in `04_database_schema.sql`. Policy ids are owned by `08_auth_roles.md`; operation (OP-) and rule (BR-) ids are owned by `07_business_logic.md`. Every endpoint is a **product decision** (REST/JSON, pending `02_recommendations.md`); the source has no API of any kind (no `fmrest`, `fmodata`, `fmxdbc`, `fmxml`, `fmphp` held by any privilege set: `objects/Bad_Idea_New.fmp12/extended-privileges/9-fmrest.txt`, `objects/Bad_Idea_New.fmp12/extended-privileges/10-fmodata.txt`).

Path keys: `{job_id}` = `job.job_id` (the integer job number; immutable, BR-JOB-01). `{task_id}` = `sub_job_task.id`. Every other `{id}` = the surrogate `id` column of the named table (natural keys such as `product.product_id` can be renamed through `ON UPDATE CASCADE`, so URLs do not use them; OD-05-14). `{process}` = a `process_id.process_id` code other than `Laser` and `Completed`.

"Cmd" = command endpoint: transactional, `Idempotency-Key` honored, writes `audit_event` in the same transaction (see `05_api_design.md`, Errors, concurrency, and observability).

## Auth, session, account (08)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 1 | POST | `/auth/sign-in` | 08 sign-in (office, email + password; MFA for ADMIN) | public | `app_user` (`password_hash`, `mfa_enabled`, `locked_until`, `last_sign_in_at`), `audit_event` | 401 `invalid_credentials` (same message for unknown user and wrong password); 423 `locked` after 5 failures (08). Rotates session id. |
| 2 | POST | `/auth/sign-out` | 08 sign-out | signed-in | session store (OD-04-25), `audit_event` | 204 |
| 3 | GET | `/auth/session` | 08 current principal | signed-in | `app_user`, `station_device` | Returns user id, display name, role code, device id if any, and the list of policy ids the principal holds (for UI visibility only). Never returns hashes (T-08-14). |
| 4 | POST | `/auth/step-up` | 08 step-up re-authentication | ADMIN | `app_user`, `audit_event` | Required before AP-08, AP-11, AP-14 when the last check is older than 10 min (08 Session policy). 401 `step_up_failed`. |
| 5 | POST | `/auth/invitations/{token}/accept` | 08 invite acceptance (set first credential) | public (single-use token, 72 h) | `app_user` | 410 `invitation_expired`; 409 `invitation_used` |
| 6 | POST | `/auth/device-sign-in` | 08 station device sign-in | public (device credential) | `station_device` (`credential_hash`, `last_seen_at`, `revoked_at`) | Long-lived device session, station routes only (OD-08-03). 401 on revoked device. |
| 7 | POST | `/auth/operator-context` | 08 operator PIN per action | station device session | `app_user` (`pin_hash`, `pin_failed_count`, `locked_until`) | Body: operator user id + PIN. Returns an operator token valid for one command or 5 min idle (08). 401 `invalid_pin`; 423 `locked`. |
| 8 | POST | `/me/pin` | 08 change own PIN | OPERATOR, OFFICE, ADMIN | `app_user` (`pin_hash`, `pin_must_change`) | 422 weak PIN |
| 9 | POST | `/me/password` | 08 change own password (local accounts, D-33 default) | signed-in, non-device | `app_user.password_hash` | Removed if D-33 selects an IdP. |

## Administration (AP-08, AP-13)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 10 | GET | `/admin/users` | 08 list users | AP-08 | `app_user` | Hash columns never serialized. |
| 11 | POST | `/admin/users` | 08 invite/create user | AP-08 (+ step-up) | `app_user`, `audit_event` | 409 `duplicate_email` (`app_user_email_lower_uq`) |
| 12 | PATCH | `/admin/users/{id}` | 08 change name, role, activate/deactivate | AP-08 (+ step-up) | `app_user` (`role_code`, `active`, `deactivated_at`), `audit_event` | 409 `last_admin` (T-08-20). Deactivation ends sessions at once. |
| 13 | POST | `/admin/users/{id}/reset-pin` | 08 reset PIN | AP-08 | `app_user` (`pin_hash`, `pin_must_change`, `pin_failed_count`) | Returns a one-time PIN once. |
| 14 | POST | `/admin/users/{id}/reinvite` | 08 reset credential by new invite | AP-08 | `app_user` | |
| 15 | PUT | `/admin/users/{id}/stations` | 08 optional station scope (OD-08-09) | AP-08 | `user_station` | Whole-set replace. Only meaningful when scoping is on. |
| 16 | GET | `/admin/devices` | 08 list devices | AP-08 | `station_device` | `credential_hash` never serialized. |
| 17 | POST | `/admin/devices` | 08 register device | AP-08 (+ step-up) | `station_device`, `audit_event` | Returns the device credential once. 409 `duplicate_name`. |
| 18 | POST | `/admin/devices/{id}/revoke` | 08 revoke device | AP-08 | `station_device` (`active`, `revoked_at`, `revoked_by`) | Ends device sessions at once. |
| 19 | GET | `/admin/audit-events` | 08 read audit log | AP-13 | `audit_event` | Filters: `entity`, `entity_id`, `user_id`, `action`, `from`, `to`; keyset paging on `occurred_at, id`. |

## Jobs (JOB)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 20 | GET | `/jobs` | OP-JOB-07 (BR-JOB-12, BR-JOB-13) | AP-07 | `job`, `order_status`, `sub_job`, `v_job_production` | `view=entry\|master`, `status`, `q` (job number contains), `product` (line product contains). Sort `job_id`. |
| 21 | GET | `/jobs/{job_id}` | OP-JOB-07 detail; OP-TIME-02 (BR-TIME-02..04) | AP-07 (AP-10 n/a) | `job`, `v_job_production`, `sub_job`, `v_sub_job_progress`, `sub_job_task`, `v_sub_job_task_estimate`, `laser` | Includes `allowed_actions` and `version`. |
| 22 | POST | `/jobs` | OP-JOB-01 (BR-JOB-01) | AP-02 | `job` (sequence `job_number_seq`), `audit_event` | Cmd. 422 `validation_failed` |
| 23 | PATCH | `/jobs/{job_id}` | OP-JOB-02 (BR-JOB-02, BR-JOB-04) | AP-02 | `job`, `product_on_sheet`, `cut_sheet_files_for_sheets`, `audit_event` | Requires `version`. 409 `stale_version`; 422 `laser_without_program_file`. Response shows the server-applied side effects (cut sheet, quantity, laser). |
| 24 | POST | `/jobs/{job_id}/release` | OP-JOB-03 (BR-JOB-05, -06, -07) | AP-02 | `job`, `product_on_sheet`, `product_process`, `process_id`, `process_status`, `sub_job`, `sub_job_task`, `audit_event` | Cmd. 409 `already_released` (body carries existing lines); 409 `invalid_job_state`; 422 `sheets_needed_unavailable`. |
| 25 | POST | `/jobs/{job_id}/status` | OP-JOB-04 (BR-JOB-10) | AP-02 | `job.job_status_id`, `order_status`, `audit_event` | Cmd. Body: `status`, `screen` (`entry\|master\|queue`), `version`. 422 `transition_not_allowed`. |
| 26 | POST | `/jobs/{job_id}/cancel` | OP-JOB-05 (BR-JOB-11) | AP-02 | `job`, `sub_job_task`, `task_times`, `laser_task_times`, `laser.job_in_work`, `audit_event` | Cmd. Body: `reason`, `version`. 409 `invalid_job_state` (Completed). Reason stored in `audit_event.changes`. |
| 27 | DELETE | `/jobs/{job_id}` | 08 hard delete | AP-11 (+ step-up) | `job`, `audit_event` | Only an unreleased job can go (FK RESTRICT from `sub_job`, `laser_task_times`): else 409 `in_use`. |
| 28 | GET | `/jobs/{job_id}/sheet` | OP-SYS-01 (BR-SYS-02, -03) | AP-09 | `job`, `product`, `sub_job`, `sub_job_task`, `stored_file` | Print projection (see `05_api_design.md`, Print). 404 `not_found`. |
| 29 | GET | `/jobs/{job_id}/laser-runs` | OP-TIME-02 (BR-TIME-01, -02) | AP-07 | `laser_task_times`, `v_laser_task_times` | Each row carries `editable` (AP-06 predicate). |

## Laser station (LASER)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 30 | GET | `/laser-queue` | OP-LASER-01 (BR-LASER-01) | AP-07 | `job`, `v_job_production`, `sub_job_task`, `process_id`, `laser`, `order_status` | `status`, `q`, `product`, `laser_id`, `show_completed`. ETag for polling. |
| 31 | POST | `/jobs/{job_id}/laser/start` | OP-LASER-02 mode start (BR-LASER-02, -03, -04, -07, BR-JOB-08) | AP-05 | `job`, `laser` (`job_in_work`), `laser_task_times`, `sub_job_task`, `audit_event` | Cmd. 409 `laser_busy`, `laser_not_assigned`, `invalid_job_state`, `invalid_task_state`. |
| 32 | POST | `/jobs/{job_id}/laser/resume` | OP-LASER-02 mode resume | AP-05 | same as 31 | Cmd. Same guards; precondition laser state Paused. |
| 33 | POST | `/jobs/{job_id}/laser/pause` | OP-LASER-03 (BR-LASER-05, BR-TIME-10) | AP-05 | `laser`, `laser_task_times.time_stop`, `sub_job_task`, `audit_event` | Cmd. 409 `invalid_task_state`; 409 `no_open_run` if not exactly one open run. |
| 34 | POST | `/jobs/{job_id}/laser/complete` | OP-LASER-04 (BR-LASER-06) + internal OP-JOB-06 (BR-JOB-09) | AP-05 | `laser`, `laser_task_times`, `sub_job_task`, `sub_job`, `job`, `audit_event` | Cmd. 409 `invalid_task_state`. Response carries `print_offer` (OP-SYS-01, D-13). |

## Other stations (STATION)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 35 | GET | `/stations/{process}/queue` | OP-STATION-01 (BR-STATION-01, -03) | AP-07 | `sub_job`, `v_sub_job_progress`, `sub_job_task`, `v_sub_job_task_estimate`, `job`, `product` | `status`, `q`, `product`, `show_completed`. 404 for unknown process; 400 for `Laser`/`Completed`. ETag for polling. |
| 36 | GET | `/tasks/{task_id}` | OP-TIME-02 (BR-TIME-07, -08) | AP-07 | `sub_job_task`, `v_sub_job_task_estimate`, `task_times` | Includes `allowed_actions`, `version`, time entries. |
| 37 | POST | `/tasks/{task_id}/start` | OP-STATION-02 mode start (BR-STATION-04, -05) | AP-05 (+ OD-08-09 scope) | `sub_job_task`, `task_times` (new row, `quantity` = line part quantity), `audit_event` | Cmd. 409 `invalid_task_state`, `invalid_job_state`, `open_entry_exists`. 400 when `{task_id}` is a Laser task (use rows 31-34). |
| 38 | POST | `/tasks/{task_id}/resume` | OP-STATION-02 mode resume | AP-05 | same as 37 (`quantity` null) | Cmd. Precondition Paused. |
| 39 | POST | `/tasks/{task_id}/pause` | OP-STATION-03 (BR-STATION-06, BR-TIME-10) | AP-05 | `task_times.time_stop`, `sub_job_task`, `audit_event` | Cmd. 409 `invalid_task_state`, `no_open_entry`. |
| 40 | POST | `/tasks/{task_id}/complete` | OP-STATION-04 (BR-STATION-07, -08) + internal OP-JOB-06 | AP-05 | `task_times`, `sub_job_task` (this and next), `sub_job`, `job`, `audit_event` | Cmd. 409 `invalid_task_state`. Response carries `print_offer`. |

## Live refresh (D-62)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 41 | GET | `/events` | none (transport for OP-LASER-01, OP-STATION-01, OP-SCHED-03 refresh) | AP-07 | none (PostgreSQL `LISTEN/NOTIFY` after commit) | `text/event-stream`; events carry ids only, never row data. Optional: polling with ETag on rows 30, 35, 42, 43 works without it (OD-05-03). |

## Scheduling (SCHED)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 42 | GET | `/schedule/laser` | OP-SCHED-03 (BR-SCHED-01) + OP-LASER-01 filters | AP-07 | `job`, `v_job_production`, `v_laser_daily_load` | `date`, `laser_id` required; returns the day's jobs and the total (`total_estimated_seconds`, `overloaded` at >= 8 h). |
| 43 | GET | `/schedule/stations/{process}` | OP-SCHED-03 (BR-SCHED-02) + OP-STATION-01 filters (BR-SCHED-04) | AP-07 | `sub_job_task`, `v_sub_job_task_estimate`, `v_task_daily_load`, `v_sub_job_progress` | `date` required. |
| 44 | GET | `/schedule/load` | OP-SCHED-03 | AP-07 | `v_laser_daily_load`, `v_task_daily_load` | `from`, `to` (max 62 days), `laser_id` or `process`. |
| 45 | PATCH | `/jobs/{job_id}/laser-schedule` | OP-SCHED-01 (BR-SCHED-01, BR-JOB-04) | AP-04 | `job` (`laser_schedule_date`, `laser_id`), `audit_event` | Requires `version`. 422 `laser_without_program_file`; 409 `stale_version`. |
| 46 | PATCH | `/tasks/{task_id}/schedule` | OP-SCHED-02 (BR-SCHED-02) | AP-04 | `sub_job_task.schedule_date`, `audit_event` | Requires `version`. 409 `invalid_task_state` (Completed task). |

## Time entries (TIME)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 47 | GET | `/time-entries` | OP-TIME-02 (BR-TIME-05, -07) | AP-07 | `task_times` | `task_id` or (`job_id`, `product_id`, `process_id`); each row carries `editable`. |
| 48 | PATCH | `/time-entries/{id}` | OP-TIME-01 (BR-TIME-11) | AP-06 (OPERATOR own: `task_times.recorded_by_user_id`) | `task_times` (`time_start`, `time_stop`, `quantity`), `audit_event` | Requires `version`. 403 `not_own_entry`; 422 `stop_before_start`. `recorded_by_user_id` in the body is rejected (T-08-06). |
| 49 | PATCH | `/laser-runs/{id}` | OP-TIME-01 (BR-TIME-11, Laser Queue popover) | AP-06 (own: `laser_task_times.recorded_by_user_id`) | `laser_task_times` (`time_start`, `time_stop`), `audit_event` | Same as 48. |
| 50 | GET | `/products/{id}/averages` | OP-TIME-02 (BR-TIME-06) | AP-07 | `v_product_process_average` | One row per process. |

## Products and profiles (PROD)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 51 | GET | `/products` | OP-PROD-01 (scripts 9, 81) | AP-07 (AP-10 fields omitted) | `product` | `q` (product id contains), `description` contains, `cut_sheet` (Product#30 filter). |
| 52 | GET | `/products/{id}` | OP-PROD-01 | AP-07 (AP-10) | `product`, `product_process`, `product_on_sheet`, `weld_profiles_for_product`, `tap_tooling_profile`, `finishing_containers`, `stored_file` | `unit_price`, `unit_cost` only under AP-10. |
| 53 | POST | `/products` | OP-PROD-01 (BR-PROD-01) | AP-03 | `product`, `audit_event` | 409 `duplicate_key` (`product_product_id_uq`). |
| 54 | PATCH | `/products/{id}` | OP-PROD-01 (also assigns `brake_profile_id`, `blast_profile_id`, `image_file_id`) | AP-03 (cost fields need AP-10 to write) | `product`, `audit_event` | Requires `version`. 409 `stale_version`, `duplicate_key`. |
| 55 | PUT | `/products/{id}/routing` | OP-PROD-01 (BR-PROD-02) | AP-03 | `product_process` | Whole-set replace; values must be in `process_id` and not `Laser`/`Completed` (BR-JOB-06). Does not change released jobs. |
| 56 | DELETE | `/products/{id}` | 08 hard delete (BR-PROD-05) | AP-11 (+ step-up) | `product` (cascades `product_process`, `tap_tooling_profile`) | 409 `in_use` (RESTRICT from `job`, `sub_job`, `product_on_sheet`, ...). |
| 57 | GET | `/brake-profiles` | OP-PROD-02 | AP-07 (AP-10: `brake_cost`) | `brake_profiles` | |
| 58 | GET | `/brake-profiles/{id}` | OP-PROD-02 | AP-07 (AP-10) | `brake_profiles`, `brake_containers`, `stored_file` | |
| 59 | POST | `/products/{id}/brake-profile` | OP-PROD-02 (BR-PROD-03) | AP-03 | `brake_profiles`, `product.brake_profile_id`, `audit_event` | Cmd. Creates a profile and assigns it to this product in one transaction. 409 `duplicate_key`. |
| 60 | PATCH | `/brake-profiles/{id}` | OP-PROD-02 | AP-03 | `brake_profiles` | Requires `version`. |
| 61 | POST | `/brake-profiles/{id}/steps` | OP-PROD-02 (BR-PROD-04) | AP-03 | `brake_containers` (`brake_profile_id` from the path) | Parent comes from the path only (BR-PROD-04). |
| 62 | PATCH | `/brake-profiles/{id}/steps/{step_id}` | OP-PROD-02 | AP-03 | `brake_containers` (`step`, `description`, `brake_container_file_id`) | Parent cannot change. |
| 63 | DELETE | `/brake-profiles/{id}/steps/{step_id}` | OP-PROD-02 | AP-03 (OD-05-08) | `brake_containers` | |
| 64 | GET | `/blast-profiles` | OP-PROD-03 | AP-07 (AP-10: `blast_cost`) | `blast_profile` | |
| 65 | POST | `/products/{id}/blast-profile` | OP-PROD-03 (BR-PROD-03) | AP-03 | `blast_profile`, `product.blast_profile_id` | Cmd. Sets `blast_profile_id`, never `brake_profile_id` (T-07-31). |
| 66 | PATCH | `/blast-profiles/{id}` | OP-PROD-03 | AP-03 | `blast_profile` | Requires `version`. |
| 67 | GET | `/weld-profiles` | OP-PROD-04 | AP-07 | `weld_profile` | |
| 68 | GET | `/weld-profiles/{id}` | OP-PROD-04 | AP-07 | `weld_profile`, `weld_profile_specs`, `weld_containers`, `stored_file` | |
| 69 | POST | `/weld-profiles` | OP-PROD-04 | AP-03 | `weld_profile` | 409 `duplicate_key` |
| 70 | PATCH | `/weld-profiles/{id}` | OP-PROD-04 | AP-03 | `weld_profile` | |
| 71 | PUT | `/products/{id}/weld-profiles` | OP-PROD-04 (BR-PROD-06) | AP-03 | `weld_profiles_for_product` (`weld_profile_id`, `sequence`) | Whole-set replace; `sequence` required. |
| 72 | POST | `/weld-profiles/{id}/specs` | OP-PROD-04 (BR-PROD-04) | AP-03 | `weld_profile_specs` (`weld_profile_id` from the path, `welder_id`, `amperage`, `wire`, `gas`) | Replaces the `gFilterWeldProfileID` auto-enter. |
| 73 | PATCH | `/weld-profiles/{id}/specs/{spec_id}` | OP-PROD-04 | AP-03 | `weld_profile_specs` | |
| 74 | DELETE | `/weld-profiles/{id}/specs/{spec_id}` | OP-PROD-04 | AP-03 (OD-05-08) | `weld_profile_specs` | |
| 75 | POST | `/weld-profiles/{id}/images` | OP-PROD-04 (BR-PROD-04) | AP-03 | `weld_containers.image_file_id` | Body: `file_id` from row 89. |
| 76 | DELETE | `/weld-profiles/{id}/images/{image_id}` | OP-PROD-04 | AP-03 (OD-05-08) | `weld_containers` | |
| 77 | GET | `/tap-tooling` | OP-PROD-04 | AP-07 | `tap_tooling_detail` | |
| 78 | POST | `/tap-tooling` | OP-PROD-04 | AP-03 | `tap_tooling_detail` | 409 `duplicate_key` |
| 79 | PATCH | `/tap-tooling/{id}` | OP-PROD-04 | AP-03 | `tap_tooling_detail` | |
| 80 | PUT | `/products/{id}/tap-tooling` | OP-PROD-04 (BR-PROD-05, -06) | AP-03 | `tap_tooling_profile` (`tap_tooling_id`, `sequence`) | Whole-set replace; never deletes `tap_tooling_detail` (D-12). |
| 81 | POST | `/tap-tooling/{id}/images` | OP-PROD-04 | AP-03 | `tap_tooling_containers` | |
| 82 | DELETE | `/tap-tooling/{id}/images/{image_id}` | OP-PROD-04 | AP-03 (OD-05-08) | `tap_tooling_containers` | |
| 83 | POST | `/products/{id}/finishing-images` | OP-PROD-04 | AP-03 | `finishing_containers` | |
| 84 | DELETE | `/products/{id}/finishing-images/{image_id}` | OP-PROD-04 | AP-03 (OD-05-08) | `finishing_containers` | |

## Cut sheets (CUT)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 85 | GET | `/cut-sheets` | OP-CUT-01 (scripts 10, 80) | AP-07 (AP-10: `laser_cost`) | `cut_sheet`, `product_on_sheet` | `q` (cut sheet id contains), `description`, `product` contains. |
| 86 | GET | `/cut-sheets/{id}` | OP-CUT-01, OP-CUT-02 | AP-07 (AP-10) | `cut_sheet`, `product_on_sheet`, `cut_sheet_files_for_sheets`, `v_cut_sheet_file_laser_stats`, `material`, `stored_file` | |
| 87 | POST | `/cut-sheets` | OP-CUT-01 (BR-CUT-01) | AP-03 | `cut_sheet` | 409 `duplicate_key` |
| 88 | PATCH | `/cut-sheets/{id}` | OP-CUT-01 | AP-03 (`laser_cost` write needs AP-10) | `cut_sheet` (incl. `image_file_id`) | Requires `version`. |

## Files (container replacement, D-10)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 89 | POST | `/files` | file upload for OP-PROD-01..04, OP-CUT-01 (D-10) | AP-03 | `stored_file`, object storage | Multipart; returns `file_id`. 413 `file_too_large`; 415 `unsupported_type`. |
| 90 | GET | `/files/{id}` | file read (D-10) | AP-07 | `stored_file` | 302 to a short-lived signed object-storage URL; `?meta=1` returns metadata. |

## Cut sheets (continued)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 91 | DELETE | `/cut-sheets/{id}` | 08 hard delete (BR-CUT-04) | AP-11 (+ step-up) | `cut_sheet` | 409 `in_use` |
| 92 | POST | `/cut-sheets/{id}/products` | OP-CUT-01 (BR-CUT-02) | AP-03 | `product_on_sheet` | 409 `duplicate_key` (`product_on_sheet_uq`); 422 quantity not > 0. |
| 93 | PATCH | `/cut-sheets/{id}/products/{pos_id}` | OP-CUT-01 | AP-03 | `product_on_sheet.quantity` | Released jobs keep their line quantities. |
| 94 | DELETE | `/cut-sheets/{id}/products/{pos_id}` | OP-CUT-01 (BR-CUT-04) | AP-03 (OD-05-08) | `product_on_sheet` | Does not delete `cut_sheet_files_for_sheets` (D-12). |
| 95 | POST | `/cut-sheets/{id}/files` | OP-CUT-02 (BR-CUT-03) | AP-03 | `cut_sheet_files_for_sheets` | 409 `duplicate_key` (`cut_sheet_files_for_sheets_uq`). |
| 96 | PATCH | `/cut-sheets/{id}/files/{file_row_id}` | OP-CUT-02 | AP-03 | `cut_sheet_files_for_sheets` (`cut_sheet_file_id`, `laser_id`) | |
| 97 | DELETE | `/cut-sheets/{id}/files/{file_row_id}` | OP-CUT-02 | AP-03 (OD-05-08) | `cut_sheet_files_for_sheets` | 409 `in_use` if a job on this sheet has this laser (BR-JOB-04 would be broken). |

## Reference data (REF)

`{kind}` for AP-03 tables: `lasers` (`laser`), `materials` (`material`), `shipping` (`shipping`), `welders` (`welder`). `{wkind}` for AP-14 tables: `order-statuses` (`order_status`), `process-statuses` (`process_status`), `processes` (`process_id`).

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 98 | GET | `/reference/{kind}` | OP-REF-01 | AP-07 (AP-10: `material.cost`) | four tables above | Also serves the field-based value lists (pickers). |
| 99 | POST | `/reference/{kind}` | OP-REF-01 (BR-REF-03) | AP-03 | same | 409 `duplicate_key` |
| 100 | PATCH | `/reference/{kind}/{id}` | OP-REF-01 | AP-03 | same | Requires `version`. `laser.job_in_work` is read-only here (only rows 31-34 and 26 write it). |
| 101 | DELETE | `/reference/{kind}/{id}` | 08 hard delete | AP-11 (+ step-up) | same | 409 `in_use` |
| 102 | GET | `/reference/{wkind}` | OP-REF-02 | AP-07 | three tables above | Sorted by `sequence`. |
| 103 | POST | `/reference/{wkind}` | OP-REF-02 (BR-REF-01, -02) | AP-14 (+ step-up) | same | 409 `duplicate_key` |
| 104 | PATCH | `/reference/{wkind}/{id}` | OP-REF-02 (BR-REF-04) | AP-14 (+ step-up) | same | 409 `system_code` when renaming a code the server refers to (BR-REF-04). |
| 105 | DELETE | `/reference/{wkind}/{id}` | OP-REF-02 | AP-14 and AP-11 (+ step-up) | same | 409 `system_code` / `in_use`. |

## Lookups (value lists that carry a rule)

| # | Method | Path | OP / 08 operation | Policy | Tables (04) | Notes and errors |
|---:|---|---|---|---|---|---|
| 106 | GET | `/lookups/lasers-for-cut-sheet` | OP-JOB-02 / OP-SCHED-01 picker (BR-JOB-04; `objects/Bad_Idea_New.fmp12/value-lists/39-vlLaserAvailable.txt`) | AP-07 | `cut_sheet_files_for_sheets`, `laser` | `cut_sheet_id` required. |
| 107 | GET | `/lookups/cut-sheets-for-product` | OP-JOB-02 picker (BR-JOB-02) | AP-07 | `product_on_sheet`, `cut_sheet` | `product_id` required. |
| 108 | GET | `/lookups/job-status-transitions` | OP-JOB-04 picker (BR-JOB-10; value lists 35, 41) | AP-07 | `order_status_transition` (04) | `screen`, `from`. |

Total: 108 endpoints (the `{kind}` and `{wkind}` rows count once each; expanded per table they are 4 × 4 + 3 × 4 = 28 paths instead of 8).
