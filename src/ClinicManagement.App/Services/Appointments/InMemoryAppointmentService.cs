using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;

namespace ClinicManagement.App.Services.Appointments;

/// <summary>
/// In-memory UI data source for the Appointments schedule screens until PMP's EF Core AppointmentService is integrated.
/// </summary>
public sealed class InMemoryAppointmentService : IAppointmentService
{
    private readonly IAuthorizationService? _authorizationService;
    private readonly object _sync = new();
    private readonly List<SpecialtyOption> _specialties;
    private readonly List<DoctorOption> _doctors;
    private readonly List<AppointmentPatientOption> _patients;
    private readonly List<AppointmentRecord> _records;
    private int _nextAppointmentId;

    public InMemoryAppointmentService(IAuthorizationService? authorizationService)
    {
        _authorizationService = authorizationService;

        _specialties =
        [
            new SpecialtyOption(1, "Nội tổng quát"),
            new SpecialtyOption(2, "Nhi khoa"),
            new SpecialtyOption(3, "Tim mạch"),
            new SpecialtyOption(4, "Răng-Hàm-Mặt"),
            new SpecialtyOption(5, "Mắt")
        ];

        _doctors =
        [
            new DoctorOption(1, "BS. Nguyễn Văn An", 1, "Nội tổng quát"),
            new DoctorOption(2, "BS. Trần Minh Châu", 2, "Nhi khoa"),
            new DoctorOption(3, "BS. Lê Quốc Khánh", 3, "Tim mạch"),
            new DoctorOption(4, "BS. Phạm Thu Trang", 4, "Răng-Hàm-Mặt"),
            new DoctorOption(5, "BS. Võ Hoàng Nam", 5, "Mắt")
        ];

        _patients = CreateSamplePatients();
        _records = CreateSampleAppointments();
        _nextAppointmentId = _records.Count == 0 ? 1 : _records.Max(r => r.AppointmentId) + 1;
    }

    public bool IsMockDataSource => true;

    public Task<AppointmentLookups> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        EnsureCanViewAppointments();
        return Task.FromResult(new AppointmentLookups(_specialties.ToList(), _doctors.ToList()));
    }

    public Task<IReadOnlyList<AppointmentListItem>> GetAppointmentsAsync(
        AppointmentQuery query,
        CancellationToken cancellationToken = default)
    {
        EnsureCanViewAppointments();
        ArgumentNullException.ThrowIfNull(query);

        var start = query.StartDate.ToDateTime(TimeOnly.MinValue);
        var endExclusive = query.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        lock (_sync)
        {
            IEnumerable<AppointmentRecord> filtered = _records.Where(r =>
                r.StartTime >= start && r.StartTime < endExclusive);

            if (query.SpecialtyId.HasValue)
            {
                filtered = filtered.Where(r =>
                {
                    var doctor = _doctors.FirstOrDefault(d => d.DoctorId == r.DoctorId);
                    return doctor?.SpecialtyId == query.SpecialtyId.Value;
                });
            }

            if (query.DoctorId.HasValue)
            {
                filtered = filtered.Where(r => r.DoctorId == query.DoctorId.Value);
            }

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                filtered = filtered.Where(r => string.Equals(r.Status, query.Status, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(query.SearchTerm))
            {
                var keyword = query.SearchTerm.Trim();
                filtered = filtered.Where(r =>
                    FormatCode(r.AppointmentId).Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.PatientCode.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.PatientName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.PatientPhone.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.Reason.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            }

            IReadOnlyList<AppointmentListItem> result = filtered
                .OrderBy(r => r.StartTime)
                .ThenBy(r => r.AppointmentId)
                .Select(ToListItem)
                .ToList();

            return Task.FromResult(result);
        }
    }

    public Task<OperationResult> RescheduleAsync(
        RescheduleAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageAppointments);
        ArgumentNullException.ThrowIfNull(request);

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0 || reason.Length > 200)
        {
            return Task.FromResult(OperationResult.Failure("Lý do khám không được để trống và tối đa 200 ký tự."));
        }

        if (request.NewEndTime <= request.NewStartTime)
        {
            return Task.FromResult(OperationResult.Failure("Giờ kết thúc phải lớn hơn giờ bắt đầu."));
        }

        if (request.NewStartTime < DateTime.Now.AddMinutes(-5))
        {
            return Task.FromResult(OperationResult.Failure("Không thể đổi lịch hẹn về thời điểm trong quá khứ (BR-02)."));
        }

        var doctor = _doctors.FirstOrDefault(d => d.DoctorId == request.DoctorId);
        if (doctor is null)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng chọn bác sĩ hợp lệ."));
        }

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.AppointmentId == request.AppointmentId);
            if (record is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy lịch hẹn cần đổi."));
            }

            if (record.Status is AppointmentStatuses.Examined or AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow)
            {
                return Task.FromResult(OperationResult.Failure(
                    $"Không thể đổi lịch hẹn ở trạng thái \"{record.Status}\"."));
            }

            var hasOverlap = _records.Any(other =>
                other.AppointmentId != record.AppointmentId &&
                other.DoctorId == request.DoctorId &&
                other.Status is not (AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow) &&
                request.NewStartTime < other.EndTime &&
                request.NewEndTime > other.StartTime);

            if (hasOverlap)
            {
                return Task.FromResult(OperationResult.Failure(
                    $"{doctor.FullName} đã có lịch hẹn trùng trong khung giờ này (BR-01). Vui lòng chọn giờ khác."));
            }

            record.DoctorId = request.DoctorId;
            record.StartTime = request.NewStartTime;
            record.EndTime = request.NewEndTime;
            record.Reason = reason;

            return Task.FromResult(OperationResult.Success(
                $"Đã đổi lịch hẹn {FormatCode(record.AppointmentId)} sang {record.StartTime:HH:mm dd/MM/yyyy} ({doctor.FullName})."));
        }
    }

    public Task<OperationResult> CancelAsync(
        CancelAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageAppointments);
        ArgumentNullException.ThrowIfNull(request);

        var cancelReason = request.CancelReason?.Trim() ?? string.Empty;
        if (cancelReason.Length == 0 || cancelReason.Length > 200)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng nhập lý do hủy lịch (tối đa 200 ký tự, theo BR-12)."));
        }

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.AppointmentId == request.AppointmentId);
            if (record is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy lịch hẹn cần hủy."));
            }

            if (record.Status == AppointmentStatuses.Cancelled)
            {
                return Task.FromResult(OperationResult.Failure("Lịch hẹn này đã bị hủy trước đó."));
            }

            if (record.Status == AppointmentStatuses.Examined)
            {
                return Task.FromResult(OperationResult.Failure("Không thể hủy lịch hẹn đã hoàn tất khám."));
            }

            record.Status = AppointmentStatuses.Cancelled;
            record.CancelReason = cancelReason;

            return Task.FromResult(OperationResult.Success(
                $"Đã hủy lịch hẹn {FormatCode(record.AppointmentId)} — khung giờ {record.StartTime:HH:mm dd/MM/yyyy} đã được giải phóng."));
        }
    }

    public Task<OperationResult> UpdateStatusAsync(
        int appointmentId,
        string newStatus,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageAppointments);

        if (!AppointmentStatuses.All.Contains(newStatus))
        {
            return Task.FromResult(OperationResult.Failure("Trạng thái lịch hẹn không hợp lệ."));
        }

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.AppointmentId == appointmentId);
            if (record is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy lịch hẹn."));
            }

            if (record.Status is AppointmentStatuses.Cancelled or AppointmentStatuses.Examined)
            {
                return Task.FromResult(OperationResult.Failure(
                    $"Không thể đổi trạng thái lịch hẹn đã ở mức \"{record.Status}\"."));
            }

            record.Status = newStatus;
            return Task.FromResult(OperationResult.Success(
                $"Đã cập nhật lịch hẹn {FormatCode(record.AppointmentId)} sang trạng thái \"{newStatus}\"."));
        }
    }

    public Task<IReadOnlyList<AppointmentPatientOption>> SearchPatientsAsync(
        string? keyword,
        CancellationToken cancellationToken = default)
    {
        EnsureCanViewAppointments();
        var term = keyword?.Trim() ?? string.Empty;

        IEnumerable<AppointmentPatientOption> query = _patients;
        if (term.Length > 0)
        {
            query = query.Where(p =>
                p.PatientCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Phone.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        IReadOnlyList<AppointmentPatientOption> result = query
            .OrderBy(p => p.PatientId)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<DoctorScheduleSlot>> GetDoctorScheduleSlotsAsync(
        int doctorId,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        EnsureCanViewAppointments();

        TimeOnly[] standardStarts =
        [
            new(7, 30), new(8, 0), new(8, 30), new(9, 0), new(9, 30), new(10, 0), new(10, 30), new(11, 0),
            new(13, 30), new(14, 0), new(14, 30), new(15, 0), new(15, 30), new(16, 0), new(16, 30)
        ];

        lock (_sync)
        {
            var dayStart = date.ToDateTime(TimeOnly.MinValue);
            var dayEnd = date.AddDays(1).ToDateTime(TimeOnly.MinValue);

            var activeAppointments = _records
                .Where(r =>
                    r.DoctorId == doctorId &&
                    r.StartTime >= dayStart &&
                    r.StartTime < dayEnd &&
                    r.Status is not (AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow))
                .OrderBy(r => r.StartTime)
                .ToList();

            var slots = new List<DoctorScheduleSlot>(standardStarts.Length);
            foreach (var start in standardStarts)
            {
                var end = start.AddMinutes(30);
                var withinShift = IsWithinDoctorShift(doctorId, date, start, end);
                var slotStartDt = date.ToDateTime(start);
                var slotEndDt = date.ToDateTime(end);

                var conflict = activeAppointments.FirstOrDefault(other =>
                    slotStartDt < other.EndTime && slotEndDt > other.StartTime);

                string? conflictSummary = null;
                if (!withinShift)
                {
                    conflictSummary = date.DayOfWeek == DayOfWeek.Sunday
                        ? "Chủ Nhật phòng khám không có ca trực được duyệt (BR-02)."
                        : "Ngoài khung giờ làm việc đã duyệt của bác sĩ (BR-02).";
                }
                else if (conflict is not null)
                {
                    conflictSummary = $"Trùng lịch {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm} ({conflict.PatientName})";
                }

                slots.Add(new DoctorScheduleSlot(
                    start,
                    end,
                    withinShift,
                    conflict is not null,
                    conflictSummary));
            }

            return Task.FromResult<IReadOnlyList<DoctorScheduleSlot>>(slots);
        }
    }

    public Task<OperationResult> CreateAppointmentAsync(
        CreateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageAppointments);
        ArgumentNullException.ThrowIfNull(request);

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0 || reason.Length > 200)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng nhập lý do khám (tối đa 200 ký tự)."));
        }

        if (request.EndTime <= request.StartTime)
        {
            return Task.FromResult(OperationResult.Failure("Giờ kết thúc phải lớn hơn giờ bắt đầu."));
        }

        if (request.StartTime < DateTime.Now.AddMinutes(-5))
        {
            return Task.FromResult(OperationResult.Failure("Không thể đặt lịch hẹn trong quá khứ (BR-02)."));
        }

        var patient = _patients.FirstOrDefault(p => p.PatientId == request.PatientId);
        if (patient is null)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng chọn bệnh nhân hợp lệ."));
        }

        var doctor = _doctors.FirstOrDefault(d => d.DoctorId == request.DoctorId);
        if (doctor is null)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng chọn bác sĩ phụ trách hợp lệ."));
        }

        var bookingDate = DateOnly.FromDateTime(request.StartTime);
        var startOnly = TimeOnly.FromDateTime(request.StartTime);
        var endOnly = TimeOnly.FromDateTime(request.EndTime);
        if (!IsWithinDoctorShift(doctor.DoctorId, bookingDate, startOnly, endOnly))
        {
            return Task.FromResult(OperationResult.Failure(
                $"{doctor.FullName} không có ca làm việc được duyệt trong khung {startOnly:HH:mm}–{endOnly:HH:mm} ngày {bookingDate:dd/MM/yyyy} (BR-02 / BR-16)."));
        }

        lock (_sync)
        {
            var conflict = _records.FirstOrDefault(other =>
                other.DoctorId == request.DoctorId &&
                other.Status is not (AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow) &&
                request.StartTime < other.EndTime &&
                request.EndTime > other.StartTime);

            if (conflict is not null)
            {
                return Task.FromResult(OperationResult.Failure(
                    $"{doctor.FullName} đã có lịch hẹn trùng lúc {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm} ({conflict.PatientName}) theo BR-01. Vui lòng chọn giờ khác."));
            }

            var newId = _nextAppointmentId++;
            var record = new AppointmentRecord
            {
                AppointmentId = newId,
                PatientId = patient.PatientId,
                PatientCode = patient.PatientCode,
                PatientName = patient.FullName,
                PatientAge = patient.Age,
                PatientGender = patient.Gender,
                Phone = patient.Phone,
                PatientAddress = patient.Address,
                PatientTierName = patient.TierName,
                PatientTierDiscountPercent = patient.TierDiscountPercent,
                IsReturningPatient = patient.IsReturningPatient,
                InsuranceSummary = patient.InsuranceSummary,
                DoctorId = doctor.DoctorId,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                Reason = reason,
                Status = AppointmentStatuses.Scheduled,
                IsFollowUp = false,
                CreatedAt = DateTime.Now
            };

            _records.Add(record);

            return Task.FromResult(OperationResult.Success(
                $"Đã đặt lịch hẹn {FormatCode(record.AppointmentId)} cho {patient.FullName} lúc {record.StartTime:HH:mm dd/MM/yyyy} ({doctor.FullName})."));
        }
    }

    private static bool IsWithinDoctorShift(int doctorId, DateOnly date, TimeOnly start, TimeOnly end)
    {
        if (date.DayOfWeek == DayOfWeek.Sunday)
        {
            return false;
        }

        // Morning shift: 07:30 - 11:30; Afternoon shift: 13:30 - 17:00
        var inMorning = start >= new TimeOnly(7, 30) && end <= new TimeOnly(11, 30);
        var inAfternoon = start >= new TimeOnly(13, 30) && end <= new TimeOnly(17, 0);

        // Demo edge case: Doctor #5 (Mắt) works morning shift only on Saturdays so UI can showcase shift boundary
        if (doctorId == 5 && date.DayOfWeek == DayOfWeek.Saturday)
        {
            return inMorning;
        }

        return inMorning || inAfternoon;
    }

    private static List<AppointmentPatientOption> CreateSamplePatients() =>
    [
        new(1, "BN0001", "Nguyễn Minh Quân", 34, "Nam", "0912345678", "128 Nguyễn Thị Minh Khai, Quận 3, TP.HCM", "VIP", 5m, true, "DN4791234567890 • Mức hưởng 80%"),
        new(2, "BN0002", "Trần Thị Thu Hà", 39, "Nữ", "0987654321", "45 Võ Văn Ngân, TP. Thủ Đức, TP.HCM", "VVIP", 10m, true, "GD4799876543210 • Mức hưởng 100%"),
        new(3, "BN0003", "Lê Hoàng Phúc", 25, "Nam", "0903112233", "19 Lý Thường Kiệt, Quận 10, TP.HCM", "Thường", 0m, false, null),
        new(4, "BN0004", "Phạm Ngọc Mai", 31, "Nữ", "0934556677", "72 Phan Xích Long, Phú Nhuận, TP.HCM", "VIP", 5m, true, "HS4790011223344 • Hết hạn BHYT"),
        new(5, "BN0005", "Võ Thanh Tùng", 47, "Nam", "0978223344", "310 Cách Mạng Tháng 8, Quận 3, TP.HCM", "Thường", 0m, true, "TE1795566778899 • Mức hưởng 50%"),
        new(6, "BN0006", "Đỗ Khánh Linh", 22, "Nữ", "0909887766", "14 Nguyễn Huệ, Quận 1, TP.HCM", "Thường", 0m, false, null),
        new(7, "BN0007", "Bùi Quốc Bảo", 43, "Nam", "0918776655", "88 Hoàng Diệu 2, TP. Thủ Đức, TP.HCM", "VIP", 5m, true, "DN4793344556677 • Mức hưởng 80%"),
        new(8, "BN0008", "Hoàng Mỹ Duyên", 28, "Nữ", "0961239876", "52 Lê Văn Sỹ, Tân Bình, TP.HCM", "Thường", 0m, true, null),
        new(9, "BN0009", "Đặng Gia Huy", 36, "Nam", "0932119988", "205 Điện Biên Phủ, Bình Thạnh, TP.HCM", "VVIP", 10m, true, "CC1798899001122 • Mức hưởng 100%"),
        new(10, "BN0010", "Lý Thanh Thảo", 24, "Nữ", "0945667788", "99 Pasteur, Quận 1, TP.HCM", "Thường", 0m, false, null)
    ];

    private void EnsureCanViewAppointments()
    {
        if (_authorizationService is null)
        {
            return;
        }

        if (!_authorizationService.HasPermission(ClinicPermission.ManageAppointments) &&
            !_authorizationService.HasPermission(ClinicPermission.ViewOwnAppointments))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền xem lịch hẹn.");
        }
    }

    private AppointmentListItem ToListItem(AppointmentRecord r)
    {
        var doctor = _doctors.First(d => d.DoctorId == r.DoctorId);
        return new AppointmentListItem(
            r.AppointmentId,
            FormatCode(r.AppointmentId),
            r.PatientId,
            r.PatientCode,
            r.PatientName,
            r.PatientAge,
            r.PatientGender,
            r.PatientPhone,
            r.PatientAddress,
            r.PatientTierName,
            r.PatientTierDiscountPercent,
            r.IsReturningPatient,
            r.InsuranceSummary,
            doctor.DoctorId,
            doctor.FullName,
            doctor.SpecialtyId,
            doctor.SpecialtyName,
            r.StartTime,
            r.EndTime,
            r.Reason,
            r.Status,
            r.CancelReason,
            r.IsFollowUp,
            r.FollowUpDate,
            r.CreatedAt);
    }

    private static string FormatCode(int id) => $"LH-{DateTime.Today:yyyyMMdd}-{id:D3}";

    private static List<AppointmentRecord> CreateSampleAppointments()
    {
        var today = DateTime.Today;
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var monday = today.AddDays(-daysSinceMonday);
        var todayDate = DateOnly.FromDateTime(today);

        return
        [
            // Today (spread across morning & afternoon slots so Day List + Week Grid + Free Slots all shine)
            new AppointmentRecord
            {
                AppointmentId = 1, PatientId = 1, PatientCode = "BN0001", PatientName = "Nguyễn Minh Quân",
                PatientAge = 34, PatientGender = "Nam", Phone = "0912345678",
                PatientAddress = "128 Nguyễn Thị Minh Khai, Quận 3, TP.HCM",
                PatientTierName = "VIP", PatientTierDiscountPercent = 5m, IsReturningPatient = true,
                InsuranceSummary = "DN4791234567890 • Mức hưởng 80%",
                DoctorId = 1,
                StartTime = today.AddHours(7).AddMinutes(30), EndTime = today.AddHours(7).AddMinutes(50),
                Reason = "Đau thượng vị, tái khám tăng huyết áp", Status = AppointmentStatuses.CheckedIn,
                IsFollowUp = true, FollowUpDate = todayDate, CreatedAt = today.AddDays(-2)
            },
            new AppointmentRecord
            {
                AppointmentId = 2, PatientId = 2, PatientCode = "BN0002", PatientName = "Trần Thị Thu Hà",
                PatientAge = 39, PatientGender = "Nữ", Phone = "0987654321",
                PatientAddress = "45 Võ Văn Ngân, TP. Thủ Đức, TP.HCM",
                PatientTierName = "VVIP", PatientTierDiscountPercent = 10m, IsReturningPatient = true,
                InsuranceSummary = "GD4799876543210 • Mức hưởng 100%",
                DoctorId = 3,
                StartTime = today.AddHours(8).AddMinutes(30), EndTime = today.AddHours(9),
                Reason = "Khám tim mạch, đo điện tâm đồ", Status = AppointmentStatuses.Examined,
                IsFollowUp = true, FollowUpDate = todayDate, CreatedAt = today.AddDays(-1)
            },
            new AppointmentRecord
            {
                AppointmentId = 3, PatientId = 3, PatientCode = "BN0003", PatientName = "Lê Hoàng Phúc",
                PatientAge = 25, PatientGender = "Nam", Phone = "0903112233",
                PatientAddress = "19 Lý Thường Kiệt, Quận 10, TP.HCM",
                PatientTierName = "Thường", PatientTierDiscountPercent = 0m, IsReturningPatient = false,
                InsuranceSummary = null,
                DoctorId = 4,
                StartTime = today.AddHours(9).AddMinutes(30), EndTime = today.AddHours(10),
                Reason = "Cạo vôi răng và kiểm tra sâu răng", Status = AppointmentStatuses.Scheduled,
                IsFollowUp = false, CreatedAt = today.AddDays(-1)
            },
            new AppointmentRecord
            {
                AppointmentId = 4, PatientId = 4, PatientCode = "BN0004", PatientName = "Phạm Ngọc Mai",
                PatientAge = 31, PatientGender = "Nữ", Phone = "0934556677",
                PatientAddress = "72 Phan Xích Long, Phú Nhuận, TP.HCM",
                PatientTierName = "VIP", PatientTierDiscountPercent = 5m, IsReturningPatient = true,
                InsuranceSummary = "HS4790011223344 • Hết hạn BHYT",
                DoctorId = 5,
                StartTime = today.AddHours(10).AddMinutes(30), EndTime = today.AddHours(10).AddMinutes(50),
                Reason = "Tái khám khô mắt, đo thị lực", Status = AppointmentStatuses.CheckedIn,
                IsFollowUp = true, FollowUpDate = todayDate, CreatedAt = today.AddDays(-3)
            },
            new AppointmentRecord
            {
                AppointmentId = 5, PatientId = 5, PatientCode = "BN0005", PatientName = "Võ Thanh Tùng",
                PatientAge = 47, PatientGender = "Nam", Phone = "0978223344",
                PatientAddress = "310 Cách Mạng Tháng 8, Quận 3, TP.HCM",
                PatientTierName = "Thường", PatientTierDiscountPercent = 0m, IsReturningPatient = true,
                InsuranceSummary = "TE1795566778899 • Mức hưởng 50%",
                DoctorId = 1,
                StartTime = today.AddHours(14).AddMinutes(30), EndTime = today.AddHours(14).AddMinutes(50),
                Reason = "Khám đau dạ dày âm ỉ", Status = AppointmentStatuses.Scheduled,
                IsFollowUp = false, CreatedAt = today.AddDays(-1)
            },
            new AppointmentRecord
            {
                AppointmentId = 6, PatientId = 6, PatientCode = "BN0006", PatientName = "Đỗ Khánh Linh",
                PatientAge = 22, PatientGender = "Nữ", Phone = "0909887766",
                PatientAddress = "14 Nguyễn Huệ, Quận 1, TP.HCM",
                PatientTierName = "Thường", PatientTierDiscountPercent = 0m, IsReturningPatient = false,
                InsuranceSummary = null,
                DoctorId = 2,
                StartTime = today.AddHours(15).AddMinutes(30), EndTime = today.AddHours(15).AddMinutes(50),
                Reason = "Sốt nhẹ và ho khan", Status = AppointmentStatuses.Cancelled,
                CancelReason = "Bệnh nhân bận việc đột xuất, sẽ đặt lại sau",
                IsFollowUp = false, CreatedAt = today.AddDays(-2)
            },

            // Other weekdays in the current week (populate the 7-day Time-Slot Grid)
            new AppointmentRecord
            {
                AppointmentId = 7, PatientId = 7, PatientCode = "BN0007", PatientName = "Bùi Quốc Bảo",
                PatientAge = 43, PatientGender = "Nam", Phone = "0918776655",
                PatientAddress = "88 Hoàng Diệu 2, TP. Thủ Đức, TP.HCM",
                PatientTierName = "VIP", PatientTierDiscountPercent = 5m, IsReturningPatient = true,
                InsuranceSummary = "DN4793344556677 • Mức hưởng 80%",
                DoctorId = 1,
                StartTime = monday.AddHours(7).AddMinutes(30), EndTime = monday.AddHours(7).AddMinutes(50),
                Reason = "Khám định kỳ tiêu hóa", Status = AppointmentStatuses.Examined,
                IsFollowUp = true, FollowUpDate = DateOnly.FromDateTime(monday), CreatedAt = monday.AddDays(-3)
            },
            new AppointmentRecord
            {
                AppointmentId = 8, PatientId = 8, PatientCode = "BN0008", PatientName = "Hoàng Mỹ Duyên",
                PatientAge = 28, PatientGender = "Nữ", Phone = "0961239876",
                PatientAddress = "52 Lê Văn Sỹ, Tân Bình, TP.HCM",
                PatientTierName = "Thường", PatientTierDiscountPercent = 0m, IsReturningPatient = true,
                InsuranceSummary = null,
                DoctorId = 1,
                StartTime = monday.AddHours(9).AddMinutes(30), EndTime = monday.AddHours(9).AddMinutes(50),
                Reason = "Đau bụng âm ỉ", Status = AppointmentStatuses.Scheduled,
                IsFollowUp = false, CreatedAt = monday.AddDays(-2)
            },
            new AppointmentRecord
            {
                AppointmentId = 9, PatientId = 9, PatientCode = "BN0009", PatientName = "Đặng Gia Huy",
                PatientAge = 36, PatientGender = "Nam", Phone = "0932119988",
                PatientAddress = "205 Điện Biên Phủ, Bình Thạnh, TP.HCM",
                PatientTierName = "VVIP", PatientTierDiscountPercent = 10m, IsReturningPatient = true,
                InsuranceSummary = "CC1798899001122 • Mức hưởng 100%",
                DoctorId = 4,
                StartTime = monday.AddDays(1).AddHours(10).AddMinutes(30), EndTime = monday.AddDays(1).AddHours(11),
                Reason = "Trám răng thẩm mỹ", Status = AppointmentStatuses.NoShow,
                IsFollowUp = false, CreatedAt = monday.AddDays(-1)
            },
            new AppointmentRecord
            {
                AppointmentId = 10, PatientId = 10, PatientCode = "BN0010", PatientName = "Lý Thanh Thảo",
                PatientAge = 24, PatientGender = "Nữ", Phone = "0945667788",
                PatientAddress = "99 Pasteur, Quận 1, TP.HCM",
                PatientTierName = "Thường", PatientTierDiscountPercent = 0m, IsReturningPatient = false,
                InsuranceSummary = null,
                DoctorId = 5,
                StartTime = monday.AddDays(2).AddHours(8).AddMinutes(30), EndTime = monday.AddDays(2).AddHours(8).AddMinutes(50),
                Reason = "Kiểm tra độ cận thị", Status = AppointmentStatuses.Scheduled,
                IsFollowUp = true, FollowUpDate = DateOnly.FromDateTime(monday.AddDays(2)), CreatedAt = monday
            },
            new AppointmentRecord
            {
                AppointmentId = 11, PatientId = 1, PatientCode = "BN0001", PatientName = "Nguyễn Minh Quân",
                PatientAge = 34, PatientGender = "Nam", Phone = "0912345678",
                PatientAddress = "128 Nguyễn Thị Minh Khai, Quận 3, TP.HCM",
                PatientTierName = "VIP", PatientTierDiscountPercent = 5m, IsReturningPatient = true,
                InsuranceSummary = "DN4791234567890 • Mức hưởng 80%",
                DoctorId = 3,
                StartTime = monday.AddDays(3).AddHours(13).AddMinutes(30), EndTime = monday.AddDays(3).AddHours(14),
                Reason = "Siêu âm tim theo hẹn bác sĩ", Status = AppointmentStatuses.Scheduled,
                IsFollowUp = true, FollowUpDate = DateOnly.FromDateTime(monday.AddDays(3)), CreatedAt = today
            },
            new AppointmentRecord
            {
                AppointmentId = 12, PatientId = 2, PatientCode = "BN0002", PatientName = "Trần Thị Thu Hà",
                PatientAge = 39, PatientGender = "Nữ", Phone = "0987654321",
                PatientAddress = "45 Võ Văn Ngân, TP. Thủ Đức, TP.HCM",
                PatientTierName = "VVIP", PatientTierDiscountPercent = 10m, IsReturningPatient = true,
                InsuranceSummary = "GD4799876543210 • Mức hưởng 100%",
                DoctorId = 1,
                StartTime = monday.AddDays(4).AddHours(14).AddMinutes(30), EndTime = monday.AddDays(4).AddHours(14).AddMinutes(50),
                Reason = "Đọc kết quả xét nghiệm máu", Status = AppointmentStatuses.Scheduled,
                IsFollowUp = true, FollowUpDate = DateOnly.FromDateTime(monday.AddDays(4)), CreatedAt = today
            }
        ];
    }

    private sealed class AppointmentRecord
    {
        public int AppointmentId { get; init; }
        public int PatientId { get; init; }
        public string PatientCode { get; init; } = string.Empty;
        public string PatientName { get; init; } = string.Empty;
        public int PatientAge { get; init; }
        public string PatientGender { get; init; } = string.Empty;
        public string Phone { get; init; } = string.Empty;
        public string PatientPhone => Phone;
        public string PatientAddress { get; init; } = string.Empty;
        public string PatientTierName { get; init; } = "Thường";
        public decimal PatientTierDiscountPercent { get; init; }
        public bool IsReturningPatient { get; init; }
        public string? InsuranceSummary { get; init; }
        public int DoctorId { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = AppointmentStatuses.Scheduled;
        public string? CancelReason { get; set; }
        public bool IsFollowUp { get; init; }
        public DateOnly? FollowUpDate { get; init; }
        public DateTime CreatedAt { get; init; }
    }
}
