#!/usr/bin/env python3
"""
Make sample input files for the OR Performance Dashboard: the four weekly files
(admission requests, Approval Desk, cancellation form, SSI report) for each hospital and week.

Everything in them is invented: patient names and IDs, doctors, insurers, approval and
reservation numbers. No row comes from a real file. Safe to commit and to show.

    python3 scripts/make-samples.py                 # the last 4 full weeks before today
    python3 scripts/make-samples.py 2026-11-08 4    # 4 weeks from Sunday 8 Nov 2026
    SAMPLES_TODAY=2026-12-08 python3 scripts/make-samples.py 2026-11-08 4   # as if run on that day

Output: samples/<hospital>/week-<dd>-<dd-mon>/1-admission-requests-….csv, 2-approval-desk-….csv, 3-cancellations-….csv,
4-ssi-….xlsx
and samples/<hospital>/surgeon-roster-<hospital>.xlsx: the hospital's invented surgeons, for Settings › Import Setting.
The same start date and day of running always give the same files (fixed random seed; "today" decides which reserved
cases were already operated on, so set SAMPLES_TODAY to repeat an earlier run). The roster and SSI workbooks need
openpyxl (pip install openpyxl).
"""
import csv
import datetime as dt
import math
import os
import random
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "samples")

# Clinic list A (as in the app's defaults) with a share of the requests, and the list B name of the Approval Desk.
CLINICS = [
    ("GENERAL SURGERY CLINIC", 18, "4-GENERAL SURGERY CLINIC", (45, 150)),
    ("ORTHOPEDICS", 14, "12-ORTHOPEDICS", (60, 180)),
    ("ENT CLINIC", 13, "7-ENT CLINIC", (30, 120)),
    ("UROLOGY CLINIC", 10, "8-UROLOGY CLINIC", (30, 120)),
    ("OPHTHALMOLOGY", 9, "6-OPHTHALMOLOGY", (20, 60)),
    ("PLASTIC SURGERY CLINIC", 6, "16-PLASTIC SURGERY CLINIC", (60, 180)),
    ("SPINAL SURGERY", 5, "27-SPINAL SURGERY", (120, 240)),
    ("NEURO SURGERY", 4, "18-NEURO SURGERY", (120, 270)),
    ("VASCULAR", 4, "35-VASCULAR", (60, 180)),
    ("BARIATRICS", 5, "4-GENERAL SURGERY CLINIC", (60, 150)),
    ("Oncology", 3, "255-Oncology", (60, 180)),
    ("Maxilliofacial Surgery", 3, "95-Maxilliofacial Surgery", (45, 150)),
    ("Pediatric Urology", 3, "91-Pediatric Urology", (30, 90)),
    ("Thoracic and Foregut Surgery", 2, "126-Thoracic and Foregut Surgery", (90, 210)),
    ("Pediatric Surgery", 1, "2-PEDIATRIC", (30, 120)),
]
# Clinics outside list A: in the export, left out by the app.
OTHER_CLINICS = ["PEDIATRIC", "INTERNAL MEDICINE CLINIC", "OB-GYNE", "CARDIOLOGY", "NEUROLOGY CLINIC",
                 "GASTROENTEROLOGY", "NEONATAL INTENSIVE CARE UNIT", "FAMILY MEDICINE"]
OTHER_APPROVAL_CLINICS = ["17-DENTAL CLINIC", "26-FAMILY MEDICINE", "14-ENDOCRINE CLINIC", "21-CARDIOLOGY",
                          "23-PHYSIOTHERAPY", "1-INTERNAL MEDICINE CLINIC", "10-ER CLINIC", "9-GASTROENTEROLOGY"]
OTHER_TYPES = ["OUTPATIENT", "DENTAL", "MEDICATION", "REFILL MEDICINE APPROVAL", "PHYSIOTHERAPY", "Emergency"]
PROCEDURES = {
    "GENERAL SURGERY CLINIC": ["Laparoscopic cholecystectomy", "Inguinal hernia repair", "Appendectomy", "Excision of lipoma"],
    "ORTHOPEDICS": ["Knee arthroscopy", "ORIF distal radius", "Total knee replacement", "ACL reconstruction"],
    "ENT CLINIC": ["Tonsillectomy", "Septoplasty", "FESS", "Adenoidectomy"],
    "UROLOGY CLINIC": ["Ureteroscopy", "TURP", "Circumcision", "Cystoscopy"],
    "OPHTHALMOLOGY": ["Phaco with IOL", "Pterygium excision", "Vitrectomy"],
    "PLASTIC SURGERY CLINIC": ["Abdominoplasty", "Rhinoplasty", "Scar revision"],
    "SPINAL SURGERY": ["Lumbar discectomy", "Spinal fusion L4-L5"],
    "NEURO SURGERY": ["Craniotomy", "VP shunt"],
    "VASCULAR": ["Varicose vein stripping", "AV fistula creation"],
    "BARIATRICS": ["Sleeve gastrectomy", "Gastric bypass"],
    "Oncology": ["Port insertion", "Wide local excision"],
    "Maxilliofacial Surgery": ["Wisdom tooth extraction under GA", "ORIF mandible"],
    "Pediatric Urology": ["Orchidopexy", "Hypospadias repair"],
    "Thoracic and Foregut Surgery": ["VATS", "Fundoplication"],
    "Pediatric Surgery": ["Pediatric hernia repair", "Pyloromyotomy"],
}
# Remarks matched by the app's default rejection mapping, and a few it does not match (Unclassified).
REMARKS = [
    ("Need Justification for the requested procedure", 30), ("No indication for admission", 18),
    ("FU NEW BMR required", 8), ("Cancel Duplicated Service", 9), ("lacking the laboratory work up", 8),
    ("Cancel Not Covered Service", 12), ("Change code and resubmit", 6), ("Cancel As per patient request", 4),
    ("Cancel DAMA", 2), ("Payer declined, see portal", 3),
]
CANCEL_REASONS = [
    ("Patient no-show / not admitted", 30, ["NOT ADMITTED, did not come", "Patient did not show up", "Not admitted, no reply on calls"]),
    ("Cancelled by doctor", 20, ["Surgeon emergency case", "Doctor travelling", "Doctor postponed the case"]),
    ("Patient condition", 28, ["PATIENT ADMITTED, has fever and cough", "High blood pressure", "High blood sugar", "Upper respiratory infection"]),
    ("Financial issue", 12, ["NOT ADMITTED DUE TO FINANCIAL ISSUE", "Insurance approval expired"]),
    ("Others", 10, ["OR time not available", "Equipment not available"]),
]
INSURERS = ["Northwind Health", "Crescent Care", "Oasis Medical Cover", "Palm Assurance", "Falcon Health Plan", "Self pay"]
EMPLOYERS = ["Sample Trading Co", "Demo Logistics", "Example Industries", "Test Contracting", "Placeholder Foods", "Model Retail"]
FIRST = ["Ahmed", "Mohammed", "Fatimah", "Noura", "Khalid", "Sara", "Omar", "Layla", "Yousef", "Huda", "Faisal", "Reem",
         "Abdullah", "Maha", "Hassan", "Aisha", "Tariq", "Lina", "Saad", "Mona", "Nasser", "Dana", "Ali", "Hind"]
LAST = ["Al Sample", "Al Demo", "Al Test", "Al Example", "Al Mock", "Al Placeholder", "Bin Fictive", "Al Invent",
        "Al Model", "Al Specimen", "Al Dummy", "Bin Trial"]

# Each hospital: size (list A requests a week), OR rooms, and how it performs. The trend moves the
# performance a little each week, so the weekly comparison has something to show.
HOSPITALS = {
    "al-suwaidi": dict(requests=235, rooms=10, er_share=0.30, clear_days=1.3, res_days=2.9, reserve=0.62,
                       er_surgery=0.22, reject=0.12, cancel=0.065, resched=0.45, late_first=0.65, trend=-0.04),
    "al-rayan":   dict(requests=150, rooms=6, er_share=0.25, clear_days=0.9, res_days=2.2, reserve=0.70,
                       er_surgery=0.28, reject=0.08, cancel=0.045, resched=0.60, late_first=0.45, trend=-0.06),
    "al-sahafa":  dict(requests=90, rooms=4, er_share=0.35, clear_days=1.7, res_days=3.4, reserve=0.55,
                       er_surgery=0.18, reject=0.16, cancel=0.085, resched=0.35, late_first=0.75, trend=0.03),
}
SESSION_START, SESSION_END = dt.time(7, 30), dt.time(15, 30)
WORKING_DAYS = {6, 0, 1, 2, 3}  # Python weekday: Sun=6, Mon=0 … Thu=3


def pick(rnd, weighted):
    total = sum(w for _, w, *_ in weighted)
    x = rnd.uniform(0, total)
    for item in weighted:
        x -= item[1]
        if x <= 0:
            return item
    return weighted[-1]


def name(rnd):
    return f"{rnd.choice(FIRST)} {rnd.choice(FIRST)} {rnd.choice(LAST)}".upper()


def stamp(d):
    return d.strftime("%Y-%m-%d %H:%M:%S") if d else ""


def hhmm(d):
    return d.strftime("%H%M") if d else ""


def next_working(d):
    while d.weekday() not in WORKING_DAYS:
        d += dt.timedelta(days=1)
    return d


def label(start):
    end = start + dt.timedelta(days=6)
    return f"{start:%d}-{end:%d-%b}".lower() if start.month == end.month else f"{start:%d-%b}-{end:%d-%b}".lower()


class Hospital:
    def __init__(self, slug, cfg, seed):
        self.slug, self.cfg = slug, cfg
        self.rnd = random.Random(seed)
        r = self.rnd
        # Doctors: 2–4 per clinic, made up.
        self.doctors = {c[0]: [f"DR. {name(r)}" for _ in range(r.randint(2, 4))] for c in CLINICS}
        self.anaesthetists = [f"DR. {name(r)}" for _ in range(4)]
        self.ids = iter(range(r.randint(1000, 5000) * 10_000, 10**9))
        self.next_req = 2026_000_000 + r.randint(10_000, 90_000)
        self.next_res = 500_000 + r.randint(0, 90_000)
        self.next_adm = 2026_500_000 + r.randint(0, 90_000)
        self.next_appr = 260_000_000 + r.randint(0, 900_000)
        self.next_proc = 7_300_000 + r.randint(0, 9_000)

    def patient(self):
        return name(self.rnd), f"9{self.rnd.randint(10**8, 10**9 - 1)}"

    def company(self):
        r = self.rnd
        return f"{r.choice(INSURERS)}_{r.choice(EMPLOYERS)}_{r.randint(10_000_000, 99_999_999)}"


def week(h, start, index, today):
    """The admissions and Approval Desk files of one week (the cancellation form needs every week's requests: see main)."""
    r, c = h.rnd, h.cfg
    k = 1 + c["trend"] * index  # performance drift this week
    end = start + dt.timedelta(days=7)
    n = max(20, int(r.gauss(c["requests"], c["requests"] * 0.06)))
    adm_rows, surgical = [], []

    for _ in range(n):
        clinic, _, list_b, minutes = pick(r, CLINICS)
        er = r.random() < c["er_share"]
        at = dt.datetime.combine(start + dt.timedelta(days=r.randrange(7)), dt.time()) + dt.timedelta(minutes=r.randrange(7 * 60, 22 * 60))
        req = dict(clinic=clinic, list_b=list_b, minutes=minutes, er=er, at=at, doctor=r.choice(h.doctors[clinic]),
                   no=h.next_req, patient=h.patient(), company=h.company())
        h.next_req += r.randint(1, 3)
        req["appr_at"] = at + dt.timedelta(hours=min(72, r.expovariate(1 / 3)))
        cleared = res = None
        if not er and r.random() < 0.88:
            cleared = at + dt.timedelta(days=r.gammavariate(2, c["clear_days"] * k / 2))
            if r.random() < c["reserve"] / k:
                res = next_working((cleared + dt.timedelta(days=r.gammavariate(2.2, c["res_days"] * k / 2.2))).date())
        elif er and r.random() < c["er_surgery"] / k:
            cleared = at + dt.timedelta(hours=r.uniform(1, 10))
            res = next_working((cleared + dt.timedelta(days=r.choice([0, 0, 1, 1, 2, 5, 9, 18]))).date())
        req["cleared"], req["result"] = cleared, ("Confirm OR Booking" if res or (cleared and r.random() < 0.7) else "pending" if cleared else "")
        req["res_day"] = res
        if res and res < today and r.random() > c["cancel"] / k:
            surgical.append(req)
        elif res:
            req["cancelled"] = res if r.random() < 0.85 else None
        adm_rows.append(req)

    # Theatre schedule: each day's cases spread over the rooms, back to back from the session start.
    by_day = {}
    for s in surgical:
        by_day.setdefault(s["res_day"], []).append(s)
    for day, cases in by_day.items():
        r.shuffle(cases)
        rooms = {i: None for i in range(1, c["rooms"] + 1)}
        for i, s in enumerate(cases):
            room = 1 + i % c["rooms"]
            planned = rooms[room] or dt.datetime.combine(day, SESSION_START)
            booked = int(round(r.uniform(*s["minutes"]) / 15) * 15) + 45
            first = rooms[room] is None
            late = r.random() < (c["late_first"] * k if first else 0.35)
            room_in = planned + dt.timedelta(minutes=r.randint(16, 50) if late else r.randint(-5, 12))
            op_start = room_in + dt.timedelta(minutes=r.randint(15, 40))
            op_end = op_start + dt.timedelta(minutes=max(15, int(r.gauss(booked - 45, (booked - 45) * 0.2))))
            room_out = op_end + dt.timedelta(minutes=r.randint(8, 25))
            s.update(room=str(room), res_start=planned, booked=booked, room_in=room_in, op_start=op_start, op_end=op_end, room_out=room_out,
                     res_id=h.next_res, proc=f"0{h.next_proc}", proc_name=r.choice(PROCEDURES[s["clinic"]]))
            h.next_res += 1
            h.next_proc += r.randint(1, 4)
            rooms[room] = max(planned + dt.timedelta(minutes=booked), room_out + dt.timedelta(minutes=r.randint(15, 40)))

    # ── 1. Admission requests ───────────────────────────────────────────────
    header = ["PatientName", "PatientID", "Clinic Name", "Admission Requester Doctor", "AdmissionRequestNo", "AdmissionRequestDate",
              "CompannyName", "Package Patient", "Room Type", "Approval Status", "Approval Request Date", "Approval Type", "Approval Remarks",
              "Anaesthesia Clearance Time stamp", "Anaesthesia Evaluator Name", "Anaesthesia Result", "OR Reservation Start Date&Time",
              "OR Reservation End Date&Time", "OR Reservation Duration(MINUTES)", "Admission Date", "Admitted Clinic Name", "Admitted From ER",
              "Surgery Date", "Surgeon Name", "OR Room", "Procedure ID", "Procedure Name", "Operation Start Time", "Operation End Time",
              "Room Time Start", "Room Time End", "AdmissionNo", "OTReservationID"]
    rows = []
    for q in adm_rows:
        done = "room_in" in q
        res_start = q.get("res_start") or (dt.datetime.combine(q["res_day"], dt.time(r.randint(8, 13), r.choice([0, 30]))) if q["res_day"] else None)
        booked = q.get("booked") or (r.choice([60, 90, 120]) if res_start else None)
        admitted = (dt.datetime.combine(q["res_day"], dt.time(6)) + dt.timedelta(minutes=r.randint(0, 90))) if done else \
                   (q["at"] + dt.timedelta(minutes=r.randint(20, 90)) if q["er"] and r.random() < 0.6 else None)
        status = r.choices(["Approved", "Partial Approved", "DisApproved", "InProgress", ""], [70, 6, 9, 8, 7])[0]
        row = [q["patient"][0], q["patient"][1], q["clinic"], q["doctor"], q["no"], stamp(q["at"]), q["company"], r.choice(["Yes", "No"]),
               r.choice(["PRIVATE ROOM", "SHARED ROOM", "SUITE"]), status, stamp(q["appr_at"]), "INPATIENT" if status else "",
               status.lower() if status else "", stamp(q["cleared"]), r.choice(h.anaesthetists) if q["cleared"] else "", q["result"],
               stamp(res_start), stamp(res_start + dt.timedelta(minutes=booked)) if res_start else "", booked or "",
               stamp(admitted), q["clinic"] if admitted else "", "ER" if q["er"] else "OPD",
               stamp(dt.datetime.combine(q["res_day"], dt.time())) if done else "", q["doctor"] if done else "",
               q.get("room", ""), q.get("proc", ""), q.get("proc_name", ""), hhmm(q.get("op_start")), hhmm(q.get("op_end")),
               hhmm(q.get("room_in")), hhmm(q.get("room_out")), (h.next_adm + q["no"] % 100_000) if admitted else "", q.get("res_id", "")]
        rows.append(row)
        q["row"] = row
        if r.random() < 0.1:  # the export repeats a request once per approval line
            rows.append(row)
    for _ in range(int(n * 1.2)):  # requests of clinics outside list A, left out by the app
        at = dt.datetime.combine(start + dt.timedelta(days=r.randrange(7)), dt.time()) + dt.timedelta(minutes=r.randrange(24 * 60))
        clinic, p = r.choice(OTHER_CLINICS), h.patient()
        rows.append([p[0], p[1], clinic, f"DR. {name(r)}", h.next_req, stamp(at), h.company(), "No", r.choice(["PRIVATE ROOM", "SHARED ROOM"]),
                     "Approved", stamp(at + dt.timedelta(minutes=r.randint(5, 120))), "INPATIENT", "approved", "", "", "", "", "", "",
                     stamp(at + dt.timedelta(minutes=r.randint(20, 90))), clinic, r.choice(["ER", "ER", "OPD"]),
                     "", "", "", "", "", "", "", "", "", h.next_adm + h.next_req % 100_000, ""])
        h.next_req += 1
    rows.sort(key=lambda x: x[5])

    # ── 2. Approval Desk ────────────────────────────────────────────────────
    a_header = ["EApprovalStatus", "ApprovalNo", "ApprovalStatus", "ApprovalDate", "PatientId", "Patient Name", "ApprovalType", "CompanyApprovalNo",
                "Company Name", "SubCategory Name", "Clinic Name", "Doctor Name", "IsUCAFUpdated", "AppointmentNo", "AdmissionNo", "AdmissionRequestNo",
                "Requested Amt.", "Approved Amt", "Created User", "Edited User", "Authorizer Name", "Last Remark", "Last Internal User Remark"]
    e_status = {"Approved": "approved", "Partial approved": "partial", "DisApproved": "rejected", "Cancelled": "cancelled", "In Progress": "Not Submitted"}
    staff = [f"user{r.randint(100, 999)}" for _ in range(5)]
    a_rows = []

    def approval(status, kind, clinic, doctor, req_no, patient, company, when):
        amount = r.choice([2500, 4800, 7600, 12000, 18500, 26000])
        remark = pick(r, REMARKS)[0] if status == "DisApproved" else ("approved" if status != "In Progress" else "")
        approved = amount if status == "Approved" else int(amount * r.uniform(0.4, 0.9)) if status == "Partial approved" else 0
        a_rows.append([e_status[status], h.next_appr, status, stamp(when), patient[1], patient[0], kind, r.randint(10**8, 10**9 - 1),
                       f"{r.randint(10_000, 99_999)}-{company}", f"{r.randint(1, 9)}-{r.choice(['VIP', 'A', 'B', 'CLASS A'])}", clinic, doctor,
                       "FALSE", 0 if req_no else r.randint(4 * 10**7, 5 * 10**7), 0, req_no or 0, amount, approved,
                       r.choice(staff), r.choice(staff), r.choice(staff), remark, ""])
        h.next_appr += r.randint(1, 6)

    reject = c["reject"] * k
    for q in adm_rows:  # inpatient approvals of the list A requests, dated in the week
        for _ in range(1 if r.random() < 0.85 else 2):
            when = min(dt.datetime.combine(end, dt.time()) - dt.timedelta(minutes=1), q["appr_at"] + dt.timedelta(hours=r.uniform(0, 30)))
            status = r.choices(["Approved", "Partial approved", "DisApproved", "In Progress", "Cancelled"],
                               [1 - reject - 0.17, 0.10, reject, 0.04, 0.03])[0]
            kind = r.choices(["INPATIENT", "INWARD REFERRAL PROCEDURE", "INTERBRANCH REFERRAL"], [85, 10, 5])[0]
            approval(status, kind, q["list_b"], q["doctor"], q["no"], q["patient"], q["company"], when)
    for _ in range(n * 3):  # other approval types and clinics, left out by the app
        when = dt.datetime.combine(start + dt.timedelta(days=r.randrange(7)), dt.time()) + dt.timedelta(minutes=r.randrange(24 * 60))
        status = r.choices(["Approved", "Partial approved", "DisApproved", "In Progress", "Cancelled"], [60, 20, 10, 5, 5])[0]
        approval(status, r.choice(OTHER_TYPES), r.choice(OTHER_APPROVAL_CLINICS), f"DR. {name(r)}", None, h.patient(), h.company(), when)
    a_rows.sort(key=lambda x: x[3], reverse=True)

    return (header, rows), (a_header, a_rows), adm_rows


def cancellations(h, start, index):
    """The week's cancellation form: about cancel-rate × the cases performed that week. Reserved requests that did not
    go ahead come first; invented cases (booked from earlier requests) fill up the rest."""
    r, c = h.rnd, h.cfg
    end = start + dt.timedelta(days=7)
    performed = sum(1 for q in h.requests if "room_in" in q and start <= q["res_day"] < end)
    rate = c["cancel"] * (1 + c["trend"] * index)
    want = max(1, round(performed * rate / (1 - rate) * r.uniform(0.8, 1.2)))
    picked = [{"day": q["cancelled"], "patient": q["patient"], "doctor": q["doctor"], "clinic": q["clinic"]}
              for q in h.requests if q.get("cancelled") and start <= q["cancelled"] < end][:want]
    while len(picked) < want:
        clinic = pick(r, CLINICS)[0]
        picked.append({"day": next_working(start + dt.timedelta(days=r.randrange(5))), "patient": h.patient(),
                       "doctor": r.choice(h.doctors[clinic]), "clinic": clinic})
    rows = []
    for q in picked:
        reason, _, texts = pick(r, CANCEL_REASONS)
        rows.append([q["day"].strftime("%Y-%m-%d"), q["patient"][0], q["patient"][1], q["doctor"], r.choice(PROCEDURES[q["clinic"]]),
                     "1" if reason.startswith("Patient no-show") else "", r.choice(texts), reason,
                     "Yes" if r.random() < c["resched"] else "No"])
    return sorted(rows, key=lambda x: x[0])


SPECIALTY = {
    "GENERAL SURGERY CLINIC": "General Surgery", "ORTHOPEDICS": "Orthopedics", "ENT CLINIC": "ENT", "UROLOGY CLINIC": "Urology",
    "OPHTHALMOLOGY": "Ophthalmology", "PLASTIC SURGERY CLINIC": "Plastic Surgery", "SPINAL SURGERY": "Spine Surgery",
    "NEURO SURGERY": "Neurosurgery", "VASCULAR": "Vascular Surgery", "BARIATRICS": "Bariatric Surgery", "Oncology": "Surgical Oncology",
    "Maxilliofacial Surgery": "Maxillofacial Surgery", "Pediatric Urology": "Pediatric Urology",
    "Thoracic and Foregut Surgery": "Thoracic Surgery", "Pediatric Surgery": "Pediatric Surgery",
}


# The SSI report's specialty names (column I), which differ from the clinic names of the admission requests.
SSI_SPECIALTY = {
    "GENERAL SURGERY CLINIC": "GENERAL SURGERY", "ORTHOPEDICS": "ORTHOPEDICS", "ENT CLINIC": "ENT REGULAR",
    "UROLOGY CLINIC": "UROSURGERY", "OPHTHALMOLOGY": "OPHTHALMOLOGY  GENERAL", "PLASTIC SURGERY CLINIC": "PLASTIC SURGERY",
    "SPINAL SURGERY": "SPINAL SURGERY", "NEURO SURGERY": "NEUROSURGERY", "VASCULAR": "VASCULAR SURGERY",
    "BARIATRICS": "GENERAL SURGERY", "Oncology": "GENERAL SURGERY", "Maxilliofacial Surgery": "DENTAL  PROCEDURES",
    "Pediatric Urology": "PEDIATRICS", "Thoracic and Foregut Surgery": "GENERAL SURGERY", "Pediatric Surgery": "PEDIATRICS",
}
# Theatre cases with no admission request in list A (obstetrics, dental, emergencies booked on the day): in the SSI
# report only, so the app counts them in surgical volume but cannot tell whether they came from OPD or ER.
SSI_ONLY = [
    ("OB GYNECOLOGY", 40, ["Lower segment caesarean section", "Dilatation and curettage", "Hysteroscopy", "Laparoscopic ovarian cystectomy"], (30, 90)),
    ("DENTAL  PROCEDURES", 8, ["Full mouth rehabilitation under GA", "Multiple extractions under GA"], (45, 120)),
    ("GENERAL SURGERY", 14, ["Incision and drainage of abscess", "Debridement of wound"], (20, 60)),
    ("ORTHOPEDICS", 10, ["Closed reduction and K-wiring", "Removal of implant"], (30, 90)),
    ("ENT REGULAR", 8, ["Removal of foreign body", "Control of epistaxis"], (20, 45)),
    ("OPHTHALMOLOGY  GENERAL", 6, ["Intravitreal injection", "Repair of lid laceration"], (15, 40)),
]
SSI_WOUND = [("CleanWound", 90), ("CleanContaminated", 10)]
SSI_ASA = [("NormallyHealthyPatient", 72), ("MidSystemicDis", 26), ("SevereSystemicDisNotIncapacitating", 2)]


def ssi_week(h, start, r):
    """The week's SSI report: one row per case operated on in the week, without a header row, as the HIS exports it.
    Cases of the admission requests carry their AdmissionNo and OTReservationID, so the app can match them for A9 and
    the reserved times. Cases outside list A follow on in the rooms or out of hours, and a few records are Deleted."""
    end = start + dt.timedelta(days=7)
    cases = sorted((q for q in h.requests if "room_in" in q and start <= q["res_day"] < end), key=lambda q: q["room_in"])
    rooms = {}  # (day, room) → when the room is free again
    for q in cases:
        key = (q["res_day"], q["room"])
        rooms[key] = max(rooms.get(key, q["room_out"]), q["room_out"])
    rows = []

    def row(day, room, patient, adm_no, res_id, proc, proc_name, specialty, surgeon, room_in, op_start, op_end, room_out, status="Hold"):
        an_start = room_in + dt.timedelta(minutes=r.randint(3, 12))
        an_end = max(op_end + dt.timedelta(minutes=r.randint(2, 10)), an_start + dt.timedelta(minutes=10))
        h.next_ssi += r.randint(1, 3)
        specimen = r.random() < 0.35
        return [h.next_ssi, dt.datetime.combine(day, dt.time()), int(patient[1]), adm_no or "", res_id, int(room) if room else "",
                proc, proc_name, specialty, status, pick(r, SSI_WOUND)[0], pick(r, SSI_ASA)[0], 0, 1 if r.random() < 0.01 else 0,
                surgeon, r.randint(100_000, 999_999) if r.random() < 0.35 else "", r.choice(h.anaesthetists),
                r.randint(100_000, 499_999) if r.random() < 0.65 else "", r.randint(100_000, 499_999), r.randint(100_000, 499_999), "",
                f"{room_in:%H%M} ", f"{room_in:%H:%M}", f"{room_out:%H%M} ", f"{room_out:%H:%M}",
                (room_out - room_in).total_seconds() / 86_400, f"{an_start:%H%M} ", f"{an_end:%H%M} ", f"{op_start:%H%M} ", f"{op_end:%H%M} ",
                "", "SPECIMEN FOR HISTOPATHOLOGY" if specimen else "NONE", proc_name.split()[-1].upper() if specimen else "NONE"] + [""] * 12

    for q in cases:
        rows.append(row(q["res_day"], q["room"], q["patient"], h.next_adm + q["no"] % 100_000, q["res_id"], q["proc"], q["proc_name"],
                        SSI_SPECIALTY[q["clinic"]], q["doctor"], q["room_in"], q["op_start"], q["op_end"], q["room_out"]))

    # Cases with no admission request: after the booked list in the rooms, and some out of hours (evening, weekend).
    for _ in range(round(len(cases) * r.uniform(0.25, 0.35))):
        specialty, _, procs, minutes = pick(r, SSI_ONLY)
        day = start + dt.timedelta(days=r.randrange(7))
        if day.weekday() in WORKING_DAYS and r.random() < 0.8:
            room = str(r.randint(1, h.cfg["rooms"]))
            room_in = rooms.get((day, room), dt.datetime.combine(day, SESSION_START)) + dt.timedelta(minutes=r.randint(15, 40))
        else:
            room = str(r.randint(1, h.cfg["rooms"]))
            room_in = dt.datetime.combine(day, dt.time(r.choice([16, 17, 19, 21, 23, 2])) ) + dt.timedelta(minutes=r.choice([0, 15, 30, 45]))
        op_start = room_in + dt.timedelta(minutes=r.randint(15, 35))
        op_end = op_start + dt.timedelta(minutes=r.randint(*minutes))
        room_out = op_end + dt.timedelta(minutes=r.randint(8, 20))
        rooms[(day, room)] = max(rooms.get((day, room), room_out), room_out)
        doctor = r.choice([d for ds in h.doctors.values() for d in ds]) if specialty != "OB GYNECOLOGY" else f"DR. {name(r)}"
        h.next_ssi_res += r.randint(1, 3)
        patient = (name(r), f"9{r.randint(10**8, 10**9 - 1)}")
        rows.append(row(day, room, patient, h.next_adm + 90_000 + r.randrange(10_000) if r.random() < 0.7 else "",
                        h.next_ssi_res, f"0{r.randint(7_300_000, 7_399_999)}", r.choice(procs), specialty, doctor, room_in, op_start, op_end, room_out))

    # A few records deleted in the HIS (entered twice): the app leaves them out.
    for src in r.sample(rows, min(len(rows), r.randint(1, 3))):
        dup = list(src)
        h.next_ssi += 1
        dup[0], dup[9] = h.next_ssi, "Deleted"
        rows.append(dup)
    rows.sort(key=lambda x: (x[1], x[21]))
    return rows


def write_ssi(path, rows):
    """The SSI report as an .xlsx with no header row, column B a real date cell, like the HIS export."""
    from openpyxl import Workbook

    wb = Workbook()
    ws = wb.active
    ws.title = "Sheet1"
    for row in rows:
        ws.append([v if v != "" else None for v in row])
    for cell in ws["B"]:
        cell.number_format = "dd/mm/yyyy"
    wb.save(path)


def write_roster(h, path):
    """The hospital's surgeons in the layout Settings › Import Setting reads: a Settings tab whose block is headed
    "Surgeon — name as in the surgeons reference", with employee #, specialty and the name as the reports spell it.
    No clinics and no KPI Ref tab, so the import offers the roster only. The title must not start with "Surgeon":
    the import takes the first such cell as the block's heading."""
    from openpyxl import Workbook
    from openpyxl.styles import Font, PatternFill

    r = random.Random(h.slug)  # its own random numbers: the CSV files stay the same
    wb = Workbook()
    ws = wb.active
    ws.title = "Settings"
    ws["B1"] = f"Sample roster · {h.slug.replace('-', ' ').title()} · sample data, all names invented"
    ws["B1"].font = Font(bold=True, size=13)
    head = ["Surgeon — name as in the surgeons reference", "Employee #", "Specialty", "", "", "", "Name in the reports"]
    for i, t in enumerate(head):
        cell = ws.cell(row=3, column=2 + i, value=t or None)
        if t:
            cell.font = Font(bold=True, color="FFFFFF")
            cell.fill = PatternFill("solid", fgColor="1F4E78")
    seen, row = set(), 4
    for clinic, *_ in CLINICS:
        for doctor in h.doctors[clinic]:
            if doctor in seen:
                continue
            seen.add(doctor)
            display = "Dr. " + doctor[4:].title().replace("Al ", "Al-").replace("Bin ", "bin ")
            ws.cell(row=row, column=2, value=display)
            ws.cell(row=row, column=3, value=str(r.randint(100_000, 999_999)))
            ws.cell(row=row, column=4, value=SPECIALTY[clinic])
            ws.cell(row=row, column=8, value=doctor)
            row += 1
    for col, width in {"B": 40, "C": 13, "D": 22, "H": 40}.items():
        ws.column_dimensions[col].width = width
    wb.save(path)
    return len(seen)


def write(path, header, rows):
    with open(path, "w", newline="", encoding="utf-8-sig") as f:
        w = csv.writer(f)
        w.writerow(header)
        w.writerows(rows)


def main():
    today = dt.date.fromisoformat(os.environ["SAMPLES_TODAY"]) if os.environ.get("SAMPLES_TODAY") else dt.date.today()
    if len(sys.argv) > 1:
        first = dt.date.fromisoformat(sys.argv[1])
        count = int(sys.argv[2]) if len(sys.argv) > 2 else 4
    else:
        count = 4
        this_sunday = today - dt.timedelta(days=(today.weekday() + 1) % 7)
        first = this_sunday - dt.timedelta(weeks=count)
    first -= dt.timedelta(days=(first.weekday() + 1) % 7)  # back to Sunday
    for seed, (slug, cfg) in enumerate(HOSPITALS.items(), start=1):
        h = Hospital(slug, cfg, seed * 7919 + first.toordinal())
        # A warm-up week before the first: not written, but its requests operated on in the first week are added
        # to the first week's file, so the first week has a normal number of cases.
        warm = week(h, first - dt.timedelta(weeks=1), -1, today)[2]
        h.requests = list(warm)
        weeks = []
        for i in range(count):
            start = first + dt.timedelta(weeks=i)
            adm, appr, reqs = week(h, start, i, today)
            if i == 0:
                adm[1].extend(q["row"] for q in warm if "room_in" in q and q["res_day"] >= start)
                adm[1].sort(key=lambda x: x[5])
            h.requests.extend(reqs)
            weeks.append((start, adm, appr))
        # The SSI reports draw their own random numbers, after the other files: the CSV files stay as they were.
        ssi_rnd = random.Random(f"ssi-{slug}-{first}")
        h.next_ssi = 2026_010_000 + ssi_rnd.randint(0, 9_000)
        h.next_ssi_res = h.next_res + 200_000  # reservation IDs of the cases with no request: clear of the requests' own
        for i, (start, adm, appr) in enumerate(weeks):
            canc = (["DATE", "PATIENT NAME", "PATIENT ID#", "SURGEON", "PROCEDURE", "Patient Donot Show / Not Admitted (not used)",
                     "(Specify Reason)", "Cancellation reason ▼", "Rescheduled ▼ (Yes / No)"], cancellations(h, start, i))
            lab = label(start)
            folder = os.path.join(OUT, slug, f"week-{lab}")
            os.makedirs(folder, exist_ok=True)
            write(os.path.join(folder, f"1-admission-requests-{lab}.csv"), *adm)
            write(os.path.join(folder, f"2-approval-desk-{lab}.csv"), *appr)
            write(os.path.join(folder, f"3-cancellations-{lab}.csv"), *canc)
            ssi = ssi_week(h, start, ssi_rnd)
            write_ssi(os.path.join(folder, f"4-ssi-{lab}.xlsx"), ssi)
            print(f"{slug:11} {lab:14} admissions {len(adm[1]):5}  approvals {len(appr[1]):5}  cancellations {len(canc[1]):3}  ssi {len(ssi):4}")
        n = write_roster(h, os.path.join(OUT, slug, f"surgeon-roster-{slug}.xlsx"))
        print(f"{slug:11} surgeon roster: {n} surgeons")


if __name__ == "__main__":
    main()
