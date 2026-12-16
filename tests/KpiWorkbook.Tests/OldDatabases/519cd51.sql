BEGIN TRANSACTION;
CREATE TABLE "Hospitals" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Hospitals" PRIMARY KEY,
    "Slug" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    "CapacityHours" REAL NULL
);
INSERT INTO "Hospitals" VALUES('482EBE80-4C8D-4DBC-9CCF-96759C6F1671','al-sahafa','Al Sahafa',3,NULL);
INSERT INTO "Hospitals" VALUES('600552EA-2E9D-4F58-ADB2-9DE25C924724','al-rayan','Al Rayan',2,NULL);
INSERT INTO "Hospitals" VALUES('6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','al-suwaidi','Al Suwaidi',1,NULL);
CREATE TABLE "KpiAdmissionRows" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiAdmissionRows" PRIMARY KEY,
    "WeekId" TEXT NOT NULL,
    "RowNo" INTEGER NOT NULL,
    "PatientName" TEXT NULL,
    "PatientId" TEXT NULL,
    "ClinicName" TEXT NULL,
    "RequesterDoctor" TEXT NULL,
    "RequestNo" TEXT NULL,
    "RequestDateText" TEXT NULL,
    "RequestedAt" TEXT NULL,
    "CompanyName" TEXT NULL,
    "ApprovalRequestedAt" TEXT NULL,
    "AnaesthesiaClearedAt" TEXT NULL,
    "OrReservationAt" TEXT NULL,
    "AdmittedFrom" TEXT NULL,
    "OrRoom" TEXT NULL,
    "OperationStart" TEXT NULL,
    "RowJson" TEXT NULL,
    CONSTRAINT "FK_KpiAdmissionRows_KpiWeeks_WeekId" FOREIGN KEY ("WeekId") REFERENCES "KpiWeeks" ("Id") ON DELETE CASCADE
);
CREATE TABLE "KpiApprovalRows" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiApprovalRows" PRIMARY KEY,
    "WeekId" TEXT NOT NULL,
    "RowNo" INTEGER NOT NULL,
    "ApprovalNo" TEXT NULL,
    "ApprovalStatus" TEXT NULL,
    "ApprovalType" TEXT NULL,
    "ApprovalDate" TEXT NULL,
    "PatientId" TEXT NULL,
    "ClinicName" TEXT NULL,
    "DoctorName" TEXT NULL,
    "CompanyName" TEXT NULL,
    "LastRemark" TEXT NULL,
    "ReasonCategory" TEXT NULL,
    "RowJson" TEXT NULL,
    CONSTRAINT "FK_KpiApprovalRows_KpiWeeks_WeekId" FOREIGN KEY ("WeekId") REFERENCES "KpiWeeks" ("Id") ON DELETE CASCADE
);
CREATE TABLE "KpiCancellationRows" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiCancellationRows" PRIMARY KEY,
    "WeekId" TEXT NOT NULL,
    "RowNo" INTEGER NOT NULL,
    "DateText" TEXT NULL,
    "CancelledOn" TEXT NULL,
    "PatientName" TEXT NULL,
    "PatientId" TEXT NULL,
    "Surgeon" TEXT NULL,
    "ProcedureName" TEXT NULL,
    "SpecifyReason" TEXT NULL,
    "Reason" TEXT NULL,
    "Rescheduled" TEXT NULL,
    "DateNote" TEXT NULL,
    CONSTRAINT "FK_KpiCancellationRows_KpiWeeks_WeekId" FOREIGN KEY ("WeekId") REFERENCES "KpiWeeks" ("Id") ON DELETE CASCADE
);
CREATE TABLE "KpiCancellationRules" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiCancellationRules" PRIMARY KEY,
    "Phrase" TEXT NOT NULL,
    "Category" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiCancellationRules" VALUES('0765609B-B9CB-4445-A8DF-A769D35710EB','UNFIT','Patient condition',8);
INSERT INTO "KpiCancellationRules" VALUES('0A2B5A0E-A380-4F6B-8ADC-46374A1637F1','NOT FIT','Patient condition',9);
INSERT INTO "KpiCancellationRules" VALUES('0CAEFEB0-6AAC-4E76-9DF8-F735C343C845','NO-SHOW','Patient no-show / not admitted',2);
INSERT INTO "KpiCancellationRules" VALUES('17E58010-F827-4720-B265-3CB29CDDCF9B','NOT FASTING','Patient condition',11);
INSERT INTO "KpiCancellationRules" VALUES('1E470A4C-3D02-4E38-9A36-3E7B8E247ECC','BY DOCTOR','Cancelled by doctor',6);
INSERT INTO "KpiCancellationRules" VALUES('21113215-84DD-48FE-9DD3-6D20602B78EF','APPROVAL','Financial issue',14);
INSERT INTO "KpiCancellationRules" VALUES('2E3B619E-2C40-4B22-8F1B-804CA518761F','DIDN''T COME','Patient no-show / not admitted',5);
INSERT INTO "KpiCancellationRules" VALUES('4B65E676-40AB-42CC-A25F-A93FAE3DE67A','RESCHEDULE','Others',18);
INSERT INTO "KpiCancellationRules" VALUES('6095539D-B311-442A-AC41-E4343E4023B5','RESPIRATORY','Patient condition',16);
INSERT INTO "KpiCancellationRules" VALUES('75F7806E-13DA-41DC-A2D0-2F7E4A4E417A','SURGEON','Cancelled by doctor',7);
INSERT INTO "KpiCancellationRules" VALUES('8F3ACDA0-0BF5-4BD4-908F-0AB6FAEA2784','NO SHOW','Patient no-show / not admitted',1);
INSERT INTO "KpiCancellationRules" VALUES('ACD0B897-D3C8-476F-83E4-55BC09080C57','FINANCIAL','Financial issue',12);
INSERT INTO "KpiCancellationRules" VALUES('BA0DF40B-9C0B-4AE6-9D38-B6D907C30976','BLOOD','Patient condition',17);
INSERT INTO "KpiCancellationRules" VALUES('C25314E5-340B-4D2B-B108-30BAA87C8014','DID NOT COME','Patient no-show / not admitted',4);
INSERT INTO "KpiCancellationRules" VALUES('DDD92076-CD09-482C-96C0-56A213776D14','NOT ADMITTED','Patient no-show / not admitted',3);
INSERT INTO "KpiCancellationRules" VALUES('DE31D105-AF78-458F-8CAA-5513EA9C2E08','INSURANCE','Financial issue',13);
INSERT INTO "KpiCancellationRules" VALUES('E52EBF0B-710C-418D-B7D7-2FFF9043296A','FEVER','Patient condition',10);
INSERT INTO "KpiCancellationRules" VALUES('F48C0A78-94D1-4323-8D15-E49959B4BEF2','SICK','Patient condition',15);
CREATE TABLE "KpiCategories" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiCategories" PRIMARY KEY,
    "Kind" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "NoShow" INTEGER NOT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiCategories" VALUES('09D18711-8ED8-4C02-A363-37B724290C2F','rejection','Technical',0,3);
INSERT INTO "KpiCategories" VALUES('48A75078-0F1B-460F-9648-703646282345','cancellation','Others',0,5);
INSERT INTO "KpiCategories" VALUES('60E812E5-540F-49AE-BE50-E38DEC971C31','rejection','Policy',0,1);
INSERT INTO "KpiCategories" VALUES('6C17064A-C291-4A73-8BE2-FF7E33516BFC','rejection','Medical',0,2);
INSERT INTO "KpiCategories" VALUES('9F93A15C-7E98-44E2-B2B7-35373A14AA03','cancellation','Patient no-show / not admitted',1,1);
INSERT INTO "KpiCategories" VALUES('E62B43E1-0674-4908-B218-7C6D61D835CC','cancellation','Patient condition',0,3);
INSERT INTO "KpiCategories" VALUES('E7CE3983-AFA4-4DEE-9B94-1F60FE509C9B','cancellation','Financial issue',0,4);
INSERT INTO "KpiCategories" VALUES('EC1A0294-55BC-41DD-857D-C345C2F43F13','cancellation','Cancelled by doctor',0,2);
CREATE TABLE "KpiClinics" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiClinics" PRIMARY KEY,
    "List" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiClinics" VALUES('0378FD24-194D-4119-A100-564DB9532AD7','A','Maxilliofacial Surgery',12);
INSERT INTO "KpiClinics" VALUES('13441622-81B8-416D-B9EA-DE35C7D65BAC','A','OPHTHALMOLOGY',6);
INSERT INTO "KpiClinics" VALUES('18F7943D-9CFA-4E88-BF84-CCE73B102EF7','B','3-OB-GYNE',8);
INSERT INTO "KpiClinics" VALUES('1F52F903-EE56-4673-B34E-743D2CFF562F','A','Pediatric Surgery',16);
INSERT INTO "KpiClinics" VALUES('24AD3B0B-E681-47D3-9C54-027B04016347','A','SPINAL SURGERY',10);
INSERT INTO "KpiClinics" VALUES('25523C6D-D67E-43DE-B86B-F2C953D27752','B','4-GENERAL SURGERY CLINIC',7);
INSERT INTO "KpiClinics" VALUES('35929D0D-97D7-477A-B8B3-A580F63F7B87','A','ENT CLINIC',3);
INSERT INTO "KpiClinics" VALUES('3A3A28CC-BBC7-4009-A6E3-E01317BC3B6B','B','27-SPINAL SURGERY',11);
INSERT INTO "KpiClinics" VALUES('40C7D626-0CBD-418A-B008-B9377B9495F1','B','255-Oncology',12);
INSERT INTO "KpiClinics" VALUES('457D392A-AD6C-4BB7-9C39-808CD8465943','B','35-VASCULAR',9);
INSERT INTO "KpiClinics" VALUES('4617F2C6-36F6-4B03-B51C-DFEE7E492C84','B','95-Maxilliofacial Surgery',1);
INSERT INTO "KpiClinics" VALUES('5AC399C8-D4CD-4566-975B-9C94BEE9048D','A','GENERAL SURGERY CLINIC',2);
INSERT INTO "KpiClinics" VALUES('69832547-92ED-4189-9E9E-9654461FEDFF','B','94-Thoracic Clinic',2);
INSERT INTO "KpiClinics" VALUES('6CDFEE29-5643-41F1-BF0D-BCE2DA3393B7','B','7-ENT CLINIC',5);
INSERT INTO "KpiClinics" VALUES('81C06F49-1403-4738-BF6C-34B1AC08EA49','A','NEURO SURGERY',8);
INSERT INTO "KpiClinics" VALUES('849261B4-7E77-4AF8-9CD7-FC13B1AEF804','B','91-Pediatric Urology',3);
INSERT INTO "KpiClinics" VALUES('84ACC1E9-C093-4E10-A37A-CE17A803195E','A','VASCULAR',11);
INSERT INTO "KpiClinics" VALUES('86D1FE9D-A1DB-49E8-9B58-079BB270DE02','B','12-ORTHOPEDICS',15);
INSERT INTO "KpiClinics" VALUES('95FBD079-9F6C-409E-B2D1-929EEF2BEA44','A','UROLOGY CLINIC',1);
INSERT INTO "KpiClinics" VALUES('98253B6E-B258-4E53-8E05-5186936F277B','B','126-Thoracic and Foregut Surgery',16);
INSERT INTO "KpiClinics" VALUES('9F823289-9F56-4ADA-9554-A1114BBFBE40','A','PLASTIC SURGERY CLINIC',7);
INSERT INTO "KpiClinics" VALUES('BB577858-B2D9-40F6-A56F-43B3A7591163','B','16-PLASTIC SURGERY CLINIC',14);
INSERT INTO "KpiClinics" VALUES('BB991A86-6E04-46A6-9844-86BD7CD893AE','A','ORTHOPEDICS',5);
INSERT INTO "KpiClinics" VALUES('BEAD60CA-9572-47D8-B37F-91AA066C5E06','B','18-NEURO SURGERY',13);
INSERT INTO "KpiClinics" VALUES('C383F493-8B9A-4609-A330-03C60D33B632','B','2-PEDIATRIC',10);
INSERT INTO "KpiClinics" VALUES('C7A9F896-6D90-4A82-BB00-BF15A8BFB954','A','Paediatric Surgery clinic',15);
INSERT INTO "KpiClinics" VALUES('C8C6136C-1A09-484C-AD69-D65DE544D461','A','Thoracic and Foregut Surgery',9);
INSERT INTO "KpiClinics" VALUES('C900C4B9-426B-4E4D-900A-1F818A17716B','B','8-UROLOGY CLINIC',4);
INSERT INTO "KpiClinics" VALUES('CFCF9784-8484-4EAB-9F52-033B3A37DB9A','A','Oncology',4);
INSERT INTO "KpiClinics" VALUES('D26B2A6B-8814-4BEF-8358-F767EACEB8EF','B','6-OPHTHALMOLOGY',6);
INSERT INTO "KpiClinics" VALUES('DC697397-24BB-473F-9EAF-9937EC6CFE67','A','Pediatric Urology',14);
INSERT INTO "KpiClinics" VALUES('E2FB45B7-2651-4B4A-9413-D155704B0409','A','BARIATRICS',13);
CREATE TABLE "KpiDashboardLayouts" (
    "Section" TEXT NOT NULL CONSTRAINT "PK_KpiDashboardLayouts" PRIMARY KEY,
    "CodesJson" TEXT NOT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
CREATE TABLE "KpiDashboardPages" (
    "Key" TEXT NOT NULL CONSTRAINT "PK_KpiDashboardPages" PRIMARY KEY,
    "Label" TEXT NOT NULL,
    "Title" TEXT NOT NULL,
    "Purpose" TEXT NOT NULL,
    "Icon" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    "Status" TEXT NOT NULL,
    "Seeded" INTEGER NOT NULL,
    "LayoutJson" TEXT NULL,
    "CreatedBy" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
INSERT INTO "KpiDashboardPages" VALUES('above-target','Above-target cases','Above-target cases','OPD cases whose lead time is above the target, worst first. Patient IDs are masked.','info',9,'active',1,'{"sections":[],"lists":[{"key":"aboveClear","title":null,"width":"half"},{"key":"aboveReservation","title":null,"width":"half"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('booking','Booking','Booking','Same-day cancellations, rescheduling and no-shows.','calendar',4,'active',1,'{"sections":[{"title":"","codes":["A6","A7","D6"]}],"lists":[{"key":"reasons","title":null,"width":"half"},{"key":"breakdown","title":null,"width":"half"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('cancellations','Cancellations','Same-day cancellations','The rows of the cancellations file. Only rows dated inside the week are counted.','list',7,'active',1,'{"sections":[],"lists":[{"key":"cancellations","title":null,"width":"full"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('er','ER to surgery','ER admission request to surgery','ER requests that reached surgery within 14 days, by clinic.','er-dashboard',3,'active',1,'{"sections":[{"title":"","codes":["A8"]}],"lists":[{"key":"erClinics","title":null,"width":"full"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('intra-op','Intra-op','Intra-op','Surgical volume, theatre time, on-time starts, turnover, out-of-hours cases and OR utilisation, from the SSI report.','periods',5,'active',1,'{"sections":[{"title":"","codes":["C1","C2","C3","C4","C5","C6","C7","C8","C9","C10","C11","C12","C13","C14"]}],"lists":[{"key":"rooms","title":null,"width":"half"},{"key":"clinicCases","title":null,"width":"half"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('opd','OPD to OR','OPD admission request to OR','Lead times, OR reservation, the elective share of cases, insurance rejection and the doctors.','op-dashboard',2,'active',1,'{"sections":[{"title":"","codes":["A2","A3","A4","A5","A9"]}],"lists":[{"key":"elective","title":null,"width":"half"},{"key":"opdClinics","title":null,"width":"half"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('overview','Overview','Overview','The headline KPIs and every KPI against the previous week.','dashboard',1,'active',1,'{"sections":[{"title":"Headline KPIs","codes":["A2","A3","A4","A5","A6","A7","A8","A9"]}],"lists":[{"key":"compare","title":null,"width":"full"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('rejections','Insurance rejections','Insurance rejections','DisApproved approvals in scope, with their category from the rejection reason mapping.','shield',8,'active',1,'{"sections":[],"lists":[{"key":"rejections","title":null,"width":"full"}]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
INSERT INTO "KpiDashboardPages" VALUES('supporting','Supporting KPIs','Supporting KPIs','Volumes, insurance approval and pending cases, and the data quality of the week.','data-quality',6,'active',1,'{"sections":[{"title":"Supporting KPIs","codes":["D1","D2","D3","D4","D5","D6"]},{"title":"Data quality","codes":["B8"]}],"lists":[]}','system','2026-12-16 11:34:57.551965','system','2026-12-16 11:34:57.551965');
CREATE TABLE "KpiDatasetSteps" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiDatasetSteps" PRIMARY KEY,
    "DatasetId" TEXT NOT NULL,
    "Order" INTEGER NOT NULL,
    "Op" TEXT NOT NULL,
    "Expr" TEXT NULL,
    "KeyExpr" TEXT NULL,
    "OrderExpr" TEXT NULL,
    "Alias" TEXT NULL,
    "RefDataset" TEXT NULL,
    "RefKeyExpr" TEXT NULL,
    "Notes" TEXT NULL,
    CONSTRAINT "FK_KpiDatasetSteps_KpiDatasets_DatasetId" FOREIGN KEY ("DatasetId") REFERENCES "KpiDatasets" ("Id") ON DELETE CASCADE
);
INSERT INTO "KpiDatasetSteps" VALUES('0048CD1F-8A15-4CAC-A75F-2F20AAF26F65','7879F848-40C6-4EC1-B8D0-E890D6116F72',14,'derive','trim(ClinicName)',NULL,NULL,'Clinic',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('01D7DABC-49F7-4451-B9A8-5ED7303B6C67','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',9,'derive','clockAt(Date, OperationStart, RoomInAt)',NULL,NULL,'OpStartAt',NULL,NULL,'A time earlier than the one before it is the next day.');
INSERT INTO "KpiDatasetSteps" VALUES('05EF0615-85E0-4285-908F-7F399FAFC541','7879F848-40C6-4EC1-B8D0-E890D6116F72',11,'derive','if(norm(AdmittedFrom) = @opdValue, ''OPD'', if(norm(AdmittedFrom) = @erValue, ''ER'', null))',NULL,NULL,'Origin',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('0BA5368D-FC9B-4283-8216-7ACF69B75125','D82DEE18-B49B-4C9D-A9AD-6028450636FD',4,'order',NULL,NULL,'RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('0DA8D11D-87E1-4276-85EA-C939C53CDDAA','7879F848-40C6-4EC1-B8D0-E890D6116F72',12,'derive','true',NULL,NULL,'Matched',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('13E9638E-0C2F-4753-8B91-E285B73E2C14','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',13,'derive','adm.ReservedMinutes',NULL,NULL,'ReservedMinutes',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('1A3CD5A3-EA97-4DAF-8587-5760F44ABD37','696646D9-302F-4A56-91DE-0EC2E3FAA81C',6,'derive','norm(ApprovalStatus)',NULL,NULL,'St',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('2A6CF353-ECDF-4CA2-99A3-EAAE877B9512','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',17,'derive','if(tidy(Specialty) = '''', ''(no specialty)'', tidy(Specialty))',NULL,NULL,'Clinic',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('33F9DC2A-F298-4463-BBEC-35B7504E5675','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',1,'filter','norm(Status) != @deletedStatus',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('39FB9262-284D-4F22-BC0D-7B1BF81CC2EC','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',18,'derive','''ssi''',NULL,NULL,'Source',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('3A143452-199C-49EC-8A13-50B43DFDFD6A','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',12,'derive','adm.OrReservationAt',NULL,NULL,'ResStart',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('3D761FBC-E478-4F58-A19B-90427D580767','375653AB-B342-4C88-86DB-6CFD83872604',4,'derive','isNoShow(Category)',NULL,NULL,'NoShow',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('3F1728F0-9124-4244-AFB2-E5C3BA691CB0','4AB3507C-D0A3-4E8F-BE0E-1ADD710BE9D6',3,'dedupe',NULL,'trim(RequestNo)',NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('42B9A955-CBD9-44DF-8324-7FAE3DE1539B','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',8,'derive','clockAt(Date, RoomIn)',NULL,NULL,'RoomInAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('469F39BD-287E-4C75-8F1E-093CEE11EA9D','64310564-0982-4440-AAC5-49FDB33C7DCF',1,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('4815362F-425F-4739-A521-D58BD58712B0','7879F848-40C6-4EC1-B8D0-E890D6116F72',13,'derive','null',NULL,NULL,'AnaesthesiaMinutes',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('48C11528-2C2B-4DFC-99B4-20758D25171E','7FD0D86C-C41D-4E05-8AED-98611A32AC88',2,'sequence',NULL,'[norm(Room), Date]','ResStart, RoomInAt',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('4D1B7A34-174D-49D6-BD62-6B1466E7595A','696646D9-302F-4A56-91DE-0EC2E3FAA81C',1,'filter','inWeek(ApprovalDate)',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('4ED2A954-6601-4EB2-AD33-A4B8C7C97123','7879F848-40C6-4EC1-B8D0-E890D6116F72',3,'dedupe',NULL,'CaseKey',NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('50324A6E-8774-4B0F-9BC1-742A792EF806','7879F848-40C6-4EC1-B8D0-E890D6116F72',15,'derive','''admissions''',NULL,NULL,'Source',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('51A769EC-DC8E-4D88-B3A1-E1E553FDBF89','28F4BFE6-EC0B-4FFB-9073-1DF5C13C91FC',3,'derive','if(latest.Performed, latest.CaseDate, CaseDate)',NULL,NULL,'SurgeryDay',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('540D4F35-FE27-48C6-8FC4-FFC69B8C23A5','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',3,'dedupe',NULL,'CaseKey',NULL,NULL,NULL,NULL,'One case = one OTReservationID; else one AdmissionNo on one day.');
INSERT INTO "KpiDatasetSteps" VALUES('54FF281C-825A-45CC-825E-496ABA49F832','7FD0D86C-C41D-4E05-8AED-98611A32AC88',1,'filter','Room is not blank and ResStart is not blank and RoomInAt is not blank',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('5B2A177A-4576-4F11-9D8C-2ACB2026DFDF','7879F848-40C6-4EC1-B8D0-E890D6116F72',1,'filter','Performed and inWeek(CaseDate) and norm(ClinicName) in @ListA',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('5BC63412-5910-406C-B46D-CC87363DD2EE','7879F848-40C6-4EC1-B8D0-E890D6116F72',9,'derive','clockAt(Date, RoomTimeEnd, coalesce(OpEndAt, OpStartAt, RoomInAt))',NULL,NULL,'RoomOutAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('5C9FA2E0-1355-46F3-B4CA-2D845FF3CC23','375653AB-B342-4C88-86DB-6CFD83872604',1,'filter','PatientName is not blank',NULL,NULL,NULL,NULL,NULL,'Blank lines of the form.');
INSERT INTO "KpiDatasetSteps" VALUES('651D4A03-B2D9-428A-8864-FDC16BAC8474','03A78B66-7F36-40A2-815E-0E3B2F366586',1,'filter','norm(AdmittedFrom) = @opdValue',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('6CFB8164-B679-4865-BF38-84692989A74B','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',5,'lookup',NULL,'trim(AdmissionNo)',NULL,'adm','admissions_latest','trim(AdmissionNo)','…else by AdmissionNo.');
INSERT INTO "KpiDatasetSteps" VALUES('706706CD-26BE-43F4-BE09-C386A5CFD09F','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',16,'derive','if(clockDiff(AnaesthesiaStart, AnaesthesiaEnd) > 0 and clockDiff(AnaesthesiaStart, AnaesthesiaEnd) <= @maxAnaesthesiaMinutes, clockDiff(AnaesthesiaStart, AnaesthesiaEnd), null)',NULL,NULL,'AnaesthesiaMinutes',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('76FEF4C9-1D36-4859-95A9-BAFD159B8D92','7879F848-40C6-4EC1-B8D0-E890D6116F72',5,'derive','trim(OrRoom) ?? ''''',NULL,NULL,'Room',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('792340DA-9358-47F7-9609-1622EA386032','696646D9-302F-4A56-91DE-0EC2E3FAA81C',2,'filter','norm(ApprovalType) in @approvalTypes',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('7B4108F6-68D6-4C3E-914D-F0A35F13EA51','EE7BCE02-052E-4708-BD76-18D9A820BC14',2,'sequence',NULL,'[norm(Room), Date]','RoomInAt',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('7FE4A5C1-636D-45F5-AABD-A1A811CB8971','696646D9-302F-4A56-91DE-0EC2E3FAA81C',4,'order',NULL,NULL,'RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('803C4BB1-21A0-46FB-8DD9-CB8622A23C34','7879F848-40C6-4EC1-B8D0-E890D6116F72',8,'derive','clockAt(Date, OperationEndTime, coalesce(OpStartAt, RoomInAt))',NULL,NULL,'OpEndAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('81B6D5FC-188F-4358-A819-E2716B9C6774','28F4BFE6-EC0B-4FFB-9073-1DF5C13C91FC',2,'lookup',NULL,'trim(RequestNo)',NULL,'latest','admissions_latest','trim(RequestNo)','The request''s freshest row in any upload of the hospital.');
INSERT INTO "KpiDatasetSteps" VALUES('85B19D0B-CC8D-4518-87AA-1245554A208F','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',7,'derive','trim(OrRoom) ?? ''''',NULL,NULL,'Room',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('8A1D05AB-6D07-4B3C-A1F1-7D772E951BE2','28F4BFE6-EC0B-4FFB-9073-1DF5C13C91FC',4,'derive','(latest.Performed or Performed) and (SurgeryDay is blank or RequestedAt is blank or SurgeryDay <= addDays(date(RequestedAt), @erConversionDays))',NULL,NULL,'ReachedSurgery',NULL,NULL,'Performed (in the latest row or this one) within the window; a surgery with no date counts.');
INSERT INTO "KpiDatasetSteps" VALUES('8ECA64A7-A4C5-4160-A597-F1423200D556','EE7BCE02-052E-4708-BD76-18D9A820BC14',4,'derive','minutes(prev.RoomOutAt, RoomInAt)',NULL,NULL,'Gap',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('93B59BFD-95B9-4121-8950-BB05D9F11232','D82DEE18-B49B-4C9D-A9AD-6028450636FD',3,'filter','norm(ClinicName) in @ListA',NULL,NULL,NULL,NULL,NULL,'Surgical clinics of list A (Settings → Clinics).');
INSERT INTO "KpiDatasetSteps" VALUES('965F0504-45ED-4697-B8CD-51D7E160A1FD','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',10,'derive','clockAt(Date, OperationEnd, coalesce(OpStartAt, RoomInAt))',NULL,NULL,'OpEndAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('97695E6F-A731-44F6-A75C-57C99C80F214','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',19,'order',NULL,NULL,'Date, RoomInAt',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('98456967-15DC-4D14-8817-0364A04BE3A9','375653AB-B342-4C88-86DB-6CFD83872604',3,'derive','cancellationCategory(Reason, SpecifyReason)',NULL,NULL,'Category',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('A5A0CDDD-6733-4EDA-9C6A-D3ADCF7EAED0','696646D9-302F-4A56-91DE-0EC2E3FAA81C',5,'dedupe',NULL,'trim(ApprovalNo)',NULL,NULL,NULL,NULL,'Rows without an ApprovalNo are all kept.');
INSERT INTO "KpiDatasetSteps" VALUES('A7A230B5-BA9C-41C6-8C90-062B66249B00','2CE2D989-5DF7-4265-948E-68F53F7B2C5B',1,'filter','seqNo = 1',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('A80D8336-AB8A-4DEF-AE51-E17AD304DCDF','D82DEE18-B49B-4C9D-A9AD-6028450636FD',1,'filter','RequestNo is not blank',NULL,NULL,NULL,NULL,NULL,'Rows without an AdmissionRequestNo are left out (data check).');
INSERT INTO "KpiDatasetSteps" VALUES('B04B9856-58EA-49D2-9359-5C3ED4C6362A','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',2,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,'The latest upload of a case first.');
INSERT INTO "KpiDatasetSteps" VALUES('B39A58E5-C05C-4685-ADD5-56DDDA75EB87','D82DEE18-B49B-4C9D-A9AD-6028450636FD',2,'filter','inWeek(RequestedAt)',NULL,NULL,NULL,NULL,NULL,'Requests dated in the reporting week.');
INSERT INTO "KpiDatasetSteps" VALUES('B7317765-7692-4A92-BAE4-2373E38985D2','7879F848-40C6-4EC1-B8D0-E890D6116F72',6,'derive','clockAt(Date, RoomTimeStart)',NULL,NULL,'RoomInAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C2AA8517-82E8-433F-98F8-671085E68019','7879F848-40C6-4EC1-B8D0-E890D6116F72',7,'derive','clockAt(Date, OperationStartTime, RoomInAt)',NULL,NULL,'OpStartAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C9DBD7EF-471B-4EDE-8927-77FED5E154D3','D82DEE18-B49B-4C9D-A9AD-6028450636FD',5,'dedupe',NULL,'trim(RequestNo)',NULL,NULL,NULL,NULL,'The export repeats a request once per approval line: the first row is kept.');
INSERT INTO "KpiDatasetSteps" VALUES('CA43EAE4-7DE9-437F-917B-C4C2ABB1FE82','375653AB-B342-4C88-86DB-6CFD83872604',2,'filter','inWeek(CancelledOn)',NULL,NULL,NULL,NULL,NULL,'Rows with no readable date or another week''s date are left out (data checks).');
INSERT INTO "KpiDatasetSteps" VALUES('D0E7903A-1B80-407D-9C9C-1AB81B0DF4A8','8CE89364-96EF-46FA-AEC3-FC456471A531',1,'fallback','count(ssi_week) = 0',NULL,NULL,NULL,'cases_adm',NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('D64D6568-2FE1-4C09-9A54-8F57F51DA230','4AB3507C-D0A3-4E8F-BE0E-1ADD710BE9D6',2,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('DF3A5BD9-890E-4A6C-9617-F28EDC6C1113','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',4,'lookup',NULL,'trim(OtReservationId)',NULL,'adm','admissions_latest','trim(OtReservationId)','Matched by OTReservationID…');
INSERT INTO "KpiDatasetSteps" VALUES('DF594EFF-349F-4101-BE54-0FD27DAD078E','627E19A7-C5B3-4630-834B-28500CC15057',1,'filter','seqNo > 1',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('DFC6234F-C4F3-44E1-AB65-2C602FF7A2A2','EE7BCE02-052E-4708-BD76-18D9A820BC14',1,'filter','Room is not blank and RoomInAt is not blank and RoomOutAt is not blank',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('DFF639DE-4DB1-4F75-802B-7292DC2CC4CB','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',6,'derive','date(SurgeryDate)',NULL,NULL,'Date',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('E1571EB7-A8DA-41F5-AF88-A539EEF54A5B','7879F848-40C6-4EC1-B8D0-E890D6116F72',10,'derive','OrReservationAt',NULL,NULL,'ResStart',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('E20035F7-750F-4D57-B790-FFF93FA399CD','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',14,'derive','if(norm(adm.AdmittedFrom) = @opdValue, ''OPD'', if(norm(adm.AdmittedFrom) = @erValue, ''ER'', null))',NULL,NULL,'Origin',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('E2853F38-1B49-4EFB-A135-5FED1E175BB9','696646D9-302F-4A56-91DE-0EC2E3FAA81C',3,'filter','norm(stripPrefix(ClinicName)) in @ListB',NULL,NULL,NULL,NULL,NULL,'Clinic list B, the number prefix removed.');
INSERT INTO "KpiDatasetSteps" VALUES('E6CE96F9-6A16-418E-956E-AF1F584E9E4E','EE7BCE02-052E-4708-BD76-18D9A820BC14',3,'filter','prev is not blank',NULL,NULL,NULL,NULL,NULL,'The first case of a room-day has no turnover.');
INSERT INTO "KpiDatasetSteps" VALUES('EBC8279C-EFC3-44E1-A458-320403957272','7879F848-40C6-4EC1-B8D0-E890D6116F72',2,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('EFB7547B-7FF0-4DBC-96FF-75BBFD9A2C78','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',11,'derive','clockAt(Date, RoomOut, coalesce(OpEndAt, OpStartAt, RoomInAt))',NULL,NULL,'RoomOutAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('F27FF6E1-DCE6-470E-95F9-21E28C518A9F','7879F848-40C6-4EC1-B8D0-E890D6116F72',4,'derive','CaseDate',NULL,NULL,'Date',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('F3814FF6-FAA8-4C83-A90F-A3D8161830E7','EC5438A1-372C-47CE-A00A-703AA1B16A41',1,'filter','inWeek(SurgeryDate)',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('F4D18336-939C-4197-A342-EFFECE0AFDDF','4AB3507C-D0A3-4E8F-BE0E-1ADD710BE9D6',1,'filter','RequestNo is not blank',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('F756BEBC-869F-4FDF-B816-651D799921CB','696646D9-302F-4A56-91DE-0EC2E3FAA81C',7,'filter','not (St = ''DISAPPROVED'' and startsWith(norm(ReasonCategory), @alreadyApprovedPrefix))',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('FC24E011-B0BF-4702-AFE2-4FEC9CC14F5E','273FED32-BD76-4AB4-B8B7-C1B5600BDB40',15,'derive','adm is not blank',NULL,NULL,'Matched',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('FCC7952E-9980-43C7-BAA7-EC9DE1EEC303','28F4BFE6-EC0B-4FFB-9073-1DF5C13C91FC',1,'filter','norm(AdmittedFrom) = @erValue',NULL,NULL,NULL,NULL,NULL,NULL);
CREATE TABLE "KpiDatasets" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiDatasets" PRIMARY KEY,
    "Key" TEXT NOT NULL,
    "Version" INTEGER NOT NULL,
    "Status" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Description" TEXT NULL,
    "BaseKey" TEXT NOT NULL,
    "SeedHash" TEXT NULL,
    "CreatedBy" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "PublishedBy" TEXT NULL,
    "PublishedAt" TEXT NULL
);
INSERT INTO "KpiDatasets" VALUES('03A78B66-7F36-40A2-815E-0E3B2F366586','requests_opd',1,'published','OPD requests of the week','The week''s admission requests that came from the outpatient clinic (OPD).','requests_week','585ADC3B9FD334B9','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('273FED32-BD76-4AB4-B8B7-C1B5600BDB40','cases_ssi',1,'published','Cases performed (SSI report)','Each case performed in the week according to the SSI report, counted once, matched to its admission request to get where the patient came from (OPD or ER) and the OR reservation.','ssi_week','BB4EFE99B2DDFD9C','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('28F4BFE6-EC0B-4FFB-9073-1DF5C13C91FC','requests_er',1,'published','ER requests of the week','The week''s admission requests that came from the emergency room, with whether and when each one reached surgery, taken from the request''s most recent row.','requests_week','BAFE83CFB45034C3','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('2CE2D989-5DF7-4265-948E-68F53F7B2C5B','first_cases',1,'published','First cases of each room-day','The case with the earliest reservation of each room and day.','room_day_cases','24124CF0AC799CFB','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('375653AB-B342-4C88-86DB-6CFD83872604','cancellations_week',1,'published','Same-day cancellations of the week','Same-day cancellation form rows with a patient and a date in the reporting week, each with its cancellation category.','cancellations','9094B66C09FF9E47','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('4AB3507C-D0A3-4E8F-BE0E-1ADD710BE9D6','requests_latest',1,'published','Every request, freshest row','Every admission request the hospital has uploaded, one row each, taken from the most recent upload that has it.','admissions_pool','993C77C3E2780092','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('627E19A7-C5B3-4630-834B-28500CC15057','follow_on',1,'published','Follow-on cases','Every case of a room-day after its first.','room_day_cases','1CC2BDA1985E48A3','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('64310564-0982-4440-AAC5-49FDB33C7DCF','admissions_latest',1,'published','Admission rows, freshest first','Every admission request row the hospital has uploaded, newest upload first. Other datasets look a request up here to find its most recent state.','admissions_pool','B3DAE3545267DD4E','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('696646D9-302F-4A56-91DE-0EC2E3FAA81C','approvals_scope',1,'published','Approvals in scope','Approval Desk rows dated in the week, of the approval types in scope and from the clinics of list B, counted once each. Rejections already approved on another request are left out.','approvals','1DD5977DA243A49C','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('7879F848-40C6-4EC1-B8D0-E890D6116F72','cases_adm',1,'published','Cases performed (admissions files)','Each case performed in the week according to the admission request files. Used for weeks that no SSI report covers.','admissions_pool','3B7B31FD06E207FA','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('7FD0D86C-C41D-4E05-8AED-98611A32AC88','room_day_cases',1,'published','Cases in reservation order','Cases that have a room, a reserved start and a room-in time, numbered in order of reserved start within each room and day.','cases','5A317ED45B17F081','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('8CE89364-96EF-46FA-AEC3-FC456471A531','cases',1,'published','Cases performed in the week','The cases performed in the week: from the SSI report when one covers the week, otherwise from the admission request files.','cases_ssi','5C8F2CDA77E714AA','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('D82DEE18-B49B-4C9D-A9AD-6028450636FD','requests_week',1,'published','Admission requests of the week','Admission requests dated in the reporting week from the surgical clinics of list A, counted once each.','admissions','2DD56A286D80275E','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('EC5438A1-372C-47CE-A00A-703AA1B16A41','ssi_week',1,'published','SSI rows dated in the week','SSI report rows with a surgery date in the reporting week, from any of the hospital''s uploads (deleted rows included). When there are none, the cases come from the admission request files instead.','ssi_pool','22EDE20FEC062EC6','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDatasets" VALUES('EE7BCE02-052E-4708-BD76-18D9A820BC14','turnovers',1,'published','Turnovers','The gap between one case leaving the room and the next case entering the same room on the same day.','cases','726C2D2BD4A56CC6','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
CREATE TABLE "KpiDefinitions" (
    "Code" TEXT NOT NULL CONSTRAINT "PK_KpiDefinitions" PRIMARY KEY,
    "Group" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Unit" TEXT NOT NULL,
    "Better" TEXT NOT NULL,
    "Aggregation" TEXT NOT NULL,
    "Method" TEXT NOT NULL,
    "SourceText" TEXT NOT NULL,
    "Rolling" INTEGER NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    "Engine" TEXT NOT NULL,
    "SeedHash" TEXT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
INSERT INTO "KpiDefinitions" VALUES('A2','A','Insurance rejection rate','%','lower','rate','DisApproved ÷ (Approved + Partial approved + DisApproved); approvals dated in the week, INPATIENT / INTERBRANCH REFERRAL / INWARD REFERRAL PROCEDURE, clinics in list B; one row per ApprovalNo; rejections of a request already approved on another request left out','Approval Desk report',0,1,'code','F95A97E8CC870049','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A3','A','Admission request → anaesthesia clearance','days','lower','mean','Mean of (anaesthesia clearance − admission request) in days; OPD requests of the week, list A, one row per request; blanks and negatives left out','Consolidated Admission Requests',0,2,'code','EE4CDA46B6832850','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A4','A','Anaesthesia clearance → OR reservation','days','lower','mean','Mean of (OR reservation start − anaesthesia clearance) in days; same requests as A3; blanks and negatives left out','Consolidated Admission Requests',0,3,'code','D17BB71FB4953F94','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A5','A','OPD admission request → OR reservation','%','higher','rate','OPD requests with an OR reservation ÷ OPD requests (requests of the week, list A, one row per request)','Consolidated Admission Requests',0,4,'code','14C887F251F5CF43','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A6','A','Same-day cancellation rate','%','lower','rate','Same-day cancellations in the week ÷ (cases performed in the week + same-day cancellations); cases performed counted from the SSI report unless typed on the week','Same-day cancellation form + SSI Report',1,5,'code','F333E9DF2B1F9D23','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A7','A','Rescheduling rate of cancelled cases','%','higher','rate','Same-day cancellations marked Rescheduled = Yes ÷ same-day cancellations in the week','Same-day cancellation form',1,6,'code','D96EA011C34129CD','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A8','A','ER surgical conversion rate','%','higher','rate','ER requests of the week (list A, one row per request) that reached surgery within 14 days ÷ ER requests','Consolidated Admission Requests',1,7,'code','1694BD554EA53F56','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('A9','A','Percentage of elective cases','%','none','rate','Performed cases of the week originating from OPD ÷ performed cases with a known origin (OPD or ER) × 100. Origin = Admitted From ER of the case''s admission request, matched by OTReservationID or AdmissionNo; cases with no match are listed in the data checks','SSI Report + Consolidated Admission Requests',0,8,'code','DEC2EC9917042CB9','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('B8','B','Lead-time data coverage','%','higher','rate','OPD requests with a measurable request → clearance lead time (A3 n) ÷ OPD requests (A5 denominator)','Consolidated Admission Requests',0,9,'code','CA46712F5E92407F','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C1','C','Surgical volume','count','none','count','Cases performed in the week: unique cases (OTReservationID, else AdmissionNo) by Surgery Date, Deleted rows left out; all OR rooms','SSI Report (admissions file when the week has no SSI report)',0,10,'code','98EFC9BA321AD397','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C10','C','Late room entry rate','%','lower','rate','Cases entering the room > 15 min after the reserved start ÷ cases with a reservation','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,19,'code','6C08472538B93578','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C11','C','Booked-duration accuracy','%','higher','rate','Cases whose room time is within ±15% of the reserved duration ÷ cases with a reserved duration','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,20,'code','28ACEFFE997D4F19','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C12','C','Out-of-hours cases','%','lower','rate','Not measured: needs the OR session times, which the hospital settings do not hold (they hold the weekly capacity hours)','SSI Report (admissions file when the week has no SSI report)',0,21,'code','F120E6EED795D234','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C13','C','OR utilisation','%','higher','rate','Room minutes (room in → room out, cases with an OR room) ÷ the hospital''s weekly capacity hours × 60 (set per hospital)','SSI Report (admissions file when the week has no SSI report) + OR capacity (Settings)',0,22,'code','F7BE44DFFF496263','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C14','C','Anaesthesia duration','min','none','mean','Mean of (Anaesthesia end − Anaesthesia start) per case from the SSI report, in minutes; ≤ 0 or > 720 left out. N/A when the SSI report has no anaesthesia times (entered on the week only for weeks with no SSI report)','SSI Report',0,23,'code','4CAE089CD31D557B','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C2','C','Room time (room in → room out)','min','none','mean','Mean of (Room out − Room in) per case, in minutes; ≤ 0 or > 720 left out','SSI Report (admissions file when the week has no SSI report)',0,11,'code','2FAFA359F186B2E9','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C3','C','Operation duration','min','none','mean','Mean of (Operation end − Operation start) per case, in minutes; ≤ 0 or > 720 left out','SSI Report (admissions file when the week has no SSI report)',0,12,'code','0D0B5A6CD89C2E0F','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C4','C','Preparation time (room in → operation start)','min','lower','median','Median of (Operation start − Room in), in minutes; < 0 or > 120 left out','SSI Report (admissions file when the week has no SSI report)',0,13,'code','506451E1FA84B0C4','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C5','C','Exit time (operation end → room out)','min','lower','median','Median of (Room out − Operation end), in minutes; < 0 or > 120 left out','SSI Report (admissions file when the week has no SSI report)',0,14,'code','AED8F4FCC23607D2','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C6','C','Turnover time','min','lower','mean','Mean gap between one case''s room out and the next case''s room in, same room and day; negative gaps and gaps > 180 min left out','SSI Report (admissions file when the week has no SSI report)',0,15,'code','65A24D3DF256E6C5','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C7','C','First-case on-time start','%','higher','rate','First cases of each room-day (earliest reservation) entering the room ≤ 15 min after the reserved start ÷ first cases; reserved start from the case''s OR reservation in the admissions file','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,16,'code','23B3879E97C5673B','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C8','C','First-case start delay','min','lower','median','Median of (first case room in − its reserved start), in minutes; negative = early','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,17,'code','64FCDCF33DB8F3FC','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('C9','C','Follow-on case on-time start','%','higher','rate','Non-first cases entering the room ≤ 15 min after the reserved start ÷ non-first cases with a reservation','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,18,'code','8A238465CE0B22AD','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('D1','D','Admission requests','count','none','count','Unique admission requests of the week, surgical clinics (list A), OPD and ER','Consolidated Admission Requests',0,24,'code','12004232C8E2C1AC','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('D2','D','Insurance approval rate','%','higher','rate','(Approved + Partial approved) ÷ decided approvals; same approvals as A2 (= 1 − A2)','Approval Desk report',0,25,'code','C7E37B90DC3EEEC9','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('D3','D','Insurance pending rate','%','lower','rate','Approvals In Progress ÷ all approvals in scope (as A2, every status)','Approval Desk report',0,26,'code','490E3CE4F8834796','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('D4','D','Admission request → insurance submission','hours','lower','median','Median of (Approval Request Date − AdmissionRequestDate) in hours; requests of the week, list A; negatives left out','Consolidated Admission Requests',0,27,'code','F74710AC366389AA','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('D5','D','Pending case rate (cleared, not booked)','%','lower','rate','Requests of the last 30 days with Anaesthesia Result = Confirm OR Booking and no OR reservation and no Procedure ID ÷ requests with Confirm OR Booking','Consolidated Admission Requests',0,28,'code','2D79B3996A964D6A','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiDefinitions" VALUES('D6','D','No-show rate','%','lower','rate','Same-day cancellations with reason Patient no-show ÷ (cases performed + same-day cancellations)','Same-day cancellation form',1,29,'code','F8EC04713E813557','seed','2026-12-16 11:34:57.473895');
CREATE TABLE "KpiEngineChanges" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiEngineChanges" PRIMARY KEY,
    "At" TEXT NOT NULL,
    "By" TEXT NOT NULL,
    "Kind" TEXT NOT NULL,
    "Subject" TEXT NOT NULL,
    "Summary" TEXT NOT NULL,
    "DetailsJson" TEXT NULL
);
CREATE TABLE "KpiEngineSettings" (
    "Key" TEXT NOT NULL CONSTRAINT "PK_KpiEngineSettings" PRIMARY KEY,
    "Value" TEXT NOT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
INSERT INTO "KpiEngineSettings" VALUES('dashboardPagesSeeded','1','system','2026-12-16 11:34:57.551965');
CREATE TABLE "KpiFields" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiFields" PRIMARY KEY,
    "Source" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Type" TEXT NOT NULL,
    "Origin" TEXT NOT NULL,
    "Description" TEXT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiFields" VALUES('04CF6AE8-2389-4EB5-9D89-C5D44DDC4394','admissions_pool','SourceWeek','date','built-in','The week whose upload the row came from (a later upload is fresher)',31);
INSERT INTO "KpiFields" VALUES('08366127-D2CE-4D4B-A582-F874F15B1331','admissions_pool','Reserved','bool','built-in','OTReservationID is not blank or there is an OR reservation date',29);
INSERT INTO "KpiFields" VALUES('09E0D701-441B-4E1C-A58C-7C6F78D7D2AC','admissions','AdmittedFrom','text','column','Admitted From ER: OPD or ER',13);
INSERT INTO "KpiFields" VALUES('126DEACE-B920-4E12-AE86-AAD68333D867','cancellations','SpecifyReason','text','column','Specify reason (free text)',10);
INSERT INTO "KpiFields" VALUES('12766CDC-C9DC-42CC-B081-B401F4963991','admissions_pool','ReservedMinutes','number','rowjson','OR Reservation Duration(MINUTES)',23);
INSERT INTO "KpiFields" VALUES('158C3239-07B7-4AAA-8FEB-704531FFF55C','admissions','ApprovalRequestedAt','date','column','Approval Request Date (insurance submission)',10);
INSERT INTO "KpiFields" VALUES('1740CA64-F024-43D6-92C2-6D3236499F4F','ssi_pool','Surgeon','text','column','Surgeon',12);
INSERT INTO "KpiFields" VALUES('1A2954EF-8CFE-438B-A103-AD5371746DF3','ssi_pool','Status','text','column','Hold, or Deleted (left out)',11);
INSERT INTO "KpiFields" VALUES('1B33BDD9-0EA5-4A83-9876-7622F7ADBB3B','ssi_pool','Specialty','text','column','Specialty',10);
INSERT INTO "KpiFields" VALUES('1DEBF7B1-42AB-4176-8F93-FB9CD4C9BA96','admissions_pool','ApprovalRequestedAt','date','column','Approval Request Date (insurance submission)',10);
INSERT INTO "KpiFields" VALUES('1E9781A0-D0F4-4FF6-A2AC-394FD7F94CDD','ssi_pool','SurgeryDate','date','column','Surgery Date',3);
INSERT INTO "KpiFields" VALUES('21D1F14E-480F-4B73-8BFE-DA24B01199B1','approvals','DoctorName','text','column','Doctor Name with its number prefix',8);
INSERT INTO "KpiFields" VALUES('24637709-5DDF-41E8-BE4C-D8878912AF0A','admissions','CaseKey','text','built-in','One case: R + OTReservationID, else Q + AdmissionRequestNo, else the row',30);
INSERT INTO "KpiFields" VALUES('265A4C8C-C142-4845-9F78-C47305AA32A3','cancellations','PatientId','text','column','Patient ID (masked in previews)',6);
INSERT INTO "KpiFields" VALUES('2BC81AD4-C887-480B-A3CC-2C1A0CFA7829','ssi_pool','OtReservationId','text','column','OTReservationID',6);
INSERT INTO "KpiFields" VALUES('2C5191F4-0762-4884-800D-C1D71190E873','admissions_pool','Performed','bool','built-in','Procedure ID is not blank',28);
INSERT INTO "KpiFields" VALUES('2EE08F7E-0A04-4BEA-945F-6BE003D169AE','approvals','ApprovalDate','date','column','ApprovalDate',5);
INSERT INTO "KpiFields" VALUES('3258DAF0-970A-40DA-A32C-68EAE1E5CEDB','admissions','SurgeonName','text','rowjson','Surgeon Name',24);
INSERT INTO "KpiFields" VALUES('32B48251-6CF7-43DB-AF13-4ACDB7BF5A53','admissions','AnaesthesiaResult','text','rowjson','Anaesthesia Result, e.g. Confirm OR Booking',25);
INSERT INTO "KpiFields" VALUES('3413BD15-DED4-4657-8AFE-585E270BC228','ssi_pool','AnaesthesiaStart','text','column','Anaesthesia start (clock time as written)',16);
INSERT INTO "KpiFields" VALUES('392BE23E-A2A7-403B-93F5-2ECD7A8D23C1','admissions','PatientName','text','column','Patient name (never shown in previews)',6);
INSERT INTO "KpiFields" VALUES('3A40B11D-4D97-4039-A636-65E130A5EBA6','ssi_pool','OperationEnd','text','column','Operation end (clock time as written)',19);
INSERT INTO "KpiFields" VALUES('3B095406-B446-4388-9934-ACC336145A8E','admissions','RoomTimeStart','text','rowjson','Room Time Start (clock time as written)',19);
INSERT INTO "KpiFields" VALUES('3B92AC95-B443-40CE-9880-815DE743AC2B','ssi_pool','SsiId','text','column','SSI ID',2);
INSERT INTO "KpiFields" VALUES('3ECC86E3-13DF-402E-A175-24788B4DC133','ssi_pool','CaseKey','text','built-in','One case: R + OTReservationID, else AdmissionNo on the day, else the row',20);
INSERT INTO "KpiFields" VALUES('42B21F29-3C0B-4B07-A207-B30041E0DD37','admissions','Reserved','bool','built-in','OTReservationID is not blank or there is an OR reservation date',29);
INSERT INTO "KpiFields" VALUES('43EC0F56-CD01-42B1-A5D9-17D8745A934D','ssi_pool','OperationStart','text','column','Operation start (clock time as written)',18);
INSERT INTO "KpiFields" VALUES('44EB1E27-800B-4D3D-9FCB-02F3DD531244','admissions','CompanyName','text','column','Insurance company',9);
INSERT INTO "KpiFields" VALUES('487EF537-6B1C-41BA-862F-B4A9D21B0D9D','ssi_pool','ProcedureCode','text','column','Procedure code',8);
INSERT INTO "KpiFields" VALUES('51E11F6E-8E8B-4A27-994C-21AE20128E5A','admissions','OperationEndTime','text','rowjson','Operation End Time (clock time as written)',22);
INSERT INTO "KpiFields" VALUES('58E46175-D447-41A4-B462-DA8FC8D7AD79','admissions','AdmissionNo','text','rowjson','AdmissionNo',26);
INSERT INTO "KpiFields" VALUES('5C575D9D-F5F6-42BD-96EB-F0F388D848AD','approvals','ClinicName','text','column','Clinic Name with its number prefix, e.g. 3-OB-GYNE: compare with norm(stripPrefix(ClinicName)) in @ListB',7);
INSERT INTO "KpiFields" VALUES('5C66BAB1-D27B-4EC8-BCD9-E7D11DB72158','admissions','OrReservationAt','date','column','OR Reservation Start Date&Time',12);
INSERT INTO "KpiFields" VALUES('613814D1-5C73-4A4E-8A64-93FA9EC172CC','admissions_pool','AnaesthesiaClearedAt','date','column','Anaesthesia clearance date',11);
INSERT INTO "KpiFields" VALUES('613DCF89-B266-4CAE-A27F-247AECC9F282','admissions','RowNo','number','column','Row number in the file, below the header (1 = first data row)',1);
INSERT INTO "KpiFields" VALUES('616C2BBC-1683-471E-B76B-6776357AED4C','admissions_pool','OperationStartTime','text','rowjson','Operation Start Time (clock time; else the stored Operation Start)',21);
INSERT INTO "KpiFields" VALUES('63F342C0-AB53-4258-B1D7-32DE0D6061E4','admissions','RequesterDoctor','text','column','Requester Doctor',8);
INSERT INTO "KpiFields" VALUES('688D4502-9BD5-464A-8332-A3B4188E4016','approvals','PatientId','text','column','Patient ID (masked in previews)',6);
INSERT INTO "KpiFields" VALUES('6D62E552-8E5E-4D3C-85C3-54821CEB0575','admissions_pool','CompanyName','text','column','Insurance company',9);
INSERT INTO "KpiFields" VALUES('6EC65B4A-9119-4AC9-9F94-43937F7F8BA7','admissions','SurgeryDate','date','rowjson','Surgery Date',16);
INSERT INTO "KpiFields" VALUES('6F4EE294-72E8-4B7A-855F-1228580ADFF5','admissions_pool','RequestDateText','text','column','AdmissionRequestDate as written in the file',4);
INSERT INTO "KpiFields" VALUES('713A4133-4AB0-4C70-AE82-4366DF99D247','ssi_pool','ProcedureName','text','column','Procedure name',9);
INSERT INTO "KpiFields" VALUES('713A4651-5AC9-495C-8E4C-CB5CA6B74175','admissions_pool','OperationStart','text','column','Operation Start Time as stored on the row',15);
INSERT INTO "KpiFields" VALUES('717B1D18-A0CF-4234-8C7B-D92B4062EA9D','cancellations','Surgeon','text','column','Surgeon',7);
INSERT INTO "KpiFields" VALUES('725AB883-7123-4F09-81A1-CDF1E278ADB5','admissions_pool','OrReservationAt','date','column','OR Reservation Start Date&Time',12);
INSERT INTO "KpiFields" VALUES('73A5B0C6-C054-450E-928E-1E3CD2F27A16','ssi_pool','AnaesthesiaEnd','text','column','Anaesthesia end (clock time as written)',17);
INSERT INTO "KpiFields" VALUES('7B0F373E-28EA-46C7-B287-3B47F28CD34D','admissions','OtReservationId','text','rowjson','OTReservationID',18);
INSERT INTO "KpiFields" VALUES('7B0F6EE6-6153-429F-B4CF-B5E0DFE21287','admissions_pool','AnaesthesiaResult','text','rowjson','Anaesthesia Result, e.g. Confirm OR Booking',25);
INSERT INTO "KpiFields" VALUES('80230EC3-60EC-4CBA-B45C-619DB7E281CA','admissions_pool','ProcedureId','text','rowjson','Procedure ID: not blank = the surgery was done',17);
INSERT INTO "KpiFields" VALUES('809EEC6B-3D53-4A14-B78A-3F9240DE687F','admissions','PatientId','text','column','Patient ID (masked in previews)',5);
INSERT INTO "KpiFields" VALUES('82210CC5-CE53-4387-AB2F-717AD8101EE1','ssi_pool','RoomOut','text','column','Room out (clock time as written)',15);
INSERT INTO "KpiFields" VALUES('8346B51C-9447-41A9-8B4E-F417F859320E','admissions','AnaesthesiaClearedAt','date','column','Anaesthesia clearance date',11);
INSERT INTO "KpiFields" VALUES('83750C11-3CC0-4B73-AD09-D5AD3F684DA2','admissions','Performed','bool','built-in','Procedure ID is not blank',28);
INSERT INTO "KpiFields" VALUES('86707758-9783-4C6E-989F-B8BF16492C64','cancellations','ProcedureName','text','column','Procedure',8);
INSERT INTO "KpiFields" VALUES('8F2869D4-7A4A-45EF-BA03-B4EB845D425D','admissions_pool','SurgeryDate','date','rowjson','Surgery Date',16);
INSERT INTO "KpiFields" VALUES('9041B47E-70D8-4C3B-983D-BDD5AF2E0DB7','admissions','OperationStart','text','column','Operation Start Time as stored on the row',15);
INSERT INTO "KpiFields" VALUES('91FF9AFC-966C-4709-8FE8-5F9CD47E3645','approvals','ApprovalType','text','column','INPATIENT, INTERBRANCH REFERRAL, …',4);
INSERT INTO "KpiFields" VALUES('9B760A27-5FB9-491B-8F34-2B48BDCDB8A7','admissions_pool','ClinicName','text','column','Clinic Name: compare with norm(ClinicName) in @ListA',7);
INSERT INTO "KpiFields" VALUES('A1A071A5-2613-4759-AC18-B366B00331A8','approvals','ApprovalNo','text','column','ApprovalNo',2);
INSERT INTO "KpiFields" VALUES('A4084DC8-162F-489B-A15F-085834253290','admissions_pool','RowNo','number','column','Row number in the file, below the header (1 = first data row)',1);
INSERT INTO "KpiFields" VALUES('A852964A-7FC6-43F3-BAC3-CCA0C590B032','ssi_pool','PatientId','text','column','Patient ID (masked in previews)',4);
INSERT INTO "KpiFields" VALUES('A8E1422F-A9C7-4F65-BE38-0985E7AB5D46','cancellations','Reason','text','column','Reason chosen on the form',9);
INSERT INTO "KpiFields" VALUES('ABADE2A6-E817-437D-985B-5361C3DFF15C','ssi_pool','AdmissionNo','text','column','AdmissionNo',5);
INSERT INTO "KpiFields" VALUES('AD732635-5997-4F32-ABFB-A60A862FC018','admissions_pool','SurgeonName','text','rowjson','Surgeon Name',24);
INSERT INTO "KpiFields" VALUES('ADF30DEB-1A3D-48B3-84FF-96A928155365','admissions_pool','PatientName','text','column','Patient name (never shown in previews)',6);
INSERT INTO "KpiFields" VALUES('AEB90DA4-4C9C-4A85-B02F-906B242D4698','admissions_pool','OperationEndTime','text','rowjson','Operation End Time (clock time as written)',22);
INSERT INTO "KpiFields" VALUES('B02E4A2B-16F4-4D3F-9C23-421B4BD9FC0A','admissions_pool','OrRoom','text','column','OR room',14);
INSERT INTO "KpiFields" VALUES('B06BA51B-783B-4D3D-92B7-CD3A421971A7','admissions','RequestedAt','date','column','AdmissionRequestDate (date and time)',3);
INSERT INTO "KpiFields" VALUES('B19D8884-7A21-4963-BD46-6FA317C3DC31','approvals','LastRemark','text','column','Last Remark',10);
INSERT INTO "KpiFields" VALUES('B26AA93B-5EFD-43CA-B4AA-E7A57635421A','admissions','CaseDate','date','built-in','The day of the surgery: Surgery Date, else the OR reservation''s date',27);
INSERT INTO "KpiFields" VALUES('B2947F9A-5C0C-4E92-AC43-0F9E798AD514','admissions_pool','CaseDate','date','built-in','The day of the surgery: Surgery Date, else the OR reservation''s date',27);
INSERT INTO "KpiFields" VALUES('B47DF048-D7F4-487F-B5DE-3125B9E3DCDA','approvals','ReasonCategory','text','column','Rejection reason Category from the report''s second sheet',11);
INSERT INTO "KpiFields" VALUES('B9E89FBE-3F3F-47AF-999B-CD108F575649','cancellations','PatientName','text','column','Patient name (never shown in previews)',5);
INSERT INTO "KpiFields" VALUES('BFE004D1-7664-4D5D-93B3-1BF3A38258FD','admissions','OperationStartTime','text','rowjson','Operation Start Time (clock time; else the stored Operation Start)',21);
INSERT INTO "KpiFields" VALUES('C5A2CCA5-03B2-4512-A319-7F72DE1E15BB','cancellations','Rescheduled','text','column','Yes or No',11);
INSERT INTO "KpiFields" VALUES('C8AB3A30-9C91-488E-9F2A-4BE81F02EEF6','approvals','CompanyName','text','column','Insurance company',9);
INSERT INTO "KpiFields" VALUES('C914F1BB-A9AC-4E6C-AE0E-EBBD78C375DA','admissions','ProcedureId','text','rowjson','Procedure ID: not blank = the surgery was done',17);
INSERT INTO "KpiFields" VALUES('CA0B710B-7122-45D7-9CA5-8BEF8B2E6D96','admissions_pool','AdmissionNo','text','rowjson','AdmissionNo',26);
INSERT INTO "KpiFields" VALUES('CA7C197B-4225-4A94-A970-AA71CD47E53A','admissions_pool','RoomTimeStart','text','rowjson','Room Time Start (clock time as written)',19);
INSERT INTO "KpiFields" VALUES('CFF4C97D-451E-49F7-8D9E-8905121F3896','admissions_pool','AdmittedFrom','text','column','Admitted From ER: OPD or ER',13);
INSERT INTO "KpiFields" VALUES('D2B00E53-3754-4F65-A4AA-035BCDEE62AF','admissions','SourceWeek','date','built-in','The week whose upload the row came from (a later upload is fresher)',31);
INSERT INTO "KpiFields" VALUES('D377476F-7A0D-4107-AE08-43C7FA335259','approvals','RowNo','number','column','Row number in the file',1);
INSERT INTO "KpiFields" VALUES('D3FAC2C5-C784-43DE-A6B1-80DBBB5FAA53','admissions','RoomTimeEnd','text','rowjson','Room Time End (clock time as written)',20);
INSERT INTO "KpiFields" VALUES('D4BCE653-F715-4C07-BC0A-F60076E9801A','admissions_pool','RequestNo','text','column','AdmissionRequestNo',2);
INSERT INTO "KpiFields" VALUES('D5CBB90D-F732-47C2-AC34-FB23C1F1BAD7','admissions_pool','RequestedAt','date','column','AdmissionRequestDate (date and time)',3);
INSERT INTO "KpiFields" VALUES('D78D0E55-FE65-4A62-B2DE-5053130E1722','admissions_pool','CaseKey','text','built-in','One case: R + OTReservationID, else Q + AdmissionRequestNo, else the row',30);
INSERT INTO "KpiFields" VALUES('DB06B4C8-1B73-41F1-ABE2-D18D9D00D788','admissions','ClinicName','text','column','Clinic Name: compare with norm(ClinicName) in @ListA',7);
INSERT INTO "KpiFields" VALUES('DC01F1FA-0965-48A8-BF31-4BC09A54994F','admissions','OrRoom','text','column','OR room',14);
INSERT INTO "KpiFields" VALUES('DCDA22E2-6CAA-4455-B164-51823A60E894','admissions','RequestNo','text','column','AdmissionRequestNo',2);
INSERT INTO "KpiFields" VALUES('DE757B74-319E-4B04-A093-9086058824A3','admissions','RequestDateText','text','column','AdmissionRequestDate as written in the file',4);
INSERT INTO "KpiFields" VALUES('DF7F657D-FA0C-40DB-A619-CFC72C713EF6','ssi_pool','RoomIn','text','column','Room in (clock time as written)',14);
INSERT INTO "KpiFields" VALUES('E1582D9B-9EF8-4766-A334-FC3BC69FD183','cancellations','DateNote','text','column','ambiguous · other-format · blank',4);
INSERT INTO "KpiFields" VALUES('E4EE00C2-6F2C-4F1B-B77F-080BEE5F6E15','admissions_pool','OtReservationId','text','rowjson','OTReservationID',18);
INSERT INTO "KpiFields" VALUES('E50E7060-56B2-46D1-8A6B-7EF9064F1F25','approvals','ApprovalStatus','text','column','Approved, Partial Approved, DisApproved, In Progress, Cancelled',3);
INSERT INTO "KpiFields" VALUES('E8BB19A1-3B32-47CE-8B2F-5E6AF5E4AD8C','admissions_pool','RoomTimeEnd','text','rowjson','Room Time End (clock time as written)',20);
INSERT INTO "KpiFields" VALUES('EBE9A2C0-5E24-4383-90CB-9EAE1732E573','admissions_pool','PatientId','text','column','Patient ID (masked in previews)',5);
INSERT INTO "KpiFields" VALUES('EF71FE59-D4D4-46E4-ACC3-D8B5D8A5BA4D','cancellations','DateText','text','column','The date as written',3);
INSERT INTO "KpiFields" VALUES('F1C4DFDA-F8F1-42E5-85E5-123E50C9AF8D','admissions_pool','RequesterDoctor','text','column','Requester Doctor',8);
INSERT INTO "KpiFields" VALUES('F8981835-2289-4324-8F2F-06B8B7145C30','cancellations','RowNo','number','column','Row number in the file',1);
INSERT INTO "KpiFields" VALUES('F983939C-D82A-4485-9000-F2E872FF3964','ssi_pool','SourceWeek','date','built-in','The week whose upload the row came from (a later upload is fresher)',21);
INSERT INTO "KpiFields" VALUES('F9FDECD7-77CC-48E0-829B-2B4AA98E9D7E','ssi_pool','RowNo','number','column','Row number in the file',1);
INSERT INTO "KpiFields" VALUES('FB16C6E6-1B93-4056-A3DF-75DE0AC8EBBB','cancellations','CancelledOn','date','column','Date of the cancellation, read with the format chosen on import',2);
INSERT INTO "KpiFields" VALUES('FC1AD5BE-FFB7-40B2-8879-DA46DDB456CF','ssi_pool','OrRoom','text','column','OR room',7);
INSERT INTO "KpiFields" VALUES('FD96B203-A6C8-4146-BDA6-02EAA9C4C157','ssi_pool','Anaesthetist','text','column','Anaesthetist',13);
INSERT INTO "KpiFields" VALUES('FF66BF82-B205-469D-AF45-5D1F1BF8F3D0','admissions','ReservedMinutes','number','rowjson','OR Reservation Duration(MINUTES)',23);
CREATE TABLE "KpiFormulas" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiFormulas" PRIMARY KEY,
    "Code" TEXT NOT NULL,
    "Version" INTEGER NOT NULL,
    "Status" TEXT NOT NULL,
    "Mode" TEXT NOT NULL,
    "DatasetKey" TEXT NULL,
    "FilterExpr" TEXT NULL,
    "NumeratorExpr" TEXT NULL,
    "DenominatorExpr" TEXT NULL,
    "ValueExpr" TEXT NULL,
    "MinExpr" TEXT NULL,
    "MinInclusive" INTEGER NOT NULL,
    "MaxExpr" TEXT NULL,
    "MaxInclusive" INTEGER NOT NULL,
    "DetailTemplate" TEXT NULL,
    "Notes" TEXT NULL,
    "SeedHash" TEXT NULL,
    "CreatedBy" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "PublishedBy" TEXT NULL,
    "PublishedAt" TEXT NULL
);
INSERT INTO "KpiFormulas" VALUES('13FCCCD5-C6A0-439F-A3B4-EAAF9932292C','C2',1,'published','rows','cases',NULL,NULL,NULL,'minutes(RoomInAt, RoomOutAt)','0',0,'@maxCaseMinutes',1,'median {median(values):0} min',NULL,'C7639C31C607B92B','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('176530E4-C50E-4BFD-8F5E-2490F2F2908B','C8',1,'published','rows','first_cases',NULL,NULL,NULL,'minutes(ResStart, RoomInAt)',NULL,1,NULL,1,'{n:N0} room-days · mean {mean(values):0} min',NULL,'EA4B5E3A2F94D47A','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('18B40E07-F63E-4025-AD50-F4832C901F08','C13',1,'published','scalar','cases',NULL,'if(Hospital.CapacityHours > 0, sum(cases, minutes(RoomInAt, RoomOutAt), Room is not blank and minutes(RoomInAt, RoomOutAt) > 0 and minutes(RoomInAt, RoomOutAt) <= @maxCaseMinutes), 0)','if(Hospital.CapacityHours > 0, round(Hospital.CapacityHours * 60), 0)',NULL,NULL,1,NULL,1,'{if(Hospital.CapacityHours > 0, text(num, ''N0'') + '' of '' + text(den, ''N0'') + '' capacity minutes ('' + text(Hospital.CapacityHours, ''0.##'') + '' h a week)'', ''Set the weekly hour capacity in Settings → Hospitals'')}',NULL,'F43FA4BD6E8E17BE','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('1FE383F3-44BE-4C35-A631-93B26D0FF971','A9',1,'published','rows','cases','Origin in [''OPD'', ''ER'']','Origin = ''OPD''',NULL,NULL,NULL,1,NULL,1,'OPD {count(rows, Origin = ''OPD''):N0} · ER {count(rows, Origin = ''ER''):N0} · origin unknown {count(cases, Origin is blank):N0} of {count(cases):N0} cases',NULL,'3BB8D2B648EEC3B0','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('407A961C-0892-434A-80A8-07FC566F1E73','C14',1,'published','scalar','cases',NULL,'if(count(ssi_week) > 0, sum(cases, AnaesthesiaMinutes), (Entries.AnaesthesiaMinutes ?? 0) * if(Entries.AnaesthesiaMinutes is blank, 0, max(1, Entries.AnaesthesiaCases ?? 1)))','if(count(ssi_week) > 0, count(cases, AnaesthesiaMinutes is not blank), if(Entries.AnaesthesiaMinutes is blank, 0, max(1, Entries.AnaesthesiaCases ?? 1)))',NULL,NULL,1,NULL,1,'{if(count(ssi_week) > 0, if(den = 0, ''No anaesthesia start / end times in the SSI report'', text(den, ''N0'') + '' of '' + text(count(cases), ''N0'') + '' cases with anaesthesia times · median '' + text(median(cases, AnaesthesiaMinutes), ''0'') + '' min''), if(Entries.AnaesthesiaMinutes is blank, ''Upload the SSI report, or enter the average anaesthesia duration on the week'', text(den, ''0'') + '' case(s), entered on the week''))}',NULL,'386FB5FE09C65835','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('4653133F-86C4-4D72-A3AD-D5C9A716A981','C9',1,'published','rows','follow_on',NULL,'RoomInAt <= addMinutes(ResStart, @onTimeGraceMin)',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'A238F596B1CD5B1B','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('4A57FE25-66F9-4DF1-B43D-379B10DF591E','A8',1,'published','rows','requests_er',NULL,'ReachedSurgery',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'A870F910E17D883D','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('674F1EDA-E9AA-48AA-BC20-FDD21D93ADC5','D6',1,'published','scalar','cancellations_week',NULL,'count(cancellations_week, NoShow)','coalesce(Week.ElectiveCasesPerformed, count(cases)) + count(cancellations_week)',NULL,NULL,1,NULL,1,NULL,NULL,'7D54F6B13883C3A9','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('6B413840-D046-44DC-8C90-EEB03E65BADB','B8',1,'published','rows','requests_opd',NULL,'days(RequestedAt, AnaesthesiaClearedAt) >= 0',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'F01EEFA95FF650B9','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('7B82031D-F554-4562-B51A-631D754B10F5','A3',1,'published','rows','requests_opd',NULL,NULL,NULL,'days(RequestedAt, AnaesthesiaClearedAt)','0',1,NULL,1,'median {median(values):0.00} days · {ratio(count(values, it > (target(''A3'') ?? @clearLimitDaysDefault)), n):pct} over {target(''A3'') ?? @clearLimitDaysDefault:0.##} day(s)',NULL,'4700F6AC7BB5D595','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('83FD151C-5805-44DC-B28C-431832448179','A2',1,'published','rows','approvals_scope','St in [''APPROVED'', ''PARTIAL APPROVED'', ''DISAPPROVED'']','St = ''DISAPPROVED''',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'B43A29157629F648','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('84BB6030-2FE9-4627-839A-672A5B3ACB54','D4',1,'published','rows','requests_week',NULL,NULL,NULL,'hours(RequestedAt, ApprovalRequestedAt)','0',1,NULL,1,'{n:N0} requests · mean {mean(values):0.0} hours',NULL,'64246160CF68063E','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('852F96EE-F815-4B5E-A649-0652CA482171','C7',1,'published','rows','first_cases',NULL,'RoomInAt <= addMinutes(ResStart, @onTimeGraceMin)',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'5510794C75B6AFEB','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('90696C79-F7D0-4910-9DC1-29DC7B9D3639','D1',1,'published','rows','requests_week',NULL,NULL,NULL,NULL,NULL,1,NULL,1,'OPD {count(requests_opd):N0} · ER {count(requests_er):N0}',NULL,'FC46B35660B1658C','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('95AEFD80-75B0-4E72-9AAA-2F99AFFEE526','C11',1,'published','rows','cases','ReservedMinutes > 0 and minutes(RoomInAt, RoomOutAt) > 0 and minutes(RoomInAt, RoomOutAt) <= @maxCaseMinutes','minutes(RoomInAt, RoomOutAt) / ReservedMinutes >= 1 - @bookingBandPct / 100 and minutes(RoomInAt, RoomOutAt) / ReservedMinutes <= 1 + @bookingBandPct / 100',NULL,NULL,NULL,1,NULL,1,'overrun {ratio(count(rows, minutes(RoomInAt, RoomOutAt) / ReservedMinutes > 1 + @bookingBandPct / 100), n):pct} · early finish {ratio(count(rows, minutes(RoomInAt, RoomOutAt) / ReservedMinutes < 1 - @bookingBandPct / 100), n):pct}',NULL,'73A04E25B81DC9FE','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('9BBF47A7-57D4-4C03-9D11-828CFB9D21D0','C5',1,'published','rows','cases',NULL,NULL,NULL,'minutes(OpEndAt, RoomOutAt)','0',1,'@maxExitMinutes',1,'{n:N0} cases · mean {mean(values):0} min',NULL,'0AFB2CED9B22F773','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('A6201DA4-F1E5-43E0-BF5A-46CDB7822A44','A4',1,'published','rows','requests_opd',NULL,NULL,NULL,'days(AnaesthesiaClearedAt, OrReservationAt)','0',1,NULL,1,'median {median(values):0.00} days · {ratio(count(values, it > (target(''A4'') ?? @reservationLimitDaysDefault)), n):pct} over {target(''A4'') ?? @reservationLimitDaysDefault:0.##} day(s)',NULL,'BD36AADA2CD2925C','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('A75081C4-21E8-4785-9692-828A2B19C341','C4',1,'published','rows','cases',NULL,NULL,NULL,'minutes(RoomInAt, OpStartAt)','0',1,'@maxPrepMinutes',1,'{n:N0} cases · mean {mean(values):0} min',NULL,'11F83A4053B98522','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('AA9E57E6-4B0C-4FB3-BC6A-908C0662F2EF','A7',1,'published','rows','cancellations_week',NULL,'norm(Rescheduled) = ''YES''',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'A9FDDC7A761DD9EB','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('ABE5BF36-4E36-4CB2-AF38-58EF8E7FC95F','D2',1,'published','rows','approvals_scope','St in [''APPROVED'', ''PARTIAL APPROVED'', ''DISAPPROVED'']','St in [''APPROVED'', ''PARTIAL APPROVED'']',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'F06F5043970C9E91','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('AFD1CAD7-CE3F-4CE4-A936-08FB803E3C35','D3',1,'published','rows','approvals_scope',NULL,'St = ''IN PROGRESS''',NULL,NULL,NULL,1,NULL,1,'{num} of {den} approvals',NULL,'821CE96C60652530','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('C12FBA4D-1595-4E08-875C-ED7CAAD36D4D','C6',1,'published','rows','turnovers',NULL,NULL,NULL,'Gap','0',1,'@maxTurnoverMinutes',1,'median {median(values):0} min{if(target(''C6'') is blank, '''', '' · '' + text(ratio(count(values, it <= target(''C6'')), n), ''pct'') + '' within '' + text(target(''C6''), ''0'') + '' min'')}',NULL,'8861145444E68F9C','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('CBD28D8A-15ED-460F-BB6E-617F60FD3ADC','A6',1,'published','scalar','cancellations_week',NULL,'count(cancellations_week)','coalesce(Week.ElectiveCasesPerformed, count(cases)) + count(cancellations_week)',NULL,NULL,1,NULL,1,'{num} cancelled of {den} scheduled · cases performed {coalesce(Week.ElectiveCasesPerformed, count(cases))}{if(Week.ElectiveCasesPerformed is not blank, '' (typed)'', if(count(ssi_week) > 0, '' (SSI report)'', '' (admissions file: no SSI report)''))}',NULL,'600EC92988435A46','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('E21C4111-0827-4ABA-975B-6544E105CFE1','D5',1,'published','rows','requests_latest','RequestedAt >= addDays(Week.End, -@pendingWindowDays) and RequestedAt < Week.End and norm(ClinicName) in @ListA and norm(AnaesthesiaResult) in @pendingAnaesthesiaResult','OtReservationId is blank and not Performed',NULL,NULL,NULL,1,NULL,1,'{num} of {den} cleared requests of the last {@pendingWindowDays} days',NULL,'9D7474FB0CAAB5BD','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('E4FC4484-5DD6-4375-896B-C3B0C83CF076','C10',1,'published','rows','cases','ResStart is not blank and RoomInAt is not blank','RoomInAt > addMinutes(ResStart, @onTimeGraceMin)',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'90714723C6C9CAA7','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('E54EAC8C-38B0-4BF6-88CB-C1D78FD0F4FE','C1',1,'published','rows','cases',NULL,NULL,NULL,NULL,NULL,1,NULL,1,'OPD {count(cases, Origin = ''OPD''):N0} · ER {count(cases, Origin = ''ER''):N0}{if(count(cases, Origin is blank) > 0, '' · origin unknown '' + text(count(cases, Origin is blank), ''N0''), '''')}{if(count(ssi_week) > 0, '' · SSI report'', '' · admissions file (no SSI report)'')}',NULL,'4E38D6CE2EFD600B','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('E9A4F022-4A96-455E-BC24-5723D6526882','C12',1,'published','not-measured',NULL,NULL,NULL,NULL,NULL,NULL,1,NULL,1,'Not measured: needs the OR session times, which the hospital settings do not hold',NULL,'34A963A9FBFEFDE6','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('F055FBF2-DD10-4188-8BFF-BAC6BED23703','A5',1,'published','rows','requests_opd',NULL,'Reserved',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'D015D40BE1712EB7','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiFormulas" VALUES('FE387CFD-16EA-49C2-93A8-C3172F3A8887','C3',1,'published','rows','cases',NULL,NULL,NULL,'minutes(OpStartAt, OpEndAt)','0',0,'@maxCaseMinutes',1,'median {median(values):0} min',NULL,'8CA076FA57F46DBD','seed','2026-12-16 11:34:57.473895','seed','2026-12-16 11:34:57.473895');
CREATE TABLE "KpiGroups" (
    "Key" TEXT NOT NULL CONSTRAINT "PK_KpiGroups" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
INSERT INTO "KpiGroups" VALUES('A','Headline KPIs',1,'seed','2026-12-16 11:34:57.417738');
INSERT INTO "KpiGroups" VALUES('B','Data quality',4,'seed','2026-12-16 11:34:57.420942');
INSERT INTO "KpiGroups" VALUES('C','Intra-op KPIs',2,'seed','2026-12-16 11:34:57.420899');
INSERT INTO "KpiGroups" VALUES('D','Supporting KPIs',3,'seed','2026-12-16 11:34:57.420937');
CREATE TABLE "KpiParameters" (
    "Key" TEXT NOT NULL CONSTRAINT "PK_KpiParameters" PRIMARY KEY,
    "Label" TEXT NOT NULL,
    "Type" TEXT NOT NULL,
    "ValueJson" TEXT NOT NULL,
    "DefaultJson" TEXT NOT NULL,
    "Unit" TEXT NULL,
    "Min" REAL NULL,
    "Max" REAL NULL,
    "Description" TEXT NULL,
    "SortOrder" INTEGER NOT NULL,
    "SeedHash" TEXT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
INSERT INTO "KpiParameters" VALUES('alreadyApprovedPrefix','Already-approved reason prefix','text','"APPROVED"','"APPROVED"',NULL,NULL,NULL,'A DisApproved row whose rejection reason Category starts with this was approved on another request: left out of A2, D2, D3.',14,'292B3EBC073E9ED7','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('approvalTypes','Approval types in scope','list','[
        "INPATIENT",
        "INTERBRANCH REFERRAL",
        "INWARD REFERRAL PROCEDURE"
      ]','[
        "INPATIENT",
        "INTERBRANCH REFERRAL",
        "INWARD REFERRAL PROCEDURE"
      ]',NULL,NULL,NULL,'Approval Desk rows of these types count in A2, D2 and D3. Capitals and extra spaces are ignored.',13,'0122451B18236196','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('bookingBandPct','Booked-duration band','number','15','15','%',0.0,100.0,'Room time within ± this share of the reserved duration counts as accurate (C11); above is an overrun, below an early finish.',3,'3A4F81D5F301EFA1','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('clearLimitDaysDefault','Request → clearance limit (no target)','number','1','1','days',0.0,365.0,'The A3 limit for the ''over'' share and the exception list when A3 has no target.',11,'9FE9BABC934A3F6F','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('deletedStatus','Deleted SSI status','text','"DELETED"','"DELETED"',NULL,NULL,NULL,'SSI report rows with this Status are left out.',17,'5404A9FBECB4DECE','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('erConversionDays','ER conversion window','number','14','14','days',0.0,365.0,'An ER request counts as converted when its surgery is within this many days of the request (A8).',2,'723316A2F7636D4B','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('erValue','ER value (Admitted From ER)','text','"ER"','"ER"',NULL,NULL,NULL,'The value of Admitted From ER that means the request came from the emergency room.',16,'5D9ACED4B34827A9','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('maxAnaesthesiaMinutes','Longest valid anaesthesia time','number','720','720','min',1.0,2880.0,'Anaesthesia durations above this are left out (C14).',7,'086A8FBDA56E2A2C','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('maxCaseMinutes','Longest valid room / operation time','number','720','720','min',1.0,2880.0,'Room times and operation durations above this are left out as errors (C2, C3, C11, C13).',6,'3F991CA6B4824C30','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('maxExitMinutes','Longest valid exit time','number','120','120','min',1.0,1440.0,'Operation end → room out above this is left out (C5).',9,'984430B528178BFC','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('maxPrepMinutes','Longest valid preparation time','number','120','120','min',1.0,1440.0,'Room in → operation start above this is left out (C4).',8,'C00FA16168115647','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('maxTurnoverMinutes','Longest valid turnover','number','180','180','min',1.0,1440.0,'Gaps between cases in a room above this are left out (C6).',10,'7F0F5E50C4224836','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('onTimeGraceMin','On-time grace','number','15','15','min',0.0,240.0,'A case is on time when it enters the room no more than this many minutes after its reserved start (C7, C9, C10).',1,'222E24B3A3EDFE48','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('opdValue','OPD value (Admitted From ER)','text','"OPD"','"OPD"',NULL,NULL,NULL,'The value of Admitted From ER that means the request came from the clinic.',15,'12F928EEE53C8FB3','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('pendingAnaesthesiaResult','Cleared for booking (Anaesthesia Result)','list','[
        "CONFIRM OR BOOKING"
      ]','[
        "CONFIRM OR BOOKING"
      ]',NULL,NULL,NULL,'Anaesthesia Result values that mean the request is cleared for OR booking (D5). Capitals and extra spaces are ignored.',5,'EC362A445DC29348','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('pendingWindowDays','Pending-case window','number','30','30','days',1.0,365.0,'Requests of the last this many days (to the end of the week) are checked for a booking (D5).',4,'A7F1293B28A35EE3','seed','2026-12-16 11:34:57.473895');
INSERT INTO "KpiParameters" VALUES('reservationLimitDaysDefault','Clearance → reservation limit (no target)','number','3','3','days',0.0,365.0,'The A4 limit for the ''over'' share and the exception list when A4 has no target.',12,'C66203A559D253E0','seed','2026-12-16 11:34:57.473895');
CREATE TABLE "KpiParityResults" (
    "Code" TEXT NOT NULL CONSTRAINT "PK_KpiParityResults" PRIMARY KEY,
    "CheckedAt" TEXT NOT NULL,
    "Weeks" INTEGER NOT NULL,
    "Matches" INTEGER NOT NULL,
    "MismatchesJson" TEXT NULL
);
CREATE TABLE "KpiRejectionRules" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiRejectionRules" PRIMARY KEY,
    "Phrase" TEXT NOT NULL,
    "Category" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiRejectionRules" VALUES('233EB880-DD2E-48F9-A41A-06C8601FEA13','Cancel Duplicated Service','Technical',4);
INSERT INTO "KpiRejectionRules" VALUES('3AF7BAD7-5086-4D0D-B9ED-705378F1D4E5','No indication','Medical',2);
INSERT INTO "KpiRejectionRules" VALUES('4CAD7AC1-F1E7-49C1-8067-DE333ABE0B48','Need Justification','Medical',1);
INSERT INTO "KpiRejectionRules" VALUES('5D5DBACF-46D7-4DAE-BC57-DBC2FBD59F16','Cancel As per patient request','Unclassified',8);
INSERT INTO "KpiRejectionRules" VALUES('65101D0C-9918-4E47-8873-31558BBEC1F2','Change code','Technical',7);
INSERT INTO "KpiRejectionRules" VALUES('753F4A0B-214D-4363-A362-EE40F342CDE1','Cancel DAMA','Unclassified',9);
INSERT INTO "KpiRejectionRules" VALUES('79364F03-1D0B-4285-8741-1A831BBE632E','lacking the laboratory work up','Technical',5);
INSERT INTO "KpiRejectionRules" VALUES('E86019FF-34E5-4BA1-A131-A1C85AE87307','FU NEW BMR','Medical',3);
INSERT INTO "KpiRejectionRules" VALUES('EF72C3F4-AC2D-4A5B-AC90-C8705161003C','Cancel Not Covered Service','Policy',6);
CREATE TABLE "KpiSsiRows" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiSsiRows" PRIMARY KEY,
    "WeekId" TEXT NOT NULL,
    "RowNo" INTEGER NOT NULL,
    "SsiId" TEXT NULL,
    "SurgeryDate" TEXT NULL,
    "PatientId" TEXT NULL,
    "AdmissionNo" TEXT NULL,
    "OtReservationId" TEXT NULL,
    "OrRoom" TEXT NULL,
    "ProcedureCode" TEXT NULL,
    "ProcedureName" TEXT NULL,
    "Specialty" TEXT NULL,
    "Status" TEXT NULL,
    "Surgeon" TEXT NULL,
    "Anaesthetist" TEXT NULL,
    "RoomIn" TEXT NULL,
    "RoomOut" TEXT NULL,
    "AnaesthesiaStart" TEXT NULL,
    "AnaesthesiaEnd" TEXT NULL,
    "OperationStart" TEXT NULL,
    "OperationEnd" TEXT NULL,
    "RowJson" TEXT NULL,
    CONSTRAINT "FK_KpiSsiRows_KpiWeeks_WeekId" FOREIGN KEY ("WeekId") REFERENCES "KpiWeeks" ("Id") ON DELETE CASCADE
);
CREATE TABLE "KpiSurgeons" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiSurgeons" PRIMARY KEY,
    "HospitalId" TEXT NULL,
    "DisplayName" TEXT NOT NULL,
    "ReportName" TEXT NULL,
    "EmployeeNo" TEXT NULL,
    "Specialty" TEXT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiSurgeons" VALUES('074FA520-E506-49E9-A153-B169AB9A5B92','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. A''Mohsin Zakhary','ABDULMOHSIN ABDULRAHMAN A ALZAKRI','103323','General Surgery / Thoracic',74);
INSERT INTO "KpiSurgeons" VALUES('08F55C39-C04A-4568-9D1F-C6B38575AE40','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Muhammad Mousa Muhammad Abukhater','MUHAMMAD MOUSA MUHAMMAD ABUKHATER','325302','Bariatric',70);
INSERT INTO "KpiSurgeons" VALUES('09183766-1EF5-4395-8763-29B84C3EAFDD','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Abdullah Al Zahrani','ABDULLAH SAEED O ALZAHRANI','70368','Orthopedic',32);
INSERT INTO "KpiSurgeons" VALUES('0C6BD09F-BAC2-4EBB-A183-1FAC7196AB95','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Alhanouf Abdulrahman Alotaibi',NULL,'472387','General Surgery',68);
INSERT INTO "KpiSurgeons" VALUES('0D610048-6B90-4774-A7BF-F485EF1185E4','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Alya Shujaa A Almutairi','ALYA SHUJAA A ALMUTAIRI','442775','ENT',126);
INSERT INTO "KpiSurgeons" VALUES('0DB9DF21-A9A0-4AAB-BA77-987DF1EF3A26','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ahmed Al Roqi','AHMAD ALROQI','139867','ENT',109);
INSERT INTO "KpiSurgeons" VALUES('0DE1C7CC-B4D9-45E5-A5CB-3394BB0F6304','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Salem Mohammed S Alzaid',NULL,'436726','Ophthalmology',155);
INSERT INTO "KpiSurgeons" VALUES('0DE386C3-DB20-4CF6-8139-6A14AE09B507','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Waleed Khaleed Alhoshan','WALEED KHALEEL ALHOSHAN','263022','Orthopedic Surgery',91);
INSERT INTO "KpiSurgeons" VALUES('111A515D-1BD3-4515-A444-932BE8E9465C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Rabea Hussameldin Habib','RABEA HUSSAMELDIN HABIB','461020','Orthopedic Surgery',99);
INSERT INTO "KpiSurgeons" VALUES('113DF366-DF9E-4406-98AC-EB291D36BB0A','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ali Al Zahrani','ALI M. EID ZAHRANI','186702','General Surgery',58);
INSERT INTO "KpiSurgeons" VALUES('13FBDAAC-93C4-4B1F-965E-348FA4236C04','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Saad Abdulaziz Alhaddab','SAAD ABDULAZIZ A HADDAB','235519','Ophthalmology',142);
INSERT INTO "KpiSurgeons" VALUES('14680FAE-8E1F-465F-9E0C-184A533FD132','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Omar Saad M Alhadlaq','OMAR SAAD M ALHADLAQ','356763','Ophthalmology',147);
INSERT INTO "KpiSurgeons" VALUES('165EAC33-8B2B-4BFF-A6BB-E33DF3F809E0','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Shaker Osaywid Alreshidi','SHAKER OSAYWID EID ALRESHIDI','315624','Ophthalmology',145);
INSERT INTO "KpiSurgeons" VALUES('16A6FE5D-E5F5-4BFB-ADC9-0BBF0CC4FD6E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Shazia Maqsood','SHAZIA MAQSOOD MUHAMMAD TARIQ','4709','OB GYNE',40);
INSERT INTO "KpiSurgeons" VALUES('190E1DC2-4A9F-4572-B6C7-200119EB4F17','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','DR. ZEINA RAYMOND SAWAYA','ZEINA RAYMOND SAWAYA','290586','General Surgery',4);
INSERT INTO "KpiSurgeons" VALUES('19312CC8-B017-44FF-8D3D-ABC0280F4D23','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Jaber Al Shammari (MGI)','JABER OBAID L ALSHAMMARI','70783','ENT',18);
INSERT INTO "KpiSurgeons" VALUES('1C840C1F-E5C5-4C5E-9F03-1FDD5960CAB6','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Arshad Mahmood Bhatti','ARSHAD MAHMOOD BHATTI','16377','Orthopedic',34);
INSERT INTO "KpiSurgeons" VALUES('1D8EE17E-8221-4232-B1F8-353AA32E4E39','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Khaled Kamel Bedaiwi','KHALED KAMEL BEDAIWI','267751','Urology',186);
INSERT INTO "KpiSurgeons" VALUES('1F54F2D4-4CB9-4A48-85FA-62E18606F960','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Hanadi Hussein','HANADY HUSSEIN WAHDOW','466121','General Surgery',6);
INSERT INTO "KpiSurgeons" VALUES('26C65A01-04F3-4050-B2E8-5BD1E079DF7E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Prof. Khaled AlSaleh','KHALID A. ALSALEH','70945 - 2','Neuro Surgery / Spinal',86);
INSERT INTO "KpiSurgeons" VALUES('2A54AD4C-8038-4FFA-A08D-E53E09B5AB81','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ameen Saim Aldahar',NULL,'469746','General Surgery / Thoracic',76);
INSERT INTO "KpiSurgeons" VALUES('2A6852C1-5A4E-479C-9A04-AC8965995411','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammed Saleh Al Harbi','MOHAMMED AL HARBI','349022','Orthopedic Surgery',103);
INSERT INTO "KpiSurgeons" VALUES('2AE17632-D302-4197-8F48-A1825E30E13C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Raed Abdullah Al Asmi','RAED ABDULLAH AL ASMI','268282','Urology',185);
INSERT INTO "KpiSurgeons" VALUES('2CC7AA60-08CA-428C-BD7D-AEDB9A7CABCC','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Abdullah Sultan Alessimi','ABDULLAH SULTAN D ALESSIMI','175802','Urology',182);
INSERT INTO "KpiSurgeons" VALUES('2D549CEB-76D8-4F38-B19C-BAB47AF2DFE5','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Khaled Albahoth','KHALID IBRAHIM ALBAHOOTH','276210','General Surgery',72);
INSERT INTO "KpiSurgeons" VALUES('36817BE0-7699-46BE-889C-6A84EAD8D018','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Jose Antonio Campos Sanudo','JOSE ANTONIO CAMPOS SANUDO','398494','Urology',22);
INSERT INTO "KpiSurgeons" VALUES('3A7A3038-719E-4A94-888F-79A888255A23','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.David Berro','DAVID HASSANEIN BERRO','324902','Neuro Surgery / Spinal',13);
INSERT INTO "KpiSurgeons" VALUES('3AF51334-EFEB-4445-84D7-8A1D54EB3914','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Faisal Abdullah Al Rashed','FAISAL AL RASHED','468923','Ophthalmology',150);
INSERT INTO "KpiSurgeons" VALUES('3C553B35-FCE6-45EE-946C-28FBFDDD9F3B','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Sewaillem Al Mutairy-Thoracic','SEWAILLEM TALIE S ALMUTAIRY','118890','General Surgery / Thoracic',73);
INSERT INTO "KpiSurgeons" VALUES('3D5E9CA9-8007-4F78-B702-BFE82605380A','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Prof. Surayie Al Dousary','SURAYIE HAMED M ALDOUSARY','70998','ENT',105);
INSERT INTO "KpiSurgeons" VALUES('3E6E0B8E-B530-4C96-A01B-03CCC0531F73','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mariam Saleh Alamro','MARIAM SALEH ALAMRO','353223','ENT',121);
INSERT INTO "KpiSurgeons" VALUES('3EA7EFA0-5C2D-42F2-B727-6F043A756697','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammed Mubarak Aldossary','MOHAMMED MUBARAK A ALDOSSARY','274203','Ophthalmology',144);
INSERT INTO "KpiSurgeons" VALUES('41B3CF87-9311-4999-9E2D-B650C705F9F5','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Musaad Humoud Alhamzah','MUSAAD HUMOUD IBRAHIM ALHAMZAH','261687','General Surgery / Vascular',81);
INSERT INTO "KpiSurgeons" VALUES('42FF6E66-147C-47A0-BB4E-6724372EF029','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Eman Abdullah Hajr','EMAN ABDULLAH HAJR','255983','ENT',113);
INSERT INTO "KpiSurgeons" VALUES('45E18D57-9C58-46F5-9E51-A83BB5BBFD4C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Bader Mohammed S Alhazzaa','BADER MOHAMMED S ALHAZZAA','399581','Ophthalmology',148);
INSERT INTO "KpiSurgeons" VALUES('466689C1-334B-4389-9101-4AF055C2626C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mansoor Alam Farooqi','MNSSOR ALAM FAROOQUI FAROUQUI','12337','Ophthalmology',146);
INSERT INTO "KpiSurgeons" VALUES('4700FB69-23D5-4A66-B92E-DDA9A30A9D52','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Hassan Ahmed Robaidi','HASSAN AHMED ROBAIDI','218899','General Surgery / Thoracic',77);
INSERT INTO "KpiSurgeons" VALUES('47755866-1D56-4040-8865-735CA60436E1','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdullah Fahad M Alotaibi','ABDULLAH FAHAD M ALOTAIBI','462884','Orthopedic Surgery',100);
INSERT INTO "KpiSurgeons" VALUES('479329CD-30FC-4299-BEB0-C6180A3B28BB','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Shadi Al Hrafsheh','SHADI MOHAMMAD MANSOUR ALSARHAN','228796','Ophthalmology',28);
INSERT INTO "KpiSurgeons" VALUES('47E9EAB9-B150-4E8D-BB2B-D0E7AABDF136','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Zainab Kalefa N Alabdullh','ZAINAB KHALEFA ALABDULLH','464283','OB GYNE',52);
INSERT INTO "KpiSurgeons" VALUES('496B67D8-F211-4CA5-8723-0E2B2C2FBA1A','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Khaled Ali Abdullah Abbas','KHALED ALI ABDULLAH ABBAS','456428','Orthopedic',38);
INSERT INTO "KpiSurgeons" VALUES('4DA2622D-DCE2-43AF-9A11-D44CCFDD0EDE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ibrahim Abdulaali','IBRAHIM ABDULAALI','173117','Urology',183);
INSERT INTO "KpiSurgeons" VALUES('4E5063A3-5F1B-4020-8A4C-307616A2D797','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Zainul Abideen P. A.','ZAINUL ABIDEEN PULPATTIL AREAKAT','16111','Ophthalmology',27);
INSERT INTO "KpiSurgeons" VALUES('4F4753A1-22FC-40A0-9E14-1FE462D3B9CA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Khlood Razook Naom','KHLOOD RAZZOK NAOM','100793','OB GYNE',43);
INSERT INTO "KpiSurgeons" VALUES('4F63ECEF-9F17-46E4-8177-69FFCE6D96C3','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hanaa Hussain Mubarak','HANA HUSSAIN M MUBARAK','335142','OB GYNE',171);
INSERT INTO "KpiSurgeons" VALUES('5354B8E2-9108-44ED-B2F9-0D523E30968E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Khalid Fahad Alhuthaily','KHALID FAHAD A ALHUTHAILY','330344','ENT',119);
INSERT INTO "KpiSurgeons" VALUES('53E55649-7090-4834-B92D-24B49946B6FA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Turki Mohammed S Bin Mahfouz','TURKI MOHAMMED SALEM BIN MAHFUTH','246502','ENT',115);
INSERT INTO "KpiSurgeons" VALUES('5406CAAE-880E-4319-9386-AB5F2099D0B7','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ali Al Orainy','ALI NASIR A ALORAINY','70540','Ophthalmology',137);
INSERT INTO "KpiSurgeons" VALUES('56442770-A1C2-48DA-BB79-74AAA08676F4','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hatem Ali AlZahrani','HATEM ALI M AL ZAHRANI','170853','ENT',110);
INSERT INTO "KpiSurgeons" VALUES('5A905A59-DA03-4461-8D5F-3C028CF4058E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdullah Alfakhri','ABDULLAH ALFAKHRI','205675','Urology',184);
INSERT INTO "KpiSurgeons" VALUES('5AB23512-1FD1-4106-904E-A0C43891FC48','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ahmed Saleh M Alotaibi','AHMED SALEH ALOTAIBI','463902','Plastic Surgery',176);
INSERT INTO "KpiSurgeons" VALUES('5B5621C5-6F88-4A52-B749-983F4A8623C4','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Maroun Abou Nader','MAROUN ABOU NADER','13931','Neuro Surgery / Spinal',12);
INSERT INTO "KpiSurgeons" VALUES('5BE00038-2B9B-4718-AB22-923750091E36','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hossam Hassan A Nasr','HOSSAM HASSAN NASR','472689','General Surgery / Vascular',80);
INSERT INTO "KpiSurgeons" VALUES('5CE2F13A-26E6-426E-A982-1377E2DB0C59','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Wajeih Yousef Al-Aali','WAJEIH AL-AALI','265944','OB GYNE',48);
INSERT INTO "KpiSurgeons" VALUES('5E277086-FA35-4DB2-BA1B-2073861BA2FA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Abdullah Al Khayal','ABDULLAH AL KHAYAL','160285','Urology',180);
INSERT INTO "KpiSurgeons" VALUES('60C86AC0-6F53-4C94-8398-511E05A1F33D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Nazia Tabassum Tariq','NAZIA TABASSUM','407713','OB GYNE',51);
INSERT INTO "KpiSurgeons" VALUES('647E228B-D696-4222-A115-F7FC371F48D3','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammed Saeed S Alharbi (oufi)','MOHAMMED ALOUFI','192404-2','Orthopedic Surgery',95);
INSERT INTO "KpiSurgeons" VALUES('6485FCAA-6654-403E-8711-30AB5AB114E4','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammed Al Sebayel',NULL,'241221','General Surgery',60);
INSERT INTO "KpiSurgeons" VALUES('67E64D0F-30AE-4245-8286-6C62A13D4805','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Yazeed Abdulelah Al Sulaiman','YAZEED ABDULILAH SULAIMAN ALSULIMAN','270063','ENT',114);
INSERT INTO "KpiSurgeons" VALUES('69E0040A-FA71-4532-B65A-CCA7B84438DF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','DR. SULTAN EIDAH AAWAD AL ZAAIDI','SULTAN EIDAH A ALZAAIDI','70898','Ophthalmology',139);
INSERT INTO "KpiSurgeons" VALUES('6A1C0B3E-F0D2-40E5-8C65-B13D33187F97','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammed Hisham Tawfik','HISHAM TAWFIK','8009','ENT',15);
INSERT INTO "KpiSurgeons" VALUES('6AC700C1-65CE-4A78-A325-FC32A6F91841','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Marzouqi Abdulaziz Salamah','MARZOUQI ABDULAZIZ SALAMAH','467278','ENT',135);
INSERT INTO "KpiSurgeons" VALUES('6C64AC50-5944-470B-B6CD-F601E20DA175','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Talal Al Shehri','TALAL ABDULLAH ALSHEHRI','378864','Orthopedic Surgery',102);
INSERT INTO "KpiSurgeons" VALUES('6DEA0D0C-8FB5-43F5-B1FC-F50810BE22FB','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Noof Al-Ananzi','NOOF AL-ANANZI','236478','OB GYNE',165);
INSERT INTO "KpiSurgeons" VALUES('6F0086B7-7F6D-4C3E-8BD6-E94D005D819D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Sameer Abdulrahman Al Bahkaly',NULL,'70647-2','ENT',117);
INSERT INTO "KpiSurgeons" VALUES('71851340-0EE3-4F46-B427-468726B7B16F','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammad Ayed Hazzazi','MOHAMMAD AYED ALHAZZAZI','205381','Ophthalmology',141);
INSERT INTO "KpiSurgeons" VALUES('745A6271-3887-4FCE-927F-8AF05CCD81D8','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Riyadh Alhedaithy','RIYADH ALHEDAITHY','196753','ENT',112);
INSERT INTO "KpiSurgeons" VALUES('7488FCAA-D2F3-4216-9002-48F58322420B','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Alwaleed Khalid Alammar','ALWALEED KHALID ALAMMAR','463904','Plastic Surgery',175);
INSERT INTO "KpiSurgeons" VALUES('74F6247B-ECE2-49E7-9922-7F8396FEE8E6','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Dalal Suttam Theyab Al Shammeri','DALAL SUTAM TH ALSHAMMARI','148343','IVF - OB GYNE',158);
INSERT INTO "KpiSurgeons" VALUES('75105A71-335D-4E2F-AF90-A7DD4CEFC57E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulaziz Saud A Alenazi','ABDULAZIZ SAUD ALENAZI','399205','ENT',127);
INSERT INTO "KpiSurgeons" VALUES('75D8CC7A-D358-4C00-BE13-7498CFB752C9','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammed Tayeb O Hazazi','MOHAMMED TAYEB HAZAZI','443728','ENT',128);
INSERT INTO "KpiSurgeons" VALUES('75EFD0BF-B236-4C57-A6CD-92992B275C59','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammad Abdullah S Meaigel','MOHAMMAD ABDULLAH MEAIGEL','435544','General Surgery',65);
INSERT INTO "KpiSurgeons" VALUES('75FE9D7A-309A-4D55-950F-2AD0C1784F75','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Elham Abdulqader Bamanie','ELHAM ABDULQADER BAMANIE','239204','OB GYNE',166);
INSERT INTO "KpiSurgeons" VALUES('773B01EF-6A39-43D7-BB17-5DF93082E5FF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nawal Shahhad Hamed Al-Braikan','NAWAL SHAHHAD HAMED AL-BRAIKAN','326103','OB GYNE',169);
INSERT INTO "KpiSurgeons" VALUES('784D169F-69DA-4987-B48E-82D22806C553','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Bader Fahad N Alanazi','BADER FAHAD ALANAZI','464662','Ophthalmology',153);
INSERT INTO "KpiSurgeons" VALUES('7AE2FD05-81E6-4BBC-9C9C-5349EC34B8EE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Sami Alhawassi','SAMI ALHAWASSI','230358','General Surgery',2);
INSERT INTO "KpiSurgeons" VALUES('7C950EC4-6D17-4026-AD7F-839C60EE37EF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ahmad Omar R Bogari','AHMAD BOGARI','397800','ENT',129);
INSERT INTO "KpiSurgeons" VALUES('7ECB5E75-F086-4EF7-86D9-FF45323AE0D1','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Yasser Ahmed Al Alhaddab','YASSER AHMED AL ALHADDAB','322485','Orthopedic Surgery',94);
INSERT INTO "KpiSurgeons" VALUES('7EDFC7EC-1E21-45F9-9DAB-4A00BA11482B','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Huda Abdulaziz Alshnaiber','HUDA ABDULAZIZ A ALSHENAIBIR','269362','OB GYNE',167);
INSERT INTO "KpiSurgeons" VALUES('8023C194-681E-4146-8E97-A2E545AAAE01','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulrahman Abdullah Al Humaizi','ABDULRAHMAN ABDULLAH H ALHUMAIZI','163673','ENT',116);
INSERT INTO "KpiSurgeons" VALUES('8194683B-7F06-458A-BFDC-FCAEB8303804','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdullah Abdulrahman Almassod','ABDULLAH ABDULRAHMAN A ALMASSOD','253085','Bariatric',69);
INSERT INTO "KpiSurgeons" VALUES('824CB0E6-70B0-4706-834E-B5728CAB056E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Athanasios Papachristos','ATHANASIOS PAPACHRISTOS','16148','Orthopedic',33);
INSERT INTO "KpiSurgeons" VALUES('8288CB92-03E3-47A6-9032-40A8BE4A9E68','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abrar Khalid Alsalamah','ABRAR ALSALAMAH','468924','Ophthalmology',151);
INSERT INTO "KpiSurgeons" VALUES('8413385D-3C2E-49B6-87CE-98FC191662C7','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammad Saleh','MOHAMMAD SALEH','311582','Ophthalmology',29);
INSERT INTO "KpiSurgeons" VALUES('85DB856E-67D1-4E7A-8B6B-269D847ED6B8','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Bayan Salman M Jan','BAYAN SALMAN M JAN','470889','ENT',19);
INSERT INTO "KpiSurgeons" VALUES('85F4743A-FC84-444E-A072-539B09F71E48','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Bandar Obaid Alsubaie','BANDAR OBAID SULOBI ALSUBAIE','327542','Neuro Surgery / Spinal',14);
INSERT INTO "KpiSurgeons" VALUES('85FFFAFA-56CF-47DD-8F1B-156402FBE92E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Zahra Radhi Almatar','ZAHRA RADHI AL MATAR','412485','General Surgery / Pediatric Surgery',9);
INSERT INTO "KpiSurgeons" VALUES('874898AE-8599-4356-90B9-EA9834C295CA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Musaed Fahad Saad Rayzah','MUSAED FAHAD SAAD RAYZAH','199169-2','General Surgery',62);
INSERT INTO "KpiSurgeons" VALUES('88399C3F-C4D8-4D36-B5DC-C0574B30C0AF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulrahman Hasan I Alfageeh','ABDULRAHMAN HASAN I ALFAGEEH','336442','Orthopedic Surgery',96);
INSERT INTO "KpiSurgeons" VALUES('889459FE-1BA0-4591-8ECD-266CE58B9F3C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Jehad Mohammed Abu Daia','JEHAD MOHAMED ABU DAIA','6770','General Surgery / Pediatric Surgery',7);
INSERT INTO "KpiSurgeons" VALUES('88C10FB8-D2F4-4B18-A304-2C377AE3657D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Faisal Rashed Alzahrani','FAISAL RASHED ALZAHRANI','398131','ENT',124);
INSERT INTO "KpiSurgeons" VALUES('89F59436-DA09-471E-87B0-3B0E1788D040','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ayman Saeed M Bahatheq',NULL,'314402','Neuro Surgery / Spinal',87);
INSERT INTO "KpiSurgeons" VALUES('8A93369C-5EE2-4DD6-9D88-B9B8D06E6D9D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulaziz Abdullah Almulhem','ABDULAZIZ ABDULLAH ALMULHEM','467578','General Surgery',66);
INSERT INTO "KpiSurgeons" VALUES('8AE1C608-8015-4F53-9EA5-E6CBC5177B0F','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nazha Mohmoud Chahine','NAZHA MAHMUD CHAHINE','12492','OB GYNE Specialist',55);
INSERT INTO "KpiSurgeons" VALUES('8CE1019D-4A15-4E66-AE10-4DBE633F0D18','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Aisha Al Asmari','AISHA SULIMAN MOHAMMED ALASMARI','339622','OB GYNE',172);
INSERT INTO "KpiSurgeons" VALUES('8E34F4CC-D999-4AA1-A965-FBEBA67162D5','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ziad Bataineh','ZIAD AHMED MAHD BATAINEH','240442','General Surgery / Pediatric Surgery',8);
INSERT INTO "KpiSurgeons" VALUES('8EA6454C-4A4A-4DD0-BEC0-0B929B49DEE2','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nazir El Khatib','NAZIR SALIM EL KHATIB','361362','ENT',17);
INSERT INTO "KpiSurgeons" VALUES('8F143BF5-CDD2-401E-B4EA-334FB1270ACE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Faisal Sami Alshenaiber',NULL,'466984','Orthopedic Surgery',101);
INSERT INTO "KpiSurgeons" VALUES('8FA0D7B3-CF55-4217-B732-61ADA4C60BA1','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Yahya Abdulaziz Al Zahrani','YAHYA ABDULAZIZ M ALZAHRANI','202190','OB GYNE',163);
INSERT INTO "KpiSurgeons" VALUES('8FA7BB54-070E-44E2-920E-FAD8112DB366','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Wisam Abdulwahab Al Zeer','WISAM AL ZEER','7082','OB GYNE Specialist',54);
INSERT INTO "KpiSurgeons" VALUES('922AA913-0A42-4870-A0E6-1A32C5552AEA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Moutasem Abdulrahim Azzubi','MOUTASEM AZZUBI','420143','Neuro Surgery / Spinal',85);
INSERT INTO "KpiSurgeons" VALUES('96DC9548-F405-42B3-970B-2A48788A8808','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Yahya Ghazwani','YAHYA QASIM M GHAZWANI','70906','Urology',178);
INSERT INTO "KpiSurgeons" VALUES('98133422-ABAC-4C15-9DFA-EA55D847D105','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Alla Battah Al Khezzi','ALLA BATTAH AL KHEZZI','326262','OB GYNE',170);
INSERT INTO "KpiSurgeons" VALUES('987D125B-A73F-4104-9B88-BA6785AC65CE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammed Abdullah Z Alshahrani','MOHAMMED ALSHAHRANI','355644','ENT',120);
INSERT INTO "KpiSurgeons" VALUES('9928C834-962A-4D53-A859-30A455D2FC18','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Yazeed Mashouq','YAZEED ABDULAZIZ ALMASHOUQ','465958','General Surgery / Vascular',79);
INSERT INTO "KpiSurgeons" VALUES('9D3DBECB-899D-48FE-8F51-B663075075CB','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammed Sultan A Albokashy','MOHAMMED SULTAN A ALBOKASHY','463639','ENT',132);
INSERT INTO "KpiSurgeons" VALUES('9ECDB107-DCC7-41B1-820E-24F1663752FA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Rawan Salem Alayed',NULL,'466457','ENT',134);
INSERT INTO "KpiSurgeons" VALUES('A05C7B6B-839A-4CCB-B4A8-C28B305FE35C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Moez Quertatani','MOEZ ALARABI OUERTATANI','245581','Orthopedic',36);
INSERT INTO "KpiSurgeons" VALUES('A1171BF4-3455-42B8-9910-5431CA5771E5','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Youssuf Abdullah Al Suhaibani','YOUSSUF ABDULLAH M ALSUHAIBANI','70546','General Surgery',63);
INSERT INTO "KpiSurgeons" VALUES('A17EB128-C7E0-4808-B1F7-0E1BBAA358EE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Khalida Al Otaibi','KHALIDAH HAMAD A ALOTAIBI','70391','OB GYNE',161);
INSERT INTO "KpiSurgeons" VALUES('A2B53AE6-2A65-4A1E-AB46-091A266B287D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Abeer Saleh Othman','ABEER SALEH ABED OTHMAN','7485','ENT',16);
INSERT INTO "KpiSurgeons" VALUES('A2E3EBD1-30D2-42A1-81AA-E99F96492785','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Yahya Mohammed Alyamani','YAHYA MOHAMMED Y ALYAMANI','305202','OB GYNE',168);
INSERT INTO "KpiSurgeons" VALUES('A3634D30-2AC3-48B2-8FC6-9D4631D43207','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Thana Mohammed Ahmed Bashir','THANA MOHAMMED AHMED BASHIR','6486','OB GYNE',45);
INSERT INTO "KpiSurgeons" VALUES('A5E7E6C3-48F1-4E33-8D09-BF11C7EDDA5E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Saci Oulhaci','SACI OULHASI','12651','Ophthalmology',26);
INSERT INTO "KpiSurgeons" VALUES('A608A22D-DF91-4A91-B523-61FC66E58D48','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulrahman Saad Saud Alhomoud','ABDULRAHMAN ALHOMOUD','453169','Ophthalmology',149);
INSERT INTO "KpiSurgeons" VALUES('A6123A8F-2915-413A-BDEC-5C177122915B','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Khalid Mohammad Alshomar','KHALID MOHAMMAD ALSHOMAR','467320','Ophthalmology',154);
INSERT INTO "KpiSurgeons" VALUES('A659443E-C8B0-4D71-AF5C-75AE42C4935E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ranya Abdulkarim Adel Abdeljabbar','RANYA ABDULKARIM ADEL ABDELJABBAR','208676','OB GYNE',44);
INSERT INTO "KpiSurgeons" VALUES('A70E3819-CE5A-449F-8517-F28A8E1DE63D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammed Fahad M Alateeq',NULL,'464744','ENT',133);
INSERT INTO "KpiSurgeons" VALUES('A7E684CD-48C2-45CC-BCD8-3EE8184D482A','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nuha Al rayes','NUHA SALEM ALRAYES','185923','ENT',125);
INSERT INTO "KpiSurgeons" VALUES('A88797C5-B07D-4202-B237-3236BE036CB6','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Abdullah Al Garni','ABDULLAH AYED Z ALGARNI','122890','General Surgery',57);
INSERT INTO "KpiSurgeons" VALUES('A8ADB43B-BD28-43E6-B249-829EAF5D1A10','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Mohammed Sulaiman Halawani','MOHAMMED SULAIMAN S HALAWANI','322486','ENT',118);
INSERT INTO "KpiSurgeons" VALUES('A91C3AF3-4960-4EAB-B72E-E373CB1E5797','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ibtesam Fawaz Khalaf Al-Shammari','IBTESAM FAWAZ K ALSHAMMARI','251362','IVF - OB GYNE',159);
INSERT INTO "KpiSurgeons" VALUES('A91F304B-1CC5-41C1-AFC6-4AF5C8720F3E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Saddam Al Demour','SADDAM AL DEMOUR','275502','Urology',24);
INSERT INTO "KpiSurgeons" VALUES('A9D603B3-CA9F-4037-B966-DBC9E47CFF9C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Othman Mosa Alhammad','OTHMAN MOSA ALHAMMAD','185667','Neuro Surgery / Spinal',83);
INSERT INTO "KpiSurgeons" VALUES('AAF58777-0A79-4577-9D10-B04D0A3C101E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. FAHAD MANSOOR ALFARDAN','FAHAD MANSOOR F ALFARDAN','70865','Ophthalmology',138);
INSERT INTO "KpiSurgeons" VALUES('AB463B96-60CC-4FE0-8E16-BFCA8902DC24','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Amjaad Battah Alkhezzi','AMJAAD BATTAH ALKHEZZI','334402','General Surgery / Vascular',78);
INSERT INTO "KpiSurgeons" VALUES('ACACDF7D-BA05-454C-A86E-80A7B6DF7FD5','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Rania Attab','RANIA AL ATTAB','120757','OB GYNE',50);
INSERT INTO "KpiSurgeons" VALUES('ACBC0619-133D-4165-A0AA-82352FC12DFB','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Rifan Aedh Ayami','RIFAN ALYAMI','467747','General Surgery',67);
INSERT INTO "KpiSurgeons" VALUES('AD22D7CB-FF47-4A4C-9632-A65F52194DD2','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Husam Nemer','HUSAM YASSER NEMER','6243','Orthopedic',39);
INSERT INTO "KpiSurgeons" VALUES('AD757E5C-EB85-4433-81A6-A97209E8B0EF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Richard Knobloch','RICHARD KNOBLOCH','416419','Orthopedic',37);
INSERT INTO "KpiSurgeons" VALUES('B28929DC-ED69-4BEA-90C7-835D41F8BDD4','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Faisal Aydh A Alotaibi','FAISAL AYDH A ALOTAIBI','327922','Bariatric',71);
INSERT INTO "KpiSurgeons" VALUES('B2B70D9D-EE52-4F49-8B70-8FF3FC39B9DE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hana Al Madani','HANA IBRAHIM A ALMADANI','70462','OB GYNE',160);
INSERT INTO "KpiSurgeons" VALUES('B5862CEF-3B68-43BC-B923-5EC28356BAF1','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ahmad Abdullah Ali Al-Saghir','AHMED ABDULLAH ALI ALSAGHIR','233626','Orthopedic Surgery',92);
INSERT INTO "KpiSurgeons" VALUES('B5A6EBB4-5B91-442C-A703-E3E402179AF3','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Amal Hemidan','AMAL IBRAHIM N ALHEMIDAN','70361','Ophthalmology',136);
INSERT INTO "KpiSurgeons" VALUES('B5A9DAAC-7021-4077-9004-C8DDEF92175D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nabila Abu Tahoun','NABILA ABO TAHOUN','13557','OB GYNE',49);
INSERT INTO "KpiSurgeons" VALUES('B8682928-1CB4-4BC5-8509-44243D7F5A02','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Faisal Abdullah Alosamey','FAISAL ABDULLAH AHMED ALOSAMEY','458034','ENT',131);
INSERT INTO "KpiSurgeons" VALUES('B880D9EC-839B-4CBB-B3DC-AFF1E191919C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Emran Elgadiem','EMRAN ALGADIEM','425464','Plastic Surgery',11);
INSERT INTO "KpiSurgeons" VALUES('B9D41096-884F-4EF5-B6C6-D4AC1BC03697','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammed Al Abdulmohsin','MOHAMMED ALABDULMOHSIN','450142','General Surgery / Thoracic',75);
INSERT INTO "KpiSurgeons" VALUES('BAA6FD2F-078D-4067-B02C-945B86A59365','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Heba Eiad A Alfaris','HEBA EIAD ALFARIS','404289','General Surgery',64);
INSERT INTO "KpiSurgeons" VALUES('BE158393-762A-4872-BE54-B25E0BD2D9D3','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Saad Al Saleh','SAAD ABDULRAZZAK M ALSALEH','118790','ENT',108);
INSERT INTO "KpiSurgeons" VALUES('BECC3147-52C4-440A-A826-17CFF99A46C2','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hamad Mohammed Alsulaiman','HAMAD MOHAMMED ALSULAIMAN','472469','Ophthalmology',156);
INSERT INTO "KpiSurgeons" VALUES('BF83C74C-FE0F-4569-A90C-7870855A1071','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hammad Akram','HAMMAD AKRAM MUHAMMAD AKRAM QURESHI','8217','General Surgery',1);
INSERT INTO "KpiSurgeons" VALUES('C15B73C0-147C-40C9-AB11-7E45ADFF5769','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Salwa Ahmad Ibrahim','SALWA AHMED MOHAMMED IBRAHIM','6443','OB GYNE',41);
INSERT INTO "KpiSurgeons" VALUES('C462DF94-1EBF-4316-BF36-AD07E94A79DC','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mohammed Abdulkader I Jomah','MOHAMMED JOMAH','397577','ENT',122);
INSERT INTO "KpiSurgeons" VALUES('C63C8743-F75B-4FA9-B01C-4C4DEDE6A8B1','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Fahad Al Yami','FAHAD ALI H ALYAMI','127118','Urology',179);
INSERT INTO "KpiSurgeons" VALUES('C77D772D-B338-430C-9986-827191B64BED','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Saad Al Shehri','SAAD AHMAD M ALSHEHRI','70365','General Surgery',56);
INSERT INTO "KpiSurgeons" VALUES('CC639BDF-5361-409F-9D3D-F38864F4C072','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulrahman Ali Alomair','ABDULRAHMAN ALI ALOMAIR','308902','Orthopedic Surgery',93);
INSERT INTO "KpiSurgeons" VALUES('CCAFA5FB-0DCC-4F94-8154-386E4A289A4D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ahmad Abdulaziz Al Dakhail','AHMAD ABDULAZIZ AL DAKHAIL','458322','ENT',130);
INSERT INTO "KpiSurgeons" VALUES('CD42BC49-0BBA-4AAB-8930-44101997CCE3','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Jawaher Thamer Al Bosieys','JAWAHER THAMER AL BOSIEYS','196047','OB GYNE',164);
INSERT INTO "KpiSurgeons" VALUES('CDBC451C-6EDE-426C-852D-EF6DAD5BAE85','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Ayyob Al Alqarni','AYYOB ALI A ALQARNI','202476','General Surgery',59);
INSERT INTO "KpiSurgeons" VALUES('CE2C628B-5F5A-484E-B3AE-DBA23A8FCD4B','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Saad Al Asiri','SAAD MOHMD S ASIRI','70099','ENT',104);
INSERT INTO "KpiSurgeons" VALUES('D346BCB0-06D6-4C58-BD47-77EC87F5E208','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Michel Hamam','MICHEL HAMAM','445442','Ophthalmology',30);
INSERT INTO "KpiSurgeons" VALUES('D38EE577-46EF-4945-AC14-9399F04FFBBE','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Saleh Azzam','SALEH SULAIMAN A ALAZZAM','70360','Orthopedic Surgery',88);
INSERT INTO "KpiSurgeons" VALUES('D3E39940-C66C-4EBD-ABD2-C09A315B056F','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Elias Khoury','ELIAS KHOURY','330802','General Surgery',3);
INSERT INTO "KpiSurgeons" VALUES('D4AAF54A-3180-49B4-A1B7-3EBF2671524E','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Amr Jad','AMR MOMTAZ A JAD','70818','Urology',21);
INSERT INTO "KpiSurgeons" VALUES('D4AF8737-8F1E-44D3-876D-D59FE40AFF40','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Al Johara Mutawa- OB','JAWHARA ABDULLAH M ALMOTAWA','70228','IVF - OB GYNE',157);
INSERT INTO "KpiSurgeons" VALUES('D6D8A503-811C-48F5-A74E-465857D8DC57','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Khalid Abdullah Alzoman','KHALID ABDULLAH ALZOMAN','310562','General Surgery',61);
INSERT INTO "KpiSurgeons" VALUES('D76B3EEA-6AD9-441B-9892-0B010B081D21','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Sharif Al Matrafi','SHARIF DHAHER THANI ALMATRAFI','343901','ENT',123);
INSERT INTO "KpiSurgeons" VALUES('D82B68F5-FF9D-47B8-8635-A7390520A8BA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Huwaida Mohamed Elattia','HOWIDA MOHAMMED ALAMIN ALATAIA','8312','OB GYNE',42);
INSERT INTO "KpiSurgeons" VALUES('D95A389F-D9B6-4357-A2F0-1E14D1457FCF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Omar Mohammad A Aljebreen','OMAR MOHAMMAD ALJEBREEN','418469','Orthopedic Surgery',97);
INSERT INTO "KpiSurgeons" VALUES('DC25F860-BC64-4E7F-B210-B7DF67C9DF15','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Zubda Malik','ZUBDA MALIK','455340','Urology',25);
INSERT INTO "KpiSurgeons" VALUES('E037DDB2-5120-4EC2-BC26-45434F57A334','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ahmed Dkhyll','AHMED MOHAMMED AL DKHYYAL','101801','ENT',106);
INSERT INTO "KpiSurgeons" VALUES('E0BF47E4-B5CB-48DD-AB51-2F7F88380449','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nawal Abdullah R Alharbi','NAWAL AL HARBI','101548','OB GYNE',174);
INSERT INTO "KpiSurgeons" VALUES('E246BD60-8188-41A8-95FE-3BABCFBAEB84','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mustafa Saud Alghanbar -Pedia','MUSTAFA SAUD S ALGHANBAR','70875','Urology',177);
INSERT INTO "KpiSurgeons" VALUES('E56F71C7-6D49-48C6-8734-16B3C1346C2C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Prof. Salem Zahrani','SALEM MOHAMMED A ALZAHRANI','70468','Orthopedic',31);
INSERT INTO "KpiSurgeons" VALUES('E884C4F2-89D6-4898-8001-C89217E4CDE6','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Samira Ajmal','SAMIRA AJMAL','7928','Plastic Surgery',10);
INSERT INTO "KpiSurgeons" VALUES('EABD1DEC-1B96-4577-A8C5-4D35D13374AA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Tahira Shahzadi','TAHIRA SHAHZADI SHAH JAHAN','6310','OB GYNE',46);
INSERT INTO "KpiSurgeons" VALUES('EDCBDB15-57B8-4322-A098-694725912BEC','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Abdulaziz Saud Bin Shebreen','ABDULAZIZ SAUD BIN SHEBREEN','283002','Neuro Surgery / Spinal',84);
INSERT INTO "KpiSurgeons" VALUES('EDE1ADBF-2486-4B46-B168-0873E00E998C','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Manal Ibrahim Bin Manie','MANAL IBRAHIM A BIN MANIE','239040','ENT',111);
INSERT INTO "KpiSurgeons" VALUES('EED5BAE7-783C-4B7D-95D1-56787BAEE6FB','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Sami Al Eissa','SAMI IBRAHIM F ALEISSA','70657','Neuro Surgery / Spinal',82);
INSERT INTO "KpiSurgeons" VALUES('EF1E6213-4FAA-4B98-B76A-BE39988C7F1D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Nadia Harbi','NADIA SAAD A ALHARBI','70278','OB GYNE',162);
INSERT INTO "KpiSurgeons" VALUES('F13AA7B1-CEBA-47DF-9C1B-32A60DC716E4','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Hina Yousuf','HINA YOUSUF MUHAMMAD YOUSUF MYSOREWALA','16058','OB GYNE',47);
INSERT INTO "KpiSurgeons" VALUES('F1D5A6CA-F297-4640-B00B-D391DCC46606','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Alhazimi Amro Yosef Saud','AMRO YOSEF SAUD ALHAZIMI','185363','Ophthalmology',140);
INSERT INTO "KpiSurgeons" VALUES('F2D9C698-DC3F-48FB-B6E5-C727615568A8','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Akeel Mohammed Almahdaly','AKEEL MOHAMMED A ALMAHDALY','273922','Orthopedic Surgery',98);
INSERT INTO "KpiSurgeons" VALUES('F3393938-7BE2-4243-8F3D-7157F853EB39','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Yasser Ibrahim Althnayan','YASSER IBRAHIM ALTHNAYAN','463903','Ophthalmology',152);
INSERT INTO "KpiSurgeons" VALUES('F525CA22-9F33-43A6-9054-1EB78F379B74','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Mazen Al Hansheil','MAZIN ABDULLAH A ALHUNAISHEL','70440','Orthopedic Surgery',89);
INSERT INTO "KpiSurgeons" VALUES('F603AED0-7EED-4FD9-9854-B03EF111FC86','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Nawaf Abdullah I Al-Fawaz','NAWAF ABDULLAH I AL-FAWAZ','244561','Ophthalmology',143);
INSERT INTO "KpiSurgeons" VALUES('F7A65ACD-3D65-4478-BAD1-4FB89A45C3A7','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Samir Omar Al Sayegh','SAMIR OMAR AL SEYEGH','109496','Orthopedic Surgery',90);
INSERT INTO "KpiSurgeons" VALUES('F84A18BC-25E3-47E4-9E51-2937A22F25BA','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Omar Mustafa Al Natour','OMAR MUSTAFA AL NATOUR','446419','General Surgery',5);
INSERT INTO "KpiSurgeons" VALUES('F93C9780-C60E-4492-B07D-ACB81E3C51AF','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr.Haitham Abdulhalim A Badr','HAITHAM BADR','223234-2','OB GYNE',173);
INSERT INTO "KpiSurgeons" VALUES('F9E17C0E-D6AB-49ED-B411-FE4C16122D88','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Ahmed A. Alasker','AHMED AL ASKER','162016','Urology',181);
INSERT INTO "KpiSurgeons" VALUES('FA76661C-9C01-4A6D-A446-3D015E4ECE59','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Majed Abdelwahab Al Hudhud','MAJED ABDELWAHAB SAID AL HUDHUD','121236','OB GYNE / IVF',53);
INSERT INTO "KpiSurgeons" VALUES('FAFB4827-FAD3-4E90-A5B0-FC5E0FA5201D','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','DR. GHULAM NABI','GHULAM NABI','412986','Urology',23);
INSERT INTO "KpiSurgeons" VALUES('FBA1B8C5-DA82-43A9-A0C0-F8BCA1E5D10A','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Amjad Fitian','AMJAD MOHAMMAD DEEB FITIAN','6172','Orthopedic',35);
INSERT INTO "KpiSurgeons" VALUES('FBE0ECFA-EBCC-4256-96CB-4B056D05C118','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. A''Aziz A''Rahman Al Qahtani','ABDULAZIZ ABDULRAHMAN ALQAHTANI','105510','ENT',107);
INSERT INTO "KpiSurgeons" VALUES('FEB4B32F-A88B-4380-B74B-4CB4D11F5E83','6F4242C0-5EB4-4EBE-840A-3DAD5CBACE4E','Dr. Javed Arshad','JAVED ARSHAD MOHAMMAD ANWER','6095','Urology',20);
CREATE TABLE "KpiTargets" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiTargets" PRIMARY KEY,
    "HospitalId" TEXT NULL,
    "Code" TEXT NOT NULL,
    "Baseline" REAL NULL,
    "Target" REAL NULL
);
INSERT INTO "KpiTargets" VALUES('431C381E-AD3E-408D-8318-642A45F2C72C',NULL,'A6',0.026642111724984652,0.02);
INSERT INTO "KpiTargets" VALUES('742E5981-28C6-4B25-8F5C-8D2A2FA9F433',NULL,'A5',NULL,NULL);
INSERT INTO "KpiTargets" VALUES('9CD252CC-1767-46F8-8E72-043D07126718',NULL,'A2',0.18544764946601458,0.05);
INSERT INTO "KpiTargets" VALUES('A57E8B25-B214-4C50-890E-63AB5D65FDB9',NULL,'A8',0.39553752535496956,0.25);
INSERT INTO "KpiTargets" VALUES('B696EAA8-2626-4B18-BC74-1C2B3EDBC1AB',NULL,'A7',0.33640552995391704,0.95);
INSERT INTO "KpiTargets" VALUES('D00AEC50-4E52-447A-B93E-5C0EC6672FF5',NULL,'A4',2.5416666666666665,2.0);
INSERT INTO "KpiTargets" VALUES('E7000160-16A7-43AF-9FE6-C048E550A796',NULL,'A3',1.0,1.0);
CREATE TABLE "KpiWeeks" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiWeeks" PRIMARY KEY,
    "HospitalId" TEXT NOT NULL,
    "Title" TEXT NOT NULL,
    "WeekStart" TEXT NOT NULL,
    "WeekStartFixed" INTEGER NOT NULL,
    "ElectiveCasesPerformed" INTEGER NULL,
    "EntriesJson" TEXT NULL,
    "CalcVersion" INTEGER NOT NULL,
    "AdmissionFile" TEXT NULL,
    "ApprovalFile" TEXT NULL,
    "CancellationFile" TEXT NULL,
    "AdmissionRows" INTEGER NOT NULL,
    "ApprovalRows" INTEGER NOT NULL,
    "CancellationRows" INTEGER NOT NULL,
    "SsiFile" TEXT NULL,
    "SsiRows" INTEGER NOT NULL,
    "Imported" INTEGER NOT NULL,
    "ImportedValuesJson" TEXT NULL,
    "ImportedFrom" TEXT NULL,
    "MetricsJson" TEXT NULL,
    "ResultJson" TEXT NULL,
    "CodedKpisJson" TEXT NULL,
    "CreatedBy" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
CREATE TABLE "Users" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY,
    "UserName" TEXT NOT NULL,
    "DisplayName" TEXT NOT NULL,
    "Role" TEXT NOT NULL,
    "HospitalId" TEXT NULL,
    "PasswordHash" TEXT NULL,
    "FailedAttempts" INTEGER NOT NULL,
    "LockedUntil" TEXT NULL,
    "LastSignInAt" TEXT NULL
);
CREATE UNIQUE INDEX "IX_Hospitals_Slug" ON "Hospitals" ("Slug");
CREATE INDEX "IX_KpiAdmissionRows_WeekId" ON "KpiAdmissionRows" ("WeekId");
CREATE INDEX "IX_KpiApprovalRows_WeekId" ON "KpiApprovalRows" ("WeekId");
CREATE INDEX "IX_KpiCancellationRows_WeekId" ON "KpiCancellationRows" ("WeekId");
CREATE INDEX "IX_KpiCancellationRules_SortOrder" ON "KpiCancellationRules" ("SortOrder");
CREATE INDEX "IX_KpiCategories_Kind_SortOrder" ON "KpiCategories" ("Kind", "SortOrder");
CREATE INDEX "IX_KpiClinics_SortOrder" ON "KpiClinics" ("SortOrder");
CREATE UNIQUE INDEX "IX_KpiDatasets_Key_Version" ON "KpiDatasets" ("Key", "Version");
CREATE INDEX "IX_KpiDatasetSteps_DatasetId_Order" ON "KpiDatasetSteps" ("DatasetId", "Order");
CREATE INDEX "IX_KpiEngineChanges_At" ON "KpiEngineChanges" ("At");
CREATE INDEX "IX_KpiFields_Source_SortOrder" ON "KpiFields" ("Source", "SortOrder");
CREATE UNIQUE INDEX "IX_KpiFormulas_Code_Version" ON "KpiFormulas" ("Code", "Version");
CREATE INDEX "IX_KpiRejectionRules_SortOrder" ON "KpiRejectionRules" ("SortOrder");
CREATE INDEX "IX_KpiSsiRows_WeekId" ON "KpiSsiRows" ("WeekId");
CREATE INDEX "IX_KpiSurgeons_SortOrder" ON "KpiSurgeons" ("SortOrder");
CREATE INDEX "IX_KpiTargets_Code_HospitalId" ON "KpiTargets" ("Code", "HospitalId");
CREATE INDEX "IX_KpiWeeks_HospitalId_WeekStart" ON "KpiWeeks" ("HospitalId", "WeekStart");
CREATE UNIQUE INDEX "IX_Users_UserName" ON "Users" ("UserName");
COMMIT;
