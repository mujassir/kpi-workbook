BEGIN TRANSACTION;
CREATE TABLE "Hospitals" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Hospitals" PRIMARY KEY,
    "Slug" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    "CapacityHours" REAL NULL
);
INSERT INTO "Hospitals" VALUES('3EE55F8A-B229-4774-9A25-26B5C31DC09D','al-sahafa','Al Sahafa',3,NULL);
INSERT INTO "Hospitals" VALUES('BC74A80A-151D-4DCA-AC4E-777913C13D04','al-suwaidi','Al Suwaidi',1,NULL);
INSERT INTO "Hospitals" VALUES('E86033AC-C80A-49A4-93D4-CF9A247C7515','al-rayan','Al Rayan',2,NULL);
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
INSERT INTO "KpiCancellationRules" VALUES('1EB3DD53-0266-47AD-89D3-B7EA4E0CB8B9','SURGEON','Cancelled by doctor',7);
INSERT INTO "KpiCancellationRules" VALUES('2004CAAC-DFB3-4B80-88C4-D6AC00ABD443','BLOOD','Patient condition',17);
INSERT INTO "KpiCancellationRules" VALUES('2AB33A74-FF1F-4E40-A4F0-0B0A8A5209A6','RESCHEDULE','Others',18);
INSERT INTO "KpiCancellationRules" VALUES('2BD3A3A9-B852-4B8C-9235-9B59F6E92E74','BY DOCTOR','Cancelled by doctor',6);
INSERT INTO "KpiCancellationRules" VALUES('4B217DFB-D083-4B32-9765-DD231DEEAECB','NOT ADMITTED','Patient no-show / not admitted',3);
INSERT INTO "KpiCancellationRules" VALUES('5963F8C8-DE95-40DD-AD3A-71EF579D54F6','SICK','Patient condition',15);
INSERT INTO "KpiCancellationRules" VALUES('739D614F-AA7A-41AA-A269-BB2D52154114','INSURANCE','Financial issue',13);
INSERT INTO "KpiCancellationRules" VALUES('81DA453D-6BB0-4B2E-AFE0-F3DD59AAC729','DID NOT COME','Patient no-show / not admitted',4);
INSERT INTO "KpiCancellationRules" VALUES('8A626002-CA9B-4A24-B362-05EE1C616A49','FINANCIAL','Financial issue',12);
INSERT INTO "KpiCancellationRules" VALUES('8BA2EE3A-AFC7-477F-9396-FCA68825C38A','NO-SHOW','Patient no-show / not admitted',2);
INSERT INTO "KpiCancellationRules" VALUES('95786316-8F5B-4030-BED7-9B151FADED11','NOT FIT','Patient condition',9);
INSERT INTO "KpiCancellationRules" VALUES('9A6DDD42-3F75-4EC1-A89B-8D08F94C268A','RESPIRATORY','Patient condition',16);
INSERT INTO "KpiCancellationRules" VALUES('A8F18B61-3E8F-48AA-A7BA-D0E3A6A85689','NO SHOW','Patient no-show / not admitted',1);
INSERT INTO "KpiCancellationRules" VALUES('BC2A7CA9-4D0C-49BB-86AB-0E25B698BFEB','UNFIT','Patient condition',8);
INSERT INTO "KpiCancellationRules" VALUES('CCAFF013-53FF-4C65-B404-50306D60D3C7','NOT FASTING','Patient condition',11);
INSERT INTO "KpiCancellationRules" VALUES('D2B09220-A4DC-4831-8B28-FDA672FD553E','APPROVAL','Financial issue',14);
INSERT INTO "KpiCancellationRules" VALUES('F03DB668-8E85-4DE2-8DAB-AC8E5BD10B31','DIDN''T COME','Patient no-show / not admitted',5);
INSERT INTO "KpiCancellationRules" VALUES('F99CDDA2-94D0-4CEE-87B0-E80FE6873F88','FEVER','Patient condition',10);
CREATE TABLE "KpiCategories" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiCategories" PRIMARY KEY,
    "Kind" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "NoShow" INTEGER NOT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiCategories" VALUES('1403178E-FC90-44F1-A94D-1F788D698E1F','cancellation','Patient no-show / not admitted',1,1);
INSERT INTO "KpiCategories" VALUES('1EC8F1A3-854B-41A3-802A-58053F730AAE','rejection','Policy',0,1);
INSERT INTO "KpiCategories" VALUES('5C436F20-3892-479F-BBA9-86A487675954','cancellation','Patient condition',0,3);
INSERT INTO "KpiCategories" VALUES('7EE50735-9F16-47D5-8AE5-48CECD563EC4','rejection','Technical',0,3);
INSERT INTO "KpiCategories" VALUES('844F7906-33E3-47C5-BDBD-1336E05DA5D7','cancellation','Others',0,5);
INSERT INTO "KpiCategories" VALUES('D0D32B9B-4941-4C96-AA3C-97A78A2D5BCC','cancellation','Cancelled by doctor',0,2);
INSERT INTO "KpiCategories" VALUES('DE47E415-31F9-4538-9EF3-B303D5FB1BE2','rejection','Medical',0,2);
INSERT INTO "KpiCategories" VALUES('E6B9AC8D-8647-4B87-8F7B-58109C9BC280','cancellation','Financial issue',0,4);
CREATE TABLE "KpiClinics" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiClinics" PRIMARY KEY,
    "List" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiClinics" VALUES('04A4DBC3-B341-4B65-BDF0-23C7DF94EB58','A','BARIATRICS',13);
INSERT INTO "KpiClinics" VALUES('1040510D-0902-4510-BDCB-89F0D78B30A5','B','94-Thoracic Clinic',2);
INSERT INTO "KpiClinics" VALUES('1370EFF5-6048-423F-98DD-32EC03834557','A','Pediatric Surgery',16);
INSERT INTO "KpiClinics" VALUES('19697FAB-EEBA-40A7-AAFD-AE936992C33D','B','16-PLASTIC SURGERY CLINIC',14);
INSERT INTO "KpiClinics" VALUES('1BA65EB4-CC86-4619-9F2D-6D4E8D44358A','A','GENERAL SURGERY CLINIC',2);
INSERT INTO "KpiClinics" VALUES('241A5989-A3F2-4F6A-83C3-81E54EDB9523','A','UROLOGY CLINIC',1);
INSERT INTO "KpiClinics" VALUES('2C542602-B367-40D6-BC07-9F074D70FA9E','A','NEURO SURGERY',8);
INSERT INTO "KpiClinics" VALUES('2DC59A7C-DF5F-455E-8C76-12760C8D44C2','A','VASCULAR',11);
INSERT INTO "KpiClinics" VALUES('32B8DEF8-C3AC-4819-AEE3-BB524A3F9017','B','7-ENT CLINIC',5);
INSERT INTO "KpiClinics" VALUES('3B98D526-87E8-46EB-9A1E-AF2B00D0B9E4','B','255-Oncology',12);
INSERT INTO "KpiClinics" VALUES('45EA03CD-5BE8-4DD1-AC5E-9328325FBB76','A','ENT CLINIC',3);
INSERT INTO "KpiClinics" VALUES('64F52B27-0BC9-41BB-9D68-B9F0DDABD37F','B','3-OB-GYNE',8);
INSERT INTO "KpiClinics" VALUES('6A55492E-729C-4B00-801E-F784448BF2B1','B','35-VASCULAR',9);
INSERT INTO "KpiClinics" VALUES('77E8DF27-B0B0-4208-82A4-9E607D6101D0','B','2-PEDIATRIC',10);
INSERT INTO "KpiClinics" VALUES('7F15E9BB-7479-4535-833B-6B3AF6EA1625','B','6-OPHTHALMOLOGY',6);
INSERT INTO "KpiClinics" VALUES('8559AE71-ECFC-4CE5-8EB6-BDD6155990DE','A','Pediatric Urology',14);
INSERT INTO "KpiClinics" VALUES('8C3E1644-7ACD-440B-BBD7-4CF573F56022','B','18-NEURO SURGERY',13);
INSERT INTO "KpiClinics" VALUES('8EC641B9-3664-4356-ACE2-E34515D1F329','A','OPHTHALMOLOGY',6);
INSERT INTO "KpiClinics" VALUES('96FCB1FD-6320-42C3-8A94-5F75FBEA7D67','B','12-ORTHOPEDICS',15);
INSERT INTO "KpiClinics" VALUES('9A69256F-AA84-4B66-91C9-198100CE34D2','B','27-SPINAL SURGERY',11);
INSERT INTO "KpiClinics" VALUES('A23C1F6C-DF6B-4028-A011-863AC736BA8A','A','Paediatric Surgery clinic',15);
INSERT INTO "KpiClinics" VALUES('AB22991D-0DFB-40E0-9245-E00BE91F4F96','A','Oncology',4);
INSERT INTO "KpiClinics" VALUES('B53BCDE2-DE6B-40A1-9092-77BE534B8EA3','B','8-UROLOGY CLINIC',4);
INSERT INTO "KpiClinics" VALUES('BC338313-90F2-4BFF-A6D3-78DC9CDEC287','A','Thoracic and Foregut Surgery',9);
INSERT INTO "KpiClinics" VALUES('BE53944D-A908-4089-84CB-6B6339D43742','B','126-Thoracic and Foregut Surgery',16);
INSERT INTO "KpiClinics" VALUES('C37B5A3A-B357-438C-B983-4EE462820DF6','B','4-GENERAL SURGERY CLINIC',7);
INSERT INTO "KpiClinics" VALUES('C50EBB97-AF9C-453E-86AB-17DEFF387140','A','Maxilliofacial Surgery',12);
INSERT INTO "KpiClinics" VALUES('D882D310-D34A-4D55-8EC7-3CA8631319D0','A','PLASTIC SURGERY CLINIC',7);
INSERT INTO "KpiClinics" VALUES('D9B7C0AE-E21F-4FB9-A821-3C92435F6A2F','A','ORTHOPEDICS',5);
INSERT INTO "KpiClinics" VALUES('EDB10776-E267-4726-9560-DAD5B271F307','B','91-Pediatric Urology',3);
INSERT INTO "KpiClinics" VALUES('EEE76456-3773-4966-8912-635CCB53D5E6','B','95-Maxilliofacial Surgery',1);
INSERT INTO "KpiClinics" VALUES('F0AB30B2-086F-4C3B-A805-7F958FB55D22','A','SPINAL SURGERY',10);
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
INSERT INTO "KpiDatasetSteps" VALUES('02125032-D345-45D6-8B24-E05153A8D799','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',5,'lookup',NULL,'trim(AdmissionNo)',NULL,'adm','admissions_latest','trim(AdmissionNo)','…else by AdmissionNo.');
INSERT INTO "KpiDatasetSteps" VALUES('06DA3B0F-F663-4B8D-AB7E-1B92811AB4DB','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',11,'derive','clockAt(Date, RoomOut, coalesce(OpEndAt, OpStartAt, RoomInAt))',NULL,NULL,'RoomOutAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('07CFF40A-72C3-4015-83B3-026D6D8E69C5','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',1,'filter','norm(Status) != @deletedStatus',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('12396AF7-3185-44AF-A59A-2A1CF0AF4D0D','9EC9CD74-19C7-4AC6-A4BD-4ACC2BE521BD',1,'filter','seqNo = 1',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('13365B79-0849-4963-86F6-240D1BF186E3','9252DF9C-1D5F-4217-84EA-02453E26DD13',3,'derive','if(latest.Performed, latest.CaseDate, CaseDate)',NULL,NULL,'SurgeryDay',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('17215178-75DE-4B6A-AA77-C7954C5216A8','8E74E295-447B-4F89-865D-28F65927F07F',4,'derive','minutes(prev.RoomOutAt, RoomInAt)',NULL,NULL,'Gap',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('17711436-D02B-442B-9484-D4D1AE012F1E','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',3,'dedupe',NULL,'CaseKey',NULL,NULL,NULL,NULL,'One case = one OTReservationID; else one AdmissionNo on one day.');
INSERT INTO "KpiDatasetSteps" VALUES('1C527632-835A-4A69-85F2-9200CA12F15C','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',3,'dedupe',NULL,'CaseKey',NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('1E2583F6-EB0F-4709-9DBC-7701421228E6','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',19,'order',NULL,NULL,'Date, RoomInAt',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('20C8E912-2656-4A50-8CF9-779D8B609C03','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',4,'lookup',NULL,'trim(OtReservationId)',NULL,'adm','admissions_latest','trim(OtReservationId)','Matched by OTReservationID…');
INSERT INTO "KpiDatasetSteps" VALUES('23F848D7-71CB-4DBE-95AA-8558CD7ACE33','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',16,'derive','if(clockDiff(AnaesthesiaStart, AnaesthesiaEnd) > 0 and clockDiff(AnaesthesiaStart, AnaesthesiaEnd) <= @maxAnaesthesiaMinutes, clockDiff(AnaesthesiaStart, AnaesthesiaEnd), null)',NULL,NULL,'AnaesthesiaMinutes',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('2740505B-4619-43C0-8535-AC834F2BED6E','9252DF9C-1D5F-4217-84EA-02453E26DD13',1,'filter','norm(AdmittedFrom) = @erValue',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('2B8FEAC7-0BC7-4AF6-81C2-1D52D69F6EEA','9252DF9C-1D5F-4217-84EA-02453E26DD13',4,'derive','(latest.Performed or Performed) and (SurgeryDay is blank or RequestedAt is blank or SurgeryDay <= addDays(date(RequestedAt), @erConversionDays))',NULL,NULL,'ReachedSurgery',NULL,NULL,'Performed (in the latest row or this one) within the window; a surgery with no date counts.');
INSERT INTO "KpiDatasetSteps" VALUES('2C6E3956-2E23-4B50-97ED-C419861C2491','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',13,'derive','null',NULL,NULL,'AnaesthesiaMinutes',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('3C0736DC-5805-4A7B-910C-538CB94E5115','222D1B85-3179-46B3-86C7-AD6E6BA5D4A5',3,'dedupe',NULL,'trim(RequestNo)',NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('3CE58AED-0E33-4814-B277-D88389EDA635','BFEB1624-9D4A-4665-9C33-F4DE6D522917',2,'filter','norm(ApprovalType) in @approvalTypes',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('40EF8330-BAE9-4FFE-B661-EA79AE6E9094','A1BC14D1-D05E-460A-B38D-FCA8646C5648',4,'order',NULL,NULL,'RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('43713D92-4D62-43D0-A5B5-B2B103B55600','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',7,'derive','clockAt(Date, OperationStartTime, RoomInAt)',NULL,NULL,'OpStartAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('4458824B-C5A4-4CE5-90BB-FE2E028D2FBD','8E74E295-447B-4F89-865D-28F65927F07F',2,'sequence',NULL,'[norm(Room), Date]','RoomInAt',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('447E422A-641A-423C-BCA0-BA1F8D68FE66','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',2,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,'The latest upload of a case first.');
INSERT INTO "KpiDatasetSteps" VALUES('486D7705-7A00-45E8-BFA9-245A6C6A565D','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',7,'derive','trim(OrRoom) ?? ''''',NULL,NULL,'Room',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('4C85F864-C09B-4DAA-BEE8-F4B8374D7FDE','7B9F6599-1360-4D08-A9C5-AF842F87B4C5',1,'filter','PatientName is not blank',NULL,NULL,NULL,NULL,NULL,'Blank lines of the form.');
INSERT INTO "KpiDatasetSteps" VALUES('4CB630FE-B42E-49C6-92BC-CC960ADEB9BA','87663959-9544-4DCB-B237-437B98EC95A0',2,'sequence',NULL,'[norm(Room), Date]','ResStart, RoomInAt',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('53FA7570-B312-4F62-BC99-12AC0E9C3B53','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',5,'derive','trim(OrRoom) ?? ''''',NULL,NULL,'Room',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('59351191-1FDD-4E73-8DC2-47B0FC5A5A69','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',2,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('5ABD310C-BB68-4081-9D4C-5EFD3FE15BBC','9252DF9C-1D5F-4217-84EA-02453E26DD13',2,'lookup',NULL,'trim(RequestNo)',NULL,'latest','admissions_latest','trim(RequestNo)','The request''s freshest row in any upload of the hospital.');
INSERT INTO "KpiDatasetSteps" VALUES('5B42639B-BBFC-4955-94C0-DC9B7588D269','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',9,'derive','clockAt(Date, OperationStart, RoomInAt)',NULL,NULL,'OpStartAt',NULL,NULL,'A time earlier than the one before it is the next day.');
INSERT INTO "KpiDatasetSteps" VALUES('609ADF9D-FE8D-4E92-A394-613739E9AE45','A1BC14D1-D05E-460A-B38D-FCA8646C5648',1,'filter','RequestNo is not blank',NULL,NULL,NULL,NULL,NULL,'Rows without an AdmissionRequestNo are left out (data check).');
INSERT INTO "KpiDatasetSteps" VALUES('67D29074-4FB3-4FA3-B491-E8A806A7824B','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',18,'derive','''ssi''',NULL,NULL,'Source',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('6B2ACD70-D22E-4D71-B216-6EFCF36603A7','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',8,'derive','clockAt(Date, OperationEndTime, coalesce(OpStartAt, RoomInAt))',NULL,NULL,'OpEndAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('70652404-A43D-41BF-894E-00AFBDC936B0','1591B611-6321-4008-8A6F-6FF8B0028933',1,'filter','norm(AdmittedFrom) = @opdValue',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('714BA068-E2D7-401C-905A-CD66B9D9E418','BFEB1624-9D4A-4665-9C33-F4DE6D522917',5,'dedupe',NULL,'trim(ApprovalNo)',NULL,NULL,NULL,NULL,'Rows without an ApprovalNo are all kept.');
INSERT INTO "KpiDatasetSteps" VALUES('74C13F31-29B8-4041-B5DD-A849B608EA5F','7B9F6599-1360-4D08-A9C5-AF842F87B4C5',4,'derive','isNoShow(Category)',NULL,NULL,'NoShow',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('783D8D93-226D-4F36-9DFE-DD416A68BB36','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',12,'derive','true',NULL,NULL,'Matched',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('7B3C7788-CCE1-4A0B-85F6-55577E18AD93','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',1,'filter','Performed and inWeek(CaseDate) and norm(ClinicName) in @ListA',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('7BC417D1-B265-482B-9343-FC09FD65F5D9','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',10,'derive','OrReservationAt',NULL,NULL,'ResStart',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('7F6C40E4-359B-4DBB-A719-0BE2940C7975','FF8A6EF6-70B7-4D89-940E-266E3DF618A5',1,'filter','seqNo > 1',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('8683B548-3EB1-4EB7-9940-544CEEA7E907','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',13,'derive','adm.ReservedMinutes',NULL,NULL,'ReservedMinutes',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('8EB2D9A0-576E-49C2-A03A-8A5570517163','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',11,'derive','if(norm(AdmittedFrom) = @opdValue, ''OPD'', if(norm(AdmittedFrom) = @erValue, ''ER'', null))',NULL,NULL,'Origin',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('8F7BF2A6-D941-4DCA-ACD6-3A9AE0062D71','87663959-9544-4DCB-B237-437B98EC95A0',1,'filter','Room is not blank and ResStart is not blank and RoomInAt is not blank',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('92814B43-1316-4BF0-BCBE-65AEECB45707','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',15,'derive','''admissions''',NULL,NULL,'Source',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('985B0CAA-90AB-423C-ACEE-2C0122C5109B','B063D057-EC97-463D-B7E1-72F46344149F',1,'filter','inWeek(SurgeryDate)',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('98FD3E83-3C5A-44A3-8DE2-71397CCD5FBE','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',4,'derive','CaseDate',NULL,NULL,'Date',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('99BE0811-BC5E-4727-9343-986DB44EFDF9','7B9F6599-1360-4D08-A9C5-AF842F87B4C5',2,'filter','inWeek(CancelledOn)',NULL,NULL,NULL,NULL,NULL,'Rows with no readable date or another week''s date are left out (data checks).');
INSERT INTO "KpiDatasetSteps" VALUES('99E7444A-6912-45AE-9AE9-4F6A96D8465E','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',9,'derive','clockAt(Date, RoomTimeEnd, coalesce(OpEndAt, OpStartAt, RoomInAt))',NULL,NULL,'RoomOutAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('9AA773D5-74AB-44B0-91D5-AF54ADA174C2','633E43C5-93A9-4CB6-9348-4CA4CF8340ED',1,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('9B8F195F-682C-4CF4-BA5B-F98B2DAB2ACB','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',6,'derive','date(SurgeryDate)',NULL,NULL,'Date',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('A0DBBC8A-3948-4F66-A8B7-415129EE566B','222D1B85-3179-46B3-86C7-AD6E6BA5D4A5',1,'filter','RequestNo is not blank',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('A611C5E6-BB23-45D3-BB21-E509FEACA817','BFEB1624-9D4A-4665-9C33-F4DE6D522917',6,'derive','norm(ApprovalStatus)',NULL,NULL,'St',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('A9864E62-3E30-470E-AB24-446FC739A4DE','A1BC14D1-D05E-460A-B38D-FCA8646C5648',5,'dedupe',NULL,'trim(RequestNo)',NULL,NULL,NULL,NULL,'The export repeats a request once per approval line: the first row is kept.');
INSERT INTO "KpiDatasetSteps" VALUES('B45BF3ED-ADF5-428A-92C4-B025911CA7A0','8E74E295-447B-4F89-865D-28F65927F07F',3,'filter','prev is not blank',NULL,NULL,NULL,NULL,NULL,'The first case of a room-day has no turnover.');
INSERT INTO "KpiDatasetSteps" VALUES('C0724C76-3B6C-48B7-A417-C6AD176192BB','FD31453C-5558-4A39-B741-CDC0B45B86A2',1,'fallback','count(ssi_week) = 0',NULL,NULL,NULL,'cases_adm',NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C24C45AC-AEA4-4909-B6BD-5EDC1F820905','222D1B85-3179-46B3-86C7-AD6E6BA5D4A5',2,'order',NULL,NULL,'SourceWeek desc, RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C58E942D-79A4-4F44-8173-AD55FA82E364','BFEB1624-9D4A-4665-9C33-F4DE6D522917',7,'filter','not (St = ''DISAPPROVED'' and startsWith(norm(ReasonCategory), @alreadyApprovedPrefix))',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C5CEC726-6A11-44F5-B740-F2A06A732346','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',17,'derive','if(tidy(Specialty) = '''', ''(no specialty)'', tidy(Specialty))',NULL,NULL,'Clinic',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C8B46334-F081-4CF5-AFA3-1FD2CBB88523','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',14,'derive','trim(ClinicName)',NULL,NULL,'Clinic',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('C9F834AA-8F2B-40F3-8D42-53F009EED7F6','BFEB1624-9D4A-4665-9C33-F4DE6D522917',4,'order',NULL,NULL,'RowNo',NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('CAE68F01-7B00-4574-B063-4592A0A74719','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',10,'derive','clockAt(Date, OperationEnd, coalesce(OpStartAt, RoomInAt))',NULL,NULL,'OpEndAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('CEA44EE3-97AD-4C59-A95A-397F7B46E3AE','BFEB1624-9D4A-4665-9C33-F4DE6D522917',3,'filter','norm(stripPrefix(ClinicName)) in @ListB',NULL,NULL,NULL,NULL,NULL,'Clinic list B, the number prefix removed.');
INSERT INTO "KpiDatasetSteps" VALUES('CF777ABE-DDE1-4ADA-A363-436F476D7CF2','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',12,'derive','adm.OrReservationAt',NULL,NULL,'ResStart',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('D01FD8FA-D1A3-434F-B4BA-9B6B7CC35988','8E74E295-447B-4F89-865D-28F65927F07F',1,'filter','Room is not blank and RoomInAt is not blank and RoomOutAt is not blank',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('D110D7EF-2A8E-4665-86B4-84982D9CC0B3','A1BC14D1-D05E-460A-B38D-FCA8646C5648',3,'filter','norm(ClinicName) in @ListA',NULL,NULL,NULL,NULL,NULL,'Surgical clinics of list A (Settings → Clinics).');
INSERT INTO "KpiDatasetSteps" VALUES('D6A77724-DE7B-401A-B354-D9A38D705F8E','7B9F6599-1360-4D08-A9C5-AF842F87B4C5',3,'derive','cancellationCategory(Reason, SpecifyReason)',NULL,NULL,'Category',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('DC6DA918-56F9-4207-99BE-98E029B2461C','A1BC14D1-D05E-460A-B38D-FCA8646C5648',2,'filter','inWeek(RequestedAt)',NULL,NULL,NULL,NULL,NULL,'Requests dated in the reporting week.');
INSERT INTO "KpiDatasetSteps" VALUES('DD25290A-BAE6-4008-9E8D-788C12870204','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',14,'derive','if(norm(adm.AdmittedFrom) = @opdValue, ''OPD'', if(norm(adm.AdmittedFrom) = @erValue, ''ER'', null))',NULL,NULL,'Origin',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('F4871749-19FB-4B88-8850-12DA25E6B60F','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',8,'derive','clockAt(Date, RoomIn)',NULL,NULL,'RoomInAt',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('F60A91A1-C88C-4DE8-9A16-7845D005AA10','BFEB1624-9D4A-4665-9C33-F4DE6D522917',1,'filter','inWeek(ApprovalDate)',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('FBE50962-26FC-4529-A467-A2CD5C996E3D','EEA19A57-BCC1-4F69-8E11-A943A2DFCB89',15,'derive','adm is not blank',NULL,NULL,'Matched',NULL,NULL,NULL);
INSERT INTO "KpiDatasetSteps" VALUES('FFF0BAE7-0FCE-492B-9142-F41F5EC58A8B','F777D6D4-6B2D-4573-B415-1B92D6FCE4C5',6,'derive','clockAt(Date, RoomTimeStart)',NULL,NULL,'RoomInAt',NULL,NULL,NULL);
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
INSERT INTO "KpiDatasets" VALUES('1591B611-6321-4008-8A6F-6FF8B0028933','requests_opd',1,'published','OPD requests of the week','The week''s admission requests that came from the outpatient clinic (OPD).','requests_week','585ADC3B9FD334B9','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('222D1B85-3179-46B3-86C7-AD6E6BA5D4A5','requests_latest',1,'published','Every request, freshest row','Every admission request the hospital has uploaded, one row each, taken from the most recent upload that has it.','admissions_pool','993C77C3E2780092','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('633E43C5-93A9-4CB6-9348-4CA4CF8340ED','admissions_latest',1,'published','Admission rows, freshest first','Every admission request row the hospital has uploaded, newest upload first. Other datasets look a request up here to find its most recent state.','admissions_pool','B3DAE3545267DD4E','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('7B9F6599-1360-4D08-A9C5-AF842F87B4C5','cancellations_week',1,'published','Same-day cancellations of the week','Same-day cancellation form rows with a patient and a date in the reporting week, each with its cancellation category.','cancellations','9094B66C09FF9E47','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('87663959-9544-4DCB-B237-437B98EC95A0','room_day_cases',1,'published','Cases in reservation order','Cases that have a room, a reserved start and a room-in time, numbered in order of reserved start within each room and day.','cases','5A317ED45B17F081','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('8E74E295-447B-4F89-865D-28F65927F07F','turnovers',1,'published','Turnovers','The gap between one case leaving the room and the next case entering the same room on the same day.','cases','726C2D2BD4A56CC6','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('9252DF9C-1D5F-4217-84EA-02453E26DD13','requests_er',1,'published','ER requests of the week','The week''s admission requests that came from the emergency room, with whether and when each one reached surgery, taken from the request''s most recent row.','requests_week','BAFE83CFB45034C3','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('9EC9CD74-19C7-4AC6-A4BD-4ACC2BE521BD','first_cases',1,'published','First cases of each room-day','The case with the earliest reservation of each room and day.','room_day_cases','24124CF0AC799CFB','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('A1BC14D1-D05E-460A-B38D-FCA8646C5648','requests_week',1,'published','Admission requests of the week','Admission requests dated in the reporting week from the surgical clinics of list A, counted once each.','admissions','2DD56A286D80275E','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('B063D057-EC97-463D-B7E1-72F46344149F','ssi_week',1,'published','SSI rows dated in the week','SSI report rows with a surgery date in the reporting week, from any of the hospital''s uploads (deleted rows included). When there are none, the cases come from the admission request files instead.','ssi_pool','22EDE20FEC062EC6','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('BFEB1624-9D4A-4665-9C33-F4DE6D522917','approvals_scope',1,'published','Approvals in scope','Approval Desk rows dated in the week, of the approval types in scope and from the clinics of list B, counted once each. Rejections already approved on another request are left out.','approvals','1DD5977DA243A49C','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('EEA19A57-BCC1-4F69-8E11-A943A2DFCB89','cases_ssi',1,'published','Cases performed (SSI report)','Each case performed in the week according to the SSI report, counted once, matched to its admission request to get where the patient came from (OPD or ER) and the OR reservation.','ssi_week','BB4EFE99B2DDFD9C','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('F777D6D4-6B2D-4573-B415-1B92D6FCE4C5','cases_adm',1,'published','Cases performed (admissions files)','Each case performed in the week according to the admission request files. Used for weeks that no SSI report covers.','admissions_pool','3B7B31FD06E207FA','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('FD31453C-5558-4A39-B741-CDC0B45B86A2','cases',1,'published','Cases performed in the week','The cases performed in the week: from the SSI report when one covers the week, otherwise from the admission request files.','cases_ssi','5C8F2CDA77E714AA','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDatasets" VALUES('FF8A6EF6-70B7-4D89-940E-266E3DF618A5','follow_on',1,'published','Follow-on cases','Every case of a room-day after its first.','room_day_cases','1CC2BDA1985E48A3','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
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
INSERT INTO "KpiDefinitions" VALUES('A2','A','Insurance rejection rate','%','lower','rate','DisApproved ÷ (Approved + Partial approved + DisApproved); approvals dated in the week, INPATIENT / INTERBRANCH REFERRAL / INWARD REFERRAL PROCEDURE, clinics in list B; one row per ApprovalNo; rejections of a request already approved on another request left out','Approval Desk report',0,1,'code','F95A97E8CC870049','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A3','A','Admission request → anaesthesia clearance','days','lower','mean','Mean of (anaesthesia clearance − admission request) in days; OPD requests of the week, list A, one row per request; blanks and negatives left out','Consolidated Admission Requests',0,2,'code','EE4CDA46B6832850','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A4','A','Anaesthesia clearance → OR reservation','days','lower','mean','Mean of (OR reservation start − anaesthesia clearance) in days; same requests as A3; blanks and negatives left out','Consolidated Admission Requests',0,3,'code','D17BB71FB4953F94','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A5','A','OPD admission request → OR reservation','%','higher','rate','OPD requests with an OR reservation ÷ OPD requests (requests of the week, list A, one row per request)','Consolidated Admission Requests',0,4,'code','14C887F251F5CF43','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A6','A','Same-day cancellation rate','%','lower','rate','Same-day cancellations in the week ÷ (cases performed in the week + same-day cancellations); cases performed counted from the SSI report unless typed on the week','Same-day cancellation form + SSI Report',1,5,'code','F333E9DF2B1F9D23','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A7','A','Rescheduling rate of cancelled cases','%','higher','rate','Same-day cancellations marked Rescheduled = Yes ÷ same-day cancellations in the week','Same-day cancellation form',1,6,'code','D96EA011C34129CD','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A8','A','ER surgical conversion rate','%','higher','rate','ER requests of the week (list A, one row per request) that reached surgery within 14 days ÷ ER requests','Consolidated Admission Requests',1,7,'code','1694BD554EA53F56','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('A9','A','Percentage of elective cases','%','none','rate','Performed cases of the week originating from OPD ÷ performed cases with a known origin (OPD or ER) × 100. Origin = Admitted From ER of the case''s admission request, matched by OTReservationID or AdmissionNo; cases with no match are listed in the data checks','SSI Report + Consolidated Admission Requests',0,8,'code','DEC2EC9917042CB9','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('B8','B','Lead-time data coverage','%','higher','rate','OPD requests with a measurable request → clearance lead time (A3 n) ÷ OPD requests (A5 denominator)','Consolidated Admission Requests',0,9,'code','CA46712F5E92407F','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C1','C','Surgical volume','count','none','count','Cases performed in the week: unique cases (OTReservationID, else AdmissionNo) by Surgery Date, Deleted rows left out; all OR rooms','SSI Report (admissions file when the week has no SSI report)',0,10,'code','98EFC9BA321AD397','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C10','C','Late room entry rate','%','lower','rate','Cases entering the room > 15 min after the reserved start ÷ cases with a reservation','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,19,'code','6C08472538B93578','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C11','C','Booked-duration accuracy','%','higher','rate','Cases whose room time is within ±15% of the reserved duration ÷ cases with a reserved duration','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,20,'code','28ACEFFE997D4F19','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C12','C','Out-of-hours cases','%','lower','rate','Not measured: needs the OR session times, which the hospital settings do not hold (they hold the weekly capacity hours)','SSI Report (admissions file when the week has no SSI report)',0,21,'code','F120E6EED795D234','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C13','C','OR utilisation','%','higher','rate','Room minutes (room in → room out, cases with an OR room) ÷ the hospital''s weekly capacity hours × 60 (set per hospital)','SSI Report (admissions file when the week has no SSI report) + OR capacity (Settings)',0,22,'code','F7BE44DFFF496263','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C14','C','Anaesthesia duration','min','none','mean','Mean of (Anaesthesia end − Anaesthesia start) per case from the SSI report, in minutes; ≤ 0 or > 720 left out. N/A when the SSI report has no anaesthesia times (entered on the week only for weeks with no SSI report)','SSI Report',0,23,'code','4CAE089CD31D557B','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C2','C','Room time (room in → room out)','min','none','mean','Mean of (Room out − Room in) per case, in minutes; ≤ 0 or > 720 left out','SSI Report (admissions file when the week has no SSI report)',0,11,'code','2FAFA359F186B2E9','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C3','C','Operation duration','min','none','mean','Mean of (Operation end − Operation start) per case, in minutes; ≤ 0 or > 720 left out','SSI Report (admissions file when the week has no SSI report)',0,12,'code','0D0B5A6CD89C2E0F','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C4','C','Preparation time (room in → operation start)','min','lower','median','Median of (Operation start − Room in), in minutes; < 0 or > 120 left out','SSI Report (admissions file when the week has no SSI report)',0,13,'code','506451E1FA84B0C4','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C5','C','Exit time (operation end → room out)','min','lower','median','Median of (Room out − Operation end), in minutes; < 0 or > 120 left out','SSI Report (admissions file when the week has no SSI report)',0,14,'code','AED8F4FCC23607D2','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C6','C','Turnover time','min','lower','mean','Mean gap between one case''s room out and the next case''s room in, same room and day; negative gaps and gaps > 180 min left out','SSI Report (admissions file when the week has no SSI report)',0,15,'code','65A24D3DF256E6C5','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C7','C','First-case on-time start','%','higher','rate','First cases of each room-day (earliest reservation) entering the room ≤ 15 min after the reserved start ÷ first cases; reserved start from the case''s OR reservation in the admissions file','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,16,'code','23B3879E97C5673B','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C8','C','First-case start delay','min','lower','median','Median of (first case room in − its reserved start), in minutes; negative = early','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,17,'code','64FCDCF33DB8F3FC','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('C9','C','Follow-on case on-time start','%','higher','rate','Non-first cases entering the room ≤ 15 min after the reserved start ÷ non-first cases with a reservation','SSI Report (admissions file when the week has no SSI report) + Consolidated Admission Requests',0,18,'code','8A238465CE0B22AD','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('D1','D','Admission requests','count','none','count','Unique admission requests of the week, surgical clinics (list A), OPD and ER','Consolidated Admission Requests',0,24,'code','12004232C8E2C1AC','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('D2','D','Insurance approval rate','%','higher','rate','(Approved + Partial approved) ÷ decided approvals; same approvals as A2 (= 1 − A2)','Approval Desk report',0,25,'code','C7E37B90DC3EEEC9','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('D3','D','Insurance pending rate','%','lower','rate','Approvals In Progress ÷ all approvals in scope (as A2, every status)','Approval Desk report',0,26,'code','490E3CE4F8834796','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('D4','D','Admission request → insurance submission','hours','lower','median','Median of (Approval Request Date − AdmissionRequestDate) in hours; requests of the week, list A; negatives left out','Consolidated Admission Requests',0,27,'code','F74710AC366389AA','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('D5','D','Pending case rate (cleared, not booked)','%','lower','rate','Requests of the last 30 days with Anaesthesia Result = Confirm OR Booking and no OR reservation and no Procedure ID ÷ requests with Confirm OR Booking','Consolidated Admission Requests',0,28,'code','2D79B3996A964D6A','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiDefinitions" VALUES('D6','D','No-show rate','%','lower','rate','Same-day cancellations with reason Patient no-show ÷ (cases performed + same-day cancellations)','Same-day cancellation form',1,29,'code','F8EC04713E813557','seed','2026-12-16 11:34:46.831031');
CREATE TABLE "KpiEngineSettings" (
    "Key" TEXT NOT NULL CONSTRAINT "PK_KpiEngineSettings" PRIMARY KEY,
    "Value" TEXT NOT NULL,
    "UpdatedBy" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
CREATE TABLE "KpiFields" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiFields" PRIMARY KEY,
    "Source" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Type" TEXT NOT NULL,
    "Origin" TEXT NOT NULL,
    "Description" TEXT NULL,
    "SortOrder" INTEGER NOT NULL
);
INSERT INTO "KpiFields" VALUES('013219E7-5DB0-4485-AFFE-33AC04C6E609','approvals','DoctorName','text','column','Doctor Name with its number prefix',8);
INSERT INTO "KpiFields" VALUES('03733409-067A-43B2-89FD-5FF488675638','cancellations','Surgeon','text','column','Surgeon',7);
INSERT INTO "KpiFields" VALUES('07381CEE-9720-45AD-AE07-1699CD27BABA','admissions_pool','RequesterDoctor','text','column','Requester Doctor',8);
INSERT INTO "KpiFields" VALUES('077BDDD2-E305-498E-829A-5AD9249DE6BD','ssi_pool','CaseKey','text','built-in','One case: R + OTReservationID, else AdmissionNo on the day, else the row',20);
INSERT INTO "KpiFields" VALUES('08159C0E-3FB7-45C6-A4B0-6D6DB561445A','admissions_pool','OperationEndTime','text','rowjson','Operation End Time (clock time as written)',22);
INSERT INTO "KpiFields" VALUES('0B2C9780-A15E-41E7-ADED-48AF3C804440','ssi_pool','AnaesthesiaStart','text','column','Anaesthesia start (clock time as written)',16);
INSERT INTO "KpiFields" VALUES('0CCF9CF8-61AD-4976-84A3-9027C86D2B5C','admissions_pool','ReservedMinutes','number','rowjson','OR Reservation Duration(MINUTES)',23);
INSERT INTO "KpiFields" VALUES('141801BE-788C-4FDE-BCEF-FA579F706EC5','admissions_pool','RoomTimeStart','text','rowjson','Room Time Start (clock time as written)',19);
INSERT INTO "KpiFields" VALUES('1C63A07C-2402-41CE-8508-95F4D4C4FE4F','admissions_pool','ProcedureId','text','rowjson','Procedure ID: not blank = the surgery was done',17);
INSERT INTO "KpiFields" VALUES('202538BB-890C-46AA-9EB7-FAE83C571D00','admissions','RowNo','number','column','Row number in the file, below the header (1 = first data row)',1);
INSERT INTO "KpiFields" VALUES('275B2AF9-B6B1-4682-8C26-86896164ADBD','admissions_pool','RowNo','number','column','Row number in the file, below the header (1 = first data row)',1);
INSERT INTO "KpiFields" VALUES('27ABF48B-6A36-4376-9565-9BC8DA18E98F','cancellations','PatientName','text','column','Patient name (never shown in previews)',5);
INSERT INTO "KpiFields" VALUES('2ACAF958-32B9-4178-ADCD-836E6C2320E9','admissions','ApprovalRequestedAt','date','column','Approval Request Date (insurance submission)',10);
INSERT INTO "KpiFields" VALUES('2CD7BDB3-A360-4410-BDB2-185433CFA031','admissions','RoomTimeEnd','text','rowjson','Room Time End (clock time as written)',20);
INSERT INTO "KpiFields" VALUES('2EC90F21-988D-4299-8B20-C94C98C8E48A','admissions','PatientId','text','column','Patient ID (masked in previews)',5);
INSERT INTO "KpiFields" VALUES('32016CF4-AB3C-4480-AAEF-0C6C7FDE7133','admissions_pool','AnaesthesiaClearedAt','date','column','Anaesthesia clearance date',11);
INSERT INTO "KpiFields" VALUES('349F2BFB-74C0-4500-B65D-7371C808BA3B','ssi_pool','ProcedureCode','text','column','Procedure code',8);
INSERT INTO "KpiFields" VALUES('3572F503-DBAF-4DE2-AB7F-B822B29D3B18','ssi_pool','OperationEnd','text','column','Operation end (clock time as written)',19);
INSERT INTO "KpiFields" VALUES('35E60CEE-5FD7-40DC-A2D1-9EAA0CBF8545','ssi_pool','Surgeon','text','column','Surgeon',12);
INSERT INTO "KpiFields" VALUES('37D3E5CB-6C4A-45AF-9BD2-ABF8A8281380','ssi_pool','OtReservationId','text','column','OTReservationID',6);
INSERT INTO "KpiFields" VALUES('3C9DA255-AC02-42D2-9FE2-DC2FAB1DF118','ssi_pool','AnaesthesiaEnd','text','column','Anaesthesia end (clock time as written)',17);
INSERT INTO "KpiFields" VALUES('3D8FBB2E-2C46-4F8F-ACC3-FC5606882733','approvals','RowNo','number','column','Row number in the file',1);
INSERT INTO "KpiFields" VALUES('40E4BFEA-F872-4A0E-9E0E-7AA7E8E79782','admissions','RequesterDoctor','text','column','Requester Doctor',8);
INSERT INTO "KpiFields" VALUES('41C9E09D-1315-4C03-8D02-3CC05AD92459','admissions','OrRoom','text','column','OR room',14);
INSERT INTO "KpiFields" VALUES('434AEEC3-F618-42BB-94EF-C1399DF632F6','admissions_pool','SurgeonName','text','rowjson','Surgeon Name',24);
INSERT INTO "KpiFields" VALUES('47373FF3-B40C-49E2-8D7F-8C745584BABE','admissions_pool','RequestedAt','date','column','AdmissionRequestDate (date and time)',3);
INSERT INTO "KpiFields" VALUES('49BDA9CD-F5CD-4A45-95B4-3B9023DC1AA0','cancellations','Rescheduled','text','column','Yes or No',11);
INSERT INTO "KpiFields" VALUES('4FB87E10-CBF1-45C5-A68A-D9EA5E09EF7E','admissions','CompanyName','text','column','Insurance company',9);
INSERT INTO "KpiFields" VALUES('4FC1ED36-EFE1-4D4B-9068-9E41A5704CE7','admissions_pool','CompanyName','text','column','Insurance company',9);
INSERT INTO "KpiFields" VALUES('51D40AE6-25E8-43B0-A72D-B0DAD1F4F5ED','admissions','Reserved','bool','built-in','OTReservationID is not blank or there is an OR reservation date',29);
INSERT INTO "KpiFields" VALUES('5672EDD0-74F7-4333-8405-7BB9BBCF793A','admissions','ProcedureId','text','rowjson','Procedure ID: not blank = the surgery was done',17);
INSERT INTO "KpiFields" VALUES('5AF1F53C-620F-43BD-B048-80C100FD7C75','ssi_pool','Specialty','text','column','Specialty',10);
INSERT INTO "KpiFields" VALUES('607B9099-E842-4707-91A7-E864D67E685A','admissions','SurgeonName','text','rowjson','Surgeon Name',24);
INSERT INTO "KpiFields" VALUES('61D46F27-8BF3-440A-AF39-FFB15DBFDF34','ssi_pool','RowNo','number','column','Row number in the file',1);
INSERT INTO "KpiFields" VALUES('63FAA7DC-833B-45A8-9A82-6542DE0FCF4A','admissions_pool','OrReservationAt','date','column','OR Reservation Start Date&Time',12);
INSERT INTO "KpiFields" VALUES('64246FE7-EAA1-4237-BF82-BCD4A94FCAA5','admissions','AnaesthesiaClearedAt','date','column','Anaesthesia clearance date',11);
INSERT INTO "KpiFields" VALUES('6492717B-92C8-4162-89D5-9B1587CA119A','admissions_pool','AdmissionNo','text','rowjson','AdmissionNo',26);
INSERT INTO "KpiFields" VALUES('6C5F36AE-C2AE-4BD4-8089-B974E9BB1E35','admissions','PatientName','text','column','Patient name (never shown in previews)',6);
INSERT INTO "KpiFields" VALUES('6E55F383-7831-4581-B13A-6A8A0498114D','admissions','AdmissionNo','text','rowjson','AdmissionNo',26);
INSERT INTO "KpiFields" VALUES('7353E452-3FA0-49DE-B714-21B21254F021','admissions','RequestDateText','text','column','AdmissionRequestDate as written in the file',4);
INSERT INTO "KpiFields" VALUES('7374D170-8117-40DC-9154-22EC1BDD06F8','ssi_pool','PatientId','text','column','Patient ID (masked in previews)',4);
INSERT INTO "KpiFields" VALUES('75F90657-1E59-4416-9A99-392BC49B4DAD','cancellations','Reason','text','column','Reason chosen on the form',9);
INSERT INTO "KpiFields" VALUES('79F8A642-F491-4550-8EA1-B33276650193','cancellations','ProcedureName','text','column','Procedure',8);
INSERT INTO "KpiFields" VALUES('8072DF09-8282-4B79-8318-82BAE2EF9BC7','admissions','OperationStartTime','text','rowjson','Operation Start Time (clock time; else the stored Operation Start)',21);
INSERT INTO "KpiFields" VALUES('84006640-CE41-4B72-85C5-A74F88527E78','admissions_pool','CaseDate','date','built-in','The day of the surgery: Surgery Date, else the OR reservation''s date',27);
INSERT INTO "KpiFields" VALUES('8CCD8EA8-1B94-4801-9C13-AADEAB8B1A31','approvals','ApprovalStatus','text','column','Approved, Partial Approved, DisApproved, In Progress, Cancelled',3);
INSERT INTO "KpiFields" VALUES('8DF9A65D-35D7-4064-A28B-59EC57E9D8EC','admissions','ReservedMinutes','number','rowjson','OR Reservation Duration(MINUTES)',23);
INSERT INTO "KpiFields" VALUES('8F3E5C91-7AEC-45E2-8552-FB64F235B27C','approvals','LastRemark','text','column','Last Remark',10);
INSERT INTO "KpiFields" VALUES('8FD7D530-2750-47B1-8E77-B09A5128BE35','cancellations','SpecifyReason','text','column','Specify reason (free text)',10);
INSERT INTO "KpiFields" VALUES('8FE8D9E0-B405-4EE2-808F-CFB04EBD563F','admissions','SourceWeek','date','built-in','The week whose upload the row came from (a later upload is fresher)',31);
INSERT INTO "KpiFields" VALUES('90AC637D-1B7B-47F2-856B-02B3F2D751D4','admissions_pool','OrRoom','text','column','OR room',14);
INSERT INTO "KpiFields" VALUES('912513DD-6AC4-4C5C-B4A5-B90AFF4F0AE7','admissions_pool','AdmittedFrom','text','column','Admitted From ER: OPD or ER',13);
INSERT INTO "KpiFields" VALUES('9225E333-A451-46F5-B35C-9A1A5EF46F3D','admissions_pool','OtReservationId','text','rowjson','OTReservationID',18);
INSERT INTO "KpiFields" VALUES('93BFB0A4-1C0F-4633-8EB7-62AEAA2027E9','cancellations','DateText','text','column','The date as written',3);
INSERT INTO "KpiFields" VALUES('94BA2544-953C-47C7-8395-01168F9D767F','approvals','CompanyName','text','column','Insurance company',9);
INSERT INTO "KpiFields" VALUES('96BA0C51-7D01-4295-B2B1-0CA7421A73D4','ssi_pool','RoomIn','text','column','Room in (clock time as written)',14);
INSERT INTO "KpiFields" VALUES('98CAA1B5-A41D-42D8-9AF7-18C3856712CA','admissions_pool','SurgeryDate','date','rowjson','Surgery Date',16);
INSERT INTO "KpiFields" VALUES('9A3EC211-9DD6-4A49-A7F1-D4FE9E6A2154','admissions_pool','RequestDateText','text','column','AdmissionRequestDate as written in the file',4);
INSERT INTO "KpiFields" VALUES('9B75EE2B-2F65-459E-85FF-6311F5DEC07C','admissions_pool','PatientName','text','column','Patient name (never shown in previews)',6);
INSERT INTO "KpiFields" VALUES('9CF4E3C5-EB28-403C-9132-00E3CBD6A016','admissions','CaseDate','date','built-in','The day of the surgery: Surgery Date, else the OR reservation''s date',27);
INSERT INTO "KpiFields" VALUES('9E26A537-60FF-41A9-AFE2-4CBB41301E41','approvals','ApprovalNo','text','column','ApprovalNo',2);
INSERT INTO "KpiFields" VALUES('9EF98112-3B89-411A-B503-8A2ED0345FC8','approvals','ReasonCategory','text','column','Rejection reason Category from the report''s second sheet',11);
INSERT INTO "KpiFields" VALUES('A02D16C7-E530-43EA-A2F5-865A94A2F9D6','admissions_pool','OperationStart','text','column','Operation Start Time as stored on the row',15);
INSERT INTO "KpiFields" VALUES('A757031D-BD4B-4B14-866D-252DFE549D84','ssi_pool','OrRoom','text','column','OR room',7);
INSERT INTO "KpiFields" VALUES('A7D997D6-71BF-4BA1-83E1-A08424048749','admissions','OperationEndTime','text','rowjson','Operation End Time (clock time as written)',22);
INSERT INTO "KpiFields" VALUES('A9130CF7-4F7C-4E87-A7CC-519B295110FA','admissions','OrReservationAt','date','column','OR Reservation Start Date&Time',12);
INSERT INTO "KpiFields" VALUES('A923363A-4228-409B-9E58-0606456DFC75','admissions_pool','AnaesthesiaResult','text','rowjson','Anaesthesia Result, e.g. Confirm OR Booking',25);
INSERT INTO "KpiFields" VALUES('B13B1790-0ECC-4B42-988A-85D97FBB7B3A','admissions_pool','Performed','bool','built-in','Procedure ID is not blank',28);
INSERT INTO "KpiFields" VALUES('B2236309-C9BE-4CAE-A44C-57E999E8F3A3','admissions_pool','OperationStartTime','text','rowjson','Operation Start Time (clock time; else the stored Operation Start)',21);
INSERT INTO "KpiFields" VALUES('B438AD52-8D79-4675-B2AF-FFADC6A3CD40','admissions_pool','ClinicName','text','column','Clinic Name: compare with norm(ClinicName) in @ListA',7);
INSERT INTO "KpiFields" VALUES('B7A7ABB1-601D-489D-A37C-86AB8B6C8176','ssi_pool','SsiId','text','column','SSI ID',2);
INSERT INTO "KpiFields" VALUES('B9482400-76C4-483E-82F5-5ED08776A8E2','admissions_pool','ApprovalRequestedAt','date','column','Approval Request Date (insurance submission)',10);
INSERT INTO "KpiFields" VALUES('BA65CEAE-1358-4D65-A590-DF5FC893CF3A','ssi_pool','ProcedureName','text','column','Procedure name',9);
INSERT INTO "KpiFields" VALUES('BBFF4394-B3CA-47AC-B122-FE97EDC681D7','approvals','ClinicName','text','column','Clinic Name with its number prefix, e.g. 3-OB-GYNE: compare with norm(stripPrefix(ClinicName)) in @ListB',7);
INSERT INTO "KpiFields" VALUES('BD3E9DF3-4259-4B03-A3B1-6BA020319DB2','ssi_pool','SurgeryDate','date','column','Surgery Date',3);
INSERT INTO "KpiFields" VALUES('BD52CC55-DB4E-44ED-8607-98B05ADAC242','admissions','RoomTimeStart','text','rowjson','Room Time Start (clock time as written)',19);
INSERT INTO "KpiFields" VALUES('BF0F7B59-906F-4A2C-84F7-11B6CD742AF1','admissions','RequestNo','text','column','AdmissionRequestNo',2);
INSERT INTO "KpiFields" VALUES('C02A59D2-352D-49EA-922E-31E9D7053FCA','admissions_pool','CaseKey','text','built-in','One case: R + OTReservationID, else Q + AdmissionRequestNo, else the row',30);
INSERT INTO "KpiFields" VALUES('C543FC97-7A5E-4A6C-A1FE-788F558B938E','cancellations','PatientId','text','column','Patient ID (masked in previews)',6);
INSERT INTO "KpiFields" VALUES('C8D6ED8B-02CA-4948-82ED-7882EF32C116','ssi_pool','Status','text','column','Hold, or Deleted (left out)',11);
INSERT INTO "KpiFields" VALUES('C95563AE-B0CF-4DB3-A4EC-E4541B4E6442','admissions','CaseKey','text','built-in','One case: R + OTReservationID, else Q + AdmissionRequestNo, else the row',30);
INSERT INTO "KpiFields" VALUES('C97143B9-6F1B-4F07-B836-28EFD87747BC','cancellations','CancelledOn','date','column','Date of the cancellation, read with the format chosen on import',2);
INSERT INTO "KpiFields" VALUES('CB61A406-D3A8-4B84-9E24-AC0878FCECD4','cancellations','RowNo','number','column','Row number in the file',1);
INSERT INTO "KpiFields" VALUES('D35C5359-7464-4B40-9DE0-014CEB559A6C','admissions','AnaesthesiaResult','text','rowjson','Anaesthesia Result, e.g. Confirm OR Booking',25);
INSERT INTO "KpiFields" VALUES('D5729300-AA16-4C5E-B1D9-FCAD39970C6E','ssi_pool','AdmissionNo','text','column','AdmissionNo',5);
INSERT INTO "KpiFields" VALUES('D923D9B8-E24C-46EB-9CBE-480769248A99','admissions_pool','Reserved','bool','built-in','OTReservationID is not blank or there is an OR reservation date',29);
INSERT INTO "KpiFields" VALUES('DA7D95DC-BDAB-4848-8339-80EE1208BD33','admissions','ClinicName','text','column','Clinic Name: compare with norm(ClinicName) in @ListA',7);
INSERT INTO "KpiFields" VALUES('DAAFAC56-27DE-4EBC-A975-4DEC2A9AECEE','ssi_pool','OperationStart','text','column','Operation start (clock time as written)',18);
INSERT INTO "KpiFields" VALUES('DB2330A7-8F29-4405-9680-A9DB48120CFC','ssi_pool','Anaesthetist','text','column','Anaesthetist',13);
INSERT INTO "KpiFields" VALUES('DE670B87-3A65-41D7-8E3E-F87A2AC31DCF','admissions_pool','PatientId','text','column','Patient ID (masked in previews)',5);
INSERT INTO "KpiFields" VALUES('E2085010-0BB3-467C-AD09-0D8D4718A92E','admissions_pool','RequestNo','text','column','AdmissionRequestNo',2);
INSERT INTO "KpiFields" VALUES('E28036AB-FA12-45E1-8B0A-49EDEB800AC9','approvals','PatientId','text','column','Patient ID (masked in previews)',6);
INSERT INTO "KpiFields" VALUES('E5658415-BE9D-4D80-922B-09BC0263CD80','admissions_pool','SourceWeek','date','built-in','The week whose upload the row came from (a later upload is fresher)',31);
INSERT INTO "KpiFields" VALUES('E7256234-D83B-44FF-A453-E2074E237974','ssi_pool','SourceWeek','date','built-in','The week whose upload the row came from (a later upload is fresher)',21);
INSERT INTO "KpiFields" VALUES('E73A7499-C2E1-4A50-B28F-54DBFE05D53B','admissions','RequestedAt','date','column','AdmissionRequestDate (date and time)',3);
INSERT INTO "KpiFields" VALUES('ED49AC03-573A-49D0-BEF8-E2B038D74778','admissions','OtReservationId','text','rowjson','OTReservationID',18);
INSERT INTO "KpiFields" VALUES('EFA08070-8E07-4D4C-9C1F-88FCBC655862','approvals','ApprovalType','text','column','INPATIENT, INTERBRANCH REFERRAL, …',4);
INSERT INTO "KpiFields" VALUES('F12F8054-E9FA-434E-B552-8F01A525DB61','approvals','ApprovalDate','date','column','ApprovalDate',5);
INSERT INTO "KpiFields" VALUES('F52C7292-4813-4FEE-93C2-5B89106ADD98','admissions','Performed','bool','built-in','Procedure ID is not blank',28);
INSERT INTO "KpiFields" VALUES('F539A815-B590-4615-8147-29173AC4CFAE','admissions','OperationStart','text','column','Operation Start Time as stored on the row',15);
INSERT INTO "KpiFields" VALUES('F817F334-93F5-427F-A08B-25CE83551C65','admissions_pool','RoomTimeEnd','text','rowjson','Room Time End (clock time as written)',20);
INSERT INTO "KpiFields" VALUES('F864AA79-33C9-4AF2-8B5C-FC489B9B2641','admissions','SurgeryDate','date','rowjson','Surgery Date',16);
INSERT INTO "KpiFields" VALUES('FA036F13-6D2A-4CC1-95D7-C1C2ACDEB245','ssi_pool','RoomOut','text','column','Room out (clock time as written)',15);
INSERT INTO "KpiFields" VALUES('FBE98807-8FFF-4652-AAA1-166CD4D3B1F8','admissions','AdmittedFrom','text','column','Admitted From ER: OPD or ER',13);
INSERT INTO "KpiFields" VALUES('FD2442CC-EDB5-4DFD-87EA-5606A32E6E1D','cancellations','DateNote','text','column','ambiguous · other-format · blank',4);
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
INSERT INTO "KpiFormulas" VALUES('002F67F5-56C3-4EF4-A7EB-AD319D0A963F','C6',1,'published','rows','turnovers',NULL,NULL,NULL,'Gap','0',1,'@maxTurnoverMinutes',1,'median {median(values):0} min{if(target(''C6'') is blank, '''', '' · '' + text(ratio(count(values, it <= target(''C6'')), n), ''pct'') + '' within '' + text(target(''C6''), ''0'') + '' min'')}',NULL,'8861145444E68F9C','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('02D8FB42-3CF9-408B-B888-2CCA97CEE3B5','D4',1,'published','rows','requests_week',NULL,NULL,NULL,'hours(RequestedAt, ApprovalRequestedAt)','0',1,NULL,1,'{n:N0} requests · mean {mean(values):0.0} hours',NULL,'64246160CF68063E','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('1294A499-31D9-45F3-8951-0B980E30B285','D2',1,'published','rows','approvals_scope','St in [''APPROVED'', ''PARTIAL APPROVED'', ''DISAPPROVED'']','St in [''APPROVED'', ''PARTIAL APPROVED'']',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'F06F5043970C9E91','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('1B33C986-54E3-4097-9007-DAE72FA02C9F','A5',1,'published','rows','requests_opd',NULL,'Reserved',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'D015D40BE1712EB7','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('1F6E5D44-7072-4AD1-AC44-DCBC63C8CFAE','A4',1,'published','rows','requests_opd',NULL,NULL,NULL,'days(AnaesthesiaClearedAt, OrReservationAt)','0',1,NULL,1,'median {median(values):0.00} days · {ratio(count(values, it > (target(''A4'') ?? @reservationLimitDaysDefault)), n):pct} over {target(''A4'') ?? @reservationLimitDaysDefault:0.##} day(s)',NULL,'BD36AADA2CD2925C','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('3D004D2E-FC8F-413D-83F1-3D00B27832A3','A8',1,'published','rows','requests_er',NULL,'ReachedSurgery',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'A870F910E17D883D','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('40855386-2824-42E5-B819-60503463C86A','A7',1,'published','rows','cancellations_week',NULL,'norm(Rescheduled) = ''YES''',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'A9FDDC7A761DD9EB','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('434B91F6-D37C-417F-BBA8-DB3573FA366F','D6',1,'published','scalar','cancellations_week',NULL,'count(cancellations_week, NoShow)','coalesce(Week.ElectiveCasesPerformed, count(cases)) + count(cancellations_week)',NULL,NULL,1,NULL,1,NULL,NULL,'7D54F6B13883C3A9','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('497684CE-6D47-4EC6-A7D7-FC8B16B7FF06','C3',1,'published','rows','cases',NULL,NULL,NULL,'minutes(OpStartAt, OpEndAt)','0',0,'@maxCaseMinutes',1,'median {median(values):0} min',NULL,'8CA076FA57F46DBD','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('4B05A703-7B0A-4D9A-8B2B-BE94F6188471','D1',1,'published','rows','requests_week',NULL,NULL,NULL,NULL,NULL,1,NULL,1,'OPD {count(requests_opd):N0} · ER {count(requests_er):N0}',NULL,'FC46B35660B1658C','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('50EC478B-B0A8-43B8-8BF7-7D23D90FB774','B8',1,'published','rows','requests_opd',NULL,'days(RequestedAt, AnaesthesiaClearedAt) >= 0',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'F01EEFA95FF650B9','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('51169D54-A01E-4BAD-B741-3D85C8D8E9D3','A2',1,'published','rows','approvals_scope','St in [''APPROVED'', ''PARTIAL APPROVED'', ''DISAPPROVED'']','St = ''DISAPPROVED''',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'B43A29157629F648','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('597DA510-2095-45AE-8A81-2096CADBE29F','A9',1,'published','rows','cases','Origin in [''OPD'', ''ER'']','Origin = ''OPD''',NULL,NULL,NULL,1,NULL,1,'OPD {count(rows, Origin = ''OPD''):N0} · ER {count(rows, Origin = ''ER''):N0} · origin unknown {count(cases, Origin is blank):N0} of {count(cases):N0} cases',NULL,'3BB8D2B648EEC3B0','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('5E0E8F9C-E1C5-47AF-9534-F6F79DEC2D9B','A6',1,'published','scalar','cancellations_week',NULL,'count(cancellations_week)','coalesce(Week.ElectiveCasesPerformed, count(cases)) + count(cancellations_week)',NULL,NULL,1,NULL,1,'{num} cancelled of {den} scheduled · cases performed {coalesce(Week.ElectiveCasesPerformed, count(cases))}{if(Week.ElectiveCasesPerformed is not blank, '' (typed)'', if(count(ssi_week) > 0, '' (SSI report)'', '' (admissions file: no SSI report)''))}',NULL,'600EC92988435A46','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('5EB8AE6C-1CB5-4D1A-B5FD-A98E81BC3E85','C13',1,'published','scalar','cases',NULL,'if(Hospital.CapacityHours > 0, sum(cases, minutes(RoomInAt, RoomOutAt), Room is not blank and minutes(RoomInAt, RoomOutAt) > 0 and minutes(RoomInAt, RoomOutAt) <= @maxCaseMinutes), 0)','if(Hospital.CapacityHours > 0, round(Hospital.CapacityHours * 60), 0)',NULL,NULL,1,NULL,1,'{if(Hospital.CapacityHours > 0, text(num, ''N0'') + '' of '' + text(den, ''N0'') + '' capacity minutes ('' + text(Hospital.CapacityHours, ''0.##'') + '' h a week)'', ''Set the weekly hour capacity in Settings → Hospitals'')}',NULL,'F43FA4BD6E8E17BE','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('653B5FCA-E4FE-450B-8FDD-CB5C7CF52905','C10',1,'published','rows','cases','ResStart is not blank and RoomInAt is not blank','RoomInAt > addMinutes(ResStart, @onTimeGraceMin)',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'90714723C6C9CAA7','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('7329D4D8-2ACD-4696-9A16-98A6F1DFE204','D5',1,'published','rows','requests_latest','RequestedAt >= addDays(Week.End, -@pendingWindowDays) and RequestedAt < Week.End and norm(ClinicName) in @ListA and norm(AnaesthesiaResult) in @pendingAnaesthesiaResult','OtReservationId is blank and not Performed',NULL,NULL,NULL,1,NULL,1,'{num} of {den} cleared requests of the last {@pendingWindowDays} days',NULL,'9D7474FB0CAAB5BD','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('8A925781-CB44-4702-94FB-5412E2F2D9D5','C14',1,'published','scalar','cases',NULL,'if(count(ssi_week) > 0, sum(cases, AnaesthesiaMinutes), (Entries.AnaesthesiaMinutes ?? 0) * if(Entries.AnaesthesiaMinutes is blank, 0, max(1, Entries.AnaesthesiaCases ?? 1)))','if(count(ssi_week) > 0, count(cases, AnaesthesiaMinutes is not blank), if(Entries.AnaesthesiaMinutes is blank, 0, max(1, Entries.AnaesthesiaCases ?? 1)))',NULL,NULL,1,NULL,1,'{if(count(ssi_week) > 0, if(den = 0, ''No anaesthesia start / end times in the SSI report'', text(den, ''N0'') + '' of '' + text(count(cases), ''N0'') + '' cases with anaesthesia times · median '' + text(median(cases, AnaesthesiaMinutes), ''0'') + '' min''), if(Entries.AnaesthesiaMinutes is blank, ''Upload the SSI report, or enter the average anaesthesia duration on the week'', text(den, ''0'') + '' case(s), entered on the week''))}',NULL,'386FB5FE09C65835','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('981F3BB8-6256-4BB0-9130-3CFD7C747D90','C12',1,'published','not-measured',NULL,NULL,NULL,NULL,NULL,NULL,1,NULL,1,'Not measured: needs the OR session times, which the hospital settings do not hold',NULL,'34A963A9FBFEFDE6','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('A559371E-EA6C-40D6-82DC-4E7927B852FB','C8',1,'published','rows','first_cases',NULL,NULL,NULL,'minutes(ResStart, RoomInAt)',NULL,1,NULL,1,'{n:N0} room-days · mean {mean(values):0} min',NULL,'EA4B5E3A2F94D47A','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('B4F1C687-CAF4-4F5D-98FA-489B40CD2E71','C7',1,'published','rows','first_cases',NULL,'RoomInAt <= addMinutes(ResStart, @onTimeGraceMin)',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'5510794C75B6AFEB','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('B65FB842-C56C-4823-933B-B67F0DAB5A9D','C2',1,'published','rows','cases',NULL,NULL,NULL,'minutes(RoomInAt, RoomOutAt)','0',0,'@maxCaseMinutes',1,'median {median(values):0} min',NULL,'C7639C31C607B92B','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('BBFFC4DC-DFC9-4EB7-AED0-B9606880E00B','C11',1,'published','rows','cases','ReservedMinutes > 0 and minutes(RoomInAt, RoomOutAt) > 0 and minutes(RoomInAt, RoomOutAt) <= @maxCaseMinutes','minutes(RoomInAt, RoomOutAt) / ReservedMinutes >= 1 - @bookingBandPct / 100 and minutes(RoomInAt, RoomOutAt) / ReservedMinutes <= 1 + @bookingBandPct / 100',NULL,NULL,NULL,1,NULL,1,'overrun {ratio(count(rows, minutes(RoomInAt, RoomOutAt) / ReservedMinutes > 1 + @bookingBandPct / 100), n):pct} · early finish {ratio(count(rows, minutes(RoomInAt, RoomOutAt) / ReservedMinutes < 1 - @bookingBandPct / 100), n):pct}',NULL,'73A04E25B81DC9FE','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('C3A72984-22EF-45AE-AA13-D7BB405BF2D7','D3',1,'published','rows','approvals_scope',NULL,'St = ''IN PROGRESS''',NULL,NULL,NULL,1,NULL,1,'{num} of {den} approvals',NULL,'821CE96C60652530','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('D1E7E4B4-9B62-4643-8DDD-9F8607739C28','A3',1,'published','rows','requests_opd',NULL,NULL,NULL,'days(RequestedAt, AnaesthesiaClearedAt)','0',1,NULL,1,'median {median(values):0.00} days · {ratio(count(values, it > (target(''A3'') ?? @clearLimitDaysDefault)), n):pct} over {target(''A3'') ?? @clearLimitDaysDefault:0.##} day(s)',NULL,'4700F6AC7BB5D595','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('DB6BDC2F-58D3-4B8A-B07B-4ED295B25C06','C4',1,'published','rows','cases',NULL,NULL,NULL,'minutes(RoomInAt, OpStartAt)','0',1,'@maxPrepMinutes',1,'{n:N0} cases · mean {mean(values):0} min',NULL,'11F83A4053B98522','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('EF8771F0-9D46-4975-9BC1-ACA3DA46D0E3','C1',1,'published','rows','cases',NULL,NULL,NULL,NULL,NULL,1,NULL,1,'OPD {count(cases, Origin = ''OPD''):N0} · ER {count(cases, Origin = ''ER''):N0}{if(count(cases, Origin is blank) > 0, '' · origin unknown '' + text(count(cases, Origin is blank), ''N0''), '''')}{if(count(ssi_week) > 0, '' · SSI report'', '' · admissions file (no SSI report)'')}',NULL,'4E38D6CE2EFD600B','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('FBEEA1A1-008F-43CF-86E4-B787AAE97692','C5',1,'published','rows','cases',NULL,NULL,NULL,'minutes(OpEndAt, RoomOutAt)','0',1,'@maxExitMinutes',1,'{n:N0} cases · mean {mean(values):0} min',NULL,'0AFB2CED9B22F773','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiFormulas" VALUES('FDBCE18E-E8DC-4728-8A1B-1603F4D5CE9D','C9',1,'published','rows','follow_on',NULL,'RoomInAt <= addMinutes(ResStart, @onTimeGraceMin)',NULL,NULL,NULL,1,NULL,1,NULL,NULL,'A238F596B1CD5B1B','seed','2026-12-16 11:34:46.831031','seed','2026-12-16 11:34:46.831031');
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
INSERT INTO "KpiParameters" VALUES('alreadyApprovedPrefix','Already-approved reason prefix','text','"APPROVED"','"APPROVED"',NULL,NULL,NULL,'A DisApproved row whose rejection reason Category starts with this was approved on another request: left out of A2, D2, D3.',14,'292B3EBC073E9ED7','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('approvalTypes','Approval types in scope','list','[
        "INPATIENT",
        "INTERBRANCH REFERRAL",
        "INWARD REFERRAL PROCEDURE"
      ]','[
        "INPATIENT",
        "INTERBRANCH REFERRAL",
        "INWARD REFERRAL PROCEDURE"
      ]',NULL,NULL,NULL,'Approval Desk rows of these types count in A2, D2 and D3. Capitals and extra spaces are ignored.',13,'0122451B18236196','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('bookingBandPct','Booked-duration band','number','15','15','%',0.0,100.0,'Room time within ± this share of the reserved duration counts as accurate (C11); above is an overrun, below an early finish.',3,'3A4F81D5F301EFA1','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('clearLimitDaysDefault','Request → clearance limit (no target)','number','1','1','days',0.0,365.0,'The A3 limit for the ''over'' share and the exception list when A3 has no target.',11,'9FE9BABC934A3F6F','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('deletedStatus','Deleted SSI status','text','"DELETED"','"DELETED"',NULL,NULL,NULL,'SSI report rows with this Status are left out.',17,'5404A9FBECB4DECE','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('erConversionDays','ER conversion window','number','14','14','days',0.0,365.0,'An ER request counts as converted when its surgery is within this many days of the request (A8).',2,'723316A2F7636D4B','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('erValue','ER value (Admitted From ER)','text','"ER"','"ER"',NULL,NULL,NULL,'The value of Admitted From ER that means the request came from the emergency room.',16,'5D9ACED4B34827A9','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('maxAnaesthesiaMinutes','Longest valid anaesthesia time','number','720','720','min',1.0,2880.0,'Anaesthesia durations above this are left out (C14).',7,'086A8FBDA56E2A2C','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('maxCaseMinutes','Longest valid room / operation time','number','720','720','min',1.0,2880.0,'Room times and operation durations above this are left out as errors (C2, C3, C11, C13).',6,'3F991CA6B4824C30','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('maxExitMinutes','Longest valid exit time','number','120','120','min',1.0,1440.0,'Operation end → room out above this is left out (C5).',9,'984430B528178BFC','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('maxPrepMinutes','Longest valid preparation time','number','120','120','min',1.0,1440.0,'Room in → operation start above this is left out (C4).',8,'C00FA16168115647','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('maxTurnoverMinutes','Longest valid turnover','number','180','180','min',1.0,1440.0,'Gaps between cases in a room above this are left out (C6).',10,'7F0F5E50C4224836','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('onTimeGraceMin','On-time grace','number','15','15','min',0.0,240.0,'A case is on time when it enters the room no more than this many minutes after its reserved start (C7, C9, C10).',1,'222E24B3A3EDFE48','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('opdValue','OPD value (Admitted From ER)','text','"OPD"','"OPD"',NULL,NULL,NULL,'The value of Admitted From ER that means the request came from the clinic.',15,'12F928EEE53C8FB3','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('pendingAnaesthesiaResult','Cleared for booking (Anaesthesia Result)','list','[
        "CONFIRM OR BOOKING"
      ]','[
        "CONFIRM OR BOOKING"
      ]',NULL,NULL,NULL,'Anaesthesia Result values that mean the request is cleared for OR booking (D5). Capitals and extra spaces are ignored.',5,'EC362A445DC29348','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('pendingWindowDays','Pending-case window','number','30','30','days',1.0,365.0,'Requests of the last this many days (to the end of the week) are checked for a booking (D5).',4,'A7F1293B28A35EE3','seed','2026-12-16 11:34:46.831031');
INSERT INTO "KpiParameters" VALUES('reservationLimitDaysDefault','Clearance → reservation limit (no target)','number','3','3','days',0.0,365.0,'The A4 limit for the ''over'' share and the exception list when A4 has no target.',12,'C66203A559D253E0','seed','2026-12-16 11:34:46.831031');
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
INSERT INTO "KpiRejectionRules" VALUES('4096014F-01D6-4E5B-AA50-E2CDD73020B6','No indication','Medical',2);
INSERT INTO "KpiRejectionRules" VALUES('497172B2-8D04-4CE9-968E-F13CD8E117C3','Cancel Not Covered Service','Policy',6);
INSERT INTO "KpiRejectionRules" VALUES('52113862-7E9E-4162-A8D6-2A7A5CAD9B1B','Cancel As per patient request','Unclassified',8);
INSERT INTO "KpiRejectionRules" VALUES('68AF9BA9-18BA-4C17-8F66-585B7DB82755','Need Justification','Medical',1);
INSERT INTO "KpiRejectionRules" VALUES('774CB9F4-584F-4874-9AC9-15C1608210F6','lacking the laboratory work up','Technical',5);
INSERT INTO "KpiRejectionRules" VALUES('8F9D2C91-C40D-4E8C-93D5-543124967306','Change code','Technical',7);
INSERT INTO "KpiRejectionRules" VALUES('9EFA2977-E63A-4F7E-93C2-4EB6C658F822','FU NEW BMR','Medical',3);
INSERT INTO "KpiRejectionRules" VALUES('C0D8EEA9-75B0-4FB1-9D69-25CBC320F99C','Cancel DAMA','Unclassified',9);
INSERT INTO "KpiRejectionRules" VALUES('D38FA236-51FE-4DA2-9E8F-A8E1F5299D81','Cancel Duplicated Service','Technical',4);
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
INSERT INTO "KpiSurgeons" VALUES('00D20CAD-F6BA-4672-85E9-3527B8859C17','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ibtesam Fawaz Khalaf Al-Shammari','IBTESAM FAWAZ K ALSHAMMARI','251362','IVF - OB GYNE',159);
INSERT INTO "KpiSurgeons" VALUES('0103F1BE-2E7C-4D27-BFB8-FEB7849E89DA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Rabea Hussameldin Habib','RABEA HUSSAMELDIN HABIB','461020','Orthopedic Surgery',99);
INSERT INTO "KpiSurgeons" VALUES('01570743-3E50-43CC-BACF-F2323E30E1A0','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abrar Khalid Alsalamah','ABRAR ALSALAMAH','468924','Ophthalmology',151);
INSERT INTO "KpiSurgeons" VALUES('019B0CCF-828B-4EC3-984D-5ADEA30F0E64','BC74A80A-151D-4DCA-AC4E-777913C13D04','DR. ZEINA RAYMOND SAWAYA','ZEINA RAYMOND SAWAYA','290586','General Surgery',4);
INSERT INTO "KpiSurgeons" VALUES('032C0E52-53FE-4ED2-AAF8-FFFE93A230D2','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Saleh Azzam','SALEH SULAIMAN A ALAZZAM','70360','Orthopedic Surgery',88);
INSERT INTO "KpiSurgeons" VALUES('033B5D13-C203-4F2E-80C4-A7F9761FDF92','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Khalida Al Otaibi','KHALIDAH HAMAD A ALOTAIBI','70391','OB GYNE',161);
INSERT INTO "KpiSurgeons" VALUES('03755689-A9CD-4737-9165-A401002A5847','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Talal Al Shehri','TALAL ABDULLAH ALSHEHRI','378864','Orthopedic Surgery',102);
INSERT INTO "KpiSurgeons" VALUES('05795CC2-F079-4B01-A4E8-B28DCD0406BE','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Othman Mosa Alhammad','OTHMAN MOSA ALHAMMAD','185667','Neuro Surgery / Spinal',83);
INSERT INTO "KpiSurgeons" VALUES('078D2897-1C7E-445B-8C13-F3C5030A5D3F','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulrahman Hasan I Alfageeh','ABDULRAHMAN HASAN I ALFAGEEH','336442','Orthopedic Surgery',96);
INSERT INTO "KpiSurgeons" VALUES('08267D84-1068-493D-BAC2-DB6880B0A1FC','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Abdullah Al Garni','ABDULLAH AYED Z ALGARNI','122890','General Surgery',57);
INSERT INTO "KpiSurgeons" VALUES('09263E72-28EB-461F-8979-15C1C6A3321C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Saci Oulhaci','SACI OULHASI','12651','Ophthalmology',26);
INSERT INTO "KpiSurgeons" VALUES('09F0B46C-9C20-453A-92B2-F3C42DC730B8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Elham Abdulqader Bamanie','ELHAM ABDULQADER BAMANIE','239204','OB GYNE',166);
INSERT INTO "KpiSurgeons" VALUES('0BEA3ECA-BE3B-483C-991E-F76A89B237FF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Prof. Surayie Al Dousary','SURAYIE HAMED M ALDOUSARY','70998','ENT',105);
INSERT INTO "KpiSurgeons" VALUES('0E4E1D9E-CB31-4E8F-8223-0D3D037696AC','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Haitham Abdulhalim A Badr','HAITHAM BADR','223234-2','OB GYNE',173);
INSERT INTO "KpiSurgeons" VALUES('0E5188F7-B1E0-42E2-8C1C-5BA97F5D4706','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hana Al Madani','HANA IBRAHIM A ALMADANI','70462','OB GYNE',160);
INSERT INTO "KpiSurgeons" VALUES('0E65B720-6726-4E52-9F57-A69D3961E627','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Thana Mohammed Ahmed Bashir','THANA MOHAMMED AHMED BASHIR','6486','OB GYNE',45);
INSERT INTO "KpiSurgeons" VALUES('0F4B1FC2-3E0C-43E4-925C-BCFC5EEABEA8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mariam Saleh Alamro','MARIAM SALEH ALAMRO','353223','ENT',121);
INSERT INTO "KpiSurgeons" VALUES('0F7010AB-8A54-445F-B2BD-CFDBC42B868D','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Rawan Salem Alayed',NULL,'466457','ENT',134);
INSERT INTO "KpiSurgeons" VALUES('0FB64B32-FE4F-4797-A018-A9F39BE10CEA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Sameer Abdulrahman Al Bahkaly',NULL,'70647-2','ENT',117);
INSERT INTO "KpiSurgeons" VALUES('106C67CC-D052-45D3-876D-917D264A99F4','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nazir El Khatib','NAZIR SALIM EL KHATIB','361362','ENT',17);
INSERT INTO "KpiSurgeons" VALUES('1091393B-E3F9-40C5-BD26-132BCAB816DA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Javed Arshad','JAVED ARSHAD MOHAMMAD ANWER','6095','Urology',20);
INSERT INTO "KpiSurgeons" VALUES('11CA9ED4-4E9B-448B-A7C9-BAEE13585A1E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Faisal Abdullah Alosamey','FAISAL ABDULLAH AHMED ALOSAMEY','458034','ENT',131);
INSERT INTO "KpiSurgeons" VALUES('12988A97-77BD-446F-ACD5-C86F40EA7D18','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Riyadh Alhedaithy','RIYADH ALHEDAITHY','196753','ENT',112);
INSERT INTO "KpiSurgeons" VALUES('137FD41C-86C6-49AD-A6DF-7DE72B62FD41','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Akeel Mohammed Almahdaly','AKEEL MOHAMMED A ALMAHDALY','273922','Orthopedic Surgery',98);
INSERT INTO "KpiSurgeons" VALUES('138AC244-25E9-46D7-8ED7-F9823D61D0A4','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nadia Harbi','NADIA SAAD A ALHARBI','70278','OB GYNE',162);
INSERT INTO "KpiSurgeons" VALUES('13A442A0-EB3E-4D4D-AEEF-D4DEFC9536D9','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mazen Al Hansheil','MAZIN ABDULLAH A ALHUNAISHEL','70440','Orthopedic Surgery',89);
INSERT INTO "KpiSurgeons" VALUES('14474B48-7D96-4816-9DB9-2E69E2B6E071','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. A''Aziz A''Rahman Al Qahtani','ABDULAZIZ ABDULRAHMAN ALQAHTANI','105510','ENT',107);
INSERT INTO "KpiSurgeons" VALUES('198A69F3-A27B-4507-9FF4-8C0327032A40','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Khaled Kamel Bedaiwi','KHALED KAMEL BEDAIWI','267751','Urology',186);
INSERT INTO "KpiSurgeons" VALUES('19EC2A66-D05A-4587-98A2-2211EE91790C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Faisal Rashed Alzahrani','FAISAL RASHED ALZAHRANI','398131','ENT',124);
INSERT INTO "KpiSurgeons" VALUES('1B3902E5-91B4-4737-B78C-43BF85FC8574','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulaziz Saud Bin Shebreen','ABDULAZIZ SAUD BIN SHEBREEN','283002','Neuro Surgery / Spinal',84);
INSERT INTO "KpiSurgeons" VALUES('1D72565D-6E64-4975-BD21-354881ABBA58','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammad Ayed Hazzazi','MOHAMMAD AYED ALHAZZAZI','205381','Ophthalmology',141);
INSERT INTO "KpiSurgeons" VALUES('1E640B39-3BDE-4F91-8292-67ED95CEC251','BC74A80A-151D-4DCA-AC4E-777913C13D04','Jawaher Thamer Al Bosieys','JAWAHER THAMER AL BOSIEYS','196047','OB GYNE',164);
INSERT INTO "KpiSurgeons" VALUES('1F74E670-6B45-4AB1-A408-01C9E1D5E67C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nabila Abu Tahoun','NABILA ABO TAHOUN','13557','OB GYNE',49);
INSERT INTO "KpiSurgeons" VALUES('2048B7F5-5CB2-4B0C-9815-967469080AF7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ayyob Al Alqarni','AYYOB ALI A ALQARNI','202476','General Surgery',59);
INSERT INTO "KpiSurgeons" VALUES('21A17724-669C-4FC9-8C6D-044A58A3E3B3','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Omar Saad M Alhadlaq','OMAR SAAD M ALHADLAQ','356763','Ophthalmology',147);
INSERT INTO "KpiSurgeons" VALUES('223A5DC9-5BF8-499A-B95F-B4B156D3A2B3','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammed Hisham Tawfik','HISHAM TAWFIK','8009','ENT',15);
INSERT INTO "KpiSurgeons" VALUES('2253C93E-6ED4-4F44-B178-7129C39C915C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ziad Bataineh','ZIAD AHMED MAHD BATAINEH','240442','General Surgery / Pediatric Surgery',8);
INSERT INTO "KpiSurgeons" VALUES('241C2B20-4FF6-43FC-81A9-00BD05FC98C9','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Bader Fahad N Alanazi','BADER FAHAD ALANAZI','464662','Ophthalmology',153);
INSERT INTO "KpiSurgeons" VALUES('25AFFB15-3FDC-440F-B778-E698349415EC','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Wajeih Yousef Al-Aali','WAJEIH AL-AALI','265944','OB GYNE',48);
INSERT INTO "KpiSurgeons" VALUES('273FA52A-94C1-43F8-91B2-AE76472B908E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Khalid Mohammad Alshomar','KHALID MOHAMMAD ALSHOMAR','467320','Ophthalmology',154);
INSERT INTO "KpiSurgeons" VALUES('28537C83-A746-40A2-A60E-42CB4BA2A7F8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Jaber Al Shammari (MGI)','JABER OBAID L ALSHAMMARI','70783','ENT',18);
INSERT INTO "KpiSurgeons" VALUES('28CF8F03-8626-49BC-BEAB-ACC475BA4138','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammed Tayeb O Hazazi','MOHAMMED TAYEB HAZAZI','443728','ENT',128);
INSERT INTO "KpiSurgeons" VALUES('29FDC02A-D5AB-4CF3-88CB-C46DB0EEF416','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Huwaida Mohamed Elattia','HOWIDA MOHAMMED ALAMIN ALATAIA','8312','OB GYNE',42);
INSERT INTO "KpiSurgeons" VALUES('2BAFEBC5-AE3D-46EC-A14E-EC3B39F26062','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammed Saleh Al Harbi','MOHAMMED AL HARBI','349022','Orthopedic Surgery',103);
INSERT INTO "KpiSurgeons" VALUES('2C5ACC1C-D090-4DC1-9C1F-5308E8D977EC','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Omar Mohammad A Aljebreen','OMAR MOHAMMAD ALJEBREEN','418469','Orthopedic Surgery',97);
INSERT INTO "KpiSurgeons" VALUES('30153BBE-1869-487E-AB1F-3F51F151714B','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Yazeed Mashouq','YAZEED ABDULAZIZ ALMASHOUQ','465958','General Surgery / Vascular',79);
INSERT INTO "KpiSurgeons" VALUES('314D6FE1-A838-4020-917F-50F47A63BCEF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Salwa Ahmad Ibrahim','SALWA AHMED MOHAMMED IBRAHIM','6443','OB GYNE',41);
INSERT INTO "KpiSurgeons" VALUES('3299DF4F-A026-4C11-90D6-48E51558FC87','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Richard Knobloch','RICHARD KNOBLOCH','416419','Orthopedic',37);
INSERT INTO "KpiSurgeons" VALUES('36F73D97-ACD9-4526-A437-D0ADE077D86D','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Moutasem Abdulrahim Azzubi','MOUTASEM AZZUBI','420143','Neuro Surgery / Spinal',85);
INSERT INTO "KpiSurgeons" VALUES('3710AC1E-A16D-43B5-8135-931EE4A0B9EE','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Maroun Abou Nader','MAROUN ABOU NADER','13931','Neuro Surgery / Spinal',12);
INSERT INTO "KpiSurgeons" VALUES('3786F1EE-DCFF-4D5A-8E03-60C1FCB202C3','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Alhanouf Abdulrahman Alotaibi',NULL,'472387','General Surgery',68);
INSERT INTO "KpiSurgeons" VALUES('3BC6E9B8-AD70-4D6A-A188-F43F6EC2FF6F','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Waleed Khaleed Alhoshan','WALEED KHALEEL ALHOSHAN','263022','Orthopedic Surgery',91);
INSERT INTO "KpiSurgeons" VALUES('3E5C5A60-C287-4BDA-B5FB-7104581DA393','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hanaa Hussain Mubarak','HANA HUSSAIN M MUBARAK','335142','OB GYNE',171);
INSERT INTO "KpiSurgeons" VALUES('3F30792E-A436-401E-A3EB-6FD4E7EAB388','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammad Abdullah S Meaigel','MOHAMMAD ABDULLAH MEAIGEL','435544','General Surgery',65);
INSERT INTO "KpiSurgeons" VALUES('405B0CD7-0FBD-4215-84F8-D98A8D1D7DAC','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Zainab Kalefa N Alabdullh','ZAINAB KHALEFA ALABDULLH','464283','OB GYNE',52);
INSERT INTO "KpiSurgeons" VALUES('4348F407-F693-4C7F-BD17-CFA9C123549B','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammed Mubarak Aldossary','MOHAMMED MUBARAK A ALDOSSARY','274203','Ophthalmology',144);
INSERT INTO "KpiSurgeons" VALUES('4807EDC4-D57C-4EE0-8027-D097F282F66F','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Faisal Abdullah Al Rashed','FAISAL AL RASHED','468923','Ophthalmology',150);
INSERT INTO "KpiSurgeons" VALUES('48F0330F-1723-4105-9DE6-C62A300FBA22','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Yahya Ghazwani','YAHYA QASIM M GHAZWANI','70906','Urology',178);
INSERT INTO "KpiSurgeons" VALUES('4AC3CBCB-DCF3-4B96-A217-02B59DBBAFF7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Shaker Osaywid Alreshidi','SHAKER OSAYWID EID ALRESHIDI','315624','Ophthalmology',145);
INSERT INTO "KpiSurgeons" VALUES('500E45A7-7F73-466A-B1E7-A52B25E91EC8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Yasser Ahmed Al Alhaddab','YASSER AHMED AL ALHADDAB','322485','Orthopedic Surgery',94);
INSERT INTO "KpiSurgeons" VALUES('5031C636-C5DC-4CE9-825B-0F08C762BDF1','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdullah Fahad M Alotaibi','ABDULLAH FAHAD M ALOTAIBI','462884','Orthopedic Surgery',100);
INSERT INTO "KpiSurgeons" VALUES('52093238-136A-487D-B747-DF6D036AD05F','BC74A80A-151D-4DCA-AC4E-777913C13D04','DR. SULTAN EIDAH AAWAD AL ZAAIDI','SULTAN EIDAH A ALZAAIDI','70898','Ophthalmology',139);
INSERT INTO "KpiSurgeons" VALUES('5232552F-547C-44BC-9E1A-098D5880F949','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. A''Mohsin Zakhary','ABDULMOHSIN ABDULRAHMAN A ALZAKRI','103323','General Surgery / Thoracic',74);
INSERT INTO "KpiSurgeons" VALUES('52563387-7E77-437A-96CE-6CAA826706F6','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Khaled Albahoth','KHALID IBRAHIM ALBAHOOTH','276210','General Surgery',72);
INSERT INTO "KpiSurgeons" VALUES('528859E4-9592-448F-88C2-7322CE4CBF1E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Yahya Mohammed Alyamani','YAHYA MOHAMMED Y ALYAMANI','305202','OB GYNE',168);
INSERT INTO "KpiSurgeons" VALUES('52AAD97C-9F8D-42D1-95E7-9BFAECF72DD7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Khalid Fahad Alhuthaily','KHALID FAHAD A ALHUTHAILY','330344','ENT',119);
INSERT INTO "KpiSurgeons" VALUES('57215A87-BB67-413B-9B3E-04ED1B00D2C5','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Samira Ajmal','SAMIRA AJMAL','7928','Plastic Surgery',10);
INSERT INTO "KpiSurgeons" VALUES('5A371486-26AC-4E7D-93EA-3523C52F4683','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Arshad Mahmood Bhatti','ARSHAD MAHMOOD BHATTI','16377','Orthopedic',34);
INSERT INTO "KpiSurgeons" VALUES('5B851DAD-21BE-4647-83D3-02FE69394B6E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammed Al Sebayel',NULL,'241221','General Surgery',60);
INSERT INTO "KpiSurgeons" VALUES('5DFDA4E8-EDD7-499E-A580-29D8066AB333','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Manal Ibrahim Bin Manie','MANAL IBRAHIM A BIN MANIE','239040','ENT',111);
INSERT INTO "KpiSurgeons" VALUES('5EB4D395-50D3-4B5E-BB5D-9EAFCE5BFDA8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ibrahim Abdulaali','IBRAHIM ABDULAALI','173117','Urology',183);
INSERT INTO "KpiSurgeons" VALUES('5F2332CD-3AD6-4810-99FB-FB2D5AD79BF9','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Noof Al-Ananzi','NOOF AL-ANANZI','236478','OB GYNE',165);
INSERT INTO "KpiSurgeons" VALUES('6178B532-41E3-4B3B-971B-1601466EBBBA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Raed Abdullah Al Asmi','RAED ABDULLAH AL ASMI','268282','Urology',185);
INSERT INTO "KpiSurgeons" VALUES('6302576F-130D-4092-B278-403C67BFC658','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Abeer Saleh Othman','ABEER SALEH ABED OTHMAN','7485','ENT',16);
INSERT INTO "KpiSurgeons" VALUES('63809D41-7401-4F16-886D-CC4902C8B601','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Elias Khoury','ELIAS KHOURY','330802','General Surgery',3);
INSERT INTO "KpiSurgeons" VALUES('64569C88-66CA-44C3-81E7-13E3B6C9DF14','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Majed Abdelwahab Al Hudhud','MAJED ABDELWAHAB SAID AL HUDHUD','121236','OB GYNE / IVF',53);
INSERT INTO "KpiSurgeons" VALUES('677AA928-9BA6-4E6E-B895-817D0C702207','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ahmed Saleh M Alotaibi','AHMED SALEH ALOTAIBI','463902','Plastic Surgery',176);
INSERT INTO "KpiSurgeons" VALUES('67883073-A136-4DBD-9D6C-AAA66BF8CC4B','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Bader Mohammed S Alhazzaa','BADER MOHAMMED S ALHAZZAA','399581','Ophthalmology',148);
INSERT INTO "KpiSurgeons" VALUES('6800CB11-0F65-4CA8-91C8-593CF8D46337','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Khaled Ali Abdullah Abbas','KHALED ALI ABDULLAH ABBAS','456428','Orthopedic',38);
INSERT INTO "KpiSurgeons" VALUES('686931D5-DE39-4E6E-BF96-CEC0C7EE0E1F','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Dalal Suttam Theyab Al Shammeri','DALAL SUTAM TH ALSHAMMARI','148343','IVF - OB GYNE',158);
INSERT INTO "KpiSurgeons" VALUES('689A6063-C62C-44F3-B746-3667EB7E3E2E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Salem Mohammed S Alzaid',NULL,'436726','Ophthalmology',155);
INSERT INTO "KpiSurgeons" VALUES('6988974E-8E1C-4039-9171-6DF11D674469','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Hanadi Hussein','HANADY HUSSEIN WAHDOW','466121','General Surgery',6);
INSERT INTO "KpiSurgeons" VALUES('6A511F3A-924A-4022-B9E0-7B03346E9F15','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Alya Shujaa A Almutairi','ALYA SHUJAA A ALMUTAIRI','442775','ENT',126);
INSERT INTO "KpiSurgeons" VALUES('6B3347F1-4DE3-448F-ACA2-45D47D01CAFA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. FAHAD MANSOOR ALFARDAN','FAHAD MANSOOR F ALFARDAN','70865','Ophthalmology',138);
INSERT INTO "KpiSurgeons" VALUES('6D26884B-01D7-451B-B432-A32802495FA0','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ahmad Abdulaziz Al Dakhail','AHMAD ABDULAZIZ AL DAKHAIL','458322','ENT',130);
INSERT INTO "KpiSurgeons" VALUES('6DFB7D3D-7AAC-4E90-A4E1-91D6C71D14D7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Emran Elgadiem','EMRAN ALGADIEM','425464','Plastic Surgery',11);
INSERT INTO "KpiSurgeons" VALUES('6E4AE93F-7B02-46AF-B2A3-166DCACF0688','BC74A80A-151D-4DCA-AC4E-777913C13D04','Prof. Khaled AlSaleh','KHALID A. ALSALEH','70945 - 2','Neuro Surgery / Spinal',86);
INSERT INTO "KpiSurgeons" VALUES('6E6A965D-C4C0-4710-964B-14522F7DA478','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Aisha Al Asmari','AISHA SULIMAN MOHAMMED ALASMARI','339622','OB GYNE',172);
INSERT INTO "KpiSurgeons" VALUES('71FFDBD1-5305-4B81-902C-A54C01764A2E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulrahman Abdullah Al Humaizi','ABDULRAHMAN ABDULLAH H ALHUMAIZI','163673','ENT',116);
INSERT INTO "KpiSurgeons" VALUES('720ED485-5B87-413A-902A-871E96D87DD4','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ayman Saeed M Bahatheq',NULL,'314402','Neuro Surgery / Spinal',87);
INSERT INTO "KpiSurgeons" VALUES('74872F70-3346-4C58-977A-7E9B1C3224A5','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hina Yousuf','HINA YOUSUF MUHAMMAD YOUSUF MYSOREWALA','16058','OB GYNE',47);
INSERT INTO "KpiSurgeons" VALUES('753C149F-49BD-4D10-BD00-E9460D3443CA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammed Al Abdulmohsin','MOHAMMED ALABDULMOHSIN','450142','General Surgery / Thoracic',75);
INSERT INTO "KpiSurgeons" VALUES('75F1100B-F96D-44F9-87B8-1CBEA5D2522A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ali Al Zahrani','ALI M. EID ZAHRANI','186702','General Surgery',58);
INSERT INTO "KpiSurgeons" VALUES('76F16D77-32E8-4EC7-ACC8-623A41DA535F','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Amjaad Battah Alkhezzi','AMJAAD BATTAH ALKHEZZI','334402','General Surgery / Vascular',78);
INSERT INTO "KpiSurgeons" VALUES('7A87A76D-FBA5-4E96-84E9-8AEB392C417E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Nazia Tabassum Tariq','NAZIA TABASSUM','407713','OB GYNE',51);
INSERT INTO "KpiSurgeons" VALUES('7B609966-83FF-4F18-AD2C-68558C70609B','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ameen Saim Aldahar',NULL,'469746','General Surgery / Thoracic',76);
INSERT INTO "KpiSurgeons" VALUES('7F461D57-C065-48F7-A941-9DFE2A138548','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Al Johara Mutawa- OB','JAWHARA ABDULLAH M ALMOTAWA','70228','IVF - OB GYNE',157);
INSERT INTO "KpiSurgeons" VALUES('7F7875B4-0823-42FB-AF10-57FC9C632E4B','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Jehad Mohammed Abu Daia','JEHAD MOHAMED ABU DAIA','6770','General Surgery / Pediatric Surgery',7);
INSERT INTO "KpiSurgeons" VALUES('80364E0C-3546-473C-AB71-C045764DCF36','BC74A80A-151D-4DCA-AC4E-777913C13D04','Prof. Salem Zahrani','SALEM MOHAMMED A ALZAHRANI','70468','Orthopedic',31);
INSERT INTO "KpiSurgeons" VALUES('82DFFA67-DA4A-424F-AFC0-5D21F9C6E2E9','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ranya Abdulkarim Adel Abdeljabbar','RANYA ABDULKARIM ADEL ABDELJABBAR','208676','OB GYNE',44);
INSERT INTO "KpiSurgeons" VALUES('830B8B2F-5B9F-41CD-86E5-C760EF734F26','BC74A80A-151D-4DCA-AC4E-777913C13D04','DR. GHULAM NABI','GHULAM NABI','412986','Urology',23);
INSERT INTO "KpiSurgeons" VALUES('8419D922-C026-416B-8BEE-0E7349A76638','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Huda Abdulaziz Alshnaiber','HUDA ABDULAZIZ A ALSHENAIBIR','269362','OB GYNE',167);
INSERT INTO "KpiSurgeons" VALUES('877CE6D0-0D79-4646-B4AE-634EB6A5FD6E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nuha Al rayes','NUHA SALEM ALRAYES','185923','ENT',125);
INSERT INTO "KpiSurgeons" VALUES('8BD7AAAA-F1BF-483A-B8E5-2AEBBA7A88AA','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Saddam Al Demour','SADDAM AL DEMOUR','275502','Urology',24);
INSERT INTO "KpiSurgeons" VALUES('8BFFF252-F6CC-43AE-B654-4552B00B19F6','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Saad Al Shehri','SAAD AHMAD M ALSHEHRI','70365','General Surgery',56);
INSERT INTO "KpiSurgeons" VALUES('8DC40F16-C435-4A0E-861E-091E590499E0','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Alhazimi Amro Yosef Saud','AMRO YOSEF SAUD ALHAZIMI','185363','Ophthalmology',140);
INSERT INTO "KpiSurgeons" VALUES('9246A4E0-F117-4DCB-9DB6-8B99DDD2619A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Athanasios Papachristos','ATHANASIOS PAPACHRISTOS','16148','Orthopedic',33);
INSERT INTO "KpiSurgeons" VALUES('92863FD0-0A43-409F-913A-443ECED88DE3','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Yahya Abdulaziz Al Zahrani','YAHYA ABDULAZIZ M ALZAHRANI','202190','OB GYNE',163);
INSERT INTO "KpiSurgeons" VALUES('93381E63-69F4-47DD-8F93-B3EC7D21E0F0','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ahmad Abdullah Ali Al-Saghir','AHMED ABDULLAH ALI ALSAGHIR','233626','Orthopedic Surgery',92);
INSERT INTO "KpiSurgeons" VALUES('93F3F7FE-C351-46FB-9E05-0E65FCF6AAB5','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Bayan Salman M Jan','BAYAN SALMAN M JAN','470889','ENT',19);
INSERT INTO "KpiSurgeons" VALUES('9452E783-3CAF-4C45-9FD3-5B0C73FC2E0F','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Marzouqi Abdulaziz Salamah','MARZOUQI ABDULAZIZ SALAMAH','467278','ENT',135);
INSERT INTO "KpiSurgeons" VALUES('94D637E1-8001-4F5C-B660-D3C77E230DFC','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Alla Battah Al Khezzi','ALLA BATTAH AL KHEZZI','326262','OB GYNE',170);
INSERT INTO "KpiSurgeons" VALUES('967E4A52-0A39-4F67-A3C0-C5BF6A25D7D6','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Ahmad Omar R Bogari','AHMAD BOGARI','397800','ENT',129);
INSERT INTO "KpiSurgeons" VALUES('97B0ED07-EBAA-4565-B1B6-B05B92293DB2','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ahmed Dkhyll','AHMED MOHAMMED AL DKHYYAL','101801','ENT',106);
INSERT INTO "KpiSurgeons" VALUES('97EBBAB6-627A-40A8-A632-CC4AEF83877E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Abdullah Al Khayal','ABDULLAH AL KHAYAL','160285','Urology',180);
INSERT INTO "KpiSurgeons" VALUES('9A630AD9-008A-432D-8904-CFCA3DAF64DF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammed Sultan A Albokashy','MOHAMMED SULTAN A ALBOKASHY','463639','ENT',132);
INSERT INTO "KpiSurgeons" VALUES('9AD7032A-2565-4CBB-BCAF-05FBEDB85A82','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Faisal Sami Alshenaiber',NULL,'466984','Orthopedic Surgery',101);
INSERT INTO "KpiSurgeons" VALUES('9B736B09-89D5-4678-9958-9F9C9926E671','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Sharif Al Matrafi','SHARIF DHAHER THANI ALMATRAFI','343901','ENT',123);
INSERT INTO "KpiSurgeons" VALUES('9CA5FE8B-C350-446E-8590-12E897B3EC46','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Amjad Fitian','AMJAD MOHAMMAD DEEB FITIAN','6172','Orthopedic',35);
INSERT INTO "KpiSurgeons" VALUES('9E1BA47F-CF44-42F6-9D25-8C35BC54731E','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Musaad Humoud Alhamzah','MUSAAD HUMOUD IBRAHIM ALHAMZAH','261687','General Surgery / Vascular',81);
INSERT INTO "KpiSurgeons" VALUES('9E3EAE3F-8C3A-4762-B94D-B10AEAFAFED0','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Bandar Obaid Alsubaie','BANDAR OBAID SULOBI ALSUBAIE','327542','Neuro Surgery / Spinal',14);
INSERT INTO "KpiSurgeons" VALUES('A056636D-4A7A-40D7-B517-07EA1170BDD2','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nazha Mohmoud Chahine','NAZHA MAHMUD CHAHINE','12492','OB GYNE Specialist',55);
INSERT INTO "KpiSurgeons" VALUES('A110F6BD-9115-44C6-B01C-47D8B255EE1C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Zahra Radhi Almatar','ZAHRA RADHI AL MATAR','412485','General Surgery / Pediatric Surgery',9);
INSERT INTO "KpiSurgeons" VALUES('A1A725D0-3001-45E8-B2E6-146E3CB62D39','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Saad Al Saleh','SAAD ABDULRAZZAK M ALSALEH','118790','ENT',108);
INSERT INTO "KpiSurgeons" VALUES('A1FD5804-ADCB-46A4-93AD-88D698EA2790','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Shazia Maqsood','SHAZIA MAQSOOD MUHAMMAD TARIQ','4709','OB GYNE',40);
INSERT INTO "KpiSurgeons" VALUES('A61F3050-BA67-4AC7-89DC-1230B2B7CA51','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Turki Mohammed S Bin Mahfouz','TURKI MOHAMMED SALEM BIN MAHFUTH','246502','ENT',115);
INSERT INTO "KpiSurgeons" VALUES('A7DAEC0C-6FBB-4FBA-BC97-2C33520E6E0A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hamad Mohammed Alsulaiman','HAMAD MOHAMMED ALSULAIMAN','472469','Ophthalmology',156);
INSERT INTO "KpiSurgeons" VALUES('AA127A77-11FF-43E7-8EF8-5232D8FB87BD','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulaziz Saud A Alenazi','ABDULAZIZ SAUD ALENAZI','399205','ENT',127);
INSERT INTO "KpiSurgeons" VALUES('AC5D8AF6-A25F-4FC5-9700-E70CA86CED78','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Musaed Fahad Saad Rayzah','MUSAED FAHAD SAAD RAYZAH','199169-2','General Surgery',62);
INSERT INTO "KpiSurgeons" VALUES('ACA638D5-C911-488F-98A3-62600567B914','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nawal Abdullah R Alharbi','NAWAL AL HARBI','101548','OB GYNE',174);
INSERT INTO "KpiSurgeons" VALUES('AD891A94-CF2E-48A6-AACB-7FA2B59B71A2','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mansoor Alam Farooqi','MNSSOR ALAM FAROOQUI FAROUQUI','12337','Ophthalmology',146);
INSERT INTO "KpiSurgeons" VALUES('ADD0C3D4-8CEB-499A-89B4-84583568D643','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Muhammad Mousa Muhammad Abukhater','MUHAMMAD MOUSA MUHAMMAD ABUKHATER','325302','Bariatric',70);
INSERT INTO "KpiSurgeons" VALUES('AE45CCAF-30B2-4A97-88F0-DD61DF03A7CF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Faisal Aydh A Alotaibi','FAISAL AYDH A ALOTAIBI','327922','Bariatric',71);
INSERT INTO "KpiSurgeons" VALUES('B1AD3F09-9D7B-4CCD-B6A2-3159201B7BBD','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Omar Mustafa Al Natour','OMAR MUSTAFA AL NATOUR','446419','General Surgery',5);
INSERT INTO "KpiSurgeons" VALUES('B201F879-317F-401C-943D-1485BE072D23','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammed Saeed S Alharbi (oufi)','MOHAMMED ALOUFI','192404-2','Orthopedic Surgery',95);
INSERT INTO "KpiSurgeons" VALUES('B227DDD8-EB87-43A2-829C-7A070BBBFF8D','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ahmed Al Roqi','AHMAD ALROQI','139867','ENT',109);
INSERT INTO "KpiSurgeons" VALUES('B6048F37-782B-4E12-8FCB-DE9F500998D3','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Sami Alhawassi','SAMI ALHAWASSI','230358','General Surgery',2);
INSERT INTO "KpiSurgeons" VALUES('B6AE5CF7-EF8C-4571-9F58-3A99F680AD12','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammad Saleh','MOHAMMAD SALEH','311582','Ophthalmology',29);
INSERT INTO "KpiSurgeons" VALUES('B71464A6-541C-4E0E-ADA3-2CD9D2112D5D','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Yazeed Abdulelah Al Sulaiman','YAZEED ABDULILAH SULAIMAN ALSULIMAN','270063','ENT',114);
INSERT INTO "KpiSurgeons" VALUES('B862416F-31DD-4A11-88F6-01D82C75314A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Eman Abdullah Hajr','EMAN ABDULLAH HAJR','255983','ENT',113);
INSERT INTO "KpiSurgeons" VALUES('B880D53C-D6D7-4151-BF41-4DF2B85FDDA8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Moez Quertatani','MOEZ ALARABI OUERTATANI','245581','Orthopedic',36);
INSERT INTO "KpiSurgeons" VALUES('BA30E5AB-8EDA-48B5-80C2-BDAABDD719A4','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Michel Hamam','MICHEL HAMAM','445442','Ophthalmology',30);
INSERT INTO "KpiSurgeons" VALUES('BA8AF092-C73D-447F-9ED4-AB20AB1EF04A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Abdullah Al Zahrani','ABDULLAH SAEED O ALZAHRANI','70368','Orthopedic',32);
INSERT INTO "KpiSurgeons" VALUES('C016A2BD-CA05-4EBC-A395-1C9784B27C87','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulaziz Abdullah Almulhem','ABDULAZIZ ABDULLAH ALMULHEM','467578','General Surgery',66);
INSERT INTO "KpiSurgeons" VALUES('C0EB6066-7348-44CE-A84A-FDAE5AB15958','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammed Sulaiman Halawani','MOHAMMED SULAIMAN S HALAWANI','322486','ENT',118);
INSERT INTO "KpiSurgeons" VALUES('C3EA09F9-298D-4284-90FD-9E4CF9BDD6B9','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mohammed Abdulkader I Jomah','MOHAMMED JOMAH','397577','ENT',122);
INSERT INTO "KpiSurgeons" VALUES('C4ECE4A8-7BF8-4B36-90A0-8BE62E7360CD','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Nawaf Abdullah I Al-Fawaz','NAWAF ABDULLAH I AL-FAWAZ','244561','Ophthalmology',143);
INSERT INTO "KpiSurgeons" VALUES('C51E122A-C470-4E10-B76C-59E7DE9B56B8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ali Al Orainy','ALI NASIR A ALORAINY','70540','Ophthalmology',137);
INSERT INTO "KpiSurgeons" VALUES('C76C00B8-807F-4263-A0F9-815257885A06','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Tahira Shahzadi','TAHIRA SHAHZADI SHAH JAHAN','6310','OB GYNE',46);
INSERT INTO "KpiSurgeons" VALUES('CE9685B0-01C3-4F3C-B19F-698330FA6A3A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Yasser Ibrahim Althnayan','YASSER IBRAHIM ALTHNAYAN','463903','Ophthalmology',152);
INSERT INTO "KpiSurgeons" VALUES('D261EDE3-6D00-4786-9D58-27F10BAD9346','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Zubda Malik','ZUBDA MALIK','455340','Urology',25);
INSERT INTO "KpiSurgeons" VALUES('D3CDD792-3344-441B-9347-05E8E5F938DB','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Jose Antonio Campos Sanudo','JOSE ANTONIO CAMPOS SANUDO','398494','Urology',22);
INSERT INTO "KpiSurgeons" VALUES('D3E150DB-DB19-4356-B0E9-BC5ACEA50AC5','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Rania Attab','RANIA AL ATTAB','120757','OB GYNE',50);
INSERT INTO "KpiSurgeons" VALUES('D432D45E-C11B-4C19-B412-61E9C8AED6BF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.David Berro','DAVID HASSANEIN BERRO','324902','Neuro Surgery / Spinal',13);
INSERT INTO "KpiSurgeons" VALUES('D5F41657-27B6-4527-98BA-81AA2E7AD09A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammed Abdullah Z Alshahrani','MOHAMMED ALSHAHRANI','355644','ENT',120);
INSERT INTO "KpiSurgeons" VALUES('D75DAD84-C94B-4B1F-B3F1-E65561D0716C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Alwaleed Khalid Alammar','ALWALEED KHALID ALAMMAR','463904','Plastic Surgery',175);
INSERT INTO "KpiSurgeons" VALUES('DBF0314C-003A-4FA3-B0C6-BEEB13A649B7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Khlood Razook Naom','KHLOOD RAZZOK NAOM','100793','OB GYNE',43);
INSERT INTO "KpiSurgeons" VALUES('DC4C7188-74A3-4C32-B855-D3ADA113E62C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Shadi Al Hrafsheh','SHADI MOHAMMAD MANSOUR ALSARHAN','228796','Ophthalmology',28);
INSERT INTO "KpiSurgeons" VALUES('DC8586A7-01D6-4E17-85FE-7AE27523933B','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdullah Abdulrahman Almassod','ABDULLAH ABDULRAHMAN A ALMASSOD','253085','Bariatric',69);
INSERT INTO "KpiSurgeons" VALUES('DD579E83-A710-40C8-B524-BE21372E03F1','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Khalid Abdullah Alzoman','KHALID ABDULLAH ALZOMAN','310562','General Surgery',61);
INSERT INTO "KpiSurgeons" VALUES('DDEFA9A4-CC19-42E8-BAEF-8C9233EDB5E8','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hossam Hassan A Nasr','HOSSAM HASSAN NASR','472689','General Surgery / Vascular',80);
INSERT INTO "KpiSurgeons" VALUES('DFB8BF0D-FB8B-494C-A6FA-8E617E3EA714','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Amal Hemidan','AMAL IBRAHIM N ALHEMIDAN','70361','Ophthalmology',136);
INSERT INTO "KpiSurgeons" VALUES('E1ACD3DA-74A8-4098-87A3-3A56BA183AF5','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Nawal Shahhad Hamed Al-Braikan','NAWAL SHAHHAD HAMED AL-BRAIKAN','326103','OB GYNE',169);
INSERT INTO "KpiSurgeons" VALUES('E304DC91-0F3A-45D7-9129-478EAD470C6D','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Amr Jad','AMR MOMTAZ A JAD','70818','Urology',21);
INSERT INTO "KpiSurgeons" VALUES('E475870C-AB52-4489-8197-30CE549D99C3','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Heba Eiad A Alfaris','HEBA EIAD ALFARIS','404289','General Surgery',64);
INSERT INTO "KpiSurgeons" VALUES('E4E314A1-E363-46AD-8AD0-FA7363E0DAE7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Saad Al Asiri','SAAD MOHMD S ASIRI','70099','ENT',104);
INSERT INTO "KpiSurgeons" VALUES('E5F68682-3CCD-46E3-8A03-02B18D41BC41','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Husam Nemer','HUSAM YASSER NEMER','6243','Orthopedic',39);
INSERT INTO "KpiSurgeons" VALUES('E6D98E00-2E7E-4B5C-9068-C4FE745F6AF0','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdullah Alfakhri','ABDULLAH ALFAKHRI','205675','Urology',184);
INSERT INTO "KpiSurgeons" VALUES('E7BB6EE6-9386-4D78-8F79-C7677730E05C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hatem Ali AlZahrani','HATEM ALI M AL ZAHRANI','170853','ENT',110);
INSERT INTO "KpiSurgeons" VALUES('EA7CD899-D857-4A68-9EA0-0A3873DD19CF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Samir Omar Al Sayegh','SAMIR OMAR AL SEYEGH','109496','Orthopedic Surgery',90);
INSERT INTO "KpiSurgeons" VALUES('EAF9679B-6407-4518-A60B-0FFCB55BD835','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Sami Al Eissa','SAMI IBRAHIM F ALEISSA','70657','Neuro Surgery / Spinal',82);
INSERT INTO "KpiSurgeons" VALUES('EB969E31-3D6F-4ED5-9338-7562509EBBB7','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Fahad Al Yami','FAHAD ALI H ALYAMI','127118','Urology',179);
INSERT INTO "KpiSurgeons" VALUES('EC38063F-8FE7-4C6F-A547-CB9F97628075','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Hassan Ahmed Robaidi','HASSAN AHMED ROBAIDI','218899','General Surgery / Thoracic',77);
INSERT INTO "KpiSurgeons" VALUES('ED856E29-D56C-41E7-841E-B6A158C9BE3C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Sewaillem Al Mutairy-Thoracic','SEWAILLEM TALIE S ALMUTAIRY','118890','General Surgery / Thoracic',73);
INSERT INTO "KpiSurgeons" VALUES('EE299D28-2139-4EDB-BB59-BE0543A778FF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Ahmed A. Alasker','AHMED AL ASKER','162016','Urology',181);
INSERT INTO "KpiSurgeons" VALUES('EE5C1DE1-98BE-4860-949D-2D6B19B18DA9','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Youssuf Abdullah Al Suhaibani','YOUSSUF ABDULLAH M ALSUHAIBANI','70546','General Surgery',63);
INSERT INTO "KpiSurgeons" VALUES('EEB9C8E4-EDBF-41AF-9EAC-03A0A6576F64','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Abdullah Sultan Alessimi','ABDULLAH SULTAN D ALESSIMI','175802','Urology',182);
INSERT INTO "KpiSurgeons" VALUES('EFEF0130-C095-4EAE-9EA7-F22BE2A3D6FF','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Rifan Aedh Ayami','RIFAN ALYAMI','467747','General Surgery',67);
INSERT INTO "KpiSurgeons" VALUES('F00C69B0-5FA0-4A5C-BAA8-B2D8F1E3922A','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Wisam Abdulwahab Al Zeer','WISAM AL ZEER','7082','OB GYNE Specialist',54);
INSERT INTO "KpiSurgeons" VALUES('F0AD5366-1E2D-4C63-A821-42709E37CA57','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulrahman Saad Saud Alhomoud','ABDULRAHMAN ALHOMOUD','453169','Ophthalmology',149);
INSERT INTO "KpiSurgeons" VALUES('F15F20C6-731A-44A9-830E-98A560CF737D','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Hammad Akram','HAMMAD AKRAM MUHAMMAD AKRAM QURESHI','8217','General Surgery',1);
INSERT INTO "KpiSurgeons" VALUES('F3DC9ACF-3C94-46CB-9BA1-6FED5EBB2B40','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Saad Abdulaziz Alhaddab','SAAD ABDULAZIZ A HADDAB','235519','Ophthalmology',142);
INSERT INTO "KpiSurgeons" VALUES('F45689A8-A6FD-459D-8A73-85D4D1BEBF29','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Zainul Abideen P. A.','ZAINUL ABIDEEN PULPATTIL AREAKAT','16111','Ophthalmology',27);
INSERT INTO "KpiSurgeons" VALUES('F89992D1-D62A-41E1-81CF-0084518F0210','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr. Mustafa Saud Alghanbar -Pedia','MUSTAFA SAUD S ALGHANBAR','70875','Urology',177);
INSERT INTO "KpiSurgeons" VALUES('FBD8644C-2AC5-40C6-AC44-0D9F655AE188','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Abdulrahman Ali Alomair','ABDULRAHMAN ALI ALOMAIR','308902','Orthopedic Surgery',93);
INSERT INTO "KpiSurgeons" VALUES('FEF1FDA9-4494-4F2E-836F-62D63110A83C','BC74A80A-151D-4DCA-AC4E-777913C13D04','Dr.Mohammed Fahad M Alateeq',NULL,'464744','ENT',133);
CREATE TABLE "KpiTargets" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_KpiTargets" PRIMARY KEY,
    "HospitalId" TEXT NULL,
    "Code" TEXT NOT NULL,
    "Baseline" REAL NULL,
    "Target" REAL NULL
);
INSERT INTO "KpiTargets" VALUES('2493FC35-BAF5-4C97-972F-EC50653C2D57',NULL,'A2',0.18544764946601458,0.05);
INSERT INTO "KpiTargets" VALUES('2E5C6A20-DFE3-40B9-AA0C-10DAF10CDBFF',NULL,'A7',0.33640552995391704,0.95);
INSERT INTO "KpiTargets" VALUES('43375A9B-47B3-4715-98EF-64679B72302C',NULL,'A3',1.0,1.0);
INSERT INTO "KpiTargets" VALUES('622101C6-25E1-4394-954E-8199CF6A21C1',NULL,'A6',0.026642111724984652,0.02);
INSERT INTO "KpiTargets" VALUES('8047CF61-3480-47D4-8D93-6B3822FC0C88',NULL,'A8',0.39553752535496956,0.25);
INSERT INTO "KpiTargets" VALUES('902A2193-9EB2-457F-8C41-82C5A813E863',NULL,'A5',NULL,NULL);
INSERT INTO "KpiTargets" VALUES('93E6B7EB-39B8-4D63-BBF4-E178E76924D2',NULL,'A4',2.5416666666666665,2.0);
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
CREATE INDEX "IX_KpiFields_Source_SortOrder" ON "KpiFields" ("Source", "SortOrder");
CREATE UNIQUE INDEX "IX_KpiFormulas_Code_Version" ON "KpiFormulas" ("Code", "Version");
CREATE INDEX "IX_KpiRejectionRules_SortOrder" ON "KpiRejectionRules" ("SortOrder");
CREATE INDEX "IX_KpiSsiRows_WeekId" ON "KpiSsiRows" ("WeekId");
CREATE INDEX "IX_KpiSurgeons_SortOrder" ON "KpiSurgeons" ("SortOrder");
CREATE INDEX "IX_KpiTargets_Code_HospitalId" ON "KpiTargets" ("Code", "HospitalId");
CREATE INDEX "IX_KpiWeeks_HospitalId_WeekStart" ON "KpiWeeks" ("HospitalId", "WeekStart");
CREATE UNIQUE INDEX "IX_Users_UserName" ON "Users" ("UserName");
COMMIT;
