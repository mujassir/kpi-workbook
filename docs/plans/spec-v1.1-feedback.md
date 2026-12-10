# Customer feedback: DDS KPI specification v1.1

Sources: customer email (spec v1.1, `ORT001_DDS_VIDA_KPI_Specification_YAS_v1.1.xlsx`), sample SSI export (`SSI NOV 15 TO DEC 5.xls`), meeting notes.

## What the SSI sample shows (affects issues 2–4)

- One sheet, 989 rows, **no header row**: columns must be mapped by position (45 columns). Kingsoft-saved BIFF `.xls`; ExcelDataReader reads it.
- Covers **3 reporting weeks** (15 Nov – 5 Dec, Surgery Date in column B as an Excel date). One upload must be filtered to the week, and could serve neighbouring weeks too.
- No hospital column: assume one SSI file per hospital.
- Column guesses to confirm with the customer:

| Col | Guess | Evidence |
|---|---|---|
| A | SSI record ID | unique, sequential |
| B | Surgery Date | Excel date, 21 days |
| C | Patient ID (MRN) | |
| D | AdmissionNo (?) | `2026030552`, same shape as AdmissionNo in the admissions file; 24 repeats (multi-procedure) |
| E | OTReservationID (?) | 6 digits, 22 repeats |
| F | OR room number | 0–10 (one 20), 84 blank |
| G / H | Procedure code / name | |
| I | Specialty | `ENT REGULAR`, `UROSURGERY`… not the list A clinic names |
| J | Status | `Hold` 985, `Deleted` 5 |
| K / L | Wound class / ASA | |
| N | 0/1 flag (11 ones) — emergency? | |
| O / Q | Surgeon / anaesthetist | |
| V–Y | Times HHMM + HH:MM, always filled | scheduled start / end? |
| Z | Y − W as a day fraction | booked duration? |
| AA–AD | 4 times HHMM, sometimes blank | room in · room out · op start · op end? (AA < AC < AD < AB) |

- **Not in the file:** case origin (OPD / ER), clinic list A name, anaesthesia start/end (unless AA/AB are anaesthesia), reservation start as a date-time.

---

## Issues

Order: 1, 5 and 6 have no dependencies. 2 comes before 3 and 4. 6 comes before 7. 8 needs a sample file.

### 1. Remove A1 Surgical clinic conversion rate
Labels: `enhancement` · Size: S

The customer asked to drop A1 from the dashboard (spec v1.1 no longer has it).

- Remove A1 from `KpiCatalog.All`, the calculator (`KpiCalculator.cs` ~234), the B1 per-clinic conversion table (`KpiOpd.Conversion`) and the OPD consultations entry on the week (`KpiWeekEntries.OpdConsultations`).
- Remove A1 from `defaults.json` targets, the settings target list and the settings import.
- Remove it from the dashboards, group view, trends and Excel export (`web/src/app/features/*`, `KpiExcelExport.cs`).
- Existing weeks: stored values for A1 drop out on recalculation; stored targets for A1 are ignored or deleted by `SchemaUpgrade`.
- Update tests (`ReferenceWeekTests`, `SampleWeeksTests`).

Done when no screen, export or API result shows A1 and all tests pass.

### 2. Import the SSI report as the 4th file of a week
Labels: `enhancement` · Size: L · Blocks: 3, 4

- **Detection:** recognise the SSI export in `KpiService.Detect` with no header row (for example 45 columns, an Excel date in B, `Hold`/`Deleted` in J, HHMM times in V–AD). Also accept a version with headers if Vida3 adds them later.
- **Column map:** keep the position → field map in one place (code constant first; move it to a setting if hospitals' exports differ). Confirm the column meanings with the customer first (table above).
- **Storage:** new `KpiSsiRow` entity (week id, row no, case id, surgery date, room, specialty, surgeon, procedure, status, times, booked duration, admission no, reservation id). Add `SsiFile` / `SsiRows` on `KpiWeek`; schema upgrade.
- **Filters:** keep Surgery Date inside the reporting week (Sunday–Saturday); drop `Deleted`; one case = one validated case ID (decide: column A, or D+procedure); build date-times from Surgery Date + HHMM, adding a day when a time is earlier than the one before it.
- **Checks panel:** SSI file present, rows outside the week, deleted rows, duplicates, rows missing times. Flag missing fields; never estimate (spec v1.1, Rules & Lists).
- **New week UI** (`weeks.ts`): a 4th file slot, row count, replace / remove. Decide whether SSI is required or optional; with no SSI file the SSI KPIs show N/A.
- One file covering several weeks: either keep only the week's rows, or offer to attach the same file to the other weeks it covers.
- Sample SSI files under `samples/<hospital>/` (anonymised, via `scripts/make-samples.py`) and detection tests in `DetectTests`.

Done when an SSI file can be added to a week, is stored filtered to that week, and its checks show on the week.

### 3. Calculate surgical volume and the intra-op KPIs from the SSI report
Labels: `enhancement` · Size: L · Depends on: 2

Spec v1.1: C1–C14 and the A6 denominator use the SSI report for the same reporting week.

- C1 Surgical volume: unique performed SSI cases in the week.
- C2–C6 (room time, operation, preparation, exit, turnover), C7–C11 (on-time starts, delay, late entry, booked-duration accuracy), C13 utilisation: switch the case source from the admissions file to SSI rows. Reservation start/duration come from the SSI scheduled times (to confirm, issue 2).
- C14 Anaesthesia duration: from SSI anaesthesia start/end if the export has them; otherwise N/A (spec: do not substitute). Remove the manual anaesthesia entry once SSI supplies it.
- A6 Same-day cancellation rate and D6 No-show: denominator = SSI performed cases + same-day cancellations. Remove the typed "cases performed" field (`ElectiveCasesPerformed`) or keep it only as an override.
- C13 OR rooms: SSI rooms are numbers (0–10); hospital settings hold OR room names. Add a room mapping or switch settings to SSI room numbers; exclude LDR / non-OR rooms.
- Clinic breakdowns: SSI has specialties (`ENT REGULAR`, `UROSURGERY`), not list A names. Add a specialty → clinic mapping, or break down by SSI specialty. Spec scope is "all OR rooms", with clinic as a breakdown only.
- New KPI C12 Out-of-hours cases % (in spec v1.1, not in the app): Room In outside the session hours ÷ performed cases.
- Update KPI method/source text in `KpiCatalog`, the Excel export, and reference tests with expected values from the SSI sample.

Done when the C KPIs and C1 on every dashboard come from the SSI file of the week, and show N/A with a check when there is none.

### 4. New KPI A9: Percentage of elective cases
Labels: `enhancement` · Size: M · Depends on: 2

Customer: (performed cases originating from OPD ÷ all performed cases) × 100, from the SSI report.

- The SSI sample has no OPD/ER origin column. Options: (a) Vida3 adds an origin column to the SSI export; (b) join SSI cases to the admissions file (AdmissionNo / OTReservationID → `Admitted From ER`); (c) treat column N as an emergency flag. Confirm with the customer; (b) is possible today. Cases with no match are flagged and counted in a check, not guessed.
- Add A9 to `KpiCatalog` (group A, %, rate, no direction or higher better: confirm), a baseline/target row, dashboards, trends, group view and Excel export.
- Breakdown by clinic/specialty. N/A when there are no performed cases.

Done when A9 shows on every dashboard with n, and unmatched cases are listed in the checks.

### 5. Cancellation form: read dates written DD/MM or MM/DD
Labels: `bug` · Size: M

Today `KpiFileReader.Date` reads text day-first only, and real Excel dates as they are stored.

The date format is used only to validate and import the cancellation file. Dates are stored already normalised, so nothing after import depends on the format.

**Out of scope:** the rest of the application keeps its date format as is (DD/MM/YYYY on screens, dashboards and Excel export). The import choice only says how to read the source file.

- **Default DD/MM/YYYY.** Cancellation form dates are read day-first unless the user picks otherwise.
- **Choose the format on import.** On New week (and when replacing the cancellation file on a week), the cancellation file row shows a date format choice: DD/MM/YYYY (selected) or MM/DD/YYYY.
- **Validate before saving.** The inspect step shows how the dates read with the chosen format: first / last date, how many fall in the reporting week, how many are ambiguous or unreadable. Switching the format updates this before saving.
  - If the file has dates that only make sense the other way (e.g. 11/25/2026 under DD/MM), show a warning suggesting MM/DD. Never switch on its own.
- **Import.** Each date is parsed with the chosen format, normalised to a date (time stripped) and stored as a date. The format itself is not stored; to change it, re-import the file.
- Ambiguous dates (both parts ≤ 12) use the chosen format. Dates that fit neither format, or contradict the chosen format, are flagged in the checks and listed on the cancellation table. Never guessed.
- Real Excel date cells typed in the other locale (month and day swapped) are flagged where possible: outside the reporting week, but inside it when swapped.
- Same parsing for the scheduled surgery date if the form carries one (spec A6 step 1).
- Tests for both formats, ambiguous and invalid values.

Done when a form written MM/DD, imported with MM/DD chosen, gives the same A6 as the same form written DD/MM imported with the default, with ambiguous dates flagged.

### 6. Let users add and edit rejection categories
Labels: `enhancement` · Size: M · Blocks: 7

Categories are fixed today (`KpiCatalog.RejectionCategories`: Policy, Medical, Technical, Unclassified).

- Store categories (new `KpiCategory` table, kind = rejection), seeded with Policy / Medical / Technical. Unclassified stays built in.
- Settings > Rejection mapping: add, rename, reorder and delete categories. Rename updates the rules that use it; delete asks where their rules go.
- Rule editor picks from the stored categories. Categories from the Approval Desk sheet 2 that are not in the list: map them by name (case-insensitive) or show them as new categories.
- B4 split, the rejection list, Excel export and settings import use the stored categories.
- Group admins only, like the rules today.

Done when a new category can be created, used in a rule, and appears in the B4 split on the dashboards.

### 7. Cancellation reason mapping, like the rejection mapping
Labels: `enhancement` · Size: M · Depends on: 6

Today the reason must exactly match one of the 5 form reasons (`KpiCatalog.CancellationReasons`).

- Cancellation categories stored like issue 6 (kind = cancellation). Seed: the form's 5 reasons, or the spec's B7 list (No show · Insurance not approved · Patient not fit · Equipment / OR issue · Surgeon unavailable · Other): confirm with the customer.
- Mark one category as "no-show" for D6.
- Phrase → category rules matched against the "Cancellation reason" and "(Specify Reason)" columns, same matching as rejection rules (case, spaces, invisible characters ignored, first match wins). Exact reason match first, then rules, else Other/Unclassified.
- Settings > Cancellation mapping screen (copy of the rejection mapping screen), with a test box showing which category a text gets.
- B7 split and the cancellation table show the category and the rule that matched.

Done when free-text cancellation reasons land in a category through the mapping and B7 always adds up to A6.

### 8. Import past weeks from one compiled workbook
Labels: `enhancement` · Size: L · Needs: a sample of the compiled file

So trends, week-on-week comparison and 4-week rolling values have history from before the app was in use.

- Get a sample of the compiled file (the WDS / ORT002 workbook with many weeks, or a single sheet of weekly KPI values per hospital) and agree the layout.
- Reader: one row/column per week; week start, hospital, and each KPI value (plus numerator / denominator where the file has them, so group totals and rolling values can be combined).
- Store as "imported" weeks: KPI values only, no source rows; not recalculated; marked as imported on the dashboard and week list; can be replaced by a real week for the same dates.
- Preview before saving: weeks found, KPIs matched, weeks that already exist (skip or overwrite).
- Trends, comparison and the group view use imported weeks; Excel export marks them.
- Today `Detect` rejects any file with a KPI Ref tab; route that file to this import instead.

Done when a compiled file can be previewed and imported, and its weeks show on trends next to calculated weeks.

---

## Questions for the customer

1. SSI column headers: can Vida3 export with a header row? If not, confirm the column meanings in the table above.
2. Case origin for A9: is there an OPD/ER field in SSI, or should we match SSI cases to the admissions file? Is OPD origin a fair stand-in for elective?
3. Anaesthesia start/end: which SSI columns, if any?
4. Is the SSI report per hospital? Which value is the unique case ID?
5. OR rooms: SSI room numbers vs the room names in the hospital settings; which rooms are LDR / non-OR?
6. Cancellation categories: the form's 5 reasons or the spec's B7 list?
7. Compiled past-week file: please send a sample.
