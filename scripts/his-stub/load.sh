#!/usr/bin/env bash
# Loads the stand-in HIS (make-his-stub.py) into the compose SQL Server (service kpi-sql), for local testing of the HIS sync.
#   scripts/his-stub/load.sh
# Uses KPI_SQL_PASSWORD and HIS_READER_PASSWORD from the environment or .env (the same defaults as docker-compose.yml).
set -euo pipefail
cd "$(dirname "$0")/../.."
[ -f .env ] && set -a && . ./.env && set +a
SA="${KPI_SQL_PASSWORD:-KpiLocal_Sql2026!}"
READER="${HIS_READER_PASSWORD:-HisReader_2026!}"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
python3 scripts/his-stub/make-his-stub.py "$READER" > "$tmp/his-stub.sql"
docker compose cp "$tmp/his-stub.sql" kpi-sql:/tmp/his-stub.sql
docker compose exec -T kpi-sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -b -i /tmp/his-stub.sql
docker compose exec -T -u root kpi-sql rm -f /tmp/his-stub.sql || true
echo "Stub HIS loaded: HisGroup.dbo.STP_Project lists ProjectIds 101 (al-rayan), 102 (al-sahafa), 103 (al-suwaidi)."
