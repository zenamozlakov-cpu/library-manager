#!/bin/bash
set -euo pipefail

# Applies the checked-in EF Core migration to the selected database.
# The connection string must be supplied externally; no credentials are stored here.
if [[ -z "${LIBRARY_MIGRATION_CONNECTION:-${LIBRARY_DB_CONNECTION:-}}" ]]; then
  echo "Set LIBRARY_MIGRATION_CONNECTION (or LIBRARY_DB_CONNECTION) before running migrations." >&2
  exit 1
fi

dotnet tool restore
dotnet ef database update \
  --project src/LibraryManager.Infrastructure/LibraryManager.Infrastructure.csproj \
  --startup-project src/LibraryManager.App/LibraryManager.App.csproj
