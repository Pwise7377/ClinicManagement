-- Dữ liệu mẫu cho NGÀY HÔM NAY để test màn Khám bệnh bằng tài khoản thật "doctor". Chỉ dùng trên máy dev.
--
-- Cách chạy (tại thư mục gốc của repo, đóng app hay không đều được, chạy xong bấm "Làm mới" ở danh sách chờ):
--   sqlcmd -S "(localdb)\MSSQLLocalDB" -d ClinicManagement -E -b -f 65001 -i scripts/seed-demo-today.sql
--
-- * Chỉ THÊM dữ liệu, không sửa hay xóa dòng nào đang có. Lỗi giữa chừng thì hoàn tác toàn bộ.
-- * Chạy lại trong cùng ngày không tạo trùng. Sang ngày khác chạy lại để có lịch hẹn của ngày đó.
-- * Bệnh nhân mẫu có số điện thoại 0990000001 - 0990000008.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

DECLARE @Today date = CAST(GETDATE() AS date);
DECLARE @PastDay date = DATEADD(DAY, -30, @Today);
DECLARE @DoctorId int, @Fee decimal(18, 0), @AdminId int, @ReceptionistId int;

SELECT @DoctorId = d.DoctorId, @Fee = s.ConsultationFee
FROM Doctor d
JOIN Account a ON a.AccountId = d.AccountId
JOIN Specialty s ON s.SpecialtyId = d.SpecialtyId
WHERE a.Username = 'doctor';
SELECT @AdminId = AccountId FROM Account WHERE Username = 'admin';
SELECT @ReceptionistId = AccountId FROM Account WHERE Username = 'receptionist';

IF @DoctorId IS NULL OR @AdminId IS NULL OR @ReceptionistId IS NULL
    THROW 50001, N'Thiếu tài khoản admin/doctor/receptionist hoặc hồ sơ bác sĩ của "doctor". Hãy mở app một lần để tự tạo rồi chạy lại.', 1;

BEGIN TRANSACTION;

-- 1. Danh mục dịch vụ: thêm vài dịch vụ, trong đó có một dịch vụ đã ngưng.
INSERT INTO Service (Name, Category, Price, IsInsuranceCovered, Description, IsActive)
SELECT v.Name, v.Category, v.Price, v.Covered, N'', v.Active
FROM (VALUES
    (N'Siêu âm tim Doppler màu', N'Chẩn đoán hình ảnh', 300000, 1, 1),
    (N'Nội soi tiêu hóa trên',   N'Khám chuyên sâu',    350000, 1, 1),
    (N'Nội soi Tai Mũi Họng',    N'Khám chuyên sâu',    180000, 1, 1),
    (N'Test hơi thở H. Pylori',  N'Xét nghiệm',         220000, 0, 1),
    (N'Test nhanh cúm A/B',      N'Xét nghiệm',         160000, 0, 0)
) v (Name, Category, Price, Covered, Active)
WHERE NOT EXISTS (SELECT 1 FROM Service s WHERE s.Name = v.Name);

-- 2. Bệnh nhân, thẻ BHYT, dị ứng.
DECLARE @Plan TABLE (
    Slot int PRIMARY KEY, FullName nvarchar(100), BirthDate date, Gender nvarchar(10), Phone varchar(15),
    TierName nvarchar(50), StartTime time(0), Status nvarchar(20), Reason nvarchar(200), PatientId int NULL, IsNew bit NOT NULL DEFAULT 0);

INSERT INTO @Plan (Slot, FullName, BirthDate, Gender, Phone, TierName, StartTime, Status, Reason) VALUES
    (1, N'Nguyễn Minh Quân',  '1992-03-14', N'Nam', '0990000001', N'VIP',    '07:30', N'Đã đến', N'Đau thượng vị, ợ chua - tái khám'),
    (2, N'Trần Thu Hà',       '1985-07-02', N'Nữ',  '0990000002', N'Thường', '08:00', N'Đã đến', N'Sốt, ho khan 3 ngày'),
    (3, N'Lê Hoàng Phúc',     '1970-11-25', N'Nam', '0990000003', N'VVIP',   '08:30', N'Đã đến', N'Khám sức khỏe định kỳ'),
    (4, N'Phạm Ngọc Lan',     '2001-01-09', N'Nữ',  '0990000004', N'Thường', '09:00', N'Đã đến', N'Đau bụng âm ỉ'),
    (5, N'Võ Thanh Tùng',     '1998-05-30', N'Nam', '0990000005', N'Thường', '09:30', N'Đã đặt', N'Chóng mặt, mất ngủ'),
    (6, N'Đặng Thị Kim Oanh', '1965-09-17', N'Nữ',  '0990000006', N'Thường', '10:00', N'Đã đến', N'Sốt cao, đau mỏi người'),
    (7, N'Bùi Quốc Bảo',      '1979-12-05', N'Nam', '0990000007', N'Thường', '10:30', N'Đã khám', N'Hồi hộp, đánh trống ngực'),
    (8, N'Hoàng Mỹ Duyên',    '1998-08-21', N'Nữ',  '0990000008', N'Thường', '11:00', N'Đã khám', N'Đau họng');

INSERT INTO Patient (FullName, DateOfBirth, Gender, Phone, Address, TierId, IsDeleted, CreatedAt)
SELECT p.FullName, p.BirthDate, p.Gender, p.Phone, N'TP. Hồ Chí Minh', t.TierId, 0, GETDATE()
FROM @Plan p
JOIN PatientTier t ON t.Name = p.TierName
WHERE NOT EXISTS (SELECT 1 FROM Patient x WHERE x.Phone = p.Phone)
ORDER BY p.Slot;

UPDATE p SET PatientId = x.PatientId
FROM @Plan p
CROSS APPLY (SELECT TOP (1) PatientId FROM Patient WHERE Phone = p.Phone AND IsDeleted = 0 ORDER BY PatientId) x;

-- Slot 1: BHYT 80% còn hạn. Slot 3: BHYT 100% còn hạn. Slot 4: thẻ đã hết hạn.
INSERT INTO InsuranceCard (PatientId, CardNumber, LevelId, ExpiryDate)
SELECT p.PatientId, c.CardNumber, l.LevelId, DATEADD(DAY, c.ExpiryOffset, @Today)
FROM (VALUES
    (1, 'DN4990000000001', 80, 300),
    (3, 'HT1990000000003', 100, 300),
    (4, 'SV4990000000004', 80, -60)
) c (Slot, CardNumber, Coverage, ExpiryOffset)
JOIN @Plan p ON p.Slot = c.Slot AND p.PatientId IS NOT NULL
JOIN InsuranceLevel l ON l.CoveragePercent = c.Coverage
WHERE NOT EXISTS (SELECT 1 FROM InsuranceCard x WHERE x.CardNumber = c.CardNumber OR x.PatientId = p.PatientId);

INSERT INTO PatientAllergy (PatientId, ActiveIngredient, Note)
SELECT p.PatientId, a.Ingredient, a.Note
FROM (VALUES (1, N'Amoxicillin', N'Nổi mề đay'), (6, N'Paracetamol', N'Phát ban')) a (Slot, Ingredient, Note)
JOIN @Plan p ON p.Slot = a.Slot AND p.PatientId IS NOT NULL
WHERE NOT EXISTS (SELECT 1 FROM PatientAllergy x WHERE x.PatientId = p.PatientId);

-- 3. Ca làm việc đã duyệt (BR-02) cho hôm nay và cho ngày của lượt khám cũ.
INSERT INTO WorkShift (DoctorId, WorkDate, StartTime, EndTime, ApprovedBy, Status, ChangeRequestReason)
SELECT @DoctorId, d.WorkDate, s.StartTime, s.EndTime, @AdminId, N'Đã duyệt', N''
FROM (VALUES (@Today), (@PastDay)) d (WorkDate)
CROSS JOIN (VALUES (CAST('07:30' AS time), CAST('11:30' AS time)), ('13:00', '17:00')) s (StartTime, EndTime)
WHERE NOT EXISTS (
    SELECT 1 FROM WorkShift x
    WHERE x.DoctorId = @DoctorId AND x.WorkDate = d.WorkDate AND x.Status <> N'Từ chối'
      AND x.StartTime < s.EndTime AND x.EndTime > s.StartTime);

-- 4. Lịch hẹn hôm nay. Bỏ qua khung giờ bác sĩ đã có lịch (BR-01) hoặc bệnh nhân đã có lịch hôm nay.
UPDATE p SET IsNew = 1
FROM @Plan p
WHERE p.PatientId IS NOT NULL
  AND NOT EXISTS (
    SELECT 1 FROM Appointment a
    WHERE a.StartTime >= @Today AND a.StartTime < DATEADD(DAY, 1, @Today)
      AND (a.PatientId = p.PatientId
           OR (a.DoctorId = @DoctorId AND a.Status <> N'Đã hủy'
               AND CAST(a.StartTime AS time) < DATEADD(MINUTE, 30, p.StartTime)
               AND CAST(a.EndTime AS time) > p.StartTime)));

INSERT INTO Appointment (PatientId, DoctorId, StartTime, EndTime, Reason, Status, CreatedAt)
SELECT p.PatientId, @DoctorId,
       CAST(@Today AS datetime) + CAST(p.StartTime AS datetime),
       DATEADD(MINUTE, 30, CAST(@Today AS datetime) + CAST(p.StartTime AS datetime)),
       p.Reason, p.Status, GETDATE()
FROM @Plan p
WHERE p.IsNew = 1
ORDER BY p.Slot;

-- 5. Một lượt khám cũ cho bệnh nhân 1 để cột Lịch sử khám có dữ liệu.
INSERT INTO Appointment (PatientId, DoctorId, StartTime, EndTime, Reason, Status, CreatedAt)
SELECT p.PatientId, @DoctorId,
       DATEADD(MINUTE, 450, CAST(@PastDay AS datetime)), DATEADD(MINUTE, 480, CAST(@PastDay AS datetime)),
       N'Đau thượng vị', N'Đã khám', DATEADD(MINUTE, 420, CAST(@PastDay AS datetime))
FROM @Plan p
WHERE p.Slot = 1 AND p.PatientId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM Appointment a WHERE a.PatientId = p.PatientId AND a.StartTime < @Today)
  AND NOT EXISTS (
    SELECT 1 FROM Appointment a
    WHERE a.DoctorId = @DoctorId AND a.Status <> N'Đã hủy'
      AND a.StartTime < DATEADD(MINUTE, 480, CAST(@PastDay AS datetime))
      AND a.EndTime > DATEADD(MINUTE, 450, CAST(@PastDay AS datetime)));

-- 6. Hồ sơ khám: slot 6 đang khám dở, slot 7 và 8 đã khám xong, cộng lượt khám cũ của slot 1.
DECLARE @Visits TABLE (Slot int, IsPast bit, Symptoms nvarchar(200), Diagnosis nvarchar(200), Note nvarchar(200));
INSERT INTO @Visits VALUES
    (1, 1, N'Đau rát vùng thượng vị sau ăn',      N'Viêm niêm mạc dạ dày cấp',  N'Ăn đúng giờ, kiêng cay nóng.'),
    (6, 0, N'Sốt 39 độ, đau cơ, mệt mỏi',         N'Theo dõi cúm mùa',          N''),
    (7, 0, N'Hồi hộp khi gắng sức, không khó thở', N'Nhịp nhanh xoang',          N'Hạn chế cà phê.'),
    (8, 0, N'Đau họng, nuốt vướng',               N'Viêm họng cấp',             N'Uống nhiều nước ấm.');

DECLARE @NewVisits TABLE (Slot int, IsPast bit, AppointmentId int PRIMARY KEY, StartTime datetime2);
INSERT INTO @NewVisits
SELECT v.Slot, v.IsPast, a.AppointmentId, a.StartTime
FROM @Visits v
JOIN @Plan p ON p.Slot = v.Slot
JOIN Appointment a ON a.PatientId = p.PatientId AND a.DoctorId = @DoctorId
WHERE ((v.IsPast = 0 AND p.IsNew = 1 AND a.StartTime >= @Today AND a.StartTime < DATEADD(DAY, 1, @Today))
       OR (v.IsPast = 1 AND a.Status = N'Đã khám' AND a.StartTime = DATEADD(MINUTE, 450, CAST(@PastDay AS datetime))))
  AND NOT EXISTS (SELECT 1 FROM Visit x WHERE x.AppointmentId = a.AppointmentId);

INSERT INTO Visit (AppointmentId, Symptoms, Diagnosis, Note, CreatedAt)
SELECT n.AppointmentId, v.Symptoms, v.Diagnosis, v.Note, n.StartTime
FROM @NewVisits n
JOIN @Visits v ON v.Slot = n.Slot AND v.IsPast = n.IsPast;

-- Slot 6 có dịch vụ đã ngưng (số lượng 2): chỉ được giảm hoặc xóa, không được tăng.
INSERT INTO VisitService (VisitId, ServiceId, Quantity, UnitPrice)
SELECT vi.VisitId, s.ServiceId, x.Quantity, s.Price
FROM (VALUES
    (1, N'Nội soi tiêu hóa trên', 1),
    (6, N'Xét nghiệm máu tổng quát', 1),
    (6, N'Test nhanh cúm A/B', 2),
    (7, N'Điện tâm đồ', 1),
    (7, N'Siêu âm tim Doppler màu', 1),
    (8, N'Nội soi Tai Mũi Họng', 1)
) x (Slot, ServiceName, Quantity)
JOIN @NewVisits n ON n.Slot = x.Slot
JOIN Visit vi ON vi.AppointmentId = n.AppointmentId
CROSS APPLY (SELECT TOP (1) ServiceId, Price FROM Service WHERE Name = x.ServiceName ORDER BY ServiceId) s;

-- Slot 7: hóa đơn chưa thanh toán (vẫn sửa được dịch vụ). Slot 8: đã thanh toán (khóa theo BR-09).
-- Cả hai không có BHYT, hạng Thường, chưa kê thuốc nên bệnh nhân trả = phí khám + dịch vụ (BR-06).
INSERT INTO Invoice (VisitId, ConsultationFee, ServiceTotal, MedicineTotal, InsuranceAmount, TierDiscount, ManualDiscount,
                     ManualDiscountStatus, CreatedBy, PatientPay, Status, PaymentMethod, PaidAt, CreatedAt)
SELECT vi.VisitId, @Fee, t.ServiceTotal, 0, 0, 0, 0, N'None', @ReceptionistId, @Fee + t.ServiceTotal,
       CASE n.Slot WHEN 8 THEN N'Paid' ELSE N'Unpaid' END,
       CASE n.Slot WHEN 8 THEN N'Tiền mặt' ELSE N'' END,
       CASE n.Slot WHEN 8 THEN GETDATE() END,
       GETDATE()
FROM @NewVisits n
JOIN Visit vi ON vi.AppointmentId = n.AppointmentId
CROSS APPLY (SELECT ISNULL(SUM(vs.Quantity * vs.UnitPrice), 0) AS ServiceTotal FROM VisitService vs WHERE vs.VisitId = vi.VisitId) t
WHERE n.Slot IN (7, 8);

COMMIT TRANSACTION;

DECLARE @Added int = (SELECT COUNT(*) FROM @Plan WHERE IsNew = 1);
PRINT CONCAT(N'Xong: thêm ', @Added, N'/8 lịch hẹn mẫu cho ngày ', CONVERT(varchar(10), @Today, 103), N'.');
IF @Added < 8 PRINT N'Các lịch còn lại được bỏ qua vì bệnh nhân hoặc khung giờ đó đã có lịch hôm nay.';
