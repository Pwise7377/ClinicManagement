using System.Data;
using System.Data.Common;
using System.Globalization;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Schedules;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClinicManagement.App.Services.Appointments;

/// <summary>
/// Lịch hẹn trên SQL Server (APT-01..09). Ghi (đặt/đổi/hủy/đổi trạng thái) chạy trong transaction Serializable để
/// BR-01 (trùng lịch bác sĩ), BR-02 (nằm trọn trong ca còn hiệu lực) và trùng lịch bệnh nhân được kiểm tra
/// cùng lúc với bước ghi, không chạy song song được với Admin hủy ca hay lễ tân khác đặt cùng giờ.
/// </summary>
public sealed class EfCoreAppointmentService : IAppointmentService
{
    private const int MaxTextLength = 200;       // Appointment.Reason / CancelReason
    private const int MaxPatientResults = 30;    // SearchPatients
    private const int SlotMinutes = 30;
    private const int PastToleranceMinutes = 5;  // giống InMemory: cho phép lệch 5 phút so với hiện tại

    // Khung giờ chuẩn luôn hiển thị trong lưới slot (kể cả khi bác sĩ không có ca) để UI báo "ngoài ca" thay vì danh sách rỗng.
    private static readonly (int FromMinute, int ToMinute)[] StandardWindows =
    [
        (7 * 60 + 30, 11 * 60 + 30),
        (13 * 60 + 30, 17 * 60)
    ];

    private const string NoViewPermissionMessage = "Bạn không có quyền xem lịch hẹn.";
    private const string ConcurrencyConflictMessage =
        "Lịch hẹn hoặc lịch làm việc vừa được thay đổi bởi người dùng khác. Vui lòng tải lại dữ liệu và thử lại.";
    private const string HasVisitSuffix = "đã có hồ sơ khám (bác sĩ đã bắt đầu khám)";

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISessionContext _sessionContext;

    public EfCoreAppointmentService(
        Func<ClinicDbContext> dbContextFactory,
        IAuthorizationService authorizationService,
        ISessionContext sessionContext)
    {
        ArgumentNullException.ThrowIfNull(dbContextFactory);
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(sessionContext);
        _dbContextFactory = dbContextFactory;
        _authorizationService = authorizationService;
        _sessionContext = sessionContext;
    }

    public bool IsMockDataSource => false;

    #region Reads

    public async Task<AppointmentLookups> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        var scope = ResolveReadScope();
        if (scope.IsEmpty)
        {
            return new AppointmentLookups([], []);
        }

        await using var db = _dbContextFactory();

        var doctorQuery = db.Doctors
            .AsNoTracking()
            .Where(d => d.IsActive && d.Specialty.IsActive);
        if (scope.OwnDoctorId is { } ownDoctorId)
        {
            doctorQuery = doctorQuery.Where(d => d.DoctorId == ownDoctorId);
        }

        var doctors = await doctorQuery
            .OrderBy(d => d.DoctorId)
            .Select(d => new DoctorOption(d.DoctorId, d.FullName, d.SpecialtyId, d.Specialty.Name))
            .ToListAsync(cancellationToken);

        var specialtyQuery = db.Specialties.AsNoTracking().Where(s => s.IsActive);
        if (scope.OwnDoctorId is not null)
        {
            var specialtyIds = doctors.Select(d => d.SpecialtyId).Distinct().ToList();
            specialtyQuery = specialtyQuery.Where(s => specialtyIds.Contains(s.SpecialtyId));
        }

        var specialties = await specialtyQuery
            .OrderBy(s => s.SpecialtyId)
            .Select(s => new SpecialtyOption(s.SpecialtyId, s.Name))
            .ToListAsync(cancellationToken);

        return new AppointmentLookups(specialties, doctors);
    }

    public async Task<IReadOnlyList<AppointmentListItem>> GetAppointmentsAsync(
        AppointmentQuery query,
        CancellationToken cancellationToken = default)
    {
        var scope = ResolveReadScope();
        ArgumentNullException.ThrowIfNull(query);
        if (scope.IsEmpty || query.StartDate > query.EndDate)
        {
            return [];
        }

        var from = query.StartDate.ToDateTime(TimeOnly.MinValue);
        var to = query.EndDate == DateOnly.MaxValue
            ? DateTime.MaxValue
            : query.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        await using var db = _dbContextFactory();

        var source = db.Appointments
            .AsNoTracking()
            .Where(a => a.StartTime >= from && a.StartTime < to);

        // Role chỉ có ViewOwnAppointments: luôn ép theo bác sĩ trong session, bỏ qua DoctorId trong query.
        var doctorFilter = scope.OwnDoctorId ?? query.DoctorId;
        if (doctorFilter is { } doctorId)
        {
            source = source.Where(a => a.DoctorId == doctorId);
        }

        if (query.SpecialtyId is { } specialtyId)
        {
            source = source.Where(a => a.Doctor.SpecialtyId == specialtyId);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            source = source.Where(a => a.Status == status);
        }

        var rows = await source
            .OrderBy(a => a.StartTime)
            .ThenBy(a => a.AppointmentId)
            .Select(a => new AppointmentRow
            {
                AppointmentId = a.AppointmentId,
                PatientId = a.PatientId,
                PatientName = a.Patient.FullName,
                DateOfBirth = a.Patient.DateOfBirth,
                Gender = a.Patient.Gender,
                Phone = a.Patient.Phone,
                Address = a.Patient.Address,
                TierName = a.Patient.PatientTier.Name,
                TierDiscountPercent = a.Patient.PatientTier.DiscountPercent,
                LatestCard = a.Patient.InsuranceCards
                    .OrderByDescending(c => c.ExpiryDate)
                    .Select(c => new CardRow
                    {
                        CardNumber = c.CardNumber,
                        ExpiryDate = c.ExpiryDate,
                        CoveragePercent = c.InsuranceLevel.CoveragePercent
                    })
                    .FirstOrDefault(),
                DoctorId = a.DoctorId,
                DoctorName = a.Doctor.FullName,
                SpecialtyId = a.Doctor.SpecialtyId,
                SpecialtyName = a.Doctor.Specialty.Name,
                StartTime = a.StartTime,
                EndTime = a.EndTime,
                Reason = a.Reason,
                Status = a.Status,
                CancelReason = a.CancelReason,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync(cancellationToken);

        // Tìm theo mã LH/BN, tên, SĐT, lý do: lọc trong bộ nhớ, sau khi đã giới hạn theo khoảng ngày (mã không lưu cột).
        var keyword = query.SearchTerm?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            rows = rows.Where(r =>
                FormatAppointmentCode(r.StartTime, r.AppointmentId).Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || FormatPatientCode(r.PatientId).Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || r.PatientName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || r.Phone.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || r.Reason.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (rows.Count == 0)
        {
            return [];
        }

        // Một query cho cả trang: mọi Visit của các bệnh nhân trên trang thuộc lịch hẹn bắt đầu trước lịch muộn nhất của trang.
        // "Tái khám" và "đúng ngày hẹn tái khám" đều so sánh trong bộ nhớ với StartTime của từng lịch.
        var patientIds = rows.Select(r => r.PatientId).Distinct().ToList();
        var latestStart = rows.Max(r => r.StartTime);
        var visits = await db.Visits
            .AsNoTracking()
            .Where(v => patientIds.Contains(v.Appointment.PatientId) && v.Appointment.StartTime < latestStart)
            .Select(v => new PriorVisitRow
            {
                PatientId = v.Appointment.PatientId,
                AppointmentStartTime = v.Appointment.StartTime,
                FollowUpDate = v.FollowUpDate
            })
            .ToListAsync(cancellationToken);
        var visitsByPatient = visits.ToLookup(v => v.PatientId);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var items = new List<AppointmentListItem>(rows.Count);
        foreach (var r in rows)
        {
            var appointmentDate = DateOnly.FromDateTime(r.StartTime);
            var priorVisits = visitsByPatient[r.PatientId].Where(v => v.AppointmentStartTime < r.StartTime).ToList();
            var isFollowUp = priorVisits.Any(v => v.FollowUpDate == appointmentDate);

            items.Add(new AppointmentListItem(
                r.AppointmentId,
                FormatAppointmentCode(r.StartTime, r.AppointmentId),
                r.PatientId,
                FormatPatientCode(r.PatientId),
                r.PatientName,
                CalculateAge(r.DateOfBirth, today),
                r.Gender,
                r.Phone,
                r.Address,
                r.TierName,
                r.TierDiscountPercent,
                // D5: có Visit thuộc lịch hẹn sớm hơn lịch này (không tính Visit của chính lịch này).
                priorVisits.Count > 0,
                // Mốc "còn hạn" BHYT là ngày của lịch hẹn.
                FormatInsuranceSummary(r.LatestCard, appointmentDate),
                r.DoctorId,
                r.DoctorName,
                r.SpecialtyId,
                r.SpecialtyName,
                r.StartTime,
                r.EndTime,
                r.Reason,
                r.Status,
                r.CancelReason,
                isFollowUp,
                isFollowUp ? appointmentDate : null,
                r.CreatedAt));
        }

        return items;
    }

    public async Task<IReadOnlyList<AppointmentPatientOption>> SearchPatientsAsync(
        string? keyword,
        CancellationToken cancellationToken = default)
    {
        var scope = ResolveReadScope();
        if (scope.IsEmpty)
        {
            return [];
        }

        await using var db = _dbContextFactory();

        var source = db.Patients.AsNoTracking().Where(p => !p.IsDeleted);

        // Role chỉ xem lịch của mình: chỉ thấy bệnh nhân từng có lịch hẹn với bác sĩ đó.
        if (scope.OwnDoctorId is { } ownDoctorId)
        {
            source = source.Where(p => p.Appointments.Any(a => a.DoctorId == ownDoctorId));
        }

        var term = keyword?.Trim() ?? string.Empty;
        if (term.Length > 0)
        {
            var digits = new string(term.Where(char.IsDigit).ToArray());

            int? parsedId = null;
            if (term.StartsWith("BN", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(term[2..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                parsedId = id;
            }

            // Từ khóa là mã BN hợp lệ -> chỉ khớp theo mã; nếu không, phần số "0001" của mã sẽ bị khớp nhầm vào SĐT.
            source = parsedId is { } patientId
                ? source.Where(p => p.PatientId == patientId)
                : source.Where(p => p.FullName.Contains(term) || (digits.Length > 0 && p.Phone.Contains(digits)));
        }

        var rows = await source
            .OrderBy(p => p.PatientId)
            .Take(MaxPatientResults)
            .Select(p => new PatientRow
            {
                PatientId = p.PatientId,
                FullName = p.FullName,
                DateOfBirth = p.DateOfBirth,
                Gender = p.Gender,
                Phone = p.Phone,
                Address = p.Address,
                TierName = p.PatientTier.Name,
                TierDiscountPercent = p.PatientTier.DiscountPercent,
                // Khác GetAppointments (D5): chưa có lịch cụ thể nên "tái khám" = có ít nhất 1 Visit, giống bộ lọc IsReturning của Patient.
                IsReturning = p.Appointments.Any(a => a.Visit != null),
                LatestCard = p.InsuranceCards
                    .OrderByDescending(c => c.ExpiryDate)
                    .Select(c => new CardRow
                    {
                        CardNumber = c.CardNumber,
                        ExpiryDate = c.ExpiryDate,
                        CoveragePercent = c.InsuranceLevel.CoveragePercent
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.Today);
        return rows
            .Select(r => new AppointmentPatientOption(
                r.PatientId,
                FormatPatientCode(r.PatientId),
                r.FullName,
                CalculateAge(r.DateOfBirth, today),
                r.Gender,
                r.Phone,
                r.Address,
                r.TierName,
                r.TierDiscountPercent,
                r.IsReturning,
                FormatInsuranceSummary(r.LatestCard, today)))
            .ToList();
    }

    public async Task<IReadOnlyList<DoctorScheduleSlot>> GetDoctorScheduleSlotsAsync(
        int doctorId,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var scope = ResolveReadScope();
        if (scope.IsEmpty)
        {
            return [];
        }

        var targetDoctorId = scope.OwnDoctorId ?? doctorId;

        await using var db = _dbContextFactory();

        var doctor = await LoadDoctorStateAsync(db, targetDoctorId, cancellationToken);
        if (doctor is null)
        {
            return [];
        }

        var schedulable = doctor.IsActive && doctor.IsSpecialtyActive;
        var shifts = schedulable
            ? await LoadEffectiveShiftsAsync(db, targetDoctorId, date, cancellationToken)
            : [];

        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        var booked = await OccupyingAppointments(db)
            .Where(a => a.DoctorId == targetDoctorId && a.StartTime >= dayStart && a.StartTime < dayEnd)
            .OrderBy(a => a.StartTime)
            .Select(a => new BookedRow
            {
                StartTime = a.StartTime,
                EndTime = a.EndTime,
                PatientName = a.Patient.FullName
            })
            .ToListAsync(cancellationToken);

        string outsideMessage;
        if (!doctor.IsActive)
        {
            outsideMessage = $"Bác sĩ {doctor.FullName} đang ngừng hoạt động nên không nhận lịch hẹn.";
        }
        else if (!doctor.IsSpecialtyActive)
        {
            outsideMessage = $"Chuyên khoa của bác sĩ {doctor.FullName} đang ngừng hoạt động nên không nhận lịch hẹn.";
        }
        else if (shifts.Count == 0)
        {
            outsideMessage = "Bác sĩ không có ca làm việc được duyệt trong ngày này (BR-02).";
        }
        else
        {
            outsideMessage = "Ngoài khung giờ làm việc đã duyệt của bác sĩ (BR-02).";
        }

        var slots = new List<DoctorScheduleSlot>();
        foreach (var start in BuildSlotStarts(shifts))
        {
            var end = start.AddMinutes(SlotMinutes);
            var withinShift = shifts.Any(s => s.StartTime <= start && end <= s.EndTime);

            var slotStart = date.ToDateTime(start);
            var slotEnd = date.ToDateTime(end);
            var conflict = booked.FirstOrDefault(b => slotStart < b.EndTime && slotEnd > b.StartTime);

            string? summary = null;
            if (conflict is not null)
            {
                summary = $"Trùng lịch {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm} ({conflict.PatientName})";
            }
            else if (!withinShift)
            {
                summary = outsideMessage;
            }

            slots.Add(new DoctorScheduleSlot(start, end, withinShift, conflict is not null, summary));
        }

        return slots;
    }

    #endregion

    #region Writes

    public Task<OperationResult> CreateAppointmentAsync(
        CreateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAppointments);
        ArgumentNullException.ThrowIfNull(request);

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0 || reason.Length > MaxTextLength)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng nhập lý do khám (tối đa 200 ký tự)."));
        }

        var timeError = ValidateTimeRange(request.StartTime, request.EndTime, "Không thể đặt lịch hẹn trong quá khứ (BR-02).");
        if (timeError is not null)
        {
            return Task.FromResult(OperationResult.Failure(timeError));
        }

        return RunInSerializableTransactionAsync(async db =>
        {
            var patient = await db.Patients
                .AsNoTracking()
                .Where(p => p.PatientId == request.PatientId)
                .Select(p => new PatientState(p.PatientId, p.FullName, p.IsDeleted))
                .FirstOrDefaultAsync(cancellationToken);
            if (patient is null || patient.IsDeleted)
            {
                return OperationResult.Failure("Vui lòng chọn bệnh nhân hợp lệ (hồ sơ không tồn tại hoặc đã bị ẩn).");
            }

            var check = await CheckSlotAsync(
                db, request.DoctorId, patient, request.StartTime, request.EndTime, excludeAppointmentId: 0, cancellationToken);
            if (check.Error is not null)
            {
                return OperationResult.Failure(check.Error);
            }

            var appointment = new Appointment
            {
                PatientId = patient.PatientId,
                DoctorId = request.DoctorId,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                Reason = reason,
                Status = AppointmentStatuses.Scheduled,
                CreatedAt = DateTime.Now
            };
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync(cancellationToken);

            return OperationResult.Success(
                $"Đã đặt lịch hẹn {FormatAppointmentCode(appointment.StartTime, appointment.AppointmentId)} cho {patient.FullName} " +
                $"lúc {appointment.StartTime:HH:mm dd/MM/yyyy} ({check.Doctor!.FullName}).");
        }, cancellationToken);
    }

    public Task<OperationResult> RescheduleAsync(
        RescheduleAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAppointments);
        ArgumentNullException.ThrowIfNull(request);

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0 || reason.Length > MaxTextLength)
        {
            return Task.FromResult(OperationResult.Failure("Lý do khám không được để trống và tối đa 200 ký tự."));
        }

        var timeError = ValidateTimeRange(
            request.NewStartTime, request.NewEndTime, "Không thể đổi lịch hẹn về thời điểm trong quá khứ (BR-02).");
        if (timeError is not null)
        {
            return Task.FromResult(OperationResult.Failure(timeError));
        }

        return RunInSerializableTransactionAsync(async db =>
        {
            var appointment = await db.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == request.AppointmentId, cancellationToken);
            if (appointment is null)
            {
                return OperationResult.Failure("Không tìm thấy lịch hẹn cần đổi.");
            }

            if (appointment.Status is not (AppointmentStatuses.Scheduled or AppointmentStatuses.CheckedIn))
            {
                return OperationResult.Failure($"Không thể đổi lịch hẹn ở trạng thái \"{appointment.Status}\".");
            }

            if (await HasVisitAsync(db, appointment.AppointmentId, cancellationToken))
            {
                return OperationResult.Failure($"Không thể đổi lịch hẹn {HasVisitSuffix}.");
            }

            var patient = await db.Patients
                .AsNoTracking()
                .Where(p => p.PatientId == appointment.PatientId)
                .Select(p => new PatientState(p.PatientId, p.FullName, p.IsDeleted))
                .FirstAsync(cancellationToken);
            if (patient.IsDeleted)
            {
                return OperationResult.Failure(
                    $"Hồ sơ bệnh nhân {FormatPatientCode(patient.PatientId)} đã bị ẩn nên không thể đổi lịch hẹn. Bạn vẫn có thể hủy lịch này.");
            }

            var check = await CheckSlotAsync(
                db, request.DoctorId, patient, request.NewStartTime, request.NewEndTime, appointment.AppointmentId, cancellationToken);
            if (check.Error is not null)
            {
                return OperationResult.Failure(check.Error);
            }

            var wasCheckedIn = appointment.Status == AppointmentStatuses.CheckedIn;
            appointment.DoctorId = request.DoctorId;
            appointment.StartTime = request.NewStartTime;
            appointment.EndTime = request.NewEndTime;
            appointment.Reason = reason;
            if (wasCheckedIn)
            {
                appointment.Status = AppointmentStatuses.Scheduled;
            }

            await db.SaveChangesAsync(cancellationToken);

            var message =
                $"Đã đổi lịch hẹn {FormatAppointmentCode(appointment.StartTime, appointment.AppointmentId)} " +
                $"sang {appointment.StartTime:HH:mm dd/MM/yyyy} ({check.Doctor!.FullName}).";
            if (wasCheckedIn)
            {
                message += $" Trạng thái được đưa về \"{AppointmentStatuses.Scheduled}\" vì bệnh nhân cần check-in lại theo giờ hẹn mới.";
            }

            return OperationResult.Success(message);
        }, cancellationToken);
    }

    public Task<OperationResult> CancelAsync(
        CancelAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAppointments);
        ArgumentNullException.ThrowIfNull(request);

        var cancelReason = request.CancelReason?.Trim() ?? string.Empty;
        if (cancelReason.Length == 0 || cancelReason.Length > MaxTextLength)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng nhập lý do hủy lịch (tối đa 200 ký tự, theo BR-12)."));
        }

        return RunInSerializableTransactionAsync(async db =>
        {
            var appointment = await db.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == request.AppointmentId, cancellationToken);
            if (appointment is null)
            {
                return OperationResult.Failure("Không tìm thấy lịch hẹn cần hủy.");
            }

            switch (appointment.Status)
            {
                case AppointmentStatuses.Cancelled:
                    return OperationResult.Failure("Lịch hẹn này đã bị hủy trước đó.");
                case AppointmentStatuses.Examined:
                    return OperationResult.Failure("Không thể hủy lịch hẹn đã hoàn tất khám.");
                case AppointmentStatuses.NoShow:
                    return OperationResult.Failure(
                        "Không thể hủy lịch hẹn đã ghi nhận \"Vắng mặt\" (trạng thái cuối). Nếu bệnh nhân quay lại, vui lòng đặt lịch hẹn mới.");
                case AppointmentStatuses.Scheduled:
                case AppointmentStatuses.CheckedIn:
                    break;
                default:
                    return OperationResult.Failure($"Không thể hủy lịch hẹn ở trạng thái \"{appointment.Status}\".");
            }

            if (await HasVisitAsync(db, appointment.AppointmentId, cancellationToken))
            {
                return OperationResult.Failure($"Không thể hủy lịch hẹn {HasVisitSuffix}.");
            }

            appointment.Status = AppointmentStatuses.Cancelled;
            appointment.CancelReason = cancelReason;
            await db.SaveChangesAsync(cancellationToken);

            return OperationResult.Success(
                $"Đã hủy lịch hẹn {FormatAppointmentCode(appointment.StartTime, appointment.AppointmentId)} — " +
                $"khung giờ {appointment.StartTime:HH:mm dd/MM/yyyy} đã được giải phóng.");
        }, cancellationToken);
    }

    public Task<OperationResult> UpdateStatusAsync(
        int appointmentId,
        string newStatus,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAppointments);

        if (newStatus is null || !AppointmentStatuses.All.Contains(newStatus))
        {
            return Task.FromResult(OperationResult.Failure("Trạng thái lịch hẹn không hợp lệ."));
        }

        // Appointments chỉ chuyển Đã đặt → Đã đến / Vắng mặt. Hủy cần lý do (CancelAsync); Đã khám do service Khám bệnh đặt.
        switch (newStatus)
        {
            case AppointmentStatuses.Cancelled:
                return Task.FromResult(OperationResult.Failure(
                    "Để hủy lịch hẹn, vui lòng dùng chức năng \"Hủy lịch\" và nhập lý do hủy (BR-12)."));
            case AppointmentStatuses.Examined:
                return Task.FromResult(OperationResult.Failure(
                    "Trạng thái \"Đã khám\" chỉ được ghi nhận khi bác sĩ hoàn tất khám bệnh, không thể đặt thủ công."));
            case AppointmentStatuses.Scheduled:
                return Task.FromResult(OperationResult.Failure(
                    "Không thể đưa lịch hẹn về trạng thái \"Đã đặt\". Nếu cần đổi giờ, vui lòng dùng chức năng \"Đổi lịch\"."));
        }

        return RunInSerializableTransactionAsync(async db =>
        {
            var appointment = await db.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId, cancellationToken);
            if (appointment is null)
            {
                return OperationResult.Failure("Không tìm thấy lịch hẹn.");
            }

            var code = FormatAppointmentCode(appointment.StartTime, appointment.AppointmentId);
            if (appointment.Status != AppointmentStatuses.Scheduled)
            {
                return OperationResult.Failure(
                    $"Không thể chuyển lịch hẹn {code} từ \"{appointment.Status}\" sang \"{newStatus}\". " +
                    $"Chỉ lịch ở trạng thái \"{AppointmentStatuses.Scheduled}\" mới được chuyển sang \"{newStatus}\".");
            }

            if (await HasVisitAsync(db, appointment.AppointmentId, cancellationToken))
            {
                return OperationResult.Failure($"Không thể đổi trạng thái lịch hẹn {code} {HasVisitSuffix}.");
            }

            var now = DateTime.Now;
            if (newStatus == AppointmentStatuses.CheckedIn && appointment.StartTime.Date != now.Date)
            {
                return OperationResult.Failure(
                    $"Chỉ check-in được trong ngày hẹn ({appointment.StartTime:dd/MM/yyyy}), hôm nay là {now:dd/MM/yyyy}. " +
                    "Nếu bệnh nhân đến vào ngày khác, vui lòng đổi lịch hẹn.");
            }

            if (newStatus == AppointmentStatuses.NoShow && appointment.StartTime > now)
            {
                return OperationResult.Failure(
                    $"Chưa đến giờ hẹn ({appointment.StartTime:HH:mm dd/MM/yyyy}) nên chưa thể ghi nhận vắng mặt.");
            }

            appointment.Status = newStatus;
            await db.SaveChangesAsync(cancellationToken);

            return OperationResult.Success($"Đã cập nhật lịch hẹn {code} sang trạng thái \"{newStatus}\".");
        }, cancellationToken);
    }

    #endregion

    #region Transaction + validation helpers

    // Mọi thao tác ghi chạy Serializable: kiểm tra ca / trùng giờ / trạng thái được giữ nguyên tới lúc commit.
    private async Task<OperationResult> RunInSerializableTransactionAsync(
        Func<ClinicDbContext, Task<OperationResult>> work,
        CancellationToken cancellationToken)
    {
        await using var db = _dbContextFactory();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var result = await work(db);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return result;
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            await RollbackQuietlyAsync(transaction);
            return OperationResult.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    // Sau lỗi deadlock, server có thể đã kết thúc transaction; rollback hỏng không được che lỗi gốc.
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

    // 1205 = nạn nhân deadlock (hai người cùng đặt/đổi lịch hoặc Admin hủy ca đồng thời dưới Serializable).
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

    // Đọc: ManageAppointments (xem tất cả) hoặc ViewOwnAppointments (chỉ lịch của bác sĩ đang đăng nhập).
    private ReadScope ResolveReadScope()
    {
        if (_authorizationService.HasPermission(ClinicPermission.ManageAppointments))
        {
            return new ReadScope(false, null);
        }

        if (!_authorizationService.HasPermission(ClinicPermission.ViewOwnAppointments))
        {
            throw new UnauthorizedAccessException(NoViewPermissionMessage);
        }

        var doctorId = _sessionContext.CurrentSession?.DoctorId;
        return new ReadScope(true, doctorId);
    }

    private static string? ValidateTimeRange(DateTime start, DateTime end, string pastMessage)
    {
        if (end <= start)
        {
            return "Giờ kết thúc phải lớn hơn giờ bắt đầu.";
        }

        if (start.Date != end.Date)
        {
            return "Lịch hẹn phải bắt đầu và kết thúc trong cùng một ngày.";
        }

        if (start < DateTime.Now.AddMinutes(-PastToleranceMinutes))
        {
            return pastMessage;
        }

        return null;
    }

    // Kiểm tra bác sĩ + BR-02 + BR-01 + trùng lịch bệnh nhân. Phải gọi trong transaction Serializable.
    private static async Task<SlotCheck> CheckSlotAsync(
        ClinicDbContext db,
        int doctorId,
        PatientState patient,
        DateTime start,
        DateTime end,
        int excludeAppointmentId,
        CancellationToken cancellationToken)
    {
        var doctor = await LoadDoctorStateAsync(db, doctorId, cancellationToken);
        if (doctor is null)
        {
            return SlotCheck.Fail("Vui lòng chọn bác sĩ hợp lệ.");
        }

        if (!doctor.IsActive)
        {
            return SlotCheck.Fail($"Bác sĩ {doctor.FullName} đang ngừng hoạt động nên không thể nhận lịch hẹn.");
        }

        if (!doctor.IsSpecialtyActive)
        {
            return SlotCheck.Fail($"Chuyên khoa của bác sĩ {doctor.FullName} đang ngừng hoạt động nên không thể nhận lịch hẹn.");
        }

        // BR-02: nằm trọn trong một ca còn hiệu lực (Đã duyệt / Yêu cầu đổi-hủy) của bác sĩ trong ngày.
        var date = DateOnly.FromDateTime(start);
        var startOnly = TimeOnly.FromDateTime(start);
        var endOnly = TimeOnly.FromDateTime(end);
        var shifts = await LoadEffectiveShiftsAsync(db, doctorId, date, cancellationToken);
        if (!shifts.Any(s => s.StartTime <= startOnly && endOnly <= s.EndTime))
        {
            var shiftText = shifts.Count == 0
                ? "Bác sĩ không có ca làm việc được duyệt trong ngày này."
                : $"Ca được duyệt trong ngày: {string.Join(", ", shifts.Select(s => $"{s.StartTime:HH:mm}–{s.EndTime:HH:mm}"))}.";
            return SlotCheck.Fail(
                $"{doctor.FullName} không có ca làm việc được duyệt bao trọn khung {startOnly:HH:mm}–{endOnly:HH:mm} " +
                $"ngày {date:dd/MM/yyyy} (BR-02). {shiftText}");
        }

        // Lịch hẹn luôn nằm gọn trong một ngày nên chỉ cần quét [đầu ngày, End) -> khóa Serializable chỉ trên range của ngày đó.
        var dayStart = start.Date;

        // BR-01: không giao giờ với lịch "chiếm chỗ" của cùng bác sĩ.
        var doctorConflict = await OccupyingAppointments(db)
            .Where(a => a.DoctorId == doctorId
                        && a.AppointmentId != excludeAppointmentId
                        && a.StartTime >= dayStart && a.StartTime < end
                        && a.EndTime > start)
            .OrderBy(a => a.StartTime)
            .Select(a => new ConflictRow { StartTime = a.StartTime, EndTime = a.EndTime, OtherName = a.Patient.FullName })
            .FirstOrDefaultAsync(cancellationToken);
        if (doctorConflict is not null)
        {
            return SlotCheck.Fail(
                $"{doctor.FullName} đã có lịch hẹn trùng lúc {doctorConflict.StartTime:HH:mm}–{doctorConflict.EndTime:HH:mm} " +
                $"({doctorConflict.OtherName}) theo BR-01. Vui lòng chọn giờ khác.");
        }

        // Một bệnh nhân không thể có hai lịch hẹn giao giờ (kể cả với bác sĩ khác).
        var patientConflict = await OccupyingAppointments(db)
            .Where(a => a.PatientId == patient.PatientId
                        && a.AppointmentId != excludeAppointmentId
                        && a.StartTime >= dayStart && a.StartTime < end
                        && a.EndTime > start)
            .OrderBy(a => a.StartTime)
            .Select(a => new ConflictRow { StartTime = a.StartTime, EndTime = a.EndTime, OtherName = a.Doctor.FullName })
            .FirstOrDefaultAsync(cancellationToken);
        if (patientConflict is not null)
        {
            return SlotCheck.Fail(
                $"Bệnh nhân {patient.FullName} đã có lịch hẹn khác trùng giờ lúc {patientConflict.StartTime:HH:mm}–{patientConflict.EndTime:HH:mm} " +
                $"với {patientConflict.OtherName}. Một bệnh nhân không thể có hai lịch hẹn cùng thời điểm.");
        }

        return SlotCheck.Ok(doctor);
    }

    // Lịch "chiếm chỗ": mọi trạng thái trừ Đã hủy / Vắng mặt (cùng định nghĩa với WorkSchedule).
    private static IQueryable<Appointment> OccupyingAppointments(ClinicDbContext db) =>
        db.Appointments.Where(a =>
            a.Status != AppointmentStatuses.Cancelled && a.Status != AppointmentStatuses.NoShow);

    private static Task<bool> HasVisitAsync(ClinicDbContext db, int appointmentId, CancellationToken cancellationToken) =>
        db.Visits.AnyAsync(v => v.AppointmentId == appointmentId, cancellationToken);

    private static Task<DoctorState?> LoadDoctorStateAsync(ClinicDbContext db, int doctorId, CancellationToken cancellationToken) =>
        db.Doctors
            .AsNoTracking()
            .Where(d => d.DoctorId == doctorId)
            .Select(d => new DoctorState(d.DoctorId, d.FullName, d.IsActive, d.Specialty.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    private static async Task<List<ShiftRange>> LoadEffectiveShiftsAsync(
        ClinicDbContext db,
        int doctorId,
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var effectiveStatuses = WorkShiftStatuses.EffectiveStatuses.ToArray();
        return await db.WorkShifts
            .AsNoTracking()
            .Where(s => s.DoctorId == doctorId && s.WorkDate == date && effectiveStatuses.Contains(s.Status))
            .OrderBy(s => s.StartTime)
            .Select(s => new ShiftRange(s.StartTime, s.EndTime))
            .ToListAsync(cancellationToken);
    }

    #endregion

    #region Slots / mapping helpers

    // Lưới 30 phút căn theo :00/:30: khung chuẩn (sáng/chiều) cộng mọi mốc nằm trong ca; ca lệch lưới được làm tròn xuống mốc gần nhất.
    private static List<TimeOnly> BuildSlotStarts(IReadOnlyList<ShiftRange> shifts)
    {
        var minutes = new SortedSet<int>();
        foreach (var (fromMinute, toMinute) in StandardWindows)
        {
            for (var m = fromMinute; m + SlotMinutes <= toMinute; m += SlotMinutes)
            {
                minutes.Add(m);
            }
        }

        foreach (var shift in shifts)
        {
            var shiftEnd = ToMinutes(shift.EndTime);
            for (var m = ToMinutes(shift.StartTime) / SlotMinutes * SlotMinutes; m < shiftEnd; m += SlotMinutes)
            {
                minutes.Add(m);
            }
        }

        // TimeOnly không biểu diễn được 24:00 nên bỏ slot kết thúc đúng/qua nửa đêm.
        return minutes
            .Where(m => m + SlotMinutes < 24 * 60)
            .Select(m => new TimeOnly(m / 60, m % 60))
            .ToList();
    }

    private static int ToMinutes(TimeOnly time) => time.Hour * 60 + time.Minute;

    // Mã hiển thị tính khi đọc, không lưu cột (đồng bộ với EfCoreMedicalRecordService / EfCorePatientService).
    private static string FormatAppointmentCode(DateTime startTime, int appointmentId) =>
        $"LH-{startTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{appointmentId:D3}";

    private static string FormatPatientCode(int patientId) => $"BN{patientId:D4}";

    private static int CalculateAge(DateOnly dateOfBirth, DateOnly today)
    {
        var age = today.Year - dateOfBirth.Year;
        if (dateOfBirth > today.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }

    private static string? FormatInsuranceSummary(CardRow? card, DateOnly referenceDate)
    {
        if (card is null)
        {
            return null;
        }

        return card.ExpiryDate < referenceDate
            ? $"{card.CardNumber} • Hết hạn BHYT"
            : $"{card.CardNumber} • Mức hưởng {card.CoveragePercent.ToString("0.#", CultureInfo.InvariantCulture)}%";
    }

    #endregion

    #region Private types

    private sealed record ReadScope(bool IsOwn, int? OwnDoctorId)
    {
        // Role chỉ có ViewOwnAppointments nhưng tài khoản chưa gắn hồ sơ bác sĩ -> không có dữ liệu nào để xem.
        public bool IsEmpty => IsOwn && OwnDoctorId is null;
    }

    private sealed record DoctorState(int DoctorId, string FullName, bool IsActive, bool IsSpecialtyActive);

    private sealed record PatientState(int PatientId, string FullName, bool IsDeleted);

    private sealed record ShiftRange(TimeOnly StartTime, TimeOnly EndTime);

    private sealed record SlotCheck(string? Error, DoctorState? Doctor)
    {
        public static SlotCheck Fail(string error) => new(error, null);
        public static SlotCheck Ok(DoctorState doctor) => new(null, doctor);
    }

    private sealed class ConflictRow
    {
        public DateTime StartTime { get; init; }
        public DateTime EndTime { get; init; }
        public string OtherName { get; init; } = string.Empty;
    }

    private sealed class BookedRow
    {
        public DateTime StartTime { get; init; }
        public DateTime EndTime { get; init; }
        public string PatientName { get; init; } = string.Empty;
    }

    private sealed class CardRow
    {
        public string CardNumber { get; init; } = string.Empty;
        public DateOnly ExpiryDate { get; init; }
        public decimal CoveragePercent { get; init; }
    }

    private sealed class PriorVisitRow
    {
        public int PatientId { get; init; }
        public DateTime AppointmentStartTime { get; init; }
        public DateOnly? FollowUpDate { get; init; }
    }

    private sealed class PatientRow
    {
        public int PatientId { get; init; }
        public string FullName { get; init; } = string.Empty;
        public DateOnly DateOfBirth { get; init; }
        public string Gender { get; init; } = string.Empty;
        public string Phone { get; init; } = string.Empty;
        public string Address { get; init; } = string.Empty;
        public string TierName { get; init; } = string.Empty;
        public decimal TierDiscountPercent { get; init; }
        public bool IsReturning { get; init; }
        public CardRow? LatestCard { get; init; }
    }

    private sealed class AppointmentRow
    {
        public int AppointmentId { get; init; }
        public int PatientId { get; init; }
        public string PatientName { get; init; } = string.Empty;
        public DateOnly DateOfBirth { get; init; }
        public string Gender { get; init; } = string.Empty;
        public string Phone { get; init; } = string.Empty;
        public string Address { get; init; } = string.Empty;
        public string TierName { get; init; } = string.Empty;
        public decimal TierDiscountPercent { get; init; }
        public CardRow? LatestCard { get; init; }
        public int DoctorId { get; init; }
        public string DoctorName { get; init; } = string.Empty;
        public int SpecialtyId { get; init; }
        public string SpecialtyName { get; init; } = string.Empty;
        public DateTime StartTime { get; init; }
        public DateTime EndTime { get; init; }
        public string Reason { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string? CancelReason { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    #endregion
}
