# Deploying InventoMIS

## Building the distribution

From the solution root:

```powershell
.\publish.ps1                    # -> .\publish\ for win-x64 (~360 MB)
.\publish.ps1 -OutputDir C:\out -Runtime win-x64
```

The script produces one **self-contained** folder — the target machine needs **no .NET
runtime, no MySQL, no Office** (project constraint, replacing legacy L-14 dependencies):

```
publish\
├── api\                  InventoMIS.Api.exe  (self-contained)
├── web\                  InventoMIS.Web.exe  (self-contained)
├── migration\            InventoMIS.Migration.exe (one-time legacy import, docs/migration.md)
├── data\                 created empty; inventomis.db + cookie keys live here at runtime
├── Start-InventoMIS.bat  starts both hosts, opens http://localhost:5081
├── Stop-InventoMIS.bat
└── README.txt            end-user instructions (run, backup, migrate, ports)
```

Ship the whole folder (copy/zip). On the target machine: run the migration once if there is
legacy data, then `Start-InventoMIS.bat`.

## How the pieces fit

- Both hosts resolve `Data:Directory` = `../data` relative to their own folder, so they share
  `publish\data\inventomis.db` (WAL mode) and the Data Protection key ring in
  `publish\data\keys` — which is what lets the API accept the Web host's auth cookie.
- Ports default to 5081 (web) / 5109 (api), set via `ASPNETCORE_URLS` in the launcher; the
  Web host's `Api:BaseUrl` defaults to the API port and can be overridden with the
  `Api__BaseUrl` environment variable.
- First run migrates + seeds the database automatically (admin / Admin@123 — change it).

## Verified

The published output (not the dev build) was started via the launcher's exact commands and
checked end-to-end: API health, login, authenticated dashboard, cookie-authenticated API call,
PDF report export, and database + keys created in `publish\data`. The bundled migration exe
runs standalone.

## Security notes for production use

- Change the admin password immediately; migrated users share a default password.
- The default binding is localhost-only. For LAN use, bind to the machine address and open
  the firewall ports. Anything beyond a trusted LAN should sit behind a reverse proxy that
  terminates HTTPS.
