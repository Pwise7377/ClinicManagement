using System.Data;
using System.Data.Common;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Notifications;
using ClinicManagement.App.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClinicManagement.App.Services.Schedules;

public sealed class EfCoreWorkScheduleService : IWorkScheduleService
{
    private const int MaxTextLength = 200; // DoctorAvailability.Note/RejectReason, WorkShift.ChangeRequestReason
    private const string DefaultRejectReason = "Không phù hợp phân bổ nhân sự";
    private const string ShiftNotFoundMessage = "Không tìm thấy ca làm việc.";
    private const string AvailabilityNotFoundMessage = "Không tìm thấy đăng ký lịch rảnh.";
    private const string AlreadyProcessedMessage = "Đăng ký này đã được xử lý trước đó.";
    private const string MissingDoctorProfileMessage =
        "Tài khoản hiện tại chưa được gắn hồ sơ bác sĩ nên không thể thực hiện thao tác này.";
    private const string InvalidSessionMessage = "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.";
    private const string ConcurrencyConflictMessage =
        "Lịch làm việc vừa được thay đổi bởi người dùng khác. Vui lòng tải lại dữ liệu và thử lại.";

    private static readonly string[] DayNames = ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"];

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISessionContext _sessionContext;
    private readonly INotificationService? _notificationService;

    public EfCoreWorkScheduleService(
        Func<ClinicDbContext> dbContextFactory,
        IAuthorizationService authorizationService,
        ISessionContext sessionContext,
        INotificationService? notificationService = null)
    {
        ArgumentNullException.ThrowIfNull(dbContextFactory);
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(sessionContext);
        _dbContextFactory = dbContextFactory;
        _authorizationService = authorizationService;
        _sessionContext = sessionContext;
        _notificationService = notificationService;
    }

    public bool IsMockDataSource => false;

    #region Lookups

    public async Task<IReadOnlyList<ScheduleSpecialtyOption>> GetSpecialtyOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        await using var db = _dbContextFactory();
        return await db.Specialties
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.SpecialtyId)
            .Select(s => new ScheduleSpecialtyOption(s.SpecialtyId, s.Name))
            .ToListAsync(cancellationToken);
    }

    // NOTE: ClinicDialogService.OpenAssignShiftDialog calls this with GetAwaiter().GetResult() on the UI thread.
    // Awaiting on the Dispatcher context there would deadlock, so the work runs on the thread pool (same as the Staff service).
    public Task<IReadOnlyList<ScheduleDoctorOption>> GetDoctorOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);
        return Task.Run(() => LoadDoctorOptionsAsync(cancellationToken), cancellationToken);
    }

    private async Task<IReadOnlyList<ScheduleDoctorOption>> LoadDoctorOptionsAsync(CancellationToken cancellationToken)
    {
        await using var db = _dbContextFactory();
        var doctors = await LoadSchedulableDoctorsAsync(db, specialtyId: null, cancellationToken);
        return doctors
            .Select(d => new ScheduleDoctorOption(d.DoctorId, FormatDoctorCode(d.DoctorId), d.FullName, d.SpecialtyId, d.SpecialtyName))
            .ToList();
    }

    #endregion

    #region Reads

    public async Task<WeeklyScheduleMatrix> GetWeeklyMatrixAsync(
        DateOnly weekStart,
        int? specialtyId = null,
        string? searchTerm = null,
        bool approvedOnly = false,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        var monday = GetMondayOfWeek(weekStart);
        var sunday = monday.AddDays(6);
        var nextMonday = monday.AddDays(7);
        var today = DateOnly.FromDateTime(DateTime.Today);

        var headers = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = monday.AddDays(offset);
                return new WeekDayHeaderInfo(date, DayNames[offset], date.ToString("dd/MM"), date == today);
            })
            .ToList();

        await using var db = _dbContextFactory();

        var doctors = await LoadSchedulableDoctorsAsync(
            db,
            specialtyId.HasValue && specialtyId.Value > 0 ? specialtyId : null,
            cancellationToken);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            doctors = doctors
                .Where(d =>
                    d.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || FormatDoctorCode(d.DoctorId).Contains(term, StringComparison.OrdinalIgnoreCase)
                    || d.SpecialtyName.Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var doctorIds = doctors.Select(d => d.DoctorId).ToList();
        var shiftRows = new List<ShiftRow>();
        var pendingByDoctorDay = new Dictionary<(int DoctorId, DateOnly Date), int>();

        if (doctorIds.Count > 0)
        {
            var shiftQuery = db.WorkShifts
                .AsNoTracking()
                .Where(s => doctorIds.Contains(s.DoctorId) && s.WorkDate >= monday && s.WorkDate < nextMonday);
            if (approvedOnly)
            {
                // "Còn hiệu lực" gồm cả ca đang chờ xử lý đổi/hủy: lễ tân vẫn thấy cho tới khi Admin duyệt hủy.
                var effectiveStatuses = WorkShiftStatuses.EffectiveStatuses.ToArray();
                shiftQuery = shiftQuery.Where(s => effectiveStatuses.Contains(s.Status));
            }

            shiftRows = await ProjectShifts(shiftQuery).ToListAsync(cancellationToken);

            if (!approvedOnly)
            {
                var pendingRows = await db.DoctorAvailabilities
                    .AsNoTracking()
                    .Where(a => doctorIds.Contains(a.DoctorId)
                        && a.WorkDate >= monday && a.WorkDate < nextMonday
                        && a.Status == AvailabilityStatuses.Pending)
                    .Select(a => new { a.DoctorId, a.WorkDate })
                    .ToListAsync(cancellationToken);

                foreach (var group in pendingRows.GroupBy(a => (a.DoctorId, a.WorkDate)))
                {
                    pendingByDoctorDay[group.Key] = group.Count();
                }
            }
        }

        var bookedCounts = await LoadBookedCountsAsync(db, shiftRows, cancellationToken);
        var shiftsByDoctorDay = shiftRows
            .OrderBy(s => s.StartTime)
            .ThenBy(s => s.ShiftId)
            .ToLookup(s => (s.DoctorId, s.WorkDate));

        var rows = new List<WeeklyDoctorScheduleRow>(doctors.Count);
        var totalApproved = 0;
        var totalFreeSlots = 0;

        foreach (var doctor in doctors)
        {
            var cells = new DayScheduleCell[7];
            for (var i = 0; i < 7; i++)
            {
                var day = monday.AddDays(i);
                var dayShifts = shiftsByDoctorDay[(doctor.DoctorId, day)]
                    .Select(s => ToShiftItem(s, bookedCounts))
                    .ToList();
                var pendingCount = pendingByDoctorDay.GetValueOrDefault((doctor.DoctorId, day));

                totalApproved += dayShifts.Count(s => s.IsApproved);
                totalFreeSlots += dayShifts.Where(s => s.IsApproved).Sum(s => s.FreeSlotCount);
                cells[i] = new DayScheduleCell(day, day == today, dayShifts, pendingCount);
            }

            rows.Add(new WeeklyDoctorScheduleRow(
                doctor.DoctorId, FormatDoctorCode(doctor.DoctorId), doctor.FullName, doctor.SpecialtyId, doctor.SpecialtyName,
                cells[0], cells[1], cells[2], cells[3], cells[4], cells[5], cells[6]));
        }

        var pendingTotal =
            await db.DoctorAvailabilities.CountAsync(a => a.Status == AvailabilityStatuses.Pending, cancellationToken)
            + await db.WorkShifts.CountAsync(s => s.Status == WorkShiftStatuses.ChangeRequested, cancellationToken);

        return new WeeklyScheduleMatrix(monday, sunday, headers, rows, totalApproved, totalFreeSlots, pendingTotal);
    }

    public async Task<IReadOnlyList<DoctorAvailabilityItem>> GetAvailabilitiesAsync(
        int? doctorId = null,
        int? specialtyId = null,
        string? statusFilter = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        var scope = ResolveReadScope(doctorId);
        if (scope.IsEmpty)
        {
            return [];
        }

        await using var db = _dbContextFactory();

        var query = db.DoctorAvailabilities.AsNoTracking();
        if (scope.DoctorId.HasValue)
        {
            var scopedDoctorId = scope.DoctorId.Value;
            query = query.Where(a => a.DoctorId == scopedDoctorId);
        }

        if (specialtyId.HasValue && specialtyId.Value > 0)
        {
            var specId = specialtyId.Value;
            query = query.Where(a => a.Doctor.SpecialtyId == specId);
        }

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            query = query.Where(a => a.Status == statusFilter);
        }

        var rows = await ProjectAvailabilities(
                query
                    .OrderBy(a => a.Status == AvailabilityStatuses.Pending ? 0 : 1)
                    .ThenBy(a => a.WorkDate)
                    .ThenBy(a => a.StartTime)
                    .ThenBy(a => a.AvailabilityId))
            .ToListAsync(cancellationToken);

        return rows.Select(ToAvailabilityItem).ToList();
    }

    public async Task<IReadOnlyList<WorkShiftItem>> GetChangeRequestedShiftsAsync(
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        await using var db = _dbContextFactory();

        var rows = await ProjectShifts(
                db.WorkShifts
                    .AsNoTracking()
                    .Where(s => s.Status == WorkShiftStatuses.ChangeRequested)
                    .OrderBy(s => s.WorkDate)
                    .ThenBy(s => s.StartTime)
                    .ThenBy(s => s.ShiftId))
            .ToListAsync(cancellationToken);

        var bookedCounts = await LoadBookedCountsAsync(db, rows, cancellationToken);
        return rows.Select(r => ToShiftItem(r, bookedCounts)).ToList();
    }

    public async Task<IReadOnlyList<WorkShiftItem>> GetDoctorMonthShiftsAsync(
        int? doctorId,
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);

        var scope = ResolveReadScope(doctorId);
        if (scope.IsEmpty || !scope.DoctorId.HasValue || year is < 1 or > 9998 || month is < 1 or > 12)
        {
            return [];
        }

        var scopedDoctorId = scope.DoctorId.Value;
        var firstDay = new DateOnly(year, month, 1);
        var nextMonthFirstDay = firstDay.AddMonths(1);

        await using var db = _dbContextFactory();

        var rows = await ProjectShifts(
                db.WorkShifts
                    .AsNoTracking()
                    .Where(s => s.DoctorId == scopedDoctorId && s.WorkDate >= firstDay && s.WorkDate < nextMonthFirstDay)
                    .OrderBy(s => s.WorkDate)
                    .ThenBy(s => s.StartTime)
                    .ThenBy(s => s.ShiftId))
            .ToListAsync(cancellationToken);

        var bookedCounts = await LoadBookedCountsAsync(db, rows, cancellationToken);
        return rows.Select(r => ToShiftItem(r, bookedCounts)).ToList();
    }

    #endregion

    #region Admin actions

    public async Task<ScheduleOperationResult<WorkShiftItem>> CreateShiftAsync(
        CreateWorkShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return ScheduleOperationResult<WorkShiftItem>.Failure(InvalidSessionMessage);
        }

        if (request.EndTime <= request.StartTime)
        {
            return ScheduleOperationResult<WorkShiftItem>.Failure("Giờ kết thúc ca phải lớn hơn giờ bắt đầu.");
        }

        return await RunInSerializableTransactionAsync<WorkShiftItem>(async db =>
        {
            var doctor = await LoadDoctorStateAsync(db, request.DoctorId, cancellationToken);
            if (doctor is null)
            {
                return Fail<WorkShiftItem>("Không tìm thấy bác sĩ được chọn.");
            }

            var doctorError = ValidateDoctorSchedulable(doctor);
            if (doctorError is not null)
            {
                return Fail<WorkShiftItem>(doctorError);
            }

            if (request.WorkDate < Today())
            {
                return Fail<WorkShiftItem>("Không thể xếp ca cho ngày trong quá khứ.");
            }

            if (await HasOverlappingShiftAsync(db, doctor.DoctorId, request.WorkDate, request.StartTime, request.EndTime, cancellationToken))
            {
                return Fail<WorkShiftItem>(
                    $"Bác sĩ {doctor.FullName} đã có ca làm việc chồng giờ ngày {request.WorkDate:dd/MM/yyyy} (SCH-04).");
            }

            var approverName = await LoadAccountNameAsync(db, session.AccountId, cancellationToken);
            if (approverName is null)
            {
                return Fail<WorkShiftItem>(InvalidSessionMessage);
            }

            var shift = new WorkShift
            {
                DoctorId = doctor.DoctorId,
                AvailabilityId = null,
                WorkDate = request.WorkDate,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                Status = WorkShiftStatuses.Approved,
                ApprovedBy = session.AccountId,
                ChangeRequestReason = string.Empty
            };
            db.WorkShifts.Add(shift);
            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadShiftItemAsync(db, shift.ShiftId, cancellationToken);

            return new WriteOutcome<WorkShiftItem>(
                ScheduleOperationResult<WorkShiftItem>.Success(
                    $"Đã xếp ca {FormatRange(shift.StartTime, shift.EndTime)} ngày {shift.WorkDate:dd/MM/yyyy} cho {doctor.FullName}.",
                    item),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Doctor,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Info,
                    Title: $"Phân ca trực mới — {shift.WorkDate:dd/MM/yyyy}",
                    Message: $"{approverName} đã xếp ca {FormatRange(shift.StartTime, shift.EndTime)} cho bạn.",
                    TargetModuleId: "my-shifts",
                    ActorName: approverName,
                    TargetDoctorId: shift.DoctorId));
        }, cancellationToken);
    }

    // approverName from the UI is untrusted and ignored: the approver is always the signed-in account.
    public async Task<ScheduleOperationResult<WorkShiftItem>> ApproveAvailabilityAsync(
        int availabilityId,
        string approverName,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return ScheduleOperationResult<WorkShiftItem>.Failure(InvalidSessionMessage);
        }

        return await RunInSerializableTransactionAsync<WorkShiftItem>(async db =>
        {
            var availability = await db.DoctorAvailabilities
                .FirstOrDefaultAsync(a => a.AvailabilityId == availabilityId, cancellationToken);
            if (availability is null)
            {
                return Fail<WorkShiftItem>(AvailabilityNotFoundMessage);
            }

            if (!string.Equals(availability.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal))
            {
                return Fail<WorkShiftItem>(AlreadyProcessedMessage);
            }

            var doctor = await LoadDoctorStateAsync(db, availability.DoctorId, cancellationToken);
            if (doctor is null)
            {
                return Fail<WorkShiftItem>("Không tìm thấy bác sĩ được chọn.");
            }

            var doctorError = ValidateDoctorSchedulable(doctor);
            if (doctorError is not null)
            {
                return Fail<WorkShiftItem>(doctorError);
            }

            if (availability.WorkDate < Today())
            {
                return Fail<WorkShiftItem>(
                    $"Không thể duyệt đăng ký ngày {availability.WorkDate:dd/MM/yyyy} vì đã qua. Hãy từ chối đăng ký này.");
            }

            if (await HasOverlappingShiftAsync(db, availability.DoctorId, availability.WorkDate, availability.StartTime, availability.EndTime, cancellationToken))
            {
                return Fail<WorkShiftItem>(
                    $"Không thể duyệt vì trùng giờ với ca đã xếp ngày {availability.WorkDate:dd/MM/yyyy} (SCH-04).");
            }

            var actorName = await LoadAccountNameAsync(db, session.AccountId, cancellationToken);
            if (actorName is null)
            {
                return Fail<WorkShiftItem>(InvalidSessionMessage);
            }

            var shift = new WorkShift
            {
                DoctorId = availability.DoctorId,
                AvailabilityId = availability.AvailabilityId,
                WorkDate = availability.WorkDate,
                StartTime = availability.StartTime,
                EndTime = availability.EndTime,
                Status = WorkShiftStatuses.Approved,
                ApprovedBy = session.AccountId,
                ChangeRequestReason = string.Empty
            };
            db.WorkShifts.Add(shift);
            availability.Status = AvailabilityStatuses.Approved;
            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadShiftItemAsync(db, shift.ShiftId, cancellationToken);

            return new WriteOutcome<WorkShiftItem>(
                ScheduleOperationResult<WorkShiftItem>.Success(
                    $"Đã duyệt lịch rảnh và tạo ca chính thức ngày {availability.WorkDate:dd/MM/yyyy} cho {doctor.FullName}.",
                    item),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Doctor,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Success,
                    Title: $"Đã duyệt lịch rảnh ngày {availability.WorkDate:dd/MM/yyyy}",
                    Message: $"{actorName} đã duyệt khung {FormatRange(availability.StartTime, availability.EndTime)} thành ca trực chính thức.",
                    TargetModuleId: "my-shifts",
                    ActorName: actorName,
                    TargetDoctorId: availability.DoctorId));
        }, cancellationToken);
    }

    public async Task<ScheduleOperationResult<DoctorAvailabilityItem>> RejectAvailabilityAsync(
        int availabilityId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? DefaultRejectReason : reason.Trim();
        if (normalizedReason.Length > MaxTextLength)
        {
            return ScheduleOperationResult<DoctorAvailabilityItem>.Failure(
                $"Lý do từ chối không được vượt quá {MaxTextLength} ký tự.");
        }

        return await RunInSerializableTransactionAsync<DoctorAvailabilityItem>(async db =>
        {
            var availability = await db.DoctorAvailabilities
                .FirstOrDefaultAsync(a => a.AvailabilityId == availabilityId, cancellationToken);
            if (availability is null)
            {
                return Fail<DoctorAvailabilityItem>(AvailabilityNotFoundMessage);
            }

            if (!string.Equals(availability.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal))
            {
                return Fail<DoctorAvailabilityItem>(AlreadyProcessedMessage);
            }

            availability.Status = AvailabilityStatuses.Rejected;
            availability.RejectReason = normalizedReason;
            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadAvailabilityItemAsync(db, availability.AvailabilityId, cancellationToken);

            return new WriteOutcome<DoctorAvailabilityItem>(
                ScheduleOperationResult<DoctorAvailabilityItem>.Success(
                    $"Đã từ chối đăng ký lịch rảnh ngày {availability.WorkDate:dd/MM/yyyy}.",
                    item),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Doctor,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Danger,
                    Title: $"Từ chối đăng ký lịch rảnh ngày {availability.WorkDate:dd/MM/yyyy}",
                    Message: $"Khung {FormatRange(availability.StartTime, availability.EndTime)} chưa được duyệt. Lý do: {availability.RejectReason}",
                    TargetModuleId: "availability",
                    ActorName: "Quản trị viên",
                    TargetDoctorId: availability.DoctorId));
        }, cancellationToken);
    }

    public Task<ScheduleOperationResult<bool>> ApproveShiftCancelAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        return RunInSerializableTransactionAsync<bool>(async db =>
        {
            var shift = await db.WorkShifts.FirstOrDefaultAsync(s => s.ShiftId == shiftId, cancellationToken);
            if (shift is null)
            {
                return Fail<bool>(ShiftNotFoundMessage);
            }

            if (!string.Equals(shift.Status, WorkShiftStatuses.ChangeRequested, StringComparison.Ordinal))
            {
                return Fail<bool>("Ca này không có yêu cầu đổi/hủy đang chờ xử lý.");
            }

            var booked = await CountBookedAppointmentsAsync(db, shift.DoctorId, shift.WorkDate, shift.StartTime, shift.EndTime, cancellationToken);
            if (booked > 0)
            {
                return Fail<bool>(
                    $"Ca ngày {shift.WorkDate:dd/MM/yyyy} ({FormatRange(shift.StartTime, shift.EndTime)}) hiện còn {booked} lịch hẹn. Theo SCH-07, cần chuyển/hủy các lịch hẹn trước khi hủy ca.");
            }

            db.WorkShifts.Remove(shift);
            await db.SaveChangesAsync(cancellationToken);

            return new WriteOutcome<bool>(
                ScheduleOperationResult<bool>.Success(
                    $"Đã duyệt hủy ca ngày {shift.WorkDate:dd/MM/yyyy} ({FormatRange(shift.StartTime, shift.EndTime)}).",
                    true),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Doctor,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Success,
                    Title: $"Đã duyệt hủy ca ngày {shift.WorkDate:dd/MM/yyyy}",
                    Message: $"Yêu cầu hủy ca {FormatRange(shift.StartTime, shift.EndTime)} của bạn đã được Admin chấp thuận.",
                    TargetModuleId: "my-shifts",
                    ActorName: "Quản trị viên",
                    TargetDoctorId: shift.DoctorId));
        }, cancellationToken);
    }

    public Task<ScheduleOperationResult<WorkShiftItem>> RejectShiftChangeAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        return RunInSerializableTransactionAsync<WorkShiftItem>(async db =>
        {
            var shift = await db.WorkShifts.FirstOrDefaultAsync(s => s.ShiftId == shiftId, cancellationToken);
            if (shift is null)
            {
                return Fail<WorkShiftItem>(ShiftNotFoundMessage);
            }

            if (!string.Equals(shift.Status, WorkShiftStatuses.ChangeRequested, StringComparison.Ordinal))
            {
                return Fail<WorkShiftItem>("Ca này không có yêu cầu đổi/hủy đang chờ xử lý.");
            }

            shift.Status = WorkShiftStatuses.Approved;
            shift.ChangeRequestReason = string.Empty;
            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadShiftItemAsync(db, shift.ShiftId, cancellationToken);

            return new WriteOutcome<WorkShiftItem>(
                ScheduleOperationResult<WorkShiftItem>.Success(
                    $"Đã từ chối yêu cầu đổi/hủy; giữ nguyên ca ngày {shift.WorkDate:dd/MM/yyyy}.",
                    item),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Doctor,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Warning,
                    Title: $"Giữ nguyên ca trực ngày {shift.WorkDate:dd/MM/yyyy}",
                    Message: $"Admin chưa chấp thuận yêu cầu đổi/hủy ca {FormatRange(shift.StartTime, shift.EndTime)}.",
                    TargetModuleId: "my-shifts",
                    ActorName: "Quản trị viên",
                    TargetDoctorId: shift.DoctorId));
        }, cancellationToken);
    }

    public Task<ScheduleOperationResult<bool>> DeleteShiftAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);

        return RunInSerializableTransactionAsync<bool>(async db =>
        {
            var shift = await db.WorkShifts.FirstOrDefaultAsync(s => s.ShiftId == shiftId, cancellationToken);
            if (shift is null)
            {
                return Fail<bool>(ShiftNotFoundMessage);
            }

            if (shift.WorkDate < Today())
            {
                return Fail<bool>("Không thể xóa ca đã qua ngày (giữ lịch sử làm việc).");
            }

            var booked = await CountBookedAppointmentsAsync(db, shift.DoctorId, shift.WorkDate, shift.StartTime, shift.EndTime, cancellationToken);
            if (booked > 0)
            {
                return Fail<bool>($"Không thể xóa ca vì đã có {booked} lịch hẹn của bệnh nhân (SCH-07).");
            }

            db.WorkShifts.Remove(shift);
            await db.SaveChangesAsync(cancellationToken);

            return new WriteOutcome<bool>(
                ScheduleOperationResult<bool>.Success(
                    $"Đã xóa ca làm việc ngày {shift.WorkDate:dd/MM/yyyy} ({FormatRange(shift.StartTime, shift.EndTime)}).",
                    true));
        }, cancellationToken);
    }

    #endregion

    #region Doctor actions

    // All doctor actions use session.DoctorId; any DoctorId sent by the UI is ignored.
    public async Task<ScheduleOperationResult<DoctorAvailabilityItem>> RegisterAvailabilityAsync(
        RegisterAvailabilityRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _authorizationService.EnsureAuthorized(ClinicPermission.RegisterAvailability);

        var doctorId = _sessionContext.CurrentSession?.DoctorId;
        if (!doctorId.HasValue)
        {
            return ScheduleOperationResult<DoctorAvailabilityItem>.Failure(MissingDoctorProfileMessage);
        }

        if (request.WorkDate < Today())
        {
            return ScheduleOperationResult<DoctorAvailabilityItem>.Failure("Không thể đăng ký lịch rảnh cho ngày trong quá khứ.");
        }

        if (request.EndTime <= request.StartTime)
        {
            return ScheduleOperationResult<DoctorAvailabilityItem>.Failure("Giờ kết thúc phải lớn hơn giờ bắt đầu.");
        }

        var note = request.Note?.Trim() ?? string.Empty;
        if (note.Length > MaxTextLength)
        {
            return ScheduleOperationResult<DoctorAvailabilityItem>.Failure($"Ghi chú không được vượt quá {MaxTextLength} ký tự.");
        }

        return await RunInSerializableTransactionAsync<DoctorAvailabilityItem>(async db =>
        {
            var doctor = await LoadDoctorStateAsync(db, doctorId.Value, cancellationToken);
            if (doctor is null)
            {
                return Fail<DoctorAvailabilityItem>(MissingDoctorProfileMessage);
            }

            var doctorError = ValidateDoctorSchedulable(doctor);
            if (doctorError is not null)
            {
                return Fail<DoctorAvailabilityItem>(doctorError);
            }

            // Only pending registrations are compared: an approved one is already covered by its WorkShift (checked below),
            // and a shift that was later cancelled must not keep blocking the time slot.
            var duplicatePending = await db.DoctorAvailabilities.AnyAsync(a =>
                a.DoctorId == doctor.DoctorId
                && a.WorkDate == request.WorkDate
                && a.Status == AvailabilityStatuses.Pending
                && a.StartTime < request.EndTime
                && request.StartTime < a.EndTime, cancellationToken);
            if (duplicatePending)
            {
                return Fail<DoctorAvailabilityItem>(
                    $"Bạn đã đăng ký khung giờ giao nhau trong ngày {request.WorkDate:dd/MM/yyyy}.");
            }

            if (await HasOverlappingShiftAsync(db, doctor.DoctorId, request.WorkDate, request.StartTime, request.EndTime, cancellationToken))
            {
                return Fail<DoctorAvailabilityItem>(
                    $"Khung giờ này bị trùng với ca làm việc đã được duyệt ngày {request.WorkDate:dd/MM/yyyy}.");
            }

            var availability = new DoctorAvailability
            {
                DoctorId = doctor.DoctorId,
                WorkDate = request.WorkDate,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                Status = AvailabilityStatuses.Pending,
                Note = note,
                RejectReason = string.Empty,
                CreatedAt = DateTime.Now
            };
            db.DoctorAvailabilities.Add(availability);
            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadAvailabilityItemAsync(db, availability.AvailabilityId, cancellationToken);

            return new WriteOutcome<DoctorAvailabilityItem>(
                ScheduleOperationResult<DoctorAvailabilityItem>.Success(
                    $"Đã gửi đăng ký lịch rảnh ngày {availability.WorkDate:dd/MM/yyyy} ({FormatRange(availability.StartTime, availability.EndTime)}) — Chờ Admin duyệt.",
                    item),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Admin,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Info,
                    Title: $"Đăng ký lịch rảnh mới — {doctor.FullName}",
                    Message: $"{doctor.FullName} đăng ký khung {FormatRange(availability.StartTime, availability.EndTime)} ngày {availability.WorkDate:dd/MM/yyyy}.",
                    TargetModuleId: "shifts",
                    ActorName: doctor.FullName));
        }, cancellationToken);
    }

    public async Task<ScheduleOperationResult<bool>> CancelAvailabilityAsync(
        int availabilityId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.RegisterAvailability);

        var doctorId = _sessionContext.CurrentSession?.DoctorId;
        if (!doctorId.HasValue)
        {
            return ScheduleOperationResult<bool>.Failure(MissingDoctorProfileMessage);
        }

        return await RunInSerializableTransactionAsync<bool>(async db =>
        {
            // Someone else's registration is reported as "not found" so its existence is not disclosed.
            var availability = await db.DoctorAvailabilities
                .FirstOrDefaultAsync(a => a.AvailabilityId == availabilityId && a.DoctorId == doctorId.Value, cancellationToken);
            if (availability is null)
            {
                return Fail<bool>(AvailabilityNotFoundMessage);
            }

            if (!string.Equals(availability.Status, AvailabilityStatuses.Pending, StringComparison.Ordinal))
            {
                return Fail<bool>("Chỉ được hủy đăng ký đang ở trạng thái Chờ duyệt.");
            }

            db.DoctorAvailabilities.Remove(availability);
            await db.SaveChangesAsync(cancellationToken);

            return new WriteOutcome<bool>(
                ScheduleOperationResult<bool>.Success(
                    $"Đã hủy đăng ký lịch rảnh ngày {availability.WorkDate:dd/MM/yyyy} ({FormatRange(availability.StartTime, availability.EndTime)}).",
                    true));
        }, cancellationToken);
    }

    public async Task<ScheduleOperationResult<WorkShiftItem>> RequestShiftChangeAsync(
        ShiftChangeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _authorizationService.EnsureAuthorized(ClinicPermission.RegisterAvailability);

        var doctorId = _sessionContext.CurrentSession?.DoctorId;
        if (!doctorId.HasValue)
        {
            return ScheduleOperationResult<WorkShiftItem>.Failure(MissingDoctorProfileMessage);
        }

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0)
        {
            return ScheduleOperationResult<WorkShiftItem>.Failure("Vui lòng nhập lý do xin đổi / hủy ca (SCH-07).");
        }

        if (reason.Length > MaxTextLength)
        {
            return ScheduleOperationResult<WorkShiftItem>.Failure($"Lý do không được vượt quá {MaxTextLength} ký tự.");
        }

        return await RunInSerializableTransactionAsync<WorkShiftItem>(async db =>
        {
            var shift = await db.WorkShifts
                .FirstOrDefaultAsync(s => s.ShiftId == request.ShiftId && s.DoctorId == doctorId.Value, cancellationToken);
            if (shift is null)
            {
                return Fail<WorkShiftItem>(ShiftNotFoundMessage);
            }

            if (string.Equals(shift.Status, WorkShiftStatuses.ChangeRequested, StringComparison.Ordinal))
            {
                return Fail<WorkShiftItem>("Ca này đã có yêu cầu đang chờ Admin xử lý.");
            }

            if (!string.Equals(shift.Status, WorkShiftStatuses.Approved, StringComparison.Ordinal))
            {
                return Fail<WorkShiftItem>("Chỉ ca đã được duyệt mới có thể xin đổi/hủy.");
            }

            if (shift.WorkDate < Today())
            {
                return Fail<WorkShiftItem>("Không thể xin đổi/hủy ca đã qua ngày.");
            }

            var doctorName = await db.Doctors.AsNoTracking()
                .Where(d => d.DoctorId == shift.DoctorId)
                .Select(d => d.FullName)
                .FirstOrDefaultAsync(cancellationToken) ?? "Bác sĩ";

            shift.Status = WorkShiftStatuses.ChangeRequested;
            shift.ChangeRequestReason = reason;
            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadShiftItemAsync(db, shift.ShiftId, cancellationToken);

            return new WriteOutcome<WorkShiftItem>(
                ScheduleOperationResult<WorkShiftItem>.Success(
                    $"Đã gửi yêu cầu đổi/hủy ca ngày {shift.WorkDate:dd/MM/yyyy} tới Admin xét duyệt.",
                    item),
                new PublishNotificationRequest(
                    TargetRole: ShellRole.Admin,
                    Category: NotificationCategories.Schedule,
                    Severity: NotificationSeverities.Warning,
                    Title: $"Yêu cầu đổi/hủy ca — {doctorName}",
                    Message: $"{doctorName} xin đổi/hủy ca {FormatRange(shift.StartTime, shift.EndTime)} ngày {shift.WorkDate:dd/MM/yyyy}. Lý do: {shift.ChangeRequestReason}",
                    TargetModuleId: "shifts",
                    ActorName: doctorName));
        }, cancellationToken);
    }

    #endregion

    #region Transaction + validation helpers

    // Every write runs Serializable so that overlap / appointment-count / state checks stay valid until commit (SCH-04, SCH-07).
    // Notifications are published only after a successful commit.
    private async Task<ScheduleOperationResult<T>> RunInSerializableTransactionAsync<T>(
        Func<ClinicDbContext, Task<WriteOutcome<T>>> work,
        CancellationToken cancellationToken)
    {
        await using var db = _dbContextFactory();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var outcome = await work(db);
            if (!outcome.Result.Succeeded)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return outcome.Result;
            }

            await transaction.CommitAsync(cancellationToken);
            if (outcome.Notification is not null)
            {
                _notificationService?.Publish(outcome.Notification);
            }

            return outcome.Result;
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            await RollbackQuietlyAsync(transaction);
            return ScheduleOperationResult<T>.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    // After a deadlock-victim error the server may already have ended the transaction; a failed rollback must not hide the real error.
    private static async Task RollbackQuietlyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
        }
    }

    // 1205 = deadlock victim (two admins/doctors touching the same rows under Serializable).
    private static bool IsConcurrencyConflict(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: 1205 })
            {
                return true;
            }
        }

        return false;
    }

    private static WriteOutcome<T> Fail<T>(string message) =>
        new(ScheduleOperationResult<T>.Failure(message));

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.Today);

    private static string? ValidateDoctorSchedulable(DoctorState doctor)
    {
        if (!doctor.IsActive)
        {
            return $"Bác sĩ {doctor.FullName} đang ngừng hoạt động nên không thể xếp hoặc đăng ký lịch.";
        }

        if (!doctor.IsSpecialtyActive)
        {
            return $"Chuyên khoa của bác sĩ {doctor.FullName} đang ngừng hoạt động nên không thể xếp hoặc đăng ký lịch.";
        }

        return null;
    }

    // Doctor role: always limited to the signed-in doctor's own data, whatever the caller passes.
    private ReadScope ResolveReadScope(int? requestedDoctorId)
    {
        var session = _sessionContext.CurrentSession;
        if (session is not null && string.Equals(session.Role, AccountRoles.Doctor, StringComparison.Ordinal))
        {
            return session.DoctorId.HasValue ? new ReadScope(false, session.DoctorId) : new ReadScope(true, null);
        }

        return new ReadScope(false, requestedDoctorId);
    }

    private static Task<DoctorState?> LoadDoctorStateAsync(ClinicDbContext db, int doctorId, CancellationToken cancellationToken) =>
        db.Doctors
            .AsNoTracking()
            .Where(d => d.DoctorId == doctorId)
            .Select(d => new DoctorState(d.DoctorId, d.FullName, d.IsActive, d.Specialty.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    private static Task<string?> LoadAccountNameAsync(ClinicDbContext db, int accountId, CancellationToken cancellationToken) =>
        db.Accounts
            .AsNoTracking()
            .Where(a => a.AccountId == accountId)
            .Select(a => a.FullName)
            .FirstOrDefaultAsync(cancellationToken);

    // SCH-04: two shifts of one doctor must not overlap; rejected shifts do not count. Back-to-back (end == start) is allowed.
    private static Task<bool> HasOverlappingShiftAsync(
        ClinicDbContext db,
        int doctorId,
        DateOnly workDate,
        TimeOnly startTime,
        TimeOnly endTime,
        CancellationToken cancellationToken) =>
        db.WorkShifts.AnyAsync(s =>
            s.DoctorId == doctorId
            && s.WorkDate == workDate
            && s.Status != WorkShiftStatuses.Rejected
            && s.StartTime < endTime
            && startTime < s.EndTime, cancellationToken);

    private static Task<List<DoctorRow>> LoadSchedulableDoctorsAsync(
        ClinicDbContext db,
        int? specialtyId,
        CancellationToken cancellationToken)
    {
        var query = db.Doctors
            .AsNoTracking()
            .Where(d => d.IsActive && d.Specialty.IsActive);
        if (specialtyId.HasValue)
        {
            var specId = specialtyId.Value;
            query = query.Where(d => d.SpecialtyId == specId);
        }

        return query
            .OrderBy(d => d.DoctorId)
            .Select(d => new DoctorRow(d.DoctorId, d.FullName, d.SpecialtyId, d.Specialty.Name))
            .ToListAsync(cancellationToken);
    }

    #endregion

    #region Appointment counts

    // Appointments that occupy a slot: everything except cancelled / no-show. A shift covers [start, end).
    private static IQueryable<Appointment> OccupyingAppointments(ClinicDbContext db) =>
        db.Appointments.Where(a =>
            a.Status != AppointmentStatuses.Cancelled && a.Status != AppointmentStatuses.NoShow);

    private static Task<int> CountBookedAppointmentsAsync(
        ClinicDbContext db,
        int doctorId,
        DateOnly workDate,
        TimeOnly startTime,
        TimeOnly endTime,
        CancellationToken cancellationToken)
    {
        var from = workDate.ToDateTime(startTime);
        var to = workDate.ToDateTime(endTime);
        return OccupyingAppointments(db).CountAsync(a =>
            a.DoctorId == doctorId && a.StartTime >= from && a.StartTime < to, cancellationToken);
    }

    // One query for all shifts: load appointment start times of the involved doctors in the date range, then count in memory.
    private static async Task<Dictionary<int, int>> LoadBookedCountsAsync(
        ClinicDbContext db,
        IReadOnlyList<ShiftRow> shifts,
        CancellationToken cancellationToken)
    {
        var counts = new Dictionary<int, int>(shifts.Count);
        if (shifts.Count == 0)
        {
            return counts;
        }

        var doctorIds = shifts.Select(s => s.DoctorId).Distinct().ToList();
        var from = shifts.Min(s => s.WorkDate).ToDateTime(TimeOnly.MinValue);
        var to = shifts.Max(s => s.WorkDate).AddDays(1).ToDateTime(TimeOnly.MinValue);

        var appointments = await OccupyingAppointments(db)
            .AsNoTracking()
            .Where(a => doctorIds.Contains(a.DoctorId) && a.StartTime >= from && a.StartTime < to)
            .Select(a => new { a.DoctorId, a.StartTime })
            .ToListAsync(cancellationToken);

        var startsByDoctor = appointments.ToLookup(a => a.DoctorId, a => a.StartTime);
        foreach (var shift in shifts)
        {
            var shiftStart = shift.WorkDate.ToDateTime(shift.StartTime);
            var shiftEnd = shift.WorkDate.ToDateTime(shift.EndTime);
            counts[shift.ShiftId] = startsByDoctor[shift.DoctorId].Count(t => t >= shiftStart && t < shiftEnd);
        }

        return counts;
    }

    #endregion

    #region Projection / mapping

    private static IQueryable<ShiftRow> ProjectShifts(IQueryable<WorkShift> source) =>
        source.Select(s => new ShiftRow(
            s.ShiftId,
            s.DoctorId,
            s.Doctor.FullName,
            s.Doctor.SpecialtyId,
            s.Doctor.Specialty.Name,
            s.AvailabilityId,
            s.WorkDate,
            s.StartTime,
            s.EndTime,
            s.Status,
            s.ApprovedByAccount == null ? null : s.ApprovedByAccount.FullName,
            s.ChangeRequestReason));

    private static IQueryable<AvailabilityRow> ProjectAvailabilities(IQueryable<DoctorAvailability> source) =>
        source.Select(a => new AvailabilityRow(
            a.AvailabilityId,
            a.DoctorId,
            a.Doctor.FullName,
            a.Doctor.SpecialtyId,
            a.Doctor.Specialty.Name,
            a.WorkDate,
            a.StartTime,
            a.EndTime,
            a.Status,
            a.Note,
            a.RejectReason,
            a.CreatedAt));

    private static async Task<WorkShiftItem> LoadShiftItemAsync(ClinicDbContext db, int shiftId, CancellationToken cancellationToken)
    {
        var row = await ProjectShifts(db.WorkShifts.AsNoTracking().Where(s => s.ShiftId == shiftId))
            .FirstAsync(cancellationToken);
        var counts = await LoadBookedCountsAsync(db, [row], cancellationToken);
        return ToShiftItem(row, counts);
    }

    private static async Task<DoctorAvailabilityItem> LoadAvailabilityItemAsync(
        ClinicDbContext db,
        int availabilityId,
        CancellationToken cancellationToken)
    {
        var row = await ProjectAvailabilities(db.DoctorAvailabilities.AsNoTracking().Where(a => a.AvailabilityId == availabilityId))
            .FirstAsync(cancellationToken);
        return ToAvailabilityItem(row);
    }

    // Capacity is not stored: one slot per 30 minutes, at least 2 (same formula as the in-memory service).
    private static int ComputeSlotCapacity(TimeOnly start, TimeOnly end) =>
        Math.Max(2, (int)((end.ToTimeSpan() - start.ToTimeSpan()).TotalMinutes / 30));

    private static WorkShiftItem ToShiftItem(ShiftRow row, IReadOnlyDictionary<int, int> bookedCounts) =>
        new(
            row.ShiftId,
            row.DoctorId,
            FormatDoctorCode(row.DoctorId),
            row.DoctorName,
            row.SpecialtyId,
            row.SpecialtyName,
            row.AvailabilityId,
            row.WorkDate,
            row.StartTime,
            row.EndTime,
            row.Status,
            row.ApprovedByName ?? string.Empty,
            bookedCounts.GetValueOrDefault(row.ShiftId),
            ComputeSlotCapacity(row.StartTime, row.EndTime),
            row.ChangeRequestReason);

    private static DoctorAvailabilityItem ToAvailabilityItem(AvailabilityRow row) =>
        new(
            row.AvailabilityId,
            row.DoctorId,
            FormatDoctorCode(row.DoctorId),
            row.DoctorName,
            row.SpecialtyId,
            row.SpecialtyName,
            row.WorkDate,
            row.StartTime,
            row.EndTime,
            row.Status,
            row.Note,
            row.RejectReason,
            row.CreatedAt);

    private static string FormatDoctorCode(int id) => $"BS{id:D2}";

    private static string FormatRange(TimeOnly start, TimeOnly end) => $"{start:HH\\:mm}–{end:HH\\:mm}";

    private static DateOnly GetMondayOfWeek(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    #endregion

    #region Internal records

    private sealed record DoctorRow(int DoctorId, string FullName, int SpecialtyId, string SpecialtyName);

    private sealed record DoctorState(int DoctorId, string FullName, bool IsActive, bool IsSpecialtyActive);

    private sealed record ReadScope(bool IsEmpty, int? DoctorId);

    private sealed record ShiftRow(
        int ShiftId,
        int DoctorId,
        string DoctorName,
        int SpecialtyId,
        string SpecialtyName,
        int? AvailabilityId,
        DateOnly WorkDate,
        TimeOnly StartTime,
        TimeOnly EndTime,
        string Status,
        string? ApprovedByName,
        string ChangeRequestReason);

    private sealed record AvailabilityRow(
        int AvailabilityId,
        int DoctorId,
        string DoctorName,
        int SpecialtyId,
        string SpecialtyName,
        DateOnly WorkDate,
        TimeOnly StartTime,
        TimeOnly EndTime,
        string Status,
        string Note,
        string RejectReason,
        DateTime CreatedAt);

    private readonly record struct WriteOutcome<T>(
        ScheduleOperationResult<T> Result,
        PublishNotificationRequest? Notification = null);

    #endregion
}
