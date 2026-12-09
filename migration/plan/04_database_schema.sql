-- FileMaker migration target schema
-- Written from the table, graph and value-list explorer CSVs.
--
-- Evidence:
--   source implementation(s): Bad Idea New.fmp12 (DDR from FileMaker 26.1.2, 12/9/2026)
--   objects: objects/index.tsv (all table object files in objects/Bad_Idea_New.fmp12/tables/,
--            all relationships in objects/Bad_Idea_New.fmp12/relationships/,
--            all value lists in objects/Bad_Idea_New.fmp12/value-lists/; each object below
--            cites its own file)
--   explorer CSVs: explorers/tables/csv/, explorers/graph/csv/, explorers/value-lists/csv/
--   source data profile: unavailable (D-11, D-43, D-44). No record data was profiled; the
--            DDR record counts are quoted per table (fact).
--   target database/version: PostgreSQL 16 (CONVENTIONS.md, pending 02_recommendations.md)
--   timezone/DST decision: unavailable (D-46). Product decision: instants are TIMESTAMPTZ;
--            FileMaker TimeStamp values are read as office local time at load (OD-04-04).
--   unresolved blockers: D-02 (status/process seed data), D-11 (key profile), D-12 (deletes),
--            D-21 (laser status), D-26 (laser files), D-46 (timezone). Defaults from
--            01_discovery_answers.md are assumed and cited where used.
--
-- Labels used in comments: fact (object file says so), inference, product decision,
-- unavailable. "Dn" = discovery question in 01_discovery_answers.md. "OD-04-nn" = open
-- decision listed at the end of this file. "BR-<DOMAIN>-<nn>" / "OP-<DOMAIN>-<nn>" = rule or
-- operation owned by 07_business_logic.md (the reconcile pass replaced the earlier
-- unnumbered "BR-<DOMAIN> [tag]" placeholders; the tag-to-id map is at the end of this file).
--
-- Tables, columns and keys the objects prove are executable. Constraints that rest on
-- the D-11 default ("surrogate ids; natural keys unique; migration rejects duplicates for
-- review") are executable and marked "D-11 profile"; the load must report every row they
-- reject. Constraints that rest on a question with no default stay commented out.
--
-- Multi-tenant: not applicable (one shop, one file; D-28 default).
--
-- Key design (product decision, D-11 default, OD-04-02):
--   * Every table has a surrogate `id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY`.
--   * Authored FileMaker identifiers (ProductID, CutSheetID, StatusID, ...) are kept
--     verbatim in their snake_case column with a UNIQUE constraint. They stay the
--     reversible source-to-target mapping.
--   * Child tables keep the FileMaker foreign-key value (same column name as the source
--     field) and reference the parent's natural-key UNIQUE column, ON UPDATE CASCADE so a
--     renamed part number or status follows. This keeps every relationship predicate
--     1:1 with the source and needs no key translation at load.
--   * Job.JobID becomes an INTEGER job number (D-24 default) from a sequence; every child
--     JobID column becomes INTEGER as well.
--   * ON DELETE defaults to RESTRICT (D-12 default). Only two cascades are kept:
--     sub_job_task -> task_times (rel 188) and product -> tap_tooling_profile (rel 68).
--
-- Naming: snake_case of the FileMaker name (CONVENTIONS.md). The FileMaker table
-- "ProcessID" therefore becomes table `process_id` with natural-key column
-- `process_id.process_id` (OD-04-01). Calculated fields that become view columns drop the
-- leading "c" (cLaserSum -> laser_sum); the appendix maps each one.
--
-- Not created (fact: tables explorer target = drop-candidate):
--   157 BrakeProfilesForProduct (6 records) objects/Bad_Idea_New.fmp12/tables/157-BrakeProfilesForProduct.txt
--       No table occurrence, so no layout, script, relationship or value list can reach it.
--       Product::BrakeProfileID#42 holds one brake profile per product. D-08 default: drop.
--   173 BlastProfileForProduct (4 records) objects/Bad_Idea_New.fmp12/tables/173-BlastProfileForProduct.txt
--       Same situation; Product::BlastProfileID#43 holds the one blast profile. D-08 default: drop.
--   179 globalCompleted (1 record) objects/Bad_Idea_New.fmp12/tables/179-globalCompleted.txt
--       No table occurrence; only field gCompletedTaskStatus#7 is a global (constant "Ready")
--       that nothing references. UI/session state, no data. Dropped as unused cleanup
--       (D-22 default covers unused objects; no D- question names this table: OD-04-23).
--   The data in 157/173 is exported and archived with the FileMaker file before cutover
--   (03 owns), so the decision stays reversible if D-08 is answered "many per product".

BEGIN;

-- ---------------------------------------------------------------------------
-- Source-to-target mapping register
-- ---------------------------------------------------------------------------
-- The full register is in `04_database_schema_appendix.md`: one row per field of all 30
-- base tables (200 fields), plus relationship and value-list dispositions, generated from
-- the object files and explorer CSVs. Every target object below cites its object file and
-- field id (`#<id>`), or a product-decision label.
--
-- object file | field id | source_name | target_object | disposition   (summary)
-- tables/148-Job.txt           | 6..52 | Job (34)            | job, v_job_production, v_laser_daily_load | 14 regular -> 13 columns + 1 derived (D-21); 13 calcs -> views; 7 globals dropped
-- tables/149-Product.txt       | 6..49 | Product (27)        | product, product_process, v_product_process_average | chkSubProcesses -> product_process rows; chk* stored calcs dropped; cAvg* -> view; 4 globals dropped
-- tables/150-ProductOnSheet.txt| 6..8  | ProductOnSheet (3)  | product_on_sheet | all kept
-- tables/151-CutSheet.txt      | 6..18 | CutSheet (10)       | cut_sheet | 7 kept (Image -> stored_file); 3 globals dropped
-- tables/152-SubJob.txt        | 6..36 | SubJob (25)         | sub_job, v_sub_job_progress | 5 kept; 14 calcs -> view; 6 globals dropped
-- tables/154..185              | ...   | 20 more tables      | one table each | see appendix
--
-- Globals dropped (UI session state, never columns). Fact: all are `global=True`; uses are
-- filters, selected laser/date, current process, show-completed toggle (00_app_summary.md).
-- Their behavior moves to request parameters / client state in 06 and 07.
--   Job#35 LaserLockout, Job#23 gFilterProductID, Job#22 gFilterJobID, Job#21 gFilterStatus,
--   Job#51 gFilterShowCompleted, Job#42 gFilterLaserJobDate (rel 170 match key -> query
--   parameter of v_laser_daily_load), Job#45 gSelectedLaser (rel 170 -> query parameter);
--   Product#30 gFilterSheet, Product#12 gFilterWeldProfileID (also the auto-enter source of
--   WeldProfileSpecs::WeldProfileID#6 -> API parameter, BR-PROD-04),
--   Product#22 gFilterProduct, Product#23 gFilterDescription;
--   CutSheet#13 gFilterCutSheetID, CutSheet#14 gFilterDescription, CutSheet#18 gFilterProduct;
--   SubJob#14 gFilterReady (constant "Ready"; rel 152/158 match key -> literal filter in
--   queue queries), SubJob#15 gFilterInProgressStatus (auto-enter inactive), SubJob#11
--   gFilterProductID, SubJob#19 gFilterJobID, SubJob#20 gFilterStatus, SubJob#29
--   gCurrentProcess (lookup source of TaskTimes::ProcessID#26 -> the station the request
--   comes from, BR-STATION-01, BR-STATION-05);
--   BlastProfile#10 gFilterBlastProfiles; TapToolingDetail#9 gFilterTapToolingID;
--   BrakeProfiles#10 gBrakeFilterProfileID; SubJobTask#10 gFilterProductID,
--   SubJobTask#27 gFilterScheduleDate (rel 183 match key -> query parameter of
--   v_task_daily_load); globalCompleted#7 gCompletedTaskStatus (table not created).
--   Count: 26 globals in the object files and the tables CSV `global` column (00_app_summary.md
--   corrected from 27 to 26 in the reconcile pass).

-- ---------------------------------------------------------------------------
-- Shared support objects (product decisions)
-- ---------------------------------------------------------------------------

-- updated_at maintenance for every table with audit columns. Product decision: audit
-- columns (created_at, updated_at, created_by, updated_by) are new; FileMaker has none
-- except creation timestamps on the time tables and Job::StartDate.
-- Optimistic concurrency (product decision, closes OD-05-01): every table that has this
-- trigger also gets `row_version INTEGER NOT NULL DEFAULT 1` (added in the trigger loop
-- near the end of this file) and the same trigger increments it on every UPDATE. The API
-- sends row_version as `version` and updates with `WHERE id = $1 AND row_version = $2`.
-- One mechanism for all mutable tables; `updated_at` is not used as the token because
-- now() is the transaction start time and is not unique across concurrent transactions.
CREATE FUNCTION set_updated_at() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  NEW.updated_at := now();
  NEW.row_version := OLD.row_version + 1;
  RETURN NEW;
END;
$$;

-- Identity, devices and audit. Product decisions from 08_auth_roles.md (D-03, D-33, D-34
-- defaults; AP-06, AP-08, AP-13, AP-14; OD-08-01, OD-08-03, OD-08-09). Source fact: the
-- file has one shared Admin account with an empty password and no record/field rules
-- (objects/Bad_Idea_New.fmp12/accounts/2-Admin.txt); the DDR has no passwords (D-34), so
-- every user is created new and nothing here traces to a FileMaker field.

-- Roles (CONVENTIONS.md ROLE-*; 08 may add more and must keep these). A reference table
-- rather than an enum so 08 can add roles without DDL.
CREATE TABLE app_role (
  id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  code        TEXT NOT NULL,
  name        TEXT NOT NULL,
  description TEXT,
  CONSTRAINT app_role_code_uq UNIQUE (code)
);
INSERT INTO app_role (code, name, description) VALUES
  ('ROLE-ADMIN',    'Administrator', 'Everything, incl. users/roles/devices (AP-08), audit (AP-13), workflow config (AP-14)'),
  ('ROLE-OFFICE',   'Office',        'Job entry/release, scheduling, master data, time-entry correction'),
  ('ROLE-OPERATOR', 'Operator',      'Station queues: start/pause/resume/complete; own time entries'),
  ('ROLE-VIEWER',   'Viewer',        'Read-only');

-- app_user: one named person per row (08: the shared Admin is not migrated as a login).
-- One user has exactly one role (08, OD-08-01) -> role_code column. Office sign-in uses
-- password_hash (or an IdP subject if D-33 names one); operators confirm station actions
-- with a personal PIN (pin_hash, lock after 5 failures per 08). Users are deactivated,
-- never deleted, so time entries and audit rows keep their author (08). Hashes are never
-- serialized (08 field rules). "At least one active ROLE-ADMIN" is a service rule (08).
CREATE TABLE app_user (
  id                 BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  email              TEXT,           -- office/admin login; operators may have none
  display_name       TEXT NOT NULL,
  role_code          TEXT NOT NULL,
  password_hash      TEXT,
  idp_subject        TEXT,           -- OIDC subject if D-33 selects an IdP
  mfa_enabled        BOOLEAN NOT NULL DEFAULT FALSE,  -- required for ROLE-ADMIN (08 service rule)
  pin_hash           TEXT,
  pin_must_change    BOOLEAN NOT NULL DEFAULT TRUE,
  pin_failed_count   INTEGER NOT NULL DEFAULT 0,
  locked_until       TIMESTAMPTZ,
  active             BOOLEAN NOT NULL DEFAULT TRUE,
  deactivated_at     TIMESTAMPTZ,
  last_sign_in_at    TIMESTAMPTZ,
  created_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by         BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by         BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT app_user_role_fk FOREIGN KEY (role_code)
    REFERENCES app_role (code) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT app_user_login_ck CHECK (email IS NOT NULL OR pin_hash IS NOT NULL OR idp_subject IS NOT NULL OR NOT active)
);
CREATE UNIQUE INDEX app_user_email_lower_uq ON app_user (lower(email)) WHERE email IS NOT NULL;
CREATE UNIQUE INDEX app_user_idp_subject_uq ON app_user (idp_subject) WHERE idp_subject IS NOT NULL;

-- station_device: shop-floor PC/tablet principal (08, OD-08-03). Signs in once, limited to
-- station routes, cannot act without an operator PIN. Registered and revoked by ROLE-ADMIN
-- (AP-08). Only a hash of the device credential is stored.
CREATE TABLE station_device (
  id                     BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  name                   TEXT NOT NULL,
  credential_hash        TEXT NOT NULL,
  location_note          TEXT,
  active                 BOOLEAN NOT NULL DEFAULT TRUE,
  registered_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
  registered_by          BIGINT REFERENCES app_user (id) ON DELETE RESTRICT,
  revoked_at             TIMESTAMPTZ,
  revoked_by             BIGINT REFERENCES app_user (id) ON DELETE RESTRICT,
  last_seen_at           TIMESTAMPTZ,
  updated_at             TIMESTAMPTZ NOT NULL DEFAULT now(),
  CONSTRAINT station_device_name_uq UNIQUE (name)
);

-- audit_event: append-only (08 Audit, AP-13 read ADMIN only). Fields per 08: time, user,
-- device, role, action, entity, entity id, before/after of changed fields, request id,
-- result. Retention OD-08-14 / D-45. Append-only is enforced by trigger below.
CREATE TABLE audit_event (
  id           BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  occurred_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  user_id      BIGINT REFERENCES app_user (id) ON DELETE RESTRICT,
  device_id    BIGINT REFERENCES station_device (id) ON DELETE RESTRICT,
  role_code    TEXT,
  action       TEXT NOT NULL,
  entity       TEXT,
  entity_id    TEXT,
  changes      JSONB,          -- {"field": {"before": ..., "after": ...}}
  request_id   TEXT,
  result       TEXT NOT NULL,
  CONSTRAINT audit_event_result_ck CHECK (result IN ('allowed', 'denied'))
);
CREATE INDEX audit_event_occurred_ix ON audit_event (occurred_at);
CREATE INDEX audit_event_entity_ix   ON audit_event (entity, entity_id);
CREATE INDEX audit_event_user_ix     ON audit_event (user_id);

CREATE FUNCTION audit_event_append_only() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'audit_event is append-only';
END;
$$;
CREATE TRIGGER audit_event_no_update BEFORE UPDATE OR DELETE ON audit_event
  FOR EACH ROW EXECUTE FUNCTION audit_event_append_only();

-- Sessions: server-side session store required by 08 (deactivation ends sessions at once).
-- Left to the web framework's session store; no table here (OD-04-25).

-- Container files (D-10 default: object storage, migrate all). Product decision: one
-- shared file-reference table instead of storage columns repeated on six tables. Each
-- FileMaker container field becomes `<field>_file_id` referencing this table. The bytes
-- live in object storage under storage_key; sha256 and size_bytes are the migration
-- reconciliation evidence. source_table/source_field/fm_record_id record where a migrated
-- file came from (reversible mapping). Whether a container was stored embedded or
-- externally in `Content Management/` is unavailable
-- (objects/Bad_Idea_New.fmp12/base-directories/0-BaseDirectory.txt, D-10).
CREATE TABLE stored_file (
  id            BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  storage_key   TEXT NOT NULL,
  filename      TEXT NOT NULL,
  content_type  TEXT NOT NULL,
  size_bytes    BIGINT NOT NULL CHECK (size_bytes >= 0),
  sha256        TEXT,
  source_table  TEXT,
  source_field  TEXT,
  fm_record_id  BIGINT,
  created_at    TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by    BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT stored_file_storage_key_uq UNIQUE (storage_key)
);

-- ---------------------------------------------------------------------------
-- Domains/reference values
-- ---------------------------------------------------------------------------
-- Write access to order_status, process_status and process_id is AP-14 (ROLE-ADMIN only,
-- 08_auth_roles.md): their Sequence values select queues (D-02). shipping, material,
-- welder and laser are AP-03 (ADMIN, OFFICE). Enforced in the API (no RLS).
-- The FileMaker reference tables are kept as tables (not enums): their rows are data
-- (7, 5 and 7 records), Sequence orders them, and scripts filter on Sequence ranges
-- (D-02). Seed rows come from a data export (D-02 default); the INSERTs below are
-- commented placeholders with the names visible in value lists, formulas, scripts and
-- screenshots. Sequence values are unavailable until the export arrives.
--
-- Custom value lists that are NOT tables:
--   8 vlPriority (1, 2, 3)               -> CHECK on job.priority, commented (OD-04-08)
--   35 vlJobEntryQueueStatus (5 values)  -> per-screen allowed transitions in 07 (D-19)
--   41 vlMasterQueueStatusLaser (5)      -> per-screen allowed transitions in 07 (D-19)
--   37 vlProcessIDPartEntry (5 values)   -> application filter of process_id for the
--                                           product routing picker (BR-PROD-02)
--   42 vlShowCompleted ("Task Complete") -> UI toggle, no storage (Job#51 global dropped)
--   22 vlCutSheetDropDown Copy, 34 vlJobQueueProductID -> unused, dropped (D-22)
-- Field-based value lists (6, 18, 20, 21, 24-33, 38-40) become lookups over the tables
-- below; the appendix lists each.

-- 154 OrderStatus: job status. objects/Bad_Idea_New.fmp12/tables/154-OrderStatus.txt (7 records)
-- Used through occurrence JobStatus; vlStatus (20) validates Job::JobStatusID#11.
CREATE TABLE order_status (
  id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  status_id  TEXT NOT NULL,   -- #7 StatusID: NotEmpty + Unique during data entry, strict (fact)
  sequence   INTEGER,         -- #8 Sequence: scripts filter jobs on ranges 0..1, 1..3, 5 (D-02)
  created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT order_status_status_id_uq UNIQUE (status_id)
);
-- Seed placeholder (D-02: replace with the exported rows and their Sequence values).
-- Names from vlJobEntryQueueStatus (35), vlMasterQueueStatusLaser (41), Job#11 default
-- "Entry", and script 43 ("Completed"):
-- INSERT INTO order_status (status_id, sequence) VALUES
--   ('Entry', NULL), ('Pending', NULL), ('In Queue', NULL), ('In Progress', NULL),
--   ('On Hold', NULL), ('Canceled', NULL), ('Completed', NULL);

-- 177 ProcessStatus: task status. objects/Bad_Idea_New.fmp12/tables/177-ProcessStatus.txt (5 records)
CREATE TABLE process_status (
  id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  status_id  TEXT NOT NULL,   -- #6 StatusID: no unique rule in FM; UNIQUE per D-11 profile
  sequence   INTEGER,         -- #7 Sequence: looked up into SubJobTask::StatusSequence#13
  created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT process_status_status_id_uq UNIQUE (status_id)  -- D-11 profile
);
-- Seed placeholder (D-02). Names from script 8-2_Copy_SubJobs ("Waiting", "Ready"),
-- formulas ("Ready", "In Work", "Paused"), script 41-21_CompleteLaser ("Completed"):
-- INSERT INTO process_status (status_id, sequence) VALUES
--   ('Waiting', NULL), ('Ready', NULL), ('In Work', NULL), ('Paused', NULL), ('Completed', NULL);

-- 175 ProcessID: production steps. objects/Bad_Idea_New.fmp12/tables/175-ProcessID.txt (7 records)
-- Table name kept as `process_id` by the naming rule (OD-04-01).
CREATE TABLE process_id (
  id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  process_id TEXT NOT NULL,   -- #6 ProcessID: no unique rule in FM; UNIQUE per D-11 profile
  sequence   INTEGER,         -- #7 Sequence: routing order (D-20 default: fixed order by Sequence)
  key_field  TEXT,            -- #8 KeyField: meaning unavailable (shown only on layout 78) OD-04-18
  time_table TEXT,            -- #9 TimeTable: meaning unavailable (shown only on layout 78) OD-04-18
  created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT process_id_process_id_uq UNIQUE (process_id)  -- D-11 profile
  -- , CONSTRAINT process_id_sequence_uq UNIQUE (sequence)  -- waits on D-02/D-20 export
);
-- Seed placeholder (D-02). Names from vlProcessIDPartEntry (37), Product chk* formulas
-- (#36-#41) and SubJobTask::cAverage#33 ("Laser", "Completed"). Known sequences: Laser = 1
-- (scripts 40, 60), Brake = 2 (script 48 caller on Brake Queue); others unavailable (D-07):
-- INSERT INTO process_id (process_id, sequence) VALUES
--   ('Laser', 1), ('Brake', 2), ('Weld', NULL), ('Blast', NULL), ('Tap', NULL),
--   ('Finishing', NULL), ('Completed', NULL);
-- 'Completed' is the source pseudo-process. Product decision (07 BR-STATION-08, D-05,
-- D-20; OD-05-06): new releases create no 'Completed' task and line completion is
-- sub_job.completed_at. The row is seeded only so legacy pseudo-tasks can load
-- (is_system = TRUE, active = FALSE); 03 decides whether legacy pseudo-tasks load at all.

-- user_station: optional operator station scoping (08, AP-05, OD-08-09; off by default).
-- Product decision. When enabled, an OPERATOR may operate only tasks whose process_id is
-- listed for them (laser tasks also by job.laser_id, 08). A user with no rows may operate
-- none while scoping is on.
CREATE TABLE user_station (
  id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  user_id    BIGINT NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
  process_id TEXT NOT NULL,
  created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT user_station_uq UNIQUE (user_id, process_id),
  CONSTRAINT user_station_process_fk FOREIGN KEY (process_id)
    REFERENCES process_id (process_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 174 Shipping. objects/Bad_Idea_New.fmp12/tables/174-Shipping.txt (3 records)
CREATE TABLE shipping (
  id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  shipping_id TEXT NOT NULL,  -- #6 ShippingID: no unique rule; UNIQUE per D-11 profile (graph rows 92, 111)
  description TEXT,           -- #8 Description (vlShipping display value)
  created_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by  BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by  BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT shipping_shipping_id_uq UNIQUE (shipping_id)  -- D-11 profile
);

-- 156 Material. objects/Bad_Idea_New.fmp12/tables/156-Material.txt (2 records)
CREATE TABLE material (
  id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  material_id TEXT NOT NULL,  -- #6 MaterialID: NotEmpty + Unique during data entry, strict (fact)
  description TEXT,           -- #7 Description
  usage       TEXT,           -- #8 Usage (Text in FM; meaning unavailable)
  cost        NUMERIC(14,4),  -- #9 Cost (precision: D-47, OD-04-10)
  created_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by  BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by  BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT material_material_id_uq UNIQUE (material_id)
);

-- 168 Welder. objects/Bad_Idea_New.fmp12/tables/168-Welder.txt (2 records)
-- Whether welders should become app_user rows is open (OD-04-24).
CREATE TABLE welder (
  id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  welder_id  TEXT NOT NULL,   -- #6 WelderID: no unique rule; UNIQUE per D-11 profile (graph rows 73, 132)
  created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT welder_welder_id_uq UNIQUE (welder_id)  -- D-11 profile
);

-- 181 Laser. objects/Bad_Idea_New.fmp12/tables/181-Laser.txt (2 records; vlLaserAll
-- inactive custom values "Ventis 1", "Ventis 2"). job_in_work FK is added after `job`.
CREATE TABLE laser (
  id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  laser_id    TEXT NOT NULL,  -- #6 LaserID: Always NotEmpty + Unique, strict (fact)
  job_in_work INTEGER,        -- #7 JobInWork: in vlJob (Job::JobID) during data entry; written by
                              --    scripts 46/59/41 (BR-LASER-03); FK below (OD-04-17)
  created_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by  BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by  BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT laser_laser_id_uq UNIQUE (laser_id)
);
-- Seed placeholder (D-02 export; names from vlLaserAll inactive custom values and screenshots):
-- INSERT INTO laser (laser_id) VALUES ('Ventis 1'), ('Ventis 2');

-- ---------------------------------------------------------------------------
-- Base tables: master data (PROD, CUT)
-- ---------------------------------------------------------------------------

-- 167 BrakeProfiles. objects/Bad_Idea_New.fmp12/tables/167-BrakeProfiles.txt (21 records)
CREATE TABLE brake_profiles (
  id               BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  brake_profile_id TEXT NOT NULL,  -- #6 BrakeProfileID: Unique during data entry, NOT strict (user
                                   --    could override) -> UNIQUE per D-11 profile
  description      TEXT,           -- #9 Description
  brake_cost       NUMERIC(14,4),  -- #8 BrakeCost (D-47)
  created_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT brake_profiles_brake_profile_id_uq UNIQUE (brake_profile_id)  -- D-11 profile
);

-- 159 BlastProfile. objects/Bad_Idea_New.fmp12/tables/159-BlastProfile.txt (6 records)
CREATE TABLE blast_profile (
  id               BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  blast_profile_id TEXT NOT NULL,  -- #6 BlastProfileID: no unique rule; UNIQUE per D-11 profile (graph 118, 127)
  description      TEXT,           -- #7 Description
  blast_time       INTERVAL,       -- #8 BlastTime (Time used as a duration; inference)
  blast_cost       NUMERIC(14,4),  -- #9 BlastCost: numeric during data entry, user can override (D-47)
  created_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT blast_profile_blast_profile_id_uq UNIQUE (blast_profile_id)  -- D-11 profile
);

-- 160 WeldProfile. objects/Bad_Idea_New.fmp12/tables/160-WeldProfile.txt (4 records)
CREATE TABLE weld_profile (
  id              BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  weld_profile_id TEXT NOT NULL,  -- #7 WeldProfileID: no unique rule; UNIQUE per D-11 profile (graph 75, 87)
  description     TEXT,           -- #8 Description
  created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT weld_profile_weld_profile_id_uq UNIQUE (weld_profile_id)  -- D-11 profile
);

-- 164 TapToolingDetail. objects/Bad_Idea_New.fmp12/tables/164-TapToolingDetail.txt (1 record)
-- Inference: owns TapToolingID (vlTapTooling 29 lists it with Description). D-11 asks
-- which table owns it; OD-04-14.
CREATE TABLE tap_tooling_detail (
  id             BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  tap_tooling_id TEXT NOT NULL,  -- #6 TapToolingID: no unique rule; UNIQUE per D-11 profile (graph 69, 80)
  description    TEXT,           -- #7 Description
  notes          TEXT,           -- #8 Notes
  created_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT tap_tooling_detail_tap_tooling_id_uq UNIQUE (tap_tooling_id)  -- D-11 profile
);

-- 149 Product (part). objects/Bad_Idea_New.fmp12/tables/149-Product.txt (169 records)
-- Calculated: chkLaser..chkFinishing (#36-#41, stored FilterValues of chkSubProcesses) are
-- replaced by product_process rows; cAvg* (#44, #46-#49, unstored ExecuteSQL) become
-- v_product_process_average. Globals #12, #22, #23, #30 dropped (see register).
CREATE TABLE product (
  id               BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  product_id       TEXT NOT NULL,  -- #6 ProductID: Unique during data entry, strict (value list 17
                                   --    inactive and missing, D-22)
  description      TEXT,           -- #7 Description
  customer         TEXT,           -- #35 Customer
  unit_price       NUMERIC(14,4),  -- #20 UnitPrice (D-47)
  unit_cost        NUMERIC(14,4),  -- #29 UnitCost (D-47)
  image_file_id    BIGINT REFERENCES stored_file (id) ON DELETE RESTRICT,  -- #24 image (container, D-10)
  tap_time         NUMERIC,        -- #18 TapTime (Number; unit unavailable, OD-04-19)
  finishing_status TEXT,           -- #17 FinishingStatus (free text; no value list)
  finishing_notes  TEXT,           -- #19 FinishingNotes
  brake_profile_id TEXT,           -- #42 BrakeProfileID -> brake_profiles (rel 116, 125); D-08: one per product
  blast_profile_id TEXT,           -- #43 BlastProfileID -> blast_profile (rel 118, 127); D-08: one per product
  created_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT product_product_id_uq UNIQUE (product_id),
  CONSTRAINT product_brake_profile_fk FOREIGN KEY (brake_profile_id)
    REFERENCES brake_profiles (brake_profile_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT product_blast_profile_fk FOREIGN KEY (blast_profile_id)
    REFERENCES blast_profile (blast_profile_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- product_process: product routing. Product decision (D-20 default), replacing
-- Product::chkSubProcesses#32, a return-separated multi-value checkbox (vlProcessIDPartEntry
-- 37: Brake, Weld, Blast, Tap, Finishing), and its six stored calcs chkLaser#41,
-- chkBrake#36, chkWeld#37, chkBlast#38, chkTap#39, chkFinishing#40. Script
-- 8-2_Copy_SubJobs reads them to create the routing at release (BR-JOB-05, BR-JOB-06).
-- One row per checked value. No sequence column: order is process_id.sequence (D-20
-- default "fixed order by ProcessID sequence"). Laser always first and Completed last are
-- release rules (BR-PROD-02), not rows. Load: split chkSubProcesses on returns;
-- values not in process_id are rejected for review.
-- Product -> routing rows: owned children, ON DELETE CASCADE (product decision; the source
-- values live inside the product record, so they die with it today).
CREATE TABLE product_process (
  id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  product_id TEXT NOT NULL,
  process_id TEXT NOT NULL,
  created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT product_process_uq UNIQUE (product_id, process_id),
  CONSTRAINT product_process_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE CASCADE,
  CONSTRAINT product_process_process_fk FOREIGN KEY (process_id)
    REFERENCES process_id (process_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 151 CutSheet. objects/Bad_Idea_New.fmp12/tables/151-CutSheet.txt (44 records)
-- Globals #13, #14, #18 dropped.
CREATE TABLE cut_sheet (
  id            BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  cut_sheet_id  TEXT NOT NULL,   -- #6 CutSheetID: NotEmpty + Unique during data entry, strict
  description   TEXT,            -- #8 Description
  material_id   TEXT,            -- #9 MaterialID -> material (rel 57, 71)
  image_file_id BIGINT REFERENCES stored_file (id) ON DELETE RESTRICT,  -- #12 Image (container, D-10)
  cut_time      INTERVAL,        -- #15 "Cut Time" (Time used as a duration; inference). D-16
  laser_cost    NUMERIC(14,4),   -- #16 LaserCost (D-16: shown only on layout 163; kept per default)
  notes         TEXT,            -- #17 Notes (D-16)
  created_at    TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at    TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by    BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by    BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT cut_sheet_cut_sheet_id_uq UNIQUE (cut_sheet_id),
  CONSTRAINT cut_sheet_material_fk FOREIGN KEY (material_id)
    REFERENCES material (material_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 150 ProductOnSheet: parts nested on a cut sheet. objects/Bad_Idea_New.fmp12/tables/150-ProductOnSheet.txt (72 records)
-- Relationships: 35/37/45/47/53/56/58/61/81/82/102 (identity, FK yes).
CREATE TABLE product_on_sheet (
  id           BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  cut_sheet_id TEXT NOT NULL,  -- #6 CutSheetID: NotEmpty during data entry, strict
  product_id   TEXT NOT NULL,  -- #7 ProductID: NotEmpty during data entry, strict
  quantity     INTEGER,        -- #8 Quantity: parts per sheet; numeric + NotEmpty during data entry.
                               --    NOT NULL / > 0 wait on profile (OD-04-07)
  created_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by   BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by   BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  -- (CutSheetID, ProductID): composite match target of Job rel 41; no unique rule in FM.
  CONSTRAINT product_on_sheet_uq UNIQUE (cut_sheet_id, product_id),  -- D-11 profile
  CONSTRAINT product_on_sheet_cut_sheet_fk FOREIGN KEY (cut_sheet_id)
    REFERENCES cut_sheet (cut_sheet_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT product_on_sheet_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE RESTRICT
  -- , CONSTRAINT product_on_sheet_quantity_ck CHECK (quantity > 0)  -- OD-04-07
);

-- 182 CutSheetFilesForSheets: laser program file per cut sheet and laser.
-- objects/Bad_Idea_New.fmp12/tables/182-CutSheetFilesForSheets.txt (6 records)
-- Calculated #14, #16, #17, #18 -> v_cut_sheet_file_laser_stats.
-- Rel 166 (ProductOnSheet -> CutSheetFilesForSheets on CutSheetID, cascade delete right):
-- NOT reproduced; D-12 default "do not delete sheet files".
CREATE TABLE cut_sheet_files_for_sheets (
  id                BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  laser_id          TEXT NOT NULL,  -- #6 LaserID: Always NotEmpty, in vlLaserAll, strict (fact)
  cut_sheet_id      TEXT NOT NULL,  -- #10 CutSheetID: Always NotEmpty, in vlCutSheetDropDownJobAll, strict
  cut_sheet_file_id TEXT NOT NULL,  -- #7 CutSheetFileID: Always NotEmpty, strict; laser program file
                                    --    name (text, not a container)
  created_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by        BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by        BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  -- D-26 default: one file per (cut sheet, laser). Matches rel 164/168/173 (composite
  -- CutSheetID + LaserID returns "the" file of a job). D-11 profile.
  CONSTRAINT cut_sheet_files_for_sheets_uq UNIQUE (cut_sheet_id, laser_id),
  -- Value-list validation, no relationship, in FM (fact); FK is the target equivalent.
  CONSTRAINT cut_sheet_files_for_sheets_laser_fk FOREIGN KEY (laser_id)
    REFERENCES laser (laser_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT cut_sheet_files_for_sheets_cut_sheet_fk FOREIGN KEY (cut_sheet_id)
    REFERENCES cut_sheet (cut_sheet_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 158 BrakeContainers: brake steps with images. objects/Bad_Idea_New.fmp12/tables/158-BrakeContainers.txt (7 records)
-- No key in FM. fm_record_id: product decision, reversible mapping for keyless tables (03 loads it).
CREATE TABLE brake_containers (
  id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  brake_profile_id        TEXT,     -- #6 BrakeProfileID -> brake_profiles (rel 117, 126)
  step                    INTEGER,  -- #10 Step: NotEmpty during data entry (NOT NULL waits on profile, OD-04-07)
  description             TEXT,     -- #11 Description: NotEmpty during data entry (same)
  brake_container_file_id BIGINT REFERENCES stored_file (id) ON DELETE RESTRICT,  -- #7 BrakeContainer (container, D-10)
  fm_record_id            BIGINT,
  created_at              TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at              TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by              BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by              BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT brake_containers_profile_fk FOREIGN KEY (brake_profile_id)
    REFERENCES brake_profiles (brake_profile_id) ON UPDATE CASCADE ON DELETE RESTRICT
  -- , CONSTRAINT brake_containers_step_uq UNIQUE (brake_profile_id, step)  -- OD-04-11 (no evidence)
);

-- 162 FinishingContainers: finishing images per product. objects/Bad_Idea_New.fmp12/tables/162-FinishingContainers.txt (3 records)
CREATE TABLE finishing_containers (
  id                BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  product_id        TEXT,  -- #6 ProductID -> product (rel 70, 129)
  container_file_id BIGINT REFERENCES stored_file (id) ON DELETE RESTRICT,  -- #7 Container (container, D-10)
  fm_record_id      BIGINT,
  created_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by        BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by        BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT finishing_containers_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 171 WeldProfilesForProduct. objects/Bad_Idea_New.fmp12/tables/171-WeldProfilesForProduct.txt (6 records)
CREATE TABLE weld_profiles_for_product (
  id              BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  product_id      TEXT NOT NULL,  -- #6 ProductID -> product (rel 65, 138)
  weld_profile_id TEXT NOT NULL,  -- #7 WeldProfileID -> weld_profile (rel 75, 131; needs-profile)
  sequence        INTEGER,        -- #9 Sequence: NotEmpty during data entry (OD-04-07)
  created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT weld_profiles_for_product_uq UNIQUE (product_id, weld_profile_id),  -- D-11 profile
  CONSTRAINT weld_profiles_for_product_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT weld_profiles_for_product_profile_fk FOREIGN KEY (weld_profile_id)
    REFERENCES weld_profile (weld_profile_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 163 WeldProfileSpecs. objects/Bad_Idea_New.fmp12/tables/163-WeldProfileSpecs.txt (9 records)
-- FM joins specs to WeldProfilesForProduct (rel 86, 130: sibling link on WeldProfileID,
-- graph fk_candidate "no"). Inference: WeldProfile is the parent; FK targets weld_profile
-- (OD-04-13).
CREATE TABLE weld_profile_specs (
  id              BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  weld_profile_id TEXT,     -- #6 WeldProfileID: auto-enter calc from global Product::gFilterWeldProfileID
                            --    (ProductEntry) -> API supplies it (BR-PROD-04)
  welder_id       TEXT,     -- #7 WelderID -> welder (rel 73, 132; needs-profile)
  amperage        NUMERIC,  -- #15 Amperage
  wire            TEXT,     -- #16 Wire
  gas             TEXT,     -- #17 Gas
  fm_record_id    BIGINT,
  created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT weld_profile_specs_profile_fk FOREIGN KEY (weld_profile_id)
    REFERENCES weld_profile (weld_profile_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT weld_profile_specs_welder_fk FOREIGN KEY (welder_id)
    REFERENCES welder (welder_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 165 WeldContainers. objects/Bad_Idea_New.fmp12/tables/165-WeldContainers.txt (6 records)
CREATE TABLE weld_containers (
  id              BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  weld_profile_id TEXT,  -- #6 WeldProfileID -> weld_profile (rel 87, 133; needs-profile)
  image_file_id   BIGINT REFERENCES stored_file (id) ON DELETE RESTRICT,  -- #7 Image (container, D-10)
  fm_record_id    BIGINT,
  created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by      BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT weld_containers_profile_fk FOREIGN KEY (weld_profile_id)
    REFERENCES weld_profile (weld_profile_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 161 TapToolingProfile: tooling per product. objects/Bad_Idea_New.fmp12/tables/161-TapToolingProfile.txt (2 records)
-- Rel 68: cascade delete from Product -> kept (D-12 default). Rel 69: cascade delete from
-- TapToolingProfile -> TapToolingDetail -> NOT kept (D-12 default: shared tooling stays).
CREATE TABLE tap_tooling_profile (
  id             BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  product_id     TEXT NOT NULL,  -- #6 ProductID: NotEmpty during data entry
  tap_tooling_id TEXT NOT NULL,  -- #7 TapToolingID: NotEmpty during data entry
  sequence       INTEGER,        -- #8 Sequence: numeric + NotEmpty during data entry (OD-04-07)
  created_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT tap_tooling_profile_uq UNIQUE (product_id, tap_tooling_id),  -- D-11 profile
  CONSTRAINT tap_tooling_profile_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE CASCADE,       -- rel 68, D-12
  CONSTRAINT tap_tooling_profile_detail_fk FOREIGN KEY (tap_tooling_id)
    REFERENCES tap_tooling_detail (tap_tooling_id) ON UPDATE CASCADE ON DELETE RESTRICT  -- rel 69, D-12
);

-- 172 TapToolingContainers. objects/Bad_Idea_New.fmp12/tables/172-TapToolingContainers.txt (4 records)
CREATE TABLE tap_tooling_containers (
  id             BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  tap_tooling_id TEXT,  -- #6 TapToolingID -> tap_tooling_detail (rel 80, 135; needs-profile)
  image_file_id  BIGINT REFERENCES stored_file (id) ON DELETE RESTRICT,  -- #7 Image (container, D-10)
  fm_record_id   BIGINT,
  created_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT tap_tooling_containers_detail_fk FOREIGN KEY (tap_tooling_id)
    REFERENCES tap_tooling_detail (tap_tooling_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- ---------------------------------------------------------------------------
-- Base tables: jobs and production (JOB, LASER, STATION, SCHED, TIME)
-- ---------------------------------------------------------------------------

-- Job number. Fact: Job::JobID#6 auto-enter serial, increment 1, nextValue=1018, Text
-- validated Always NotEmpty + Unique + Numeric, strict. D-24 default: INTEGER from a
-- sequence started above the current max. The load must run
--   SELECT setval('job_number_seq', GREATEST(1018, (SELECT max(job_id) FROM job)) + ...)
-- after inserting legacy jobs (03 owns). BR-JOB-01.
CREATE SEQUENCE job_number_seq AS INTEGER START WITH 1018 INCREMENT BY 1;

-- 148 Job. objects/Bad_Idea_New.fmp12/tables/148-Job.txt (11 records)
-- 13 unstored calcs -> v_job_production / v_laser_daily_load. 7 globals dropped.
-- LaserStatus#27 -> derived (D-21 default), not a column: see v_job_production.laser_status.
CREATE TABLE job (
  id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  job_id              INTEGER NOT NULL DEFAULT nextval('job_number_seq'),
                                       -- #6 JobID (Text in FM -> INTEGER, D-24; non-numeric rows rejected at load)
  product_id          TEXT,            -- #7 ProductID -> product (rel 44, 161)
  quantity_ordered    INTEGER,         -- #8 QuantityOrdered: numeric during data entry, user can override
                                       --    (INTEGER vs NUMERIC: D-47, OD-04-10)
  customer            TEXT,            -- #9 Customer
  description         TEXT,            -- #10 Description
  job_status_id       TEXT DEFAULT 'Entry',
                                       -- #11 JobStatusID: auto-enter constant "Entry"; Always in vlStatus,
                                       --    strict -> FK order_status (BR-JOB-01)
  due_date            DATE,            -- #12 DueDate
  start_date          DATE DEFAULT CURRENT_DATE,
                                       -- #25 StartDate: auto-enter creation date (office date: app sets
                                       --    it in the office time zone, OD-04-04)
  priority            SMALLINT,        -- #13 Priority (vlPriority 1-3 on layouts only; OD-04-08)
  shipping_id         TEXT,            -- #14 ShippingID -> shipping (rel 92, 111)
  cut_sheet_id        TEXT,            -- #17 CutSheetID -> cut_sheet (rel 46, 113)
  laser_id            TEXT,            -- #36 LaserID: Always in vlLaserAll, strict -> laser (rel 163, 172)
  laser_schedule_date DATE,            -- #41 LaserScheduleDate (rel 170 match target)
  created_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by          BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by          BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT job_job_id_uq UNIQUE (job_id),
  CONSTRAINT job_job_id_ck CHECK (job_id > 0),
  CONSTRAINT job_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT job_status_fk FOREIGN KEY (job_status_id)
    REFERENCES order_status (status_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT job_shipping_fk FOREIGN KEY (shipping_id)
    REFERENCES shipping (shipping_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT job_cut_sheet_fk FOREIGN KEY (cut_sheet_id)
    REFERENCES cut_sheet (cut_sheet_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT job_laser_fk FOREIGN KEY (laser_id)
    REFERENCES laser (laser_id) ON UPDATE CASCADE ON DELETE RESTRICT
  -- , CONSTRAINT job_priority_ck CHECK (priority BETWEEN 1 AND 3)  -- OD-04-08
  -- D-21 alternative if the owner keeps a stored laser state:
  -- , laser_status TEXT DEFAULT 'Ready' REFERENCES process_status (status_id)  -- #27
);
ALTER SEQUENCE job_number_seq OWNED BY job.job_id;

-- Laser.JobInWork -> job. Fact: value-list validation only (vlJob), no relationship.
-- Product decision (D-14 default enforces one job per laser on the server): FK so the
-- pointer cannot dangle. ON DELETE RESTRICT (D-12 default; D-15: jobs are cancelled, not deleted).
ALTER TABLE laser
  ADD CONSTRAINT laser_job_in_work_fk FOREIGN KEY (job_in_work)
  REFERENCES job (job_id) ON UPDATE CASCADE ON DELETE RESTRICT;
-- One laser per running job (inference from D-14; waits on 07): OD-04-17
-- ALTER TABLE laser ADD CONSTRAINT laser_job_in_work_uq UNIQUE (job_in_work);

-- 152 SubJob: one line per product of a released job. objects/Bad_Idea_New.fmp12/tables/152-SubJob.txt (31 records)
-- 14 unstored calcs -> v_sub_job_progress. 6 globals dropped.
CREATE TABLE sub_job (
  id             BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  job_id         INTEGER NOT NULL,   -- #6 JobID -> job (rel 48, 90, 105, 114)
  product_id     TEXT NOT NULL,      -- #7 ProductID -> product (rel 93, 98, 162)
  part_quantity  INTEGER,            -- #10 PartQuantity (set by script 8-2_Copy_SubJobs, BR-JOB-05, BR-JOB-06)
  sheet_quantity INTEGER,            -- #12 SheetQuantity (set by script 8-2_Copy_SubJobs)
  parts_shipped  INTEGER DEFAULT 0,  -- #16 PartsShipped: auto-enter calc 0; numeric during data entry, strict
  completed_at   TIMESTAMPTZ,        -- product decision (07 BR-STATION-08, D-05, D-20; closes OD-05-06): set when
                                     --    every routed task of the line is Completed; replaces the source
                                     --    "Completed" pseudo-task. No FileMaker field (legacy load: derived).
  created_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  -- (JobID, ProductID): composite parent of SubJobTask (rel 99, 106, 152, 158); no unique rule in FM.
  CONSTRAINT sub_job_uq UNIQUE (job_id, product_id),  -- D-11 profile
  CONSTRAINT sub_job_job_fk FOREIGN KEY (job_id)
    REFERENCES job (job_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT sub_job_product_fk FOREIGN KEY (product_id)
    REFERENCES product (product_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 176 SubJobTask: one routing step of a job line. objects/Bad_Idea_New.fmp12/tables/176-SubJobTask.txt (151 records)
-- Unstored calcs #31, #33, #34, #36, #37 and summaries #29, #38 -> v_sub_job_task_estimate /
-- v_task_daily_load. Globals #10, #27 dropped.
CREATE TABLE sub_job_task (
  id               BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  product_id       TEXT NOT NULL,     -- #6 ProductID (rel 104, 175)
  job_id           INTEGER NOT NULL,  -- #7 JobID (rel 184)
  process_id       TEXT NOT NULL,     -- #8 ProcessID: Always in vlProcessID, strict -> process_id (rel 100)
  process_sequence INTEGER,           -- #12 ProcessSequence: auto-enter lookup of ProcessID::Sequence (rel 100),
                                      --    a snapshot kept as a column (BR-REF-02)
  task_status_id   TEXT,              -- #9 TaskStatusID: Always in vlProcessStatus, strict -> process_status (rel 141)
  status_sequence  INTEGER,           -- #13 StatusSequence: auto-enter lookup of ProcessStatus::Sequence
                                      --    (rel 141), re-copied when the status changes, copies empty values
                                      --    (BR-REF-02)
  schedule_date    DATE,              -- #25 ScheduleDate (rel 183 match target; scheduling screens)
  created_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by       BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  -- (JobID, ProductID, ProcessID): composite parent of TaskTimes (rel 188); no unique rule in FM.
  CONSTRAINT sub_job_task_uq UNIQUE (job_id, product_id, process_id),  -- D-11 profile
  -- Rel 99/106 (graph meaning "filter" only because SubJob has no single key): with
  -- sub_job_uq this is the line -> task identity. Also covers rel 184 (job) and 104/175
  -- (product) transitively. D-12 default / D-15: RESTRICT.
  CONSTRAINT sub_job_task_sub_job_fk FOREIGN KEY (job_id, product_id)
    REFERENCES sub_job (job_id, product_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT sub_job_task_process_fk FOREIGN KEY (process_id)
    REFERENCES process_id (process_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT sub_job_task_status_fk FOREIGN KEY (task_status_id)
    REFERENCES process_status (status_id) ON UPDATE CASCADE ON DELETE RESTRICT
);

-- 185 TaskTimes: station work intervals. objects/Bad_Idea_New.fmp12/tables/185-TaskTimes.txt (50 records)
-- No key in FM. cTimeElapsed#10 / cTimeElapsedTime#29 reference deleted fields (<Field
-- Missing>, objects/unresolved.tsv); D-06 default rebuilds elapsed = stop - start and does
-- not migrate old elapsed values -> generated column time_elapsed.
-- recorded_by_user_id: product decision from 08_auth_roles.md (AP-06 "OPERATOR own entries
-- only"): set by the server from the operator PIN identity at start/resume, never from the
-- client. FileMaker records no user; legacy rows load with NULL (OPERATOR cannot edit them).
CREATE TABLE task_times (
  id           BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  job_id       INTEGER NOT NULL,  -- #25 JobID: NotEmpty during data entry
  process_id   TEXT NOT NULL,     -- #26 ProcessID: auto-enter lookup of global SubJob::gCurrentProcess;
                                  --    NotEmpty + in vlProcessID during data entry (BR-STATION-01, BR-STATION-05)
  product_id   TEXT NOT NULL,     -- #27 ProductID: NotEmpty + in vlProductID during data entry
  time_start   TIMESTAMPTZ NOT NULL DEFAULT now(),
                                  -- #6 timeStart: auto-enter creation timestamp; NotEmpty, strict (OD-04-04)
  time_stop    TIMESTAMPTZ,       -- #7 timeStop: set by Pause/Complete scripts (D-06)
  quantity     INTEGER,           -- #28 Quantity: set by script 62-31_StartBrake (auto-enter from
                                  --    SubJob::PartQuantity is inactive)
  time_elapsed INTERVAL GENERATED ALWAYS AS (time_stop - time_start) STORED,
                                  -- #10 cTimeElapsed / #29 cTimeElapsedTime as intended (D-06,
                                  --    BR-TIME-05); NULL while running (FM intent: 0)
  recorded_by_user_id BIGINT REFERENCES app_user (id) ON DELETE RESTRICT,  -- product decision (08, AP-06, OD-04-16)
  fm_record_id BIGINT,
  created_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by   BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by   BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  -- Rel 188: TaskTimes rows are deleted with their SubJobTask (cascade delete, left side).
  -- Kept (D-12 default).
  CONSTRAINT task_times_task_fk FOREIGN KEY (job_id, product_id, process_id)
    REFERENCES sub_job_task (job_id, product_id, process_id) ON UPDATE CASCADE ON DELETE CASCADE
  -- , CONSTRAINT task_times_stop_after_start_ck CHECK (time_stop IS NULL OR time_stop >= time_start)  -- OD-04-07
);

-- 184 LaserTaskTimes: laser run intervals per job. objects/Bad_Idea_New.fmp12/tables/184-LaserTaskTimes.txt (13 records)
-- No key in FM. Stored calcs cTimeElapsed#10, cTimeElapsedNumber#14 -> generated column.
-- Unstored #11, #16-#21 -> v_laser_task_times (they read the job's CURRENT cut sheet, laser
-- and file; snapshot columns are OD-04-06).
CREATE TABLE laser_task_times (
  id           BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  job_id       INTEGER NOT NULL,  -- #8 JobID: NotEmpty + in vlJob during data entry -> job (rel 176)
  time_start   TIMESTAMPTZ NOT NULL DEFAULT now(),
                                  -- #6 timeStart: auto-enter creation timestamp; NotEmpty, strict (OD-04-04)
  time_stop    TIMESTAMPTZ,       -- #7 timeStop: set by scripts 59-21_PauseLaser / 41-21_CompleteLaser
                                  -- recorded_by_user_id below: product decision (08, AP-06), as task_times
  time_elapsed INTERVAL GENERATED ALWAYS AS (time_stop - time_start) STORED,
                                  -- #10 cTimeElapsed (stored calc: If(IsEmpty(timeStop); 0; timeStop - timeStart))
                                  --    and #14 cTimeElapsedNumber (seconds = extract(epoch ...)); BR-TIME-01
  recorded_by_user_id BIGINT REFERENCES app_user (id) ON DELETE RESTRICT,  -- product decision (08, AP-06, OD-04-16)
  -- Snapshot at start (product decision, 07 BR-LASER-03 / BR-TIME-01 / BR-TIME-03 target; closes
  -- OD-04-06 and the laser_id part of OD-05-05). Fact: FileMaker reads these through the job
  -- (#19 cLaserID, #17 cCutSheetID, #18 cCutSheetFileID), so history moves when the job changes.
  -- The server copies job.laser_id, job.cut_sheet_id and the job's program file name when
  -- the run starts. Legacy rows: copied from the job at load (inference: the job's current
  -- values are the best available), flagged in the load report.
  laser_id          TEXT,          -- run's laser; per-laser open-run index below (D-14)
  cut_sheet_id      TEXT,          -- run's cut sheet
  cut_sheet_file_id TEXT,          -- run's laser program file name (snapshot of text; no FK)
  fm_record_id BIGINT,
  created_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by   BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  updated_by   BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT laser_task_times_job_fk FOREIGN KEY (job_id)
    REFERENCES job (job_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT laser_task_times_laser_fk FOREIGN KEY (laser_id)
    REFERENCES laser (laser_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT laser_task_times_cut_sheet_fk FOREIGN KEY (cut_sheet_id)
    REFERENCES cut_sheet (cut_sheet_id) ON UPDATE CASCADE ON DELETE RESTRICT
  -- , CONSTRAINT laser_task_times_stop_after_start_ck CHECK (time_stop IS NULL OR time_stop >= time_start)  -- OD-04-07
);

-- ---------------------------------------------------------------------------
-- Additions requested by 05_api_design.md (reconcile pass; all product decisions)
-- ---------------------------------------------------------------------------
-- None of these has a FileMaker source field. Each names the open decision it closes.

-- Manual job status transitions (07 BR-JOB-10, D-19; closes OD-05-09 and the storage part
-- of OD-04-09). Fact: Job Entry and Master Job Queue offer value list 35
-- (objects/Bad_Idea_New.fmp12/value-lists/35-vlJobEntryQueueStatus.txt); the laser, station
-- and scheduling screens offer value list 41
-- (objects/Bad_Idea_New.fmp12/value-lists/41-vlMasterQueueStatusLaser.txt). Product decision:
-- the allowed manual targets are data, one row per (screen, from, to); from_status_id NULL
-- means "from any status". Seed (D-19 default): screen 'entry' and 'master' -> the five
-- values of list 35; screen 'queue' -> the five values of list 41. 'Completed' is never a
-- manual target (BR-JOB-09); the service enforces that, not this table.
CREATE TABLE order_status_transition (
  id             BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  screen         TEXT NOT NULL,
  from_status_id TEXT,
  to_status_id   TEXT NOT NULL,
  created_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  created_by     BIGINT REFERENCES app_user (id) ON DELETE SET NULL,
  CONSTRAINT order_status_transition_screen_ck CHECK (screen IN ('entry', 'master', 'queue')),
  CONSTRAINT order_status_transition_uq UNIQUE NULLS NOT DISTINCT (screen, from_status_id, to_status_id),
  CONSTRAINT order_status_transition_from_fk FOREIGN KEY (from_status_id)
    REFERENCES order_status (status_id) ON UPDATE CASCADE ON DELETE CASCADE,
  CONSTRAINT order_status_transition_to_fk FOREIGN KEY (to_status_id)
    REFERENCES order_status (status_id) ON UPDATE CASCADE ON DELETE CASCADE
);
-- Seed placeholder (D-19 default; runs after the D-02 order_status seed):
-- INSERT INTO order_status_transition (screen, from_status_id, to_status_id) VALUES
--   ('entry', NULL, 'Canceled'), ('entry', NULL, 'In Queue'), ('entry', NULL, 'Entry'),
--   ('entry', NULL, 'On Hold'), ('entry', NULL, 'Pending'),
--   ('master', NULL, 'Canceled'), ('master', NULL, 'In Queue'), ('master', NULL, 'Entry'),
--   ('master', NULL, 'On Hold'), ('master', NULL, 'Pending'),
--   ('queue', NULL, 'Canceled'), ('queue', NULL, 'In Queue'), ('queue', NULL, 'In Progress'),
--   ('queue', NULL, 'On Hold'), ('queue', NULL, 'Pending');

-- Protected codes (07 BR-REF-04, D-02; closes the flag part of OD-05-09). Fact: scripts and
-- calcs hard-code the status and process names (07 "Status values"). Product decision: rows
-- the server refers to by code are flagged; the API refuses to rename or delete them
-- (409 system_code, 05). The seed sets is_system = TRUE for: order_status Entry, In Queue,
-- In Progress, Completed, Canceled; process_status Waiting, Ready, In Work, Paused,
-- Completed; process_id Laser, Brake, Weld, Blast, Tap, Finishing, Completed.
ALTER TABLE order_status   ADD COLUMN is_system BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE process_status ADD COLUMN is_system BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE process_id     ADD COLUMN is_system BOOLEAN NOT NULL DEFAULT FALSE;

-- Deactivate instead of delete (07 OP-PROD-01, OP-REF-01; 08 AP-03, AP-11; closes OD-05-07).
-- Product decision: inactive rows stay valid FK targets for existing jobs and history and
-- are left out of pickers and new assignments by the API. Hard delete stays AP-11.
ALTER TABLE order_status     ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE process_status   ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE process_id       ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE shipping         ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE material         ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE welder           ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE laser            ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE brake_profiles   ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE blast_profile    ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE weld_profile     ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE tap_tooling_detail ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE product          ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE cut_sheet        ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;

-- Command idempotency store (05 "Idempotency"; closes OD-05-04). Product decision: one row
-- per (Idempotency-Key, principal), written in the command's own transaction, kept 24 h
-- (housekeeping deletes rows past expires_at). principal = 'user:<app_user.id>' or
-- 'device:<station_device.id>/user:<app_user.id>' for station commands.
CREATE TABLE idempotency_key (
  idempotency_key UUID NOT NULL,
  principal       TEXT NOT NULL,
  route           TEXT NOT NULL,
  request_hash    TEXT NOT NULL,
  response_status SMALLINT NOT NULL,
  response_body   JSONB,
  created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
  expires_at      TIMESTAMPTZ NOT NULL DEFAULT now() + interval '24 hours',
  CONSTRAINT idempotency_key_pk PRIMARY KEY (idempotency_key, principal)
);
CREATE INDEX idempotency_key_expires_ix ON idempotency_key (expires_at);

-- ---------------------------------------------------------------------------
-- Relationship-derived constraints
-- ---------------------------------------------------------------------------
-- All FKs are declared inline above, each citing its relationship ids. The appendix's
-- relationship register gives the disposition of all 82 relationships. Equal
-- relationships NOT turned into FKs:
--
-- Source relationship: objects/Bad_Idea_New.fmp12/relationships/41-Job_QuantityPerSheet.txt
-- Predicates: Job::ProductID#7 Equal QuantityPerSheet::ProductID#7 AND Job::CutSheetID#17 Equal QuantityPerSheet::CutSheetID#6
-- Meaning: finds parts-per-sheet for the job (graph meaning "filter"). A job whose product
-- is not on its cut sheet is allowed today. Kept as a join in v_job_production. OD-04-12:
-- ALTER TABLE job ADD CONSTRAINT job_product_on_sheet_fk FOREIGN KEY (cut_sheet_id, product_id)
--   REFERENCES product_on_sheet (cut_sheet_id, product_id) ON UPDATE CASCADE ON DELETE RESTRICT;
--
-- Source relationships: 164-LaserQueueJob_CutSheetFilesForSheets.txt, 168-JobQueue_CutSheetFilesForTasks.txt,
--   173-Job_CutSheetFilesForJobEntry.txt (CutSheetID AND LaserID), 171-... (+ cCutSheetFileID, unstored)
-- Meaning: the job's laser program file (filter). Kept as a join (v_job_production). OD-04-12:
-- ALTER TABLE job ADD CONSTRAINT job_cut_sheet_file_fk FOREIGN KEY (cut_sheet_id, laser_id)
--   REFERENCES cut_sheet_files_for_sheets (cut_sheet_id, laser_id) ON UPDATE CASCADE ON DELETE RESTRICT;
--
-- Not FKs by nature (graph fk_candidate "no"): 86/130 (sibling WeldProfileID), 123 (SubJob
-- self-join), 152/158 (global "Ready" match -> queue filter), 156/157 (unstored ExecuteSQL
-- keys -> v_sub_job_progress), 166/167 (sibling CutSheetID; 166 cascade delete NOT kept,
-- D-12), 170 (global laser/date -> v_laser_daily_load parameters), 183 (global date ->
-- v_task_daily_load parameter). Rel 150/178 (Job::LaserStatus -> ProcessStatus) goes away
-- with the derived laser status (D-21).

-- ---------------------------------------------------------------------------
-- Indexes
-- ---------------------------------------------------------------------------
-- UNIQUE constraints above already index every natural key and composite key (leading
-- columns). The indexes below serve FK lookups/RESTRICT checks and the queue/scheduling
-- queries named in 00_app_summary.md (scripts 6, 31, 40, 42, 45, 48, 60; layouts 87, 117,
-- 128, 158-161).
CREATE INDEX job_product_id_ix            ON job (product_id);                       -- rel 44; FK check
CREATE INDEX job_cut_sheet_id_ix          ON job (cut_sheet_id);                     -- rel 46; FK check
CREATE INDEX job_job_status_id_ix         ON job (job_status_id);                    -- queues filter by status (scripts 6, 31; rel 91)
CREATE INDEX job_laser_schedule_ix        ON job (laser_id, laser_schedule_date);    -- rel 170; v_laser_daily_load
CREATE INDEX sub_job_product_id_ix        ON sub_job (product_id);                   -- rel 93/98; FK check
CREATE INDEX sub_job_task_status_ix       ON sub_job_task (task_status_id);          -- queues by status (scripts 40, 42)
CREATE INDEX sub_job_task_process_date_ix ON sub_job_task (process_id, schedule_date); -- rel 183; v_task_daily_load; station queues
CREATE INDEX sub_job_task_product_ix      ON sub_job_task (product_id);              -- rel 104/175
CREATE INDEX task_times_task_ix           ON task_times (job_id, product_id, process_id); -- rel 188 cascade; cActualTime
CREATE INDEX task_times_product_process_ix ON task_times (product_id, process_id);   -- Product cAvg* (v_product_process_average)
CREATE INDEX laser_task_times_job_ix      ON laser_task_times (job_id);              -- rel 176; cTotalLaserTime
CREATE INDEX product_on_sheet_product_ix  ON product_on_sheet (product_id);          -- rel 45; cSheetsWithThisPart
CREATE INDEX product_process_process_ix   ON product_process (process_id);           -- FK check
CREATE INDEX product_brake_profile_ix     ON product (brake_profile_id);             -- FK check
CREATE INDEX product_blast_profile_ix     ON product (blast_profile_id);             -- FK check
CREATE INDEX cut_sheet_material_ix        ON cut_sheet (material_id);                -- FK check
CREATE INDEX cut_sheet_files_laser_ix     ON cut_sheet_files_for_sheets (laser_id);  -- FK check
CREATE INDEX brake_containers_profile_ix  ON brake_containers (brake_profile_id);    -- rel 117/126 portal
CREATE INDEX finishing_containers_product_ix ON finishing_containers (product_id);   -- rel 70/129 portal
CREATE INDEX weld_profile_specs_profile_ix ON weld_profile_specs (weld_profile_id);  -- rel 86/130 portal
CREATE INDEX weld_profile_specs_welder_ix ON weld_profile_specs (welder_id);         -- FK check
CREATE INDEX weld_containers_profile_ix   ON weld_containers (weld_profile_id);      -- rel 87/133 portal
CREATE INDEX weld_profiles_for_product_profile_ix ON weld_profiles_for_product (weld_profile_id); -- FK check
CREATE INDEX tap_tooling_profile_detail_ix ON tap_tooling_profile (tap_tooling_id);  -- FK check
CREATE INDEX tap_tooling_containers_detail_ix ON tap_tooling_containers (tap_tooling_id); -- rel 80/135 portal
CREATE INDEX laser_job_in_work_ix         ON laser (job_in_work);                    -- FK check
CREATE INDEX task_times_recorded_by_ix    ON task_times (recorded_by_user_id);       -- AP-06 own-entry filter (08)
CREATE INDEX laser_task_times_recorded_by_ix ON laser_task_times (recorded_by_user_id); -- AP-06 own-entry filter (08)
CREATE INDEX user_station_process_ix      ON user_station (process_id);              -- FK check; OD-08-09 scope
CREATE INDEX laser_task_times_laser_ix    ON laser_task_times (laser_id);            -- FK check
CREATE INDEX laser_task_times_cut_sheet_ix ON laser_task_times (cut_sheet_id);       -- FK check

-- State guards as partial unique indexes (product decisions in 07; close OD-05-05). A
-- violation maps to the 409 guard codes in 05. Fact: FileMaker enforces none of these
-- (hide rules only, 07 BR-LASER-02, BR-STATION-04). Legacy rows that violate them are
-- reported by the load (D-11 profile, OD-04-26). Status literals follow the views (D-02).
-- One open task per job line (07 BR-STATION-02):
CREATE UNIQUE INDEX sub_job_task_one_open_per_line_uq ON sub_job_task (job_id, product_id)
  WHERE task_status_id IN ('Ready', 'In Work', 'Paused');
-- One open time entry per task (07 BR-TIME-10, BR-STATION-05, BR-STATION-06):
CREATE UNIQUE INDEX task_times_one_open_per_task_uq ON task_times (job_id, product_id, process_id)
  WHERE time_stop IS NULL;
-- One open laser run per job (07 BR-LASER-03, BR-LASER-05, BR-TIME-10):
CREATE UNIQUE INDEX laser_task_times_one_open_per_job_uq ON laser_task_times (job_id)
  WHERE time_stop IS NULL;
-- One open laser run per laser (07 BR-LASER-03, D-14):
CREATE UNIQUE INDEX laser_task_times_one_open_per_laser_uq ON laser_task_times (laser_id)
  WHERE time_stop IS NULL AND laser_id IS NOT NULL;

-- updated_at + row_version triggers (product decision: audit columns; OD-05-01). Every
-- table in this list gets row_version; no other table has it (audit_event, stored_file,
-- user_station, product_process, app_role, order_status_transition and idempotency_key
-- rows are insert/delete only).
DO $$
DECLARE t TEXT;
BEGIN
  FOREACH t IN ARRAY ARRAY[
    'app_user', 'station_device', 'order_status', 'process_status', 'process_id', 'shipping', 'material',
    'welder', 'laser', 'brake_profiles', 'blast_profile', 'weld_profile',
    'tap_tooling_detail', 'product', 'cut_sheet', 'product_on_sheet',
    'cut_sheet_files_for_sheets', 'brake_containers', 'finishing_containers',
    'weld_profiles_for_product', 'weld_profile_specs', 'weld_containers',
    'tap_tooling_profile', 'tap_tooling_containers', 'job', 'sub_job', 'sub_job_task',
    'task_times', 'laser_task_times']
  LOOP
    -- row_version: optimistic-concurrency token (product decision, closes OD-05-01).
    EXECUTE format('ALTER TABLE %I ADD COLUMN row_version INTEGER NOT NULL DEFAULT 1', t);
    EXECUTE format(
      'CREATE TRIGGER %I BEFORE UPDATE ON %I FOR EACH ROW EXECUTE FUNCTION set_updated_at()',
      t || '_set_updated_at', t);
  END LOOP;
END;
$$;

-- ---------------------------------------------------------------------------
-- Views/generated values/triggers
-- ---------------------------------------------------------------------------
-- Unstored calculations and summaries are recomputed, never migrated (D-48 default).
-- Each view column cites its source field. Rules belong to 07; these views are the read
-- side the API uses. Display formatting (Time vs Number twins, Substitute "-" -> "+") is
-- application logic: one interval/seconds value replaces each twin pair.
-- Status names in the WHERE clauses ('Ready', 'In Work', 'Paused', 'Laser', 'Completed')
-- are literals in the FileMaker formulas (fact); 07 may move them to flags on the
-- reference tables once D-02 is answered.

-- Product cAvg* (#44 cAvgBrake, #46 cAvgWeld, #47 cAvgBlast, #48 cAvgTap, #49 cAvgFinishing):
-- ExecuteSQL sum(TaskTimes.cTimeElapsed) / sum(TaskTimes.Quantity) per product and process,
-- rounded to whole seconds. One row per (product, process) instead of five columns.
-- As written, rows still running count in the quantity with elapsed 0 (FM intent of
-- cTimeElapsed); D-06 owns whether to keep that. BR-TIME-06.
CREATE VIEW v_product_process_average AS
SELECT tt.product_id,
       tt.process_id,
       round(sum(extract(epoch FROM coalesce(tt.time_elapsed, interval '0')))
             / nullif(sum(tt.quantity), 0))::INTEGER AS avg_seconds_per_part
FROM task_times tt
GROUP BY tt.product_id, tt.process_id;

-- LaserTaskTimes unstored calcs (objects/Bad_Idea_New.fmp12/tables/184-LaserTaskTimes.txt):
-- #16 cSheetQuantity (Job::cSheetsNeededForJob via rel 176), #19 cLaserID (Job::LaserID;
-- typed Number in FM, text here), #17 cCutSheetID (Job::CutSheetID), #18 cCutSheetFileID
-- (CutSheetFilesForSheets::CutSheetFileID via rel 176 -> 164), #11 cTotalTime (Sum of own
-- cTimeElapsed = elapsed of the row), #14 cTimeElapsedNumber, #20 cTimeElapsedAverage /
-- #21 cTimeElapsedAverageNumber (elapsed / sheet quantity; 0 when elapsed empty).
-- These read the job's CURRENT values (fact). Target (product decision, OD-04-06 closed):
-- laser_id, cut_sheet_id and cut_sheet_file_id come from the run's snapshot columns, and
-- fall back to the job's current values only where a legacy row has no snapshot.
-- BR-TIME-01, BR-TIME-03.
CREATE VIEW v_laser_task_times AS
SELECT ltt.id,
       ltt.job_id,
       ltt.time_start,
       ltt.time_stop,
       coalesce(ltt.time_elapsed, interval '0')                         AS time_elapsed,        -- #10, #11
       extract(epoch FROM coalesce(ltt.time_elapsed, interval '0'))     AS time_elapsed_seconds, -- #14
       coalesce(ltt.laser_id, j.laser_id)                                AS laser_id,     -- #19
       coalesce(ltt.cut_sheet_id, j.cut_sheet_id)                        AS cut_sheet_id, -- #17
       coalesce(ltt.cut_sheet_file_id, csf.cut_sheet_file_id)            AS cut_sheet_file_id, -- #18
       ceil(j.quantity_ordered::NUMERIC / nullif(pos.quantity, 0))::INTEGER AS sheet_quantity, -- #16
       CASE WHEN ltt.time_elapsed IS NULL THEN 0
            ELSE extract(epoch FROM ltt.time_elapsed)
                 / nullif(ceil(j.quantity_ordered::NUMERIC / nullif(pos.quantity, 0)), 0)
       END                                                               AS time_elapsed_per_sheet_seconds -- #20, #21
FROM laser_task_times ltt
JOIN job j ON j.job_id = ltt.job_id
LEFT JOIN product_on_sheet pos
       ON pos.product_id = j.product_id
      AND pos.cut_sheet_id = coalesce(ltt.cut_sheet_id, j.cut_sheet_id)         -- rel 41
LEFT JOIN cut_sheet_files_for_sheets csf
       ON csf.cut_sheet_id = coalesce(ltt.cut_sheet_id, j.cut_sheet_id)
      AND csf.laser_id = coalesce(ltt.laser_id, j.laser_id)                     -- rel 164
;

-- CutSheetFilesForSheets #14 cLaserSum, #16 cLaserSumTime, #17 cLaserAverage,
-- #18 cLaserAverageTime: ExecuteSQL sum/avg of LaserTaskTimes.cTimeElapsedNumber where
-- cCutSheetID and cCutSheetFileID equal this row's CutSheetID and CutSheetFileID.
-- Note (fact): the FM filter does not include LaserID. BR-TIME-01, BR-TIME-03.
CREATE VIEW v_cut_sheet_file_laser_stats AS
SELECT csf.id AS cut_sheet_files_for_sheets_id,
       csf.cut_sheet_id,
       csf.laser_id,
       csf.cut_sheet_file_id,
       sum(vlt.time_elapsed_seconds) AS laser_sum_seconds,      -- #14, #16
       avg(vlt.time_elapsed_seconds) AS laser_average_seconds   -- #17, #18
FROM cut_sheet_files_for_sheets csf
LEFT JOIN v_laser_task_times vlt
       ON vlt.cut_sheet_id = csf.cut_sheet_id
      AND vlt.cut_sheet_file_id = csf.cut_sheet_file_id
GROUP BY csf.id, csf.cut_sheet_id, csf.laser_id, csf.cut_sheet_file_id;

-- Job unstored calcs (objects/Bad_Idea_New.fmp12/tables/148-Job.txt):
-- #19 cSheetsWithThisPart, #18 cSheetsNeededForJob (BR-JOB-03),
-- #38 cCutSheetFileID, #34 cLaserTimePerSheet / #48 cLaserTimePerSheetInTime,
-- #43 cTotalEstimatedJobTime / #50 cTotalEstimatedJobTimeNumber (BR-TIME-04),
-- #47 cTotalLaserTime, #30 cMinProcessSequence, #29 cMinProcessID, #31
-- cMinProcessSequenceStatus (BR-LASER-01, BR-JOB-09), and #27 LaserStatus derived
-- per D-21 default (BR-LASER-08).
-- #31 as written compares ProcessStatus.Sequence with the lowest task ProcessSequence
-- (a status sequence matched against a process sequence); reproduced as written, D-02.
-- #29/#31 can return several values in FM (ExecuteSQL joins rows with "|"); string_agg
-- reproduces that.
CREATE VIEW v_job_production AS
WITH active AS (
  SELECT t.job_id, min(t.process_sequence) AS min_process_sequence
  FROM sub_job_task t
  JOIN process_id p ON p.process_id = t.process_id
  WHERE t.task_status_id IN ('Ready', 'In Work', 'Paused')
  GROUP BY t.job_id
), laser_tasks AS (
  SELECT t.job_id,
         CASE WHEN count(DISTINCT t.task_status_id) = 1 THEN min(t.task_status_id) END AS laser_status
  FROM sub_job_task t
  WHERE t.process_id = 'Laser'
  GROUP BY t.job_id
), laser_time AS (
  SELECT job_id, sum(coalesce(time_elapsed, interval '0')) AS total_laser_time
  FROM laser_task_times GROUP BY job_id
)
SELECT j.id,
       j.job_id,
       (SELECT count(*) FROM product_on_sheet x WHERE x.product_id = j.product_id)
                                                                     AS sheets_with_this_part,   -- #19
       ceil(j.quantity_ordered::NUMERIC / nullif(pos.quantity, 0))::INTEGER AS sheets_needed_for_job, -- #18
       csf.cut_sheet_file_id,                                                                    -- #38
       st.laser_average_seconds                                      AS laser_time_per_sheet_seconds, -- #34, #48
       ceil(j.quantity_ordered::NUMERIC / nullif(pos.quantity, 0)) * st.laser_average_seconds
                                                                     AS total_estimated_job_seconds, -- #43, #50
       coalesce(lt.total_laser_time, interval '0')                   AS total_laser_time,        -- #47
       a.min_process_sequence,                                                                   -- #30
       (SELECT string_agg(pr.process_id, '|') FROM process_id pr
         WHERE pr.sequence = a.min_process_sequence)                 AS min_process_id,          -- #29
       (SELECT string_agg(ps.status_id, '|') FROM process_status ps
         WHERE ps.sequence = a.min_process_sequence)                 AS min_process_sequence_status, -- #31
       lts.laser_status                                                                          -- #27 (D-21)
FROM job j
LEFT JOIN product_on_sheet pos
       ON pos.product_id = j.product_id AND pos.cut_sheet_id = j.cut_sheet_id   -- rel 41
LEFT JOIN cut_sheet_files_for_sheets csf
       ON csf.cut_sheet_id = j.cut_sheet_id AND csf.laser_id = j.laser_id       -- rel 164
LEFT JOIN v_cut_sheet_file_laser_stats st ON st.cut_sheet_files_for_sheets_id = csf.id
LEFT JOIN active a       ON a.job_id = j.job_id
LEFT JOIN laser_tasks lts ON lts.job_id = j.job_id
LEFT JOIN laser_time lt  ON lt.job_id = j.job_id;

-- Job #52 cTotalTimeSQL (ExecuteSQL sum of cTotalEstimatedJobTimeNumber for jobs with the
-- same LaserID and LaserScheduleDate = global gFilterLaserJobDate) and #44
-- cWorkdayMinutesSum (Sum over LaserQueueJobSchedule, rel 170 on globals): daily load per
-- laser. The globals become WHERE parameters (laser_id, laser_schedule_date).
-- Conditional format ">= 8:00" on scheduling layouts is UI (06). BR-SCHED-01.
CREATE VIEW v_laser_daily_load AS
SELECT j.laser_id,
       j.laser_schedule_date,
       count(*)                            AS job_count,
       sum(vjp.total_estimated_job_seconds) AS total_estimated_seconds   -- #52, #44
FROM job j
JOIN v_job_production vjp ON vjp.id = j.id
WHERE j.laser_schedule_date IS NOT NULL
GROUP BY j.laser_id, j.laser_schedule_date;

-- SubJobTask (objects/Bad_Idea_New.fmp12/tables/176-SubJobTask.txt):
-- #31 cActualTime (Sum TaskTimes::cTimeElapsed via rel 188), #33 cAverage (empty for
-- Laser/Completed, else Evaluate("QueueProduct::cAvg" & ProcessID): the product's average
-- for this process -> explicit join, no dynamic field names), #34 cEstimatedTime / #37
-- cEstimatedTimeAsTime (cAverage * SubJob::PartQuantity via rel 106, empty when no average).
-- BR-TIME-07, BR-TIME-08.
CREATE VIEW v_sub_job_task_estimate AS
SELECT t.id,
       t.job_id,
       t.product_id,
       t.process_id,
       t.task_status_id,
       t.schedule_date,
       (SELECT sum(coalesce(tt.time_elapsed, interval '0')) FROM task_times tt
         WHERE tt.job_id = t.job_id AND tt.product_id = t.product_id
           AND tt.process_id = t.process_id)                         AS actual_time,              -- #31
       CASE WHEN t.process_id IN ('Laser', 'Completed') THEN NULL
            ELSE ppa.avg_seconds_per_part END                        AS average_seconds_per_part, -- #33
       CASE WHEN t.process_id IN ('Laser', 'Completed') THEN NULL
            ELSE ppa.avg_seconds_per_part * sj.part_quantity END     AS estimated_seconds         -- #34, #37
FROM sub_job_task t
JOIN sub_job sj ON sj.job_id = t.job_id AND sj.product_id = t.product_id
LEFT JOIN v_product_process_average ppa
       ON ppa.product_id = t.product_id AND ppa.process_id = t.process_id;

-- SubJobTask #36 cTotalTimeSQL (ExecuteSQL sum of cEstimatedTime for tasks with the same
-- ProcessID and ScheduleDate; field typed Date in FM but returns Time(), fact) and the
-- summaries #29 cWorkdayMinutesSum / #38 cWorkdayMinutesSumAsTime (Total of cEstimatedTime
-- over the found set on the scheduling layouts, rel 183 global date). Daily load per
-- station. BR-SCHED-02.
CREATE VIEW v_task_daily_load AS
SELECT e.process_id,
       e.schedule_date,
       count(*)               AS task_count,
       sum(e.estimated_seconds) AS total_estimated_seconds   -- #36, #29, #38
FROM v_sub_job_task_estimate e
WHERE e.schedule_date IS NOT NULL
GROUP BY e.process_id, e.schedule_date;

-- SubJob unstored calcs (objects/Bad_Idea_New.fmp12/tables/152-SubJob.txt):
-- #8 cProcessID, #9 cProcessStatusID, #23 cProcessIDSequence (this line's task(s) in
-- Ready/In Work/Paused; "|"-joined when several), #17 cMinProcessSequenceStatus (job-level,
-- same formula as Job#31), and per process (Brake/Weld/Blast/Tap/Finishing) the task's
-- ScheduleDate (#25, #30, #32, #34, #36; the '-' -> '+' Substitute is display formatting)
-- and TaskStatusID (#26, #28, #31, #33, #35). Rel 156/157 used #8/#9 as match keys; the
-- target joins on these columns in queries. BR-STATION-01, BR-STATION-02.
CREATE VIEW v_sub_job_progress AS
SELECT sj.id,
       sj.job_id,
       sj.product_id,
       (SELECT string_agg(t.process_id, '|' ORDER BY t.process_sequence) FROM sub_job_task t
         WHERE t.job_id = sj.job_id AND t.product_id = sj.product_id
           AND t.task_status_id IN ('Ready', 'In Work', 'Paused'))     AS current_process_id,       -- #8
       (SELECT string_agg(t.task_status_id, '|' ORDER BY t.process_sequence) FROM sub_job_task t
         WHERE t.job_id = sj.job_id AND t.product_id = sj.product_id
           AND t.task_status_id IN ('Ready', 'In Work', 'Paused'))     AS current_process_status_id, -- #9
       (SELECT string_agg(t.process_sequence::TEXT, '|' ORDER BY t.process_sequence) FROM sub_job_task t
         WHERE t.job_id = sj.job_id AND t.product_id = sj.product_id
           AND t.task_status_id IN ('Ready', 'In Work', 'Paused'))     AS current_process_sequence, -- #23
       vjp.min_process_sequence_status,                                                            -- #17
       max(t.schedule_date)  FILTER (WHERE t.process_id = 'Brake')     AS brake_date,      -- #25
       max(t.task_status_id) FILTER (WHERE t.process_id = 'Brake')     AS brake_status,    -- #26
       max(t.schedule_date)  FILTER (WHERE t.process_id = 'Weld')      AS weld_date,       -- #30
       max(t.task_status_id) FILTER (WHERE t.process_id = 'Weld')      AS weld_status,     -- #28
       max(t.schedule_date)  FILTER (WHERE t.process_id = 'Blast')     AS blast_date,      -- #32
       max(t.task_status_id) FILTER (WHERE t.process_id = 'Blast')     AS blast_status,    -- #31
       max(t.schedule_date)  FILTER (WHERE t.process_id = 'Tap')       AS tap_date,        -- #34
       max(t.task_status_id) FILTER (WHERE t.process_id = 'Tap')       AS tap_status,      -- #33
       max(t.schedule_date)  FILTER (WHERE t.process_id = 'Finishing') AS finishing_date,  -- #36
       max(t.task_status_id) FILTER (WHERE t.process_id = 'Finishing') AS finishing_status -- #35
FROM sub_job sj
JOIN job j ON j.job_id = sj.job_id
JOIN v_job_production vjp ON vjp.id = j.id
LEFT JOIN sub_job_task t ON t.job_id = sj.job_id AND t.product_id = sj.product_id
GROUP BY sj.id, sj.job_id, sj.product_id, vjp.min_process_sequence_status;

-- Application logic (not views): auto-enter/lookup behavior the API performs on write.
--   Job#6 serial -> job_number_seq default (BR-JOB-01).
--   Job#11 default "Entry" -> column default (BR-JOB-01).
--   Job#25 creation date -> column default / app (OD-04-04).
--   SubJob#16 default 0 -> column default.
--   SubJobTask#12 ProcessSequence and #13 StatusSequence lookups -> set by the service on
--     insert and on status change (BR-REF-02).
--   TaskTimes#26 ProcessID from gCurrentProcess -> service sets from the station
--     (BR-STATION-01, BR-STATION-05).
--   WeldProfileSpecs#6 from gFilterWeldProfileID -> API parameter (BR-PROD-04).
--   Laser#7 JobInWork written by start/pause/complete (BR-LASER-03).
--   Routing creation from product_process at release (BR-JOB-05, BR-JOB-06, BR-PROD-02).

-- ---------------------------------------------------------------------------
-- Authorization (when database policies are selected)
-- ---------------------------------------------------------------------------
-- Not selected. Authorization is enforced in the application service layer
-- (08_auth_roles.md, AP-01..AP-14) using app_user.role_code, station_device,
-- user_station (OD-08-09) and audit_event (AP-13). Source fact: no record-level or
-- field-level rules exist today (security explorer). The schema supports AP-06 ("OPERATOR
-- own entries only") through task_times.recorded_by_user_id and
-- laser_task_times.recorded_by_user_id, and AP-14 by keeping the workflow reference tables
-- separate (order_status, process_status, process_id). The application connects with one least-privilege database
-- role (no DDL); migrations run with a separate owner role. Row-level security can be
-- added later without schema change.

COMMIT;

-- ---------------------------------------------------------------------------
-- Open decisions (OD-04-nn)
-- ---------------------------------------------------------------------------
-- OD-04-01 Table name `process_id` (FileMaker table "ProcessID") equals its key column
--          name. Kept by the naming rule so parallel artifacts line up; renaming to
--          `process` is a reconcile-pass choice.
-- OD-04-02 FK style: children reference natural-key UNIQUE columns (text, ON UPDATE
--          CASCADE) instead of surrogate ids. Keeps predicates 1:1 with FileMaker and makes
--          load trivial; cost is text FKs and cascading renames. Alternative: *_ref BIGINT
--          FKs to id. Owner: 02/04 reviewer.
-- OD-04-03 Job number: INTEGER from job_number_seq START 1018 (DDR nextValue). Confirm
--          serial is on and the next value (D-24); non-numeric legacy JobIDs are rejected.
-- OD-04-04 Timestamps: TIMESTAMPTZ; FileMaker TimeStamp values read as office local time
--          at load; DST-ambiguous values flagged. Office time zone unavailable (D-46).
--          Job.start_date default CURRENT_DATE uses the database session time zone; set
--          the session/app time zone to the office zone.
-- OD-04-05 Job.LaserStatus#27 not stored; derived from the job's Laser task status
--          (D-21 default). Scripts 46/59/41/8 set both today. If tasks of one job
--          disagree, laser_status is NULL (07 to define).
-- OD-04-06 LaserTaskTimes reads the job's current cut sheet/laser/file (#17-#19). If the
--          job changes, history changes. Resolved in the reconcile pass (product decision,
--          07 BR-TIME-01/-03 target, 05 OD-05-05): snapshot columns laser_id, cut_sheet_id,
--          cut_sheet_file_id written at start; v_laser_task_times falls back to the job for
--          legacy rows without a snapshot.
-- OD-04-07 NOT NULL / CHECK strengthening of "not empty during data entry" fields
--          (ProductOnSheet.Quantity, BrakeContainers.Step/Description, *.Sequence) and
--          time_stop >= time_start: commented until a data profile shows violations (D-11,
--          D-47). Key columns are NOT NULL now (D-11 default).
-- OD-04-08 Priority 1-3 (vlPriority on layouts only, no field validation): CHECK commented.
-- OD-04-09 Per-screen status lists (vlJobEntryQueueStatus, vlMasterQueueStatusLaser) are
--          07 transition rules (BR-JOB-10, D-19), not DB constraints. Reconcile pass: the
--          allowed transitions are stored as data in order_status_transition (OD-05-09);
--          the service checks them. Still not a constraint on job.job_status_id.
-- OD-04-10 Number precision: money NUMERIC(14,4), quantities INTEGER, Amperage/TapTime
--          NUMERIC. Needs profile (D-47); fractional quantities would be rejected.
-- OD-04-11 BrakeContainers (brake_profile_id, step) uniqueness: no evidence; commented.
-- OD-04-12 Job -> product_on_sheet (rel 41) and Job -> cut_sheet_files_for_sheets (rel
--          164/168/173) composite FKs not created: FileMaker allows a job whose product is
--          not on its sheet / with no file for its laser.
-- OD-04-13 WeldProfileSpecs FK targets weld_profile, although FileMaker joins it to
--          WeldProfilesForProduct (rel 86/130). Inference from the graph explorer.
-- OD-04-14 TapToolingDetail assumed to own TapToolingID (D-11 question).
-- OD-04-15 Rel 166 cascade (deleting a ProductOnSheet row deletes all sheet files) not
--          reproduced (D-12 default).
-- OD-04-16 task_times.recorded_by_user_id / laser_task_times.recorded_by_user_id added per
--          08 (AP-06); legacy rows NULL. created_by/updated_by on these tables are the
--          generic audit columns and may differ (e.g. OFFICE correcting an entry).
-- OD-04-17 Laser.job_in_work kept as stored pointer with FK; could be derived from the
--          In Work laser task (D-14, D-21). UNIQUE (one laser per job) commented. The
--          reconcile pass added the partial unique indexes on open laser_task_times rows
--          (one per job, one per laser), which enforce D-14 without it.
-- OD-04-18 ProcessID.KeyField#8 / TimeTable#9: meaning unavailable; kept as text.
-- OD-04-19 Product.TapTime#18 (Number) unit unknown; CutSheet "Cut Time"#15 and
--          BlastProfile.BlastTime#8 read as durations (INTERVAL).
-- OD-04-20 Empty string vs NULL: load converts '' to NULL for every column (D-47).
-- OD-04-21 Natural-key case sensitivity: FileMaker relationship matching on an
--          English-indexed text field ignores case; PostgreSQL TEXT does not. Profile for
--          case-only duplicates; option: citext or lower() unique indexes.
-- OD-04-22 TaskTimes elapsed fields are broken in FileMaker (<Field Missing>); the target
--          recomputes from start/stop (D-06). Averages over legacy data may differ.
-- OD-04-23 globalCompleted (179) dropped; no D- question names it (closest D-22).
-- OD-04-24 Welder: reference table or link to app_user (tables CSV open question).
-- OD-04-25 Session store: framework-managed (08 requires server-side sessions); add a
--          table only if the chosen framework needs one in PostgreSQL.
-- OD-04-26 Reconcile-pass additions (product decisions; each closes a 05 open decision):
--          row_version on all 29 mutable tables, bumped by set_updated_at (OD-05-01);
--          idempotency_key table (OD-05-04); partial unique indexes for one open task per
--          line, one open time entry per task, one open laser run per job and per laser,
--          plus laser_task_times.laser_id (OD-05-05); sub_job.completed_at (OD-05-06);
--          active on 13 master/reference tables (OD-05-07); order_status_transition and
--          is_system on order_status, process_status, process_id (OD-05-09). Open: legacy
--          rows that break the new partial unique indexes (several open tasks per line or
--          open time rows per task) are rejected for review at load (D-11 profile); 03 owns
--          the report.

-- ---------------------------------------------------------------------------
-- Business-rule ids (07_business_logic.md). The reconcile pass replaced each earlier
-- unnumbered "BR-<DOMAIN> [tag]" placeholder with the 07 id below.
-- ---------------------------------------------------------------------------
-- [job-number]          Job#6 serial job number, sequence start (D-24)            -> BR-JOB-01
-- [default-status]      Job#11 new job status "Entry"                            -> BR-JOB-01
-- [sheets-needed]       Job#18 Ceiling(QuantityOrdered / parts per sheet)        -> BR-JOB-03
-- [current-process]     Job#29/#30/#31 (job) and SubJob#8/#9/#17/#23 (line)      -> BR-LASER-01, BR-JOB-09 (job);
--                                                                                   BR-STATION-01, BR-STATION-02 (line)
-- [release]             script 8-2_Copy_SubJobs: sub_job + sub_job_task creation -> BR-JOB-05, BR-JOB-06
-- [routing]             product_process (chkSubProcesses#32)                     -> BR-PROD-02 (Laser first,
--                                                                                   Completed last: BR-JOB-06, BR-STATION-08)
-- [weld-spec-default]   WeldProfileSpecs#6 default weld profile                  -> BR-PROD-04
-- [laser-status]        Job#27 derived laser status (D-21)                       -> BR-LASER-08
-- [job-in-work]         Laser#7 JobInWork, one job per laser (D-14)              -> BR-LASER-03
-- [sequence-snapshot]   SubJobTask#12/#13 lookups                                -> BR-REF-02
-- [elapsed]             TaskTimes#10/#29 / LaserTaskTimes#10/#14 elapsed         -> BR-TIME-05 (task) / BR-TIME-01 (laser)
-- [task-time-process]   TaskTimes#26 process from the current station            -> BR-STATION-01, BR-STATION-05
-- [product-average]     Product#44/#46-#49 average seconds per part              -> BR-TIME-06
-- [laser-per-sheet]     LaserTaskTimes#16/#20/#21, CutSheetFilesForSheets#14-#18 -> BR-TIME-01, BR-TIME-03
-- [job-estimate]        Job#34/#43/#47/#48/#50                                   -> BR-TIME-02, BR-TIME-03, BR-TIME-04
-- [task-estimate]       SubJobTask#31/#33/#34/#37                                -> BR-TIME-07, BR-TIME-08
-- [laser-daily-load]    Job#44/#52                                               -> BR-SCHED-01
-- [process-daily-load]  SubJobTask#29/#36/#38                                    -> BR-SCHED-02

-- Verification evidence required before promotion:
-- [x] DDL applied in a disposable PostgreSQL 16.12 cluster (2026-12-09); views smoke-tested with fixture rows.
-- [x] Reconcile pass (2026-12-09): DDL re-applied to a fresh disposable PostgreSQL 16.12 database with
--     ON_ERROR_STOP (36 tables, 8 views, row_version on 29 tables); fixtures confirmed the row_version
--     bump, the four partial unique indexes (each rejects a second open row), the rel 188 cascade
--     and the v_laser_task_times snapshot fallback. Cluster removed afterwards.
-- [ ] Every source field and relationship predicate has a disposition (appendix: fields
--     done; relationships and value lists listed).
-- [ ] Candidate keys were profiled; duplicates/orphans are accounted for (D-11, D-44).
-- [ ] Constraint strengthening is approved and tested against source data (OD-04-07).
-- [ ] Timezone/DST, decimal, encoding, container, and composite-key fixtures pass.
-- [ ] Business totals and stable-value hashes reconcile after a rehearsal load.
