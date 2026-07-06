InventoMIS — Inventory & Accounting MIS
========================================

RUNNING
-------
1. Double-click Start-InventoMIS.bat
   (starts the two InventoMIS services and opens http://localhost:5081)
2. Sign in:  username "admin", password "Admin@123"
   >>> Change this password immediately (Administration > Users > Reset password).
3. To stop, double-click Stop-InventoMIS.bat.

Nothing needs to be installed — no .NET runtime, no MySQL, no Office.

YOUR DATA
---------
Everything lives in the "data" folder next to this file:
  data\inventomis.db      the database (SQLite)
  data\keys\              login-cookie encryption keys
Back up the whole "data" folder regularly (while the app is stopped, or copy
inventomis.db together with its -wal/-shm files).

MIGRATING FROM THE OLD InventoryMIS
-----------------------------------
Run this BEFORE first use (from a command prompt in this folder), pointing at
either your old MySQL server or a .sql dump file exported from it:

  migration\InventoMIS.Migration.exe --dump "C:\path\to\inventory_dump.sql" --data-dir ".\data"

or

  migration\InventoMIS.Migration.exe --mysql "Server=localhost;Database=inventory;Uid=root;Pwd=..." --data-dir ".\data"

Afterwards review data\migration-report.txt. Migrated users all get the
password "ChangeMe@123" (override with --default-password) and must change it.

PORTS
-----
Web UI:  http://localhost:5081        API: http://localhost:5109
To change them, edit the two "set ASPNETCORE_URLS=..." lines in
Start-InventoMIS.bat (if you change the API port, also set Api__BaseUrl for
the Web host, e.g. add: set Api__BaseUrl=http://localhost:NEWPORT/ before
InventoMIS.Web.exe).

To reach the app from other computers on the network, replace "localhost"
with the machine's name or IP in ASPNETCORE_URLS and allow the ports through
Windows Firewall. For anything beyond a trusted LAN, put the app behind a
reverse proxy with HTTPS.
