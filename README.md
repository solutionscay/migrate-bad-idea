# migrate-bad-idea

A demo of migrating the FileMaker file "Bad Idea New" to a desktop client and one server. The file is a production tracker for a sheet-metal shop: jobs, a station queue for each process (Laser, Brake, Weld, Blast, Tap and Finishing), time capture, and a scheduling screen per station. The source is public: the FileMaker project is at [BluesFan44/BadIdeaSupplyCo](https://github.com/BluesFan44/BadIdeaSupplyCo), and the file and its data are public.

The repo holds the DDR objects (one text file per FileMaker object), the explorer catalogs, the migration plan in progress, the layout screenshots and the data export. The raw DDR XML, the Save-as-XML file and the `.fmp12` file are not in this repo.

![Cut Sheet Entry screen](filemaker-source/screenshots/SCR-20261209-gmtw.png)

> [!WARNING]
> **The demo has no sign-in. Do not put the server on the internet.** Each person who can reach the server port can read and change all data, and can delete it. Run the server only on a private network or behind a VPN. Sign-in and roles are [#18](https://github.com/solutionscay/migrate-bad-idea/issues/18).

## How it was made

The plan was written with the [migrate-filemaker](https://github.com/solutionscay/migrate-filemaker) skill, run by agents in Skiff. The skill takes FileMaker's Database Design Report (DDR) apart into one text file per object, reads every object, and writes the plan from what the objects say.

The run:

- 1 FileMaker file with a DDR (FileMaker 26.1.2, exported 2026-12-09).
- 402 objects: 59 scripts, 67 layouts, 30 tables, 88 table occurrences, 82 relationships, 24 value lists, 26 custom menus, 10 extended privileges and more.
- The data export was made with a generated ExecuteSQL script: 27 tables, 644 rows, 26 container files.

The plan is in progress. Nothing in it is approved yet.

## Proof of concept: the laser queue

The plan leads to a running app. `src/` holds the first slice, the laser queue (UI-07 in `migration/plan/06_ui_spec.md`): a desktop client for Windows, macOS and Linux, and one API server with a SQLite database. Several clients connect to the same server and see the same data. A change in one client shows in the others immediately.

This is a demo, not a production system. **There is no sign-in: each person who can reach the server port can use it.** Keep the server on a private network or behind a VPN.

| Project | Contents |
|---|---|
| `src/BadIdea.Contracts` | C# types that the client and the server share |
| `src/BadIdea.Server` | ASP.NET Core minimal API, SignalR, EF Core with SQLite |
| `src/BadIdea.Client` | Avalonia desktop client |
| `tests/BadIdea.Server.Tests` | Tests of the laser rules |

### Prepare

You need the .NET 10 SDK (LTS). To install it for your user only, without root:

```sh
curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0 --install-dir ~/.dotnet
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
```

Do the `export` line again in each new terminal, or add it to your shell profile.

### Run the server

```sh
dotnet run --project src/BadIdea.Server
```

This server accepts clients on the same computer only. To accept clients from other computers, add `-- --urls http://0.0.0.0:5080` to the command.

At the first start, the database is empty and the server loads the FileMaker export into it. The server prints the path of the database file when it starts (`src/BadIdea.Server/data/badidea.db` with the command above). To start again from the original data, use the reset command (see [Reset the data](#reset-the-data)).

| Setting | Environment variable | Default |
|---|---|---|
| Address and port | `Urls` | `http://localhost:5080` |
| Database file | `Database__Path` | `data/badidea.db` in the working folder |
| Add six demo jobs at the first start | `Seed__DemoQueue` | `true` |
| Add demo work in Entry and at each station at the first start | `Seed__DemoStations` | `true` |
| Time zone of the shop (an IANA id, for example `America/Chicago`) | `Shop__TimeZone` | the time zone of the server computer |

The shop's day is the date in that time zone. The server uses it for "today": the start date of a new job, the dates of the demo work, and the day that Laser Scheduling and Station Scheduling open on. A client in another time zone still opens on the shop's day. Set `Shop__TimeZone` when the server computer is not in the shop's time zone, for example in a container, which runs on UTC (`BADIDEA_TIMEZONE=America/Chicago docker compose up -d`). A name that is not a time zone stops the server at the start.

In the export, the laser step of every released job is complete, so the real laser queue is empty. For that reason the first start adds six demo jobs, 1018 to 1023. Each one repeats a real job. Select "Task Complete" in the client to see the original jobs.

The export also leaves Job Entry and some station queues without work, so the first start adds six more demo jobs (`Seed__DemoStations`):

| Job | Where | Description |
|---|---|---|
| 1024 | Job Entry, status Entry | "Demo: ready to release": click Move To Job Queue |
| 1025 to 1029 | Brake, Weld, Blast, Tap and Finishing Queue | "Demo: waiting at …": the laser is done, and the next task of each line is Ready, scheduled for today |

"Scheduled for today" is the schedule date of the task, which the station queues and Station Scheduling show. The laser demo jobs are scheduled on their laser for today, so Laser Scheduling shows them too. "Today" is the shop's day (`Shop__TimeZone`).

### Reset the data

The reset is a command on the server computer, not a button in the client: each client can reach the server, and there is no sign-in. Stop the server first, then run the server program with `reset`. It deletes the database and loads the data of the first start again: the export and the demo jobs.

```sh
dotnet run --project src/BadIdea.Server -- reset
```

| Where the server runs | Command |
|---|---|
| `dotnet run` (above) | `dotnet run --project src/BadIdea.Server -- reset` |
| Docker Compose | `docker compose stop server`, `docker compose run --rm server reset`, `docker compose start server` |
| Docker | `docker stop badidea`, `docker run --rm -v badidea-data:/data badidea-server reset`, `docker start badidea` |
| Published folder or systemd | stop the server, then `Database__Path=/path/to/badidea.db ./BadIdea.Server reset` |

If a server still uses the database, the reset stops with a message and changes nothing. Each database file has one program at a time: a second server on the same file does not start either.

**Many jobs.** To try the lists with many jobs, add `--jobs 1000`: after the first data, the reset adds generated jobs until the database has 1,000 jobs. They are at each step of the work: Entry, In Queue at the laser, at each station, and Completed. The same number always gives the same data. At 1,000 jobs, each list shows in less than 0.2 s (a test checks less than 3 s), and a list draws only the rows that you see.

```sh
dotnet run --project src/BadIdea.Server -- reset --jobs 1000
```

### Connect a client

```sh
dotnet run --project src/BadIdea.Client
```

1. At the first start, the client opens Settings. Type the server address, for example `http://192.168.1.20:5080`, and click Connect. The client keeps the address for the next start. To change it later, click the gear at the top right. "Test connection" checks an address and changes nothing.
2. Select an operator at the top right.
3. Select a job, then click Start.

Start a second client to see the live updates.

#### Client packages

The client is a desktop program, not a web app. The [Delivery workflow](.github/workflows/delivery.yml) makes a package for each system. A package contains .NET, so the computer needs no .NET installation. The workflow does not run on each push: to make packages, open the Actions tab, select **Delivery**, and click **Run workflow** (this needs write access to the repository). When the run is done, download the artifact for your system from the run page (sign in to GitHub to download):

| System | Artifact | Start |
|---|---|---|
| Windows 10 or 11, x64 | `BadIdea-Client-win-x64` | Extract the zip, open the folder, and run `BadIdea.Client.exe`. |
| macOS 12 or later, Apple silicon | `BadIdea-Client-osx-arm64` | Extract the zip and move `Bad Idea.app` to Applications. |
| Linux, x64 | `BadIdea-Client-linux-x64` | `tar -xzf BadIdea-Client-linux-x64.tar.gz`, then run `BadIdea-Client-linux-x64/BadIdea.Client`. |

The artifact is a zip that contains the package: extract it two times.

**The programs have no signature of a known developer.** The system warns before the first start. Open the program only if you downloaded it from the workflow run of this repository.

- **Windows:** SmartScreen says "Windows protected your PC". Click **More info**, then **Run anyway**.
- **macOS:** the system says that it cannot check the program. Open **System Settings > Privacy & Security**, find the message about "Bad Idea" and click **Open Anyway**. Or, in Terminal: `xattr -dr com.apple.quarantine "/Applications/Bad Idea.app"`.
- **Linux:** no warning. If the program does not start, give it the execute permission: `chmod +x BadIdea-Client-linux-x64/BadIdea.Client`.

To make a package yourself, publish the client for the target system (`win-x64`, `osx-arm64`, `linux-x64`):

```sh
dotnet publish src/BadIdea.Client -c Release -r win-x64 --self-contained -o publish/client
```

### Deploy the server

Put the server on one computer in a private network, or behind a VPN. **Never on the internet: there is no sign-in.**

With Docker Compose, from the root of this repository:

```sh
docker compose up -d --build
deploy/check-server.sh http://localhost:5080
```

[compose.yaml](compose.yaml) keeps the database in the volume `badidea-data` and has `restart: unless-stopped`: the server starts again after a crash and after a restart of the host, when the Docker service starts with the host (the default). To use a different port, set `BADIDEA_PORT`, for example `BADIDEA_PORT=5090 docker compose up -d`. To install a new version, run `docker compose up -d --build` again: the container is replaced, and the data stays in the volume.

With Docker only:

```sh
docker build -t badidea-server .
docker run -d --name badidea --restart unless-stopped -p 5080:8080 -v badidea-data:/data badidea-server
```

The image contains the seed data. The volume `/data` keeps the database. Without Docker, publish the server, copy the folder to the host and run it there:

```sh
dotnet publish src/BadIdea.Server -c Release -r linux-x64 --self-contained -o publish/server
Urls=http://0.0.0.0:5080 Database__Path=/path/to/badidea.db ./publish/server/BadIdea.Server
```

To start the published server with the host, use the systemd unit [deploy/badidea-server.service](deploy/badidea-server.service). The comments in the file tell how to install it. It runs the server as the user `badidea`, keeps the database in `/var/lib/badidea-server`, and starts the server again after a crash.

Run only one server process for each database file. Open the port in the firewall of the host, then check `http://<host>:5080/health`, or run `deploy/check-server.sh http://<host>:5080` (it needs `curl` and `jq`). If you put a reverse proxy in front of the server for HTTPS, it must permit WebSockets.

### Limits of the demo

This is a proof of concept, not a production system. These parts are not in it; each one is an issue with the label `help wanted`:

- No sign-in, no roles and no station devices: [#18](https://github.com/solutionscay/migrate-bad-idea/issues/18).
- No screens for the reference data and the workflow tables: [#19](https://github.com/solutionscay/migrate-bad-idea/issues/19).
- No audit log, and no safe retry of a command: [#20](https://github.com/solutionscay/migrate-bad-idea/issues/20).
- No HTTPS, backup, updates or monitoring of the server: [#21](https://github.com/solutionscay/migrate-bad-idea/issues/21).
- No migration of real data and no cutover from FileMaker: the demo uses the test data of the export: [#22](https://github.com/solutionscay/migrate-bad-idea/issues/22).
- No tests with a keyboard only, a screen reader or a touch screen: [#23](https://github.com/solutionscay/migrate-bad-idea/issues/23).
- The client packages have no signature of a known developer (see [Client packages](#client-packages)).

### Run the tests

```sh
dotnet test
```
