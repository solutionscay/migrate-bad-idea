# Shared conventions for plan writers (Bad Idea New migration)

OUT_DIR = migration
SKILL_DIR = the migrate-filemaker skill folder
Plan artifacts go in $OUT_DIR/plan/. Object files: $OUT_DIR/objects/. Explorer CSVs: $OUT_DIR/explorers/<name>/csv/.
Read first: $OUT_DIR/plan/00_app_summary.md and $OUT_DIR/plan/01_discovery_answers.md (D- ids).

Rules (from the skill): record what the FileMaker solution does, as written, citing object files as `objects/<path>` where <path> is the `path` column of objects/index.tsv (exact file name, no wildcards). Label statements fact / inference / product decision / unavailable. Never invent behavior. Write in English. Keep template headings, CSV column names and enum values in English exactly. Do not judge whether client logic is correct; where it looks like a defect, record it as written and raise/cite the D- question.

Naming: target tables/columns are snake_case of the FileMaker name (split at lower→upper and letter→digit, keep capital runs together: ProductOnSheet -> product_on_sheet, JobID -> job_id, CutSheetFilesForSheets -> cut_sheet_files_for_sheets).

Ids:
- Domains (fixed list): JOB (job entry, release, job status), PROD (products/parts, process profiles, tooling, images), CUT (cut sheets, parts on sheet, laser program files, material), LASER (laser station queue and start/pause/complete), STATION (brake/weld/blast/tap/finishing queues and start/pause/complete), SCHED (scheduling screens and dates), TIME (time capture, elapsed, averages, estimates), REF (reference tables: statuses, processes, shipping, welders, lasers), SYS (startup, navigation, printing).
- Rules BR-<DOMAIN>-<nn>, operations OP-<DOMAIN>-<nn> (owned by 07_business_logic.md).
- Roles and policies (owned by 08_auth_roles.md). Pre-assigned so writers line up (08 may add more, must keep these):
  ROLE-ADMIN (everything, user management), ROLE-OFFICE (job entry/release, scheduling, master data: products, cut sheets, profiles, reference data), ROLE-OPERATOR (station queues: view, start/pause/resume/complete tasks, edit own time entries, print job sheet), ROLE-VIEWER (read-only).
  AP-01 admin full access; AP-02 manage jobs (create/edit/release/cancel) = ADMIN, OFFICE; AP-03 manage master data (products, profiles, cut sheets, materials, lasers, reference) = ADMIN, OFFICE; AP-04 schedule tasks/jobs = ADMIN, OFFICE; AP-05 operate station tasks (start/pause/resume/complete, laser and other stations) = ADMIN, OFFICE, OPERATOR; AP-06 edit time entries = ADMIN, OFFICE (OPERATOR own entries only); AP-07 read everything = all roles; AP-08 manage users = ADMIN; AP-09 print job sheet = all signed-in roles except VIEWER? (08 decides).
  All roles are product decisions resting on D-03 (today everyone signs in as Admin with full access).
- Screens UI-<nn> (06), jobs JOB-<nn> / integrations EXT-<nn> (05), increments I<n> (03), open decisions OD-<artifact>-<nn> (e.g. OD-07-03), tests T-<artifact>-<nn>.
- Stack (pending 02_recommendations.md, product decision): PostgreSQL 16 database; TypeScript web app (server-rendered or SPA + REST/JSON API); object storage for container files. Write SQL for PostgreSQL.
- Large inventories go in <artifact>_appendix.md generated from the catalogs.
