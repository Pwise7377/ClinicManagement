using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Notifications;
using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Schedules;

public sealed class InMemoryWorkScheduleService : IWorkScheduleService
{
    private readonly ISessionContext? _sessionContext;
    private readonly IAuthorizationService? _authorizationService;
    private readonly INotificationService? _notificationService;
    private readonly List<ScheduleSpecialtyOption> _specialties;
    private readonly List<ScheduleDoctorOption> _doctors;
    private readonly List<ShiftRecord> _shifts;
    private readonly List<AvailabilityRecord> _availabilities;
    private int _nextShiftId;
    private int _nextAvailabilityId;

    public InMemoryWorkScheduleService(
        ISessionContext? sessionContext,
        IAuthorizationService? authorizationService,
        INotificationService? notificationService = null)
    {
        _sessionContext = sessionContext;
        _authorizationService = authorizationService;
        _notificationService = notificationService;
        _specialties = CreateSeedSpecialties();
        _doctors = CreateSeedDoctors();
        _shifts = CreateSeedShifts(out _nextShiftId);
        _availabilities = CreateSeedAvailabilities(out _nextAvailabilityId);
    }

    public bool IsMockDataSource => true;

    public Task<IReadOnlyList<ScheduleSpecialtyOption>> GetSpecialtyOptionsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewWorkShifts);
        IReadOnlyList<ScheduleSpecialtyOption> result = _specialties.ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<ScheduleDoctorOption>> GetDoctorOptionsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewWorkShifts);
        IReadOnlyList<ScheduleDoctorOption> result = _doctors.ToList();
        return Task.FromResult(result);
    }

    public Task<WeeklyScheduleMatrix> GetWeeklyMatrixAsync(
        DateOnly weekStart,
        int? specialtyId = null,
        string? searchTerm = null,
        bool approvedOnly = false,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        var monday = GetMondayOfWeek(weekStart);
        var sunday = monday.AddDays(6);
        var today = DateOnly.FromDateTime(DateTime.Today);

        string[] dayNames = ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"];
        var headers = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = monday.AddDays(offset);
                return new WeekDayHeaderInfo(date, dayNames[offset], date.ToString("dd/MM"), date == today);
            })
            .ToList();

        IEnumerable<ScheduleDoctorOption> doctors = _doctors;
        if (specialtyId.HasValue && specialtyId.Value > 0)
        {
            doctors = doctors.Where(d => d.SpecialtyId == specialtyId.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            doctors = doctors.Where(d =>
                d.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.SpecialtyName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var rows = new List<WeeklyDoctorScheduleRow>();
        var totalApproved = 0;
        var totalFreeSlots = 0;

        foreach (var doc in doctors)
        {
            var cells = new DayScheduleCell[7];
            for (var i = 0; i < 7; i++)
            {
                var day = monday.AddDays(i);
                var dayShifts = _shifts
                    .Where(s => s.DoctorId == doc.DoctorId && s.WorkDate == day)
                    .Where(s => !approvedOnly || string.Equals(s.Status, WorkShiftStatuses.Approved, StringComparison.Ordinal))
                    .OrderBy(s => s.StartTime)
                    .Select(ToShiftItem)
                    .ToList();

                var pendingCount = approvedOnly
                    ? 0
                    : _availabilities.Count(a =>
                        a.DoctorId == doc.DoctorId
                        && a.WorkDate == day
                        && string.Equals(a.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal));

                totalApproved += dayShifts.Count(s => s.IsApproved);
                totalFreeSlots += dayShifts.Where(s => s.IsApproved).Sum(s => s.FreeSlotCount);
                cells[i] = new DayScheduleCell(day, day == today, dayShifts, pendingCount);
            }

            rows.Add(new WeeklyDoctorScheduleRow(
                doc.DoctorId, doc.Code, doc.FullName, doc.SpecialtyId, doc.SpecialtyName,
                cells[0], cells[1], cells[2], cells[3], cells[4], cells[5], cells[6]));
        }

        var pendingTotal = _availabilities.Count(a => string.Equals(a.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal))
            + _shifts.Count(s => string.Equals(s.Status, WorkShiftStatuses.ChangeRequested, StringComparison.Ordinal));

        return Task.FromResult(new WeeklyScheduleMatrix(
            monday, sunday, headers, rows, totalApproved, totalFreeSlots, pendingTotal));
    }

    public Task<IReadOnlyList<DoctorAvailabilityItem>> GetAvailabilitiesAsync(
        int? doctorId = null,
        int? specialtyId = null,
        string? statusFilter = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        var effectiveDoctorId = ResolveDoctorIdIfDoctorRole(doctorId);

        IEnumerable<AvailabilityRecord> filtered = _availabilities;
        if (effectiveDoctorId.HasValue)
        {
            filtered = filtered.Where(a => a.DoctorId == effectiveDoctorId.Value);
        }

        if (specialtyId.HasValue && specialtyId.Value > 0)
        {
            var specDocIds = _doctors.Where(d => d.SpecialtyId == specialtyId.Value).Select(d => d.DoctorId).ToHashSet();
            filtered = filtered.Where(a => specDocIds.Contains(a.DoctorId));
        }

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            filtered = filtered.Where(a => string.Equals(a.Status, statusFilter, StringComparison.Ordinal));
        }

        IReadOnlyList<DoctorAvailabilityItem> result = filtered
            .OrderBy(a => string.Equals(a.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(a => a.WorkDate)
            .ThenBy(a => a.StartTime)
            .Select(ToAvailabilityItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<WorkShiftItem>> GetChangeRequestedShiftsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        IReadOnlyList<WorkShiftItem> result = _shifts
            .Where(s => string.Equals(s.Status, WorkShiftStatuses.ChangeRequested, StringComparison.Ordinal))
            .OrderBy(s => s.WorkDate)
            .ThenBy(s => s.StartTime)
            .Select(ToShiftItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<WorkShiftItem>> GetDoctorMonthShiftsAsync(
        int? doctorId,
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        var effectiveDoctorId = ResolveDoctorIdIfDoctorRole(doctorId) ?? 1;
        IReadOnlyList<WorkShiftItem> result = _shifts
            .Where(s => s.DoctorId == effectiveDoctorId && s.WorkDate.Year == year && s.WorkDate.Month == month)
            .OrderBy(s => s.WorkDate)
            .ThenBy(s => s.StartTime)
            .Select(ToShiftItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<ScheduleOperationResult<WorkShiftItem>> CreateShiftAsync(
        CreateWorkShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var doctor = _doctors.FirstOrDefault(d => d.DoctorId == request.DoctorId);
        if (doctor is null)
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Không tìm thấy bác sĩ được chọn."));
        }

        if (request.EndTime <= request.StartTime)
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Giờ kết thúc ca phải lớn hơn giờ bắt đầu."));
        }

        if (HasOverlapShift(request.DoctorId, request.WorkDate, request.StartTime, request.EndTime))
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure(
                $"Bác sĩ {doctor.FullName} đã có ca làm việc chồng giờ ngày {request.WorkDate:dd/MM/yyyy} (SCH-04)."));
        }

        var capacity = Math.Max(2, (int)((request.EndTime.ToTimeSpan() - request.StartTime.ToTimeSpan()).TotalMinutes / 30));
        var created = new ShiftRecord
        {
            ShiftId = _nextShiftId++,
            DoctorId = request.DoctorId,
            AvailabilityId = null,
            WorkDate = request.WorkDate,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Status = WorkShiftStatuses.Approved,
            ApprovedByName = string.IsNullOrWhiteSpace(request.ApprovedByName) ? "Quản trị viên" : request.ApprovedByName,
            BookedAppointmentsCount = 0,
            TotalSlotCapacity = capacity
        };
        _shifts.Add(created);

        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Doctor,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Info,
            Title: $"Phân ca trực mới — {created.WorkDate:dd/MM/yyyy}",
            Message: $"{created.ApprovedByName} đã xếp ca {created.StartTime:HH\\:mm}–{created.EndTime:HH\\:mm} cho bạn.",
            TargetModuleId: "my-shifts",
            ActorName: created.ApprovedByName,
            TargetDoctorId: created.DoctorId));

        return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Success(
            $"Đã xếp ca {created.StartTime:HH\\:mm}–{created.EndTime:HH\\:mm} ngày {created.WorkDate:dd/MM/yyyy} cho {doctor.FullName}.",
            ToShiftItem(created)));
    }

    public Task<ScheduleOperationResult<WorkShiftItem>> ApproveAvailabilityAsync(
        int availabilityId,
        string approverName,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var avail = _availabilities.FirstOrDefault(a => a.AvailabilityId == availabilityId);
        if (avail is null)
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Không tìm thấy đăng ký lịch rảnh."));
        }

        if (!string.Equals(avail.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal))
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Đăng ký này đã được xử lý trước đó."));
        }

        if (HasOverlapShift(avail.DoctorId, avail.WorkDate, avail.StartTime, avail.EndTime))
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure(
                $"Không thể duyệt vì trùng giờ với ca đã xếp ngày {avail.WorkDate:dd/MM/yyyy} (SCH-04)."));
        }

        var capacity = Math.Max(2, (int)((avail.EndTime.ToTimeSpan() - avail.StartTime.ToTimeSpan()).TotalMinutes / 30));
        var created = new ShiftRecord
        {
            ShiftId = _nextShiftId++,
            DoctorId = avail.DoctorId,
            AvailabilityId = avail.AvailabilityId,
            WorkDate = avail.WorkDate,
            StartTime = avail.StartTime,
            EndTime = avail.EndTime,
            Status = WorkShiftStatuses.Approved,
            ApprovedByName = string.IsNullOrWhiteSpace(approverName) ? "Quản trị viên" : approverName,
            BookedAppointmentsCount = 0,
            TotalSlotCapacity = capacity
        };
        _shifts.Add(created);
        avail.Status = AvailabilityStatuses.Approved;

        var doc = _doctors.FirstOrDefault(d => d.DoctorId == avail.DoctorId);
        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Doctor,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Success,
            Title: $"Đã duyệt lịch rảnh ngày {avail.WorkDate:dd/MM/yyyy}",
            Message: $"{created.ApprovedByName} đã duyệt khung {avail.StartTime:HH\\:mm}–{avail.EndTime:HH\\:mm} thành ca trực chính thức.",
            TargetModuleId: "my-shifts",
            ActorName: created.ApprovedByName,
            TargetDoctorId: avail.DoctorId));

        return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Success(
            $"Đã duyệt lịch rảnh và tạo ca chính thức ngày {avail.WorkDate:dd/MM/yyyy} cho {doc?.FullName ?? "bác sĩ"}.",
            ToShiftItem(created)));
    }

    public Task<ScheduleOperationResult<DoctorAvailabilityItem>> RejectAvailabilityAsync(
        int availabilityId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var avail = _availabilities.FirstOrDefault(a => a.AvailabilityId == availabilityId);
        if (avail is null)
        {
            return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Failure("Không tìm thấy đăng ký lịch rảnh."));
        }

        avail.Status = AvailabilityStatuses.Rejected;
        avail.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Không phù hợp phân bổ nhân sự" : reason.Trim();

        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Doctor,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Danger,
            Title: $"Từ chối đăng ký lịch rảnh ngày {avail.WorkDate:dd/MM/yyyy}",
            Message: $"Khung {avail.StartTime:HH\\:mm}–{avail.EndTime:HH\\:mm} chưa được duyệt. Lý do: {avail.RejectReason}",
            TargetModuleId: "availability",
            ActorName: "Quản trị viên",
            TargetDoctorId: avail.DoctorId));

        return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Success(
            $"Đã từ chối đăng ký lịch rảnh ngày {avail.WorkDate:dd/MM/yyyy}.",
            ToAvailabilityItem(avail)));
    }

    public Task<ScheduleOperationResult<bool>> ApproveShiftCancelAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var shift = _shifts.FirstOrDefault(s => s.ShiftId == shiftId);
        if (shift is null)
        {
            return Task.FromResult(ScheduleOperationResult<bool>.Failure("Không tìm thấy ca làm việc."));
        }

        if (shift.BookedAppointmentsCount > 0)
        {
            return Task.FromResult(ScheduleOperationResult<bool>.Failure(
                $"Ca ngày {shift.WorkDate:dd/MM/yyyy} ({shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}) hiện còn {shift.BookedAppointmentsCount} lịch hẹn. Theo SCH-07, cần chuyển/hủy các lịch hẹn trước khi hủy ca."));
        }

        _shifts.Remove(shift);
        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Doctor,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Success,
            Title: $"Đã duyệt hủy ca ngày {shift.WorkDate:dd/MM/yyyy}",
            Message: $"Yêu cầu hủy ca {shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm} của bạn đã được Admin chấp thuận.",
            TargetModuleId: "my-shifts",
            ActorName: "Quản trị viên",
            TargetDoctorId: shift.DoctorId));

        return Task.FromResult(ScheduleOperationResult<bool>.Success(
            $"Đã duyệt hủy ca ngày {shift.WorkDate:dd/MM/yyyy} ({shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}).",
            true));
    }

    public Task<ScheduleOperationResult<WorkShiftItem>> RejectShiftChangeAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var shift = _shifts.FirstOrDefault(s => s.ShiftId == shiftId);
        if (shift is null)
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Không tìm thấy ca làm việc."));
        }

        shift.Status = WorkShiftStatuses.Approved;
        shift.ChangeRequestReason = string.Empty;
        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Doctor,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Warning,
            Title: $"Giữ nguyên ca trực ngày {shift.WorkDate:dd/MM/yyyy}",
            Message: $"Admin chưa chấp thuận yêu cầu đổi/hủy ca {shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}.",
            TargetModuleId: "my-shifts",
            ActorName: "Quản trị viên",
            TargetDoctorId: shift.DoctorId));

        return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Success(
            $"Đã từ chối yêu cầu đổi/hủy; giữ nguyên ca ngày {shift.WorkDate:dd/MM/yyyy}.",
            ToShiftItem(shift)));
    }

    public Task<ScheduleOperationResult<bool>> DeleteShiftAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var shift = _shifts.FirstOrDefault(s => s.ShiftId == shiftId);
        if (shift is null)
        {
            return Task.FromResult(ScheduleOperationResult<bool>.Failure("Không tìm thấy ca làm việc."));
        }

        if (shift.BookedAppointmentsCount > 0)
        {
            return Task.FromResult(ScheduleOperationResult<bool>.Failure(
                $"Không thể xóa ca vì đã có {shift.BookedAppointmentsCount} lịch hẹn của bệnh nhân (SCH-07)."));
        }

        _shifts.Remove(shift);
        return Task.FromResult(ScheduleOperationResult<bool>.Success(
            $"Đã xóa ca làm việc ngày {shift.WorkDate:dd/MM/yyyy} ({shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}).",
            true));
    }

    public Task<ScheduleOperationResult<DoctorAvailabilityItem>> RegisterAvailabilityAsync(
        RegisterAvailabilityRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.RegisterAvailability);

        var effectiveDoctorId = ResolveDoctorIdIfDoctorRole(request.DoctorId) ?? 1;
        var today = DateOnly.FromDateTime(DateTime.Today);

        if (request.WorkDate < today)
        {
            return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Failure("Không thể đăng ký lịch rảnh cho ngày trong quá khứ."));
        }

        if (request.EndTime <= request.StartTime)
        {
            return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Failure("Giờ kết thúc phải lớn hơn giờ bắt đầu."));
        }

        var duplicateAvail = _availabilities.Any(a =>
            a.DoctorId == effectiveDoctorId
            && a.WorkDate == request.WorkDate
            && !string.Equals(a.Status, AvailabilityStatuses.Rejected, StringComparison.Ordinal)
            && a.StartTime < request.EndTime
            && request.StartTime < a.EndTime);

        if (duplicateAvail)
        {
            return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Failure(
                $"Bạn đã đăng ký khung giờ giao nhau trong ngày {request.WorkDate:dd/MM/yyyy}."));
        }

        if (HasOverlapShift(effectiveDoctorId, request.WorkDate, request.StartTime, request.EndTime))
        {
            return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Failure(
                $"Khung giờ này bị trùng với ca làm việc đã được duyệt ngày {request.WorkDate:dd/MM/yyyy}."));
        }

        var created = new AvailabilityRecord
        {
            AvailabilityId = _nextAvailabilityId++,
            DoctorId = effectiveDoctorId,
            WorkDate = request.WorkDate,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Status = AvailabilityStatuses.Pending,
            Note = request.Note?.Trim() ?? string.Empty,
            CreatedAt = DateTime.Now
        };
        _availabilities.Add(created);

        var docName = _doctors.FirstOrDefault(d => d.DoctorId == effectiveDoctorId)?.FullName ?? "Bác sĩ";
        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Admin,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Info,
            Title: $"Đăng ký lịch rảnh mới — {docName}",
            Message: $"{docName} đăng ký khung {created.StartTime:HH\\:mm}–{created.EndTime:HH\\:mm} ngày {created.WorkDate:dd/MM/yyyy}.",
            TargetModuleId: "shifts",
            ActorName: docName));

        return Task.FromResult(ScheduleOperationResult<DoctorAvailabilityItem>.Success(
            $"Đã gửi đăng ký lịch rảnh ngày {created.WorkDate:dd/MM/yyyy} ({created.StartTime:HH\\:mm}–{created.EndTime:HH\\:mm}) — Chờ Admin duyệt.",
            ToAvailabilityItem(created)));
    }

    public Task<ScheduleOperationResult<bool>> CancelAvailabilityAsync(
        int availabilityId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.RegisterAvailability);

        var avail = _availabilities.FirstOrDefault(a => a.AvailabilityId == availabilityId);
        if (avail is null)
        {
            return Task.FromResult(ScheduleOperationResult<bool>.Failure("Không tìm thấy đăng ký lịch rảnh."));
        }

        if (!string.Equals(avail.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal))
        {
            return Task.FromResult(ScheduleOperationResult<bool>.Failure("Chỉ được hủy đăng ký đang ở trạng thái Chờ duyệt."));
        }

        _availabilities.Remove(avail);
        return Task.FromResult(ScheduleOperationResult<bool>.Success(
            $"Đã hủy đăng ký lịch rảnh ngày {avail.WorkDate:dd/MM/yyyy} ({avail.StartTime:HH\\:mm}–{avail.EndTime:HH\\:mm}).",
            true));
    }

    public Task<ScheduleOperationResult<WorkShiftItem>> RequestShiftChangeAsync(
        ShiftChangeRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Vui lòng nhập lý do xin đổi / hủy ca (SCH-07)."));
        }

        var shift = _shifts.FirstOrDefault(s => s.ShiftId == request.ShiftId);
        if (shift is null)
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Không tìm thấy ca làm việc."));
        }

        if (!string.Equals(shift.Status, WorkShiftStatuses.Approved, StringComparison.Ordinal))
        {
            return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Failure("Ca này đã có yêu cầu đang chờ Admin xử lý."));
        }

        shift.Status = WorkShiftStatuses.ChangeRequested;
        shift.ChangeRequestReason = request.Reason.Trim();

        var docName = _doctors.FirstOrDefault(d => d.DoctorId == shift.DoctorId)?.FullName ?? "Bác sĩ";
        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Admin,
            Category: NotificationCategories.Schedule,
            Severity: NotificationSeverities.Warning,
            Title: $"Yêu cầu đổi/hủy ca — {docName}",
            Message: $"{docName} xin đổi/hủy ca {shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm} ngày {shift.WorkDate:dd/MM/yyyy}. Lý do: {shift.ChangeRequestReason}",
            TargetModuleId: "shifts",
            ActorName: docName));

        return Task.FromResult(ScheduleOperationResult<WorkShiftItem>.Success(
            $"Đã gửi yêu cầu đổi/hủy ca ngày {shift.WorkDate:dd/MM/yyyy} tới Admin xét duyệt.",
            ToShiftItem(shift)));
    }

    private int? ResolveDoctorIdIfDoctorRole(int? requestedDoctorId)
    {
        var session = _sessionContext?.CurrentSession;
        if (session is not null && string.Equals(session.Role, AccountRoles.Doctor, StringComparison.Ordinal))
        {
            return session.DoctorId ?? 1;
        }

        return requestedDoctorId;
    }

    private bool HasOverlapShift(int doctorId, DateOnly workDate, TimeOnly startTime, TimeOnly endTime) =>
        _shifts.Any(s =>
            s.DoctorId == doctorId
            && s.WorkDate == workDate
            && s.StartTime < endTime
            && startTime < s.EndTime);

    private WorkShiftItem ToShiftItem(ShiftRecord s)
    {
        var doc = _doctors.First(d => d.DoctorId == s.DoctorId);
        return new WorkShiftItem(
            s.ShiftId,
            s.DoctorId,
            doc.Code,
            doc.FullName,
            doc.SpecialtyId,
            doc.SpecialtyName,
            s.AvailabilityId,
            s.WorkDate,
            s.StartTime,
            s.EndTime,
            s.Status,
            s.ApprovedByName,
            s.BookedAppointmentsCount,
            s.TotalSlotCapacity,
            s.ChangeRequestReason);
    }

    private DoctorAvailabilityItem ToAvailabilityItem(AvailabilityRecord a)
    {
        var doc = _doctors.First(d => d.DoctorId == a.DoctorId);
        return new DoctorAvailabilityItem(
            a.AvailabilityId,
            a.DoctorId,
            doc.Code,
            doc.FullName,
            doc.SpecialtyId,
            doc.SpecialtyName,
            a.WorkDate,
            a.StartTime,
            a.EndTime,
            a.Status,
            a.Note,
            a.RejectReason,
            a.CreatedAt);
    }

    public static DateOnly GetMondayOfWeek(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    private static List<ScheduleSpecialtyOption> CreateSeedSpecialties() =>
    [
        new(1, "Nội tổng quát"),
        new(2, "Tai Mũi Họng"),
        new(3, "Tim mạch"),
        new(4, "Nhi khoa"),
        new(5, "Mắt"),
        new(6, "Răng - Hàm - Mặt")
    ];

    private static List<ScheduleDoctorOption> CreateSeedDoctors() =>
    [
        new(1, "BS01", "BS. Nguyễn Văn An", 1, "Nội tổng quát"),
        new(2, "BS02", "BS. Lê Thị Mai", 2, "Tai Mũi Họng"),
        new(3, "BS03", "BS. Lê Quốc Khánh", 3, "Tim mạch"),
        new(4, "BS04", "BS. Trần Minh Châu", 4, "Nhi khoa"),
        new(5, "BS05", "BS. Võ Hoàng Nam", 5, "Mắt"),
        new(6, "BS06", "BS. Phạm Thu Trang", 6, "Răng - Hàm - Mặt")
    ];

    private static List<ShiftRecord> CreateSeedShifts(out int nextId)
    {
        var id = 1;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monday = GetMondayOfWeek(today);
        var list = new List<ShiftRecord>();

        void Add(int docId, DateOnly date, int sh, int sm, int eh, int em, int booked, int cap = 8, string status = WorkShiftStatuses.Approved, string changeReason = "")
        {
            list.Add(new ShiftRecord
            {
                ShiftId = id++,
                DoctorId = docId,
                WorkDate = date,
                StartTime = new TimeOnly(sh, sm),
                EndTime = new TimeOnly(eh, em),
                Status = status,
                ApprovedByName = "Nguyễn Quản Trị",
                BookedAppointmentsCount = booked,
                TotalSlotCapacity = cap,
                ChangeRequestReason = changeReason
            });
        }

        // Current week rich matrix for all 6 doctors (Mon..Sat)
        // BS01 (default logged-in Doctor) — also populate several days in the current month for calendar view!
        Add(1, monday.AddDays(0), 7, 30, 11, 30, 6, 8);
        Add(1, monday.AddDays(0), 13, 0, 17, 0, 4, 8);
        Add(1, monday.AddDays(2), 7, 30, 11, 30, 7, 8);
        Add(1, monday.AddDays(4), 7, 30, 11, 30, 3, 8);
        Add(1, monday.AddDays(4), 13, 0, 17, 0, 0, 8, WorkShiftStatuses.ChangeRequested, "Tham dự hội thảo nội khoa buổi chiều");
        Add(1, monday.AddDays(5), 7, 30, 11, 30, 5, 8);

        // Additional shifts in current month (previous & next week) for Doctor 1 calendar richness
        var prevMonday = monday.AddDays(-7);
        var nextMonday = monday.AddDays(7);
        Add(1, prevMonday.AddDays(0), 7, 30, 11, 30, 8, 8);
        Add(1, prevMonday.AddDays(2), 13, 0, 17, 0, 7, 8);
        Add(1, prevMonday.AddDays(4), 7, 30, 11, 30, 6, 8);
        Add(1, nextMonday.AddDays(1), 7, 30, 11, 30, 2, 8);
        Add(1, nextMonday.AddDays(3), 13, 0, 17, 0, 1, 8);

        // BS02 Tai Mũi Họng
        Add(2, monday.AddDays(0), 7, 30, 11, 30, 5, 8);
        Add(2, monday.AddDays(1), 13, 0, 17, 0, 8, 8);
        Add(2, monday.AddDays(3), 7, 30, 11, 30, 4, 8);
        Add(2, monday.AddDays(5), 7, 30, 11, 30, 2, 8);

        // BS03 Tim mạch
        Add(3, monday.AddDays(1), 7, 30, 11, 30, 6, 8);
        Add(3, monday.AddDays(2), 13, 0, 17, 0, 5, 8);
        Add(3, monday.AddDays(4), 7, 30, 11, 30, 4, 8, WorkShiftStatuses.ChangeRequested, "Xin chuyển sang ca sáng thứ 7 (còn lịch hẹn cần điều phối)");

        // BS04 Nhi khoa
        Add(4, monday.AddDays(0), 13, 0, 17, 0, 7, 8);
        Add(4, monday.AddDays(2), 7, 30, 11, 30, 5, 8);
        Add(4, monday.AddDays(3), 13, 0, 17, 0, 3, 8);
        Add(4, monday.AddDays(5), 13, 0, 17, 0, 4, 8);

        // BS05 Mắt
        Add(5, monday.AddDays(1), 7, 30, 11, 30, 3, 8);
        Add(5, monday.AddDays(3), 7, 30, 11, 30, 6, 8);
        Add(5, monday.AddDays(4), 13, 0, 17, 0, 2, 8);

        // BS06 Răng - Hàm - Mặt
        Add(6, monday.AddDays(0), 13, 0, 17, 0, 4, 8);
        Add(6, monday.AddDays(2), 13, 0, 17, 0, 6, 8);
        Add(6, monday.AddDays(5), 7, 30, 11, 30, 3, 8);

        nextId = id;
        return list;
    }

    private static List<AvailabilityRecord> CreateSeedAvailabilities(out int nextId)
    {
        var id = 1;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monday = GetMondayOfWeek(today);
        var now = DateTime.Now;

        var list = new List<AvailabilityRecord>
        {
            new()
            {
                AvailabilityId = id++, DoctorId = 1, WorkDate = monday.AddDays(3),
                StartTime = new TimeOnly(13, 0), EndTime = new TimeOnly(17, 0),
                Status = AvailabilityStatuses.Pending,
                Note = "Đăng ký tăng cường khám nội chiều Thứ 5", CreatedAt = now.AddHours(-5)
            },
            new()
            {
                AvailabilityId = id++, DoctorId = 1, WorkDate = monday.AddDays(8),
                StartTime = new TimeOnly(7, 30), EndTime = new TimeOnly(11, 30),
                Status = AvailabilityStatuses.Pending,
                Note = "Ưu tiên ca sáng tuần sau để theo dõi bệnh nhân tái khám", CreatedAt = now.AddHours(-3)
            },
            new()
            {
                AvailabilityId = id++, DoctorId = 2, WorkDate = monday.AddDays(4),
                StartTime = new TimeOnly(13, 0), EndTime = new TimeOnly(17, 0),
                Status = AvailabilityStatuses.Pending,
                Note = "Có thể trực phòng nội soi TMH buổi chiều", CreatedAt = now.AddHours(-2)
            },
            new()
            {
                AvailabilityId = id++, DoctorId = 5, WorkDate = monday.AddDays(5),
                StartTime = new TimeOnly(13, 0), EndTime = new TimeOnly(17, 0),
                Status = AvailabilityStatuses.Pending,
                Note = "Trực khám khúc xạ chiều Thứ 7", CreatedAt = now.AddHours(-1)
            },
            new()
            {
                AvailabilityId = id++, DoctorId = 1, WorkDate = monday.AddDays(0),
                StartTime = new TimeOnly(7, 30), EndTime = new TimeOnly(11, 30),
                Status = AvailabilityStatuses.Approved,
                Note = "Đăng ký ca sáng định kỳ", CreatedAt = now.AddDays(-3)
            },
            new()
            {
                AvailabilityId = id++, DoctorId = 1, WorkDate = monday.AddDays(1),
                StartTime = new TimeOnly(13, 0), EndTime = new TimeOnly(17, 0),
                Status = AvailabilityStatuses.Rejected,
                Note = "Đăng ký bổ sung chiều Thứ 3",
                RejectReason = "Đã đủ bác sĩ Nội tổng quát trong khung giờ này",
                CreatedAt = now.AddDays(-2)
            }
        };

        nextId = id;
        return list;
    }

    private sealed class ShiftRecord
    {
        public int ShiftId { get; set; }
        public int DoctorId { get; set; }
        public int? AvailabilityId { get; set; }
        public DateOnly WorkDate { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public string Status { get; set; } = WorkShiftStatuses.Approved;
        public string ApprovedByName { get; set; } = string.Empty;
        public int BookedAppointmentsCount { get; set; }
        public int TotalSlotCapacity { get; set; } = 8;
        public string ChangeRequestReason { get; set; } = string.Empty;
    }

    private sealed class AvailabilityRecord
    {
        public int AvailabilityId { get; set; }
        public int DoctorId { get; set; }
        public DateOnly WorkDate { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public string Status { get; set; } = AvailabilityStatuses.Pending;
        public string Note { get; set; } = string.Empty;
        public string RejectReason { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
