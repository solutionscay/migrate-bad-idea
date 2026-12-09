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

At the first start, the database is empty and the server loads the FileMaker export into it. The server prints the path of the database file when it starts (`src/BadIdea.Server/data/badidea.db` with the command above). To start again from the original data, stop the server and delete that `data` folder.

| Setting | Environment variable | Default |
|---|---|---|
| Address and port | `Urls` | `http://localhost:5080` |
| Database file | `Database__Path` | `data/badidea.db` in the working folder |
| Add six demo jobs at the first start | `Seed__DemoQueue` | `true` |

In the export, the laser step of every released job is complete, so the real laser queue is empty. For that reason the first start adds six demo jobs, 1018 to 1023. Each one repeats a real job. Select "Task Complete" in the client to see the original jobs.

### Connect a client

```sh
dotnet run --project src/BadIdea.Client
```

1. At the first start, the client opens Settings. Type the server address, for example `http://192.168.1.20:5080`, and click Connect. The client keeps the address for the next start. To change it later, click the gear at the top right. "Test connection" checks an address and changes nothing.
2. Select an operator at the top right.
3. Select a job, then click Start.

Start a second client to see the live updates. To make a client that needs no .NET installation, publish it for the target system (`win-x64`, `osx-arm64`, `linux-x64`):

```sh
dotnet publish src/BadIdea.Client -c Release -r win-x64 --self-contained -o publish/client
```

### Deploy the server

With Docker, from the root of this repository:

```sh
docker build -t badidea-server .
docker run -d --name badidea -p 5080:8080 -v badidea-data:/data badidea-server
```

The image contains the seed data. The volume `/data` keeps the database. Without Docker, publish the server, copy the folder to the host and run it there:

```sh
dotnet publish src/BadIdea.Server -c Release -r linux-x64 --self-contained -o publish/server
Urls=http://0.0.0.0:5080 Database__Path=/path/to/badidea.db ./publish/server/BadIdea.Server
```

Run only one server process for each database file. Open the port in the firewall of the host, then check `http://<host>:5080/health`. If you put a reverse proxy in front of the server for HTTPS, it must permit WebSockets.

### Run the tests

```sh
dotnet test
```
