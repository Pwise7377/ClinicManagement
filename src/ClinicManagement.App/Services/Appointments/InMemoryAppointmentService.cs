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
    private readonly List<AppointmentRecord> _records;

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

        _records = CreateSampleAppointments();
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
