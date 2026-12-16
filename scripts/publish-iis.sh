#!/usr/bin/env bash
# Builds the IIS package: the Angular app and the API in one folder, plus a zip to copy to the server.
#   publish/iis/                  the site folder
#   publish/kpi-workbook-iis.zip  the same, zipped
#   publish/kpi-sync-iis.zip      the HIS sync service (its own site)
# Framework-dependent win-x64: the server needs the ASP.NET Core 8 Hosting Bundle. See docs/iis.md.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/publish/iis"
zip="$root/publish/kpi-workbook-iis.zip"
api="$root/src/KpiWorkbook.Api"

# The web app builds in node:24-alpine, as in the Dockerfile. WEB_BUILD=local uses this machine's Node instead.
echo "== Web app"
rm -rf "$api/wwwroot"
if [ "${WEB_BUILD:-docker}" = local ]; then
  cd "$root/web"
  [ -d node_modules ] || npm ci --no-audit --no-fund
  npx ng build   # writes to src/KpiWorkbook.Api/wwwroot (angular.json)
else
  # Anonymous volumes keep the container's node_modules apart from this machine's.
  docker run --rm -v "$root:/src" -v /src/web/node_modules -v /src/web/.angular -w /src/web node:24-alpine \
    sh -c "npm ci --no-audit --no-fund && npx ng build"
fi
[ -f "$api/wwwroot/index.html" ] || { echo "The web build made no index.html" >&2; exit 1; }

echo "== API"
rm -rf "$out" "$zip"
dotnet publish "$api/KpiWorkbook.Api.csproj" -c Release -r win-x64 --self-contained false -o "$out"

# Never ship local data (patient data) or dev settings.
rm -rf "$out/data" "$out/appsettings.Development.json"
mkdir -p "$out/logs"

echo "== Zip"
cd "$out"
zip -qr "$zip" . -x '.DS_Store'
echo "Done: $zip ($(du -h "$zip" | cut -f1))"

# The HIS sync service: a second IIS site (AlwaysRunning, preload). See docs/iis.md, "HIS sync service".
echo "== HIS sync service"
sync_out="$root/publish/iis-sync"
sync_zip="$root/publish/kpi-sync-iis.zip"
rm -rf "$sync_out" "$sync_zip"
dotnet publish "$root/src/KpiWorkbook.Sync/KpiWorkbook.Sync.csproj" -c Release -r win-x64 --self-contained false -o "$sync_out"
rm -f "$sync_out/appsettings.Development.json"
mkdir -p "$sync_out/logs"
cd "$sync_out"
zip -qr "$sync_zip" . -x '.DS_Store'
echo "Done: $sync_zip ($(du -h "$sync_zip" | cut -f1))"
