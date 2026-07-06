# Builds the self-contained InventoMIS distribution folder (zero prerequisites on the target
# machine: no .NET runtime, no MySQL, no Office). PowerShell 5.1 compatible.
#
#   .\publish.ps1                    -> .\publish\  (win-x64)
#   .\publish.ps1 -OutputDir C:\out -Runtime win-x64
param(
    [string]$OutputDir = "publish",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

if (Test-Path $OutputDir) {
    Remove-Item -Recurse -Force $OutputDir
}

$projects = @(
    @{ Name = "InventoMIS.Api";       Folder = "api" },
    @{ Name = "InventoMIS.Web";       Folder = "web" },
    @{ Name = "InventoMIS.Migration"; Folder = "migration" }
)

foreach ($project in $projects) {
    Write-Host "Publishing $($project.Name) -> $OutputDir\$($project.Folder)" -ForegroundColor Cyan
    dotnet publish $project.Name -c Release -r $Runtime --self-contained true `
        -o (Join-Path $OutputDir $project.Folder) --nologo -v quiet
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $($project.Name)."
    }
}

# Launcher, docs, and the (initially empty) data folder.
Copy-Item deploy\Start-InventoMIS.bat $OutputDir
Copy-Item deploy\Stop-InventoMIS.bat $OutputDir
Copy-Item deploy\README.txt $OutputDir
New-Item -ItemType Directory -Force (Join-Path $OutputDir "data") | Out-Null

$size = [math]::Round((Get-ChildItem $OutputDir -Recurse | Measure-Object Length -Sum).Sum / 1MB, 0)
Write-Host "Done: $OutputDir ($size MB). Ship the whole folder; run Start-InventoMIS.bat." -ForegroundColor Green
