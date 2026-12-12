# FileMaker migration analysis: Bad Idea New

Output of the `migrate-filemaker` skill, run on the DDR in `filemaker-source/ddr/` (FileMaker 26.1.2, 2026-12-09).

- `plan/`: the migration plan. Start with `00_app_summary.md`, then `01_discovery_answers.md` (open questions) and `09_audit.md` (gaps). The artifacts go from `02_recommendations.md` to `08_auth_roles.md`.
- `explorers/`: one classification CSV row per FileMaker object, in 8 catalogs (`catalog.json` + `csv/`).
- `objects/`: **in git.** The DDR is split into one text file per object (verbatim client data). The repository is public, and the source and its data are public, so the objects are tracked. To rebuild it:
  `python3 <skill>/scripts/explode_ddr.py filemaker-source/ddr migration/objects`
  The plan cites object files as `objects/<path>`, relative to this folder.

Check coverage with:
`python3 <skill>/scripts/catalog_contract.py verify --catalog migration/explorers/<name>/catalog.json --csv-root migration/explorers/<name>/csv`
