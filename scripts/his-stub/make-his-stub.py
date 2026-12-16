#!/usr/bin/env python3
"""
A stand-in HIS for local testing of the HIS sync (docker compose): writes a SQL script that creates

  - HisGroup with STP_Project: one row per sample hospital, with its connection string;
  - HisHosp_<ProjectId> per hospital, with the four report procedures (dbo.KPI_Admissions, dbo.KPI_Approvals,
    dbo.KPI_Cancellations, dbo.KPI_Ssi @FromDate, @ToDate) returning the sample weeks' rows with the export's
    columns, in its order (the procedure output contract);
  - a read-only login his_reader (EXECUTE on the procedures).

The rows come from samples/<hospital>/week-*/ (the files an upload takes). Dates in the CSV files come back as
datetime, as from HIS; the SSI report is returned without its header row, as its export.

  python3 scripts/his-stub/make-his-stub.py <his_reader password> > his-stub.sql
  (scripts/his-stub/load.sh runs it against the compose SQL Server.)
Needs openpyxl.
"""
import csv
import datetime as dt
import pathlib
import re
import sys

import openpyxl

ROOT = pathlib.Path(__file__).resolve().parents[2]
SAMPLES = ROOT / "samples"
PROJECTS = {"al-rayan": (101, "AR01", "Al Rayan Hospital"), "al-sahafa": (102, "AS01", "Al Sahafa Hospital"), "al-suwaidi": (103, "SW01", "Al Suwaidi Hospital")}
KINDS = ["admissions", "approvals", "cancellations", "ssi"]
PROCS = {"admissions": "KPI_Admissions", "approvals": "KPI_Approvals", "cancellations": "KPI_Cancellations", "ssi": "KPI_Ssi"}
DATE = re.compile(r"^\d{4}-\d{2}-\d{2}([ T]\d{2}:\d{2}(:\d{2})?)?$")


def sql_text(s: str) -> str:
    return "N'" + s.replace("'", "''") + "'"


def literal(v) -> str:
    if v is None:
        return "NULL"
    if isinstance(v, bool):
        return f"CAST({int(v)} AS bit)"
    if isinstance(v, dt.datetime):
        return f"CAST('{v.isoformat(timespec='seconds')}' AS datetime2(0))"
    if isinstance(v, dt.date):
        return f"CAST('{v.isoformat()}' AS date)"
    if isinstance(v, dt.time):
        return f"CAST('{v.isoformat(timespec='seconds')}' AS time(0))"
    if isinstance(v, int):
        return f"CAST({v} AS bigint)"
    if isinstance(v, float):
        return f"CAST({repr(v)} AS float)"
    s = str(v)
    if DATE.match(s.strip()):
        return f"CAST('{s.strip().replace(' ', 'T')}' AS datetime2(0))"
    return "NULL" if s == "" else sql_text(s)


def columns(header):
    cols = []
    for i, h in enumerate(header):
        name = (str(h).strip() if h is not None else "") or f"Column{i + 1}"
        if any(c.lower() == name.lower() for c in cols):
            name = f"{name} ({i + 1})"
        cols.append(name[:128])
    return cols


def read(kind, path: pathlib.Path):
    """The report's result sets: [(columns, rows)]."""
    if path.suffix == ".csv":
        with path.open(encoding="utf-8-sig", newline="") as f:
            rows = list(csv.reader(f))
        header, data = rows[0], [r for r in rows[1:] if any(c.strip() for c in r)]
        width = len(header)
        return [(columns(header), [(r + [""] * width)[:width] for r in data])]
    wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
    ws = max(wb.worksheets, key=lambda w: w.max_row or 0)
    rows = [list(r) for r in ws.iter_rows(values_only=True)]
    width = max(len(r) for r in rows)
    if kind == "ssi":
        # No header row; only the cases (a surgery date in column B).
        data = [(r + [None] * width)[:width] for r in rows if len(r) > 1 and isinstance(r[1], dt.datetime)]
        return [([f"C{i + 1}" for i in range(width)], data)]
    return [(columns(rows[0]), [(r + [None] * width)[:width] for r in rows[1:]])]


def main():
    password = sys.argv[1] if len(sys.argv) > 1 else "HisReader_2026!"
    out = sys.stdout
    w = out.write
    w("SET NOCOUNT ON;\nGO\n")
    w(f"IF SUSER_ID('his_reader') IS NULL CREATE LOGIN his_reader WITH PASSWORD = {sql_text(password)}, CHECK_POLICY = OFF;\nGO\n")
    w("IF DB_ID('HisGroup') IS NULL CREATE DATABASE HisGroup;\nGO\nUSE HisGroup;\nGO\n")
    w("IF OBJECT_ID('dbo.STP_Project') IS NULL CREATE TABLE dbo.STP_Project (ProjectId int PRIMARY KEY, SetupId nvarchar(20), ProjectName nvarchar(100), ConnectionString nvarchar(400));\nGO\n")
    w("DELETE FROM dbo.STP_Project;\n")
    for slug, (pid, setup, name) in PROJECTS.items():
        cs = f"Server=kpi-sql;Database=HisHosp_{pid};User Id=his_reader;Password={password};TrustServerCertificate=True"
        w(f"INSERT INTO dbo.STP_Project VALUES ({pid}, {sql_text(setup)}, {sql_text(name)}, {sql_text(cs)});\n")
    w("IF USER_ID('his_reader') IS NULL CREATE USER his_reader FOR LOGIN his_reader;\nALTER ROLE db_datareader ADD MEMBER his_reader;\nGO\n")

    for slug, (pid, _, _) in PROJECTS.items():
        folder = SAMPLES / slug
        if not folder.is_dir():
            continue
        db = f"HisHosp_{pid}"
        w(f"IF DB_ID('{db}') IS NULL CREATE DATABASE {db};\nGO\nUSE {db};\nGO\n")
        w("IF USER_ID('his_reader') IS NULL CREATE USER his_reader FOR LOGIN his_reader;\nGO\n")
        weeks = sorted(d for d in folder.iterdir() if d.is_dir() and d.name.startswith("week-"))
        tables = {}  # (kind, set) -> columns
        inserts = []
        for d in weeks:
            files = sorted(f for f in d.iterdir() if f.is_file())
            sets_by_kind = {k: read(k, f) for k, f in zip(KINDS, files)}
            # The week: the Sunday of most admission requests (a few are dated the week before).
            cols, rows = sets_by_kind["admissions"][0]
            i = [c.lower() for c in cols].index("admissionrequestdate")
            sundays = []
            for r in rows:
                if str(r[i]).strip():
                    d0 = dt.date.fromisoformat(str(r[i]).strip()[:10])
                    sundays.append(d0 - dt.timedelta(days=(d0.weekday() + 1) % 7))
            sunday = max(set(sundays), key=sundays.count)
            for kind, sets in sets_by_kind.items():
                for n, (cols, rows) in enumerate(sets):
                    key = (kind, n)
                    if key not in tables:
                        tables[key] = cols
                    elif tables[key] != cols:
                        # Weeks of one export always have the same columns.
                        raise SystemExit(f"{slug} {d.name} {kind}: columns differ from the earlier weeks")
                    inserts.append((key, sunday, rows))
        for (kind, n), cols in tables.items():
            t = f"dbo.stub_{kind}_{n}"
            w(f"IF OBJECT_ID('{t}') IS NOT NULL DROP TABLE {t};\n")
            w(f"CREATE TABLE {t} (WeekStart date NOT NULL, RowNo int NOT NULL, " + ", ".join(f"[{c.replace(']', ']]')}] sql_variant NULL" for c in cols) + ");\nGO\n")
        for (kind, n), sunday, rows in inserts:
            t = f"dbo.stub_{kind}_{n}"
            for start in range(0, len(rows), 500):
                chunk = rows[start:start + 500]
                w(f"INSERT INTO {t} VALUES\n" + ",\n".join(
                    f"('{sunday.isoformat()}', {start + j + 1}, " + ", ".join(literal(v) for v in r) + ")" for j, r in enumerate(chunk)) + ";\n")
            w("GO\n")
        for kind in KINDS:
            sets = sorted(n for (k, n) in tables if k == kind)
            body = "\n".join(
                f"    SELECT {', '.join('[' + c.replace(']', ']]') + ']' for c in tables[(kind, n)])} FROM dbo.stub_{kind}_{n}"
                f" WHERE WeekStart = @FromDate ORDER BY RowNo;" for n in sets)
            w(f"CREATE OR ALTER PROCEDURE dbo.{PROCS[kind]} @FromDate date, @ToDate date AS\nBEGIN\n    SET NOCOUNT ON;\n{body}\nEND;\nGO\n")
            w(f"GRANT EXECUTE ON dbo.{PROCS[kind]} TO his_reader;\nGO\n")


if __name__ == "__main__":
    main()
