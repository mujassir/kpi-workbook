# kpi-workbook
Weekly WDS KPI dashboards from three hospital exports, with trends and Excel output

## Deploying

- Docker: `docker compose up -d --build`, then open http://localhost:5240.
- Windows IIS: `./scripts/publish-iis.sh` builds `publish/kpi-workbook-iis.zip`. See [docs/iis.md](docs/iis.md).
