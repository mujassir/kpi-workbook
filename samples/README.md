# Sample input files

The four weekly input files for each hospital, for 4 weeks (8 Nov – 5 Dec 2026):

| Hospital | Folder |
|---|---|
| Al Suwaidi | `al-suwaidi/` |
| Al Rayan | `al-rayan/` |
| Al Sahafa | `al-sahafa/` |

Each hospital folder also holds `surgeon-roster-<hospital>.xlsx`: its surgeons, for **Settings › Import Setting**.
Each week folder holds:

1. `1-admission-requests-….csv`: the HIS consolidated admission requests export
2. `2-approval-desk-….csv`: the Approval Desk report
3. `3-cancellations-….csv`: the hospital cancellation form
4. `4-ssi-….xlsx`: the SSI report of the cases operated on that week, with no header row, like the HIS export. Its booked
   cases carry the AdmissionNo and OTReservationID of their admission request, so the app can tell OPD from ER (A9). About
   a quarter of the cases (obstetrics, dental, same-day emergencies, some out of hours) have no request in the files, and a
   few records are Deleted, as in the real report.

**All data is invented.** Patient names and IDs, doctors, insurers and every number were made by
`scripts/make-samples.py`. None of it comes from a real file, so these files are safe to commit and to demo.
Real input files hold patient data: keep them in `sample-data/` (gitignored) and never commit them.

## Using them

1. Pick the hospital in the header, open **Weekly data › Add week**, and drop in the four files of one week.
2. Import the weeks oldest first, so each week's comparison has the previous week.
3. Optional, the surgeon roster: open **Settings › Import Setting**, choose the hospital under "Workbook of", upload
   its `surgeon-roster-….xlsx`, tick **Surgeon roster** and choose Update. Only the roster changes. The workbook has no
   clinics or targets. The doctors then show by name and specialty. For Al Suwaidi this replaces the default roster
   (your real surgeons) with the invented ones, so do it only on a demo or test site.
4. For out-of-hours cases (C12) and OR utilisation (C13), set the rooms and session hours in **Settings › Hospitals**. The samples use rooms
   1–10 (Al Suwaidi), 1–6 (Al Rayan) and 1–4 (Al Sahafa), from 07:30 to 15:30, Sunday to Thursday.

The hospitals differ on purpose. Al Rayan performs best and improves week to week, Al Sahafa is the weakest and
slips, and Al Suwaidi is in between. That gives the group overview and the weekly comparison something to show.

## Making them again

```bash
python3 scripts/make-samples.py                # the last 4 full weeks before today
python3 scripts/make-samples.py 2026-11-08 4   # 4 weeks from a given Sunday
SAMPLES_TODAY=2026-12-08 python3 scripts/make-samples.py 2026-11-08 4   # exactly the files here
```

The same start date and day of running always give the same files (the day decides which booked cases were already
operated on). The SSI reports use their own random numbers, so adding them left the other files unchanged. `SampleWeeksTests` checks that every week imports with no errors, and that each roster imports and names every doctor in its hospital's files.
