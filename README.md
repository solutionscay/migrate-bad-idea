# migrate-bad-idea

A demo of migrating the FileMaker file "Bad Idea New" to one web app. The file is a production tracker for a sheet-metal shop: jobs, a station queue for each process (Laser, Brake, Weld, Blast, Tap and Finishing), time capture, and a scheduling screen per station. The source is public: the FileMaker project is at [BluesFan44/BadIdeaSupplyCo](https://github.com/BluesFan44/BadIdeaSupplyCo), and the file and its data are public.

The repo holds the DDR objects (one text file per FileMaker object), the explorer catalogs, the migration plan in progress, the layout screenshots and the data export. The raw DDR XML, the Save-as-XML file and the `.fmp12` file are not in this repo.

![Cut Sheet Entry screen](filemaker-source/screenshots/SCR-20261209-gmtw.png)

## How it was made

The plan was written with the [migrate-filemaker](https://github.com/solutionscay/migrate-filemaker) skill, run by agents in Skiff. The skill takes FileMaker's Database Design Report (DDR) apart into one text file per object, reads every object, and writes the plan from what the objects say.

The run:

- 1 FileMaker file with a DDR (FileMaker 26.1.2, exported 2026-12-09).
- 402 objects: 59 scripts, 67 layouts, 30 tables, 88 table occurrences, 82 relationships, 24 value lists, 26 custom menus, 10 extended privileges and more.
- The data export was made with a generated ExecuteSQL script: 27 tables, 644 rows, 26 container files.

The plan is in progress. Nothing in it is approved yet.
