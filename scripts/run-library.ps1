param(
    [string]$EnvironmentFile = ".env.local",
    [switch]$LoadSampleData
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$envPath = if ([System.IO.Path]::IsPathRooted($EnvironmentFile)) { $EnvironmentFile } else { Join-Path $root $EnvironmentFile }

if (-not (Test-Path -LiteralPath $envPath)) {
    throw "Configuration file not found: $envPath. Copy .env.example to .env.local and fill in the two passwords."
}

$values = @{}
foreach ($line in Get-Content -LiteralPath $envPath) {
    if ($line -match '^\s*#' -or [string]::IsNullOrWhiteSpace($line)) { continue }
    if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') {
        $values[$matches[1]] = $matches[2].Trim().Trim('"').Trim("'")
    }
}

foreach ($key in @('POSTGRES_ADMIN_PASSWORD', 'LIBRARY_APP_PASSWORD')) {
    if ([string]::IsNullOrWhiteSpace($values[$key])) { throw "Required setting $key is missing from $envPath." }
}

$env:POSTGRES_ADMIN_PASSWORD = $values['POSTGRES_ADMIN_PASSWORD']
$env:LIBRARY_APP_PASSWORD = $values['LIBRARY_APP_PASSWORD']
$env:LIBRARY_MIGRATION_CONNECTION = "Host=localhost;Port=5432;Database=library_manager;Username=library_admin;Password=$($env:POSTGRES_ADMIN_PASSWORD)"
$env:LIBRARY_DB_CONNECTION = "Host=localhost;Port=5432;Database=library_manager;Username=library_app;Password=$($env:LIBRARY_APP_PASSWORD)"

Push-Location $root
try {
    docker compose up -d --wait
    dotnet tool restore
    dotnet ef database update --project src/LibraryManager.Infrastructure/LibraryManager.Infrastructure.csproj --startup-project src/LibraryManager.App/LibraryManager.App.csproj
    if ($LoadSampleData) {
        psql $env:LIBRARY_DB_CONNECTION --set=ON_ERROR_STOP=1 --file=database/sample-data.sql
    }
    dotnet run --project src/LibraryManager.App/LibraryManager.App.csproj
}
finally {
    Pop-Location
}
