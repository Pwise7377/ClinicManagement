using System.Data;
using System.Data.Common;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Patients;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClinicManagement.App.Services.MedicalRecords;

/// <summary>
/// EF Core SQL Server implementation of IMedicalRecordService enforcing RBAC, REC-01..REC-07, BR-03, and BR-13.
/// </summary>
public sealed class EfCoreMedicalRecordService : IMedicalRecordService
{
    private const string ConcurrencyConflictMessage =
        "Hồ sơ khám vừa được thay đổi ở một nơi khác. Vui lòng thử lưu lại.";

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly ISessionContext _sessionContext;
    private readonly IAuthorizationService _authorizationService;

    public EfCoreMedicalRecordService(
        Func<ClinicDbContext> dbContextFactory,
        ISessionContext sessionContext,
        IAuthorizationService authorizationService)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
        _authorizationService = authorizationService ?? throw new ArgumentNullException(nameof(authorizationService));
    }

    public bool IsMockDataSource => false;

    public async Task<DoctorQueueSummary> GetDoctorQueueAsync(
        DateOnly date,
        string? statusFilter = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewOwnAppointments);

        await using var db = _dbContextFactory();
        var doctor = await ResolveCurrentDoctorAsync(db, cancellationToken);
        if (doctor is null)
        {
            return new DoctorQueueSummary(
                date,
                0,
                _sessionContext.CurrentSession?.FullName ?? "Bác sĩ",
                "Chưa gắn chuyên khoa",
                0, 0, 0, 0, 0,
                []);
        }

        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = date.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var today = DateOnly.FromDateTime(DateTime.Today);

        var appointments = await db.Appointments
            .AsNoTracking()
            .Include(a => a.Patient).ThenInclude(p => p.PatientTier)
            .Include(a => a.Patient).ThenInclude(p => p.InsuranceCards).ThenInclude(c => c.InsuranceLevel)
            .Include(a => a.Patient).ThenInclude(p => p.PatientAllergies)
            .Include(a => a.Doctor).ThenInclude(d => d.Account)
            .Include(a => a.Doctor).ThenInclude(d => d.Specialty)
            .Include(a => a.Visit)
            .Where(a => a.DoctorId == doctor.DoctorId &&
                        a.StartTime >= dayStart &&
                        a.StartTime < dayEnd &&
                        a.Status != AppointmentStatuses.Cancelled)
            .OrderBy(a => a.StartTime)
            .ThenBy(a => a.AppointmentId)
            .ToListAsync(cancellationToken);

        var patientIds = appointments.Select(a => a.PatientId).Distinct().ToList();
        var priorVisitCounts = await db.Visits
            .AsNoTracking()
            .Where(v => patientIds.Contains(v.Appointment.PatientId))
            .GroupBy(v => v.Appointment.PatientId)
            .Select(g => new { PatientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PatientId, x => x.Count, cancellationToken);

        var mappedAll = appointments.Select(a =>
        {
            var examState = DeriveExaminationState(a);
            var activeCard = a.Patient.InsuranceCards
                .OrderByDescending(c => c.ExpiryDate)
                .FirstOrDefault();
            var insuranceBadge = activeCard is not null && activeCard.ExpiryDate >= today
                ? $"BHYT {activeCard.InsuranceLevel.CoveragePercent:0.#}%"
                : null;
            var allergies = a.Patient.PatientAllergies
                .Select(al => al.ActiveIngredient)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            var visitCount = priorVisitCounts.TryGetValue(a.PatientId, out var c) ? c : 0;
            return new DoctorQueueItem(
                a.AppointmentId,
                FormatAppointmentCode(a.StartTime, a.AppointmentId),
                a.Visit?.VisitId,
                a.PatientId,
                FormatPatientCode(a.PatientId),
                a.Patient.FullName,
                CalculateAge(a.Patient.DateOfBirth, today),
                a.Patient.Gender,
                a.Patient.Phone,
                a.Patient.PatientTier?.Name ?? "Thường",
                a.Patient.PatientTier?.DiscountPercent ?? 0m,
                insuranceBadge,
                visitCount > 0,
                a.Reason.Contains("tái khám", StringComparison.OrdinalIgnoreCase),
                allergies.Count > 0,
                allergies.Count == 0 ? string.Empty : string.Join(", ", allergies),
                a.DoctorId,
                a.Doctor.FullName,
                a.Doctor.Specialty.Name,
                a.StartTime,
                a.EndTime,
                a.Reason,
                a.Status,
                examState,
                a.Visit is not null);
        }).ToList();

        var totalCount = mappedAll.Count;
        var waitingCount = mappedAll.Count(i => i.ExaminationState == ExaminationStates.Waiting);
        var inProgressCount = mappedAll.Count(i => i.ExaminationState == ExaminationStates.InProgress);
        var completedCount = mappedAll.Count(i => i.ExaminationState == ExaminationStates.Completed);
        var noShowCount = mappedAll.Count(i => i.ExaminationState == ExaminationStates.NoShow);

        IEnumerable<DoctorQueueItem> filtered = mappedAll;
        if (!string.IsNullOrWhiteSpace(statusFilter) && !string.Equals(statusFilter, "Tất cả", StringComparison.Ordinal))
        {
            filtered = filtered.Where(i => string.Equals(i.ExaminationState, statusFilter, StringComparison.Ordinal));
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var kw = searchTerm.Trim();
            filtered = filtered.Where(i =>
                i.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                i.PatientCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                i.PatientPhone.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                i.Reason.Contains(kw, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = filtered
            .OrderBy(i => PriorityRank(i.ExaminationState))
            .ThenBy(i => i.StartTime)
            .ToList();

        return new DoctorQueueSummary(
            date,
            doctor.DoctorId,
            doctor.FullName,
            doctor.Specialty.Name,
            totalCount,
            waitingCount,
            inProgressCount,
            completedCount,
            noShowCount,
            ordered);
    }

    public async Task<ExaminationSessionDetail?> GetExaminationSessionAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        await using var db = _dbContextFactory();
        var appointment = await db.Appointments
            .AsNoTracking()
            .Include(a => a.Patient).ThenInclude(p => p.PatientTier)
            .Include(a => a.Patient).ThenInclude(p => p.InsuranceCards).ThenInclude(c => c.InsuranceLevel)
            .Include(a => a.Patient).ThenInclude(p => p.PatientAllergies)
            .Include(a => a.Doctor).ThenInclude(d => d.Account)
            .Include(a => a.Doctor).ThenInclude(d => d.Specialty)
            .Include(a => a.Visit!).ThenInclude(v => v.Prescription!).ThenInclude(pr => pr.PrescriptionDetails).ThenInclude(d => d.Medicine)
            .Include(a => a.Visit!).ThenInclude(v => v.VisitServices).ThenInclude(vs => vs.Service)
            .Include(a => a.Visit!).ThenInclude(v => v.Invoice)
            .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId, cancellationToken);

        if (appointment is null)
        {
            return null;
        }

        var currentDoctorId = await ResolveCurrentDoctorIdAsync(db, cancellationToken);
        var canWrite = _authorizationService.HasPermission(ClinicPermission.WriteClinicalRecords);
        var canEditThisAppointment = canWrite && currentDoctorId.HasValue && appointment.DoctorId == currentDoctorId.Value;

        var today = DateOnly.FromDateTime(DateTime.Today);
        var activeCard = appointment.Patient.InsuranceCards
            .OrderByDescending(c => c.ExpiryDate)
            .FirstOrDefault();

        var pastVisitEntities = await db.Visits
            .AsNoTracking()
            .Include(v => v.Appointment).ThenInclude(a => a.Patient)
            .Include(v => v.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.Account)
            .Include(v => v.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.Specialty)
            .Include(v => v.Prescription!).ThenInclude(pr => pr.PrescriptionDetails).ThenInclude(d => d.Medicine)
            .Include(v => v.VisitServices).ThenInclude(vs => vs.Service)
            .Include(v => v.Invoice)
            .Where(v => v.Appointment.PatientId == appointment.PatientId &&
                        v.AppointmentId != appointment.AppointmentId)
            .OrderByDescending(v => v.Appointment.StartTime)
            .ThenByDescending(v => v.VisitId)
            .ToListAsync(cancellationToken);

        var currentVisit = appointment.Visit is null
            ? null
            : MapVisitDetail(appointment.Visit, appointment, canWrite, currentDoctorId);

        var pastVisits = pastVisitEntities
            .Select(v => MapVisitDetail(v, v.Appointment, canWrite, currentDoctorId))
            .ToList();

        var allergies = appointment.Patient.PatientAllergies
            .Select(a => new PatientAllergyInput(a.ActiveIngredient, a.Note))
            .ToList();

        return new ExaminationSessionDetail(
            appointment.AppointmentId,
            FormatAppointmentCode(appointment.StartTime, appointment.AppointmentId),
            appointment.PatientId,
            FormatPatientCode(appointment.PatientId),
            appointment.Patient.FullName,
            appointment.Patient.DateOfBirth,
            CalculateAge(appointment.Patient.DateOfBirth, today),
            appointment.Patient.Gender,
            appointment.Patient.Phone,
            appointment.Patient.Address,
            appointment.Patient.PatientTier?.Name ?? "Thường",
            appointment.Patient.PatientTier?.DiscountPercent ?? 0m,
            activeCard?.CardNumber,
            activeCard?.InsuranceLevel?.CoveragePercent,
            activeCard?.ExpiryDate,
            activeCard is not null && activeCard.ExpiryDate >= today,
            allergies,
            appointment.DoctorId,
            appointment.Doctor.AccountId ?? 0,
            appointment.Doctor.FullName,
            appointment.Doctor.Specialty.Name,
            appointment.StartTime,
            appointment.EndTime,
            appointment.Reason,
            appointment.Status,
            canEditThisAppointment,
            currentVisit,
            pastVisits);
    }

    public async Task<IReadOnlyList<OrderableServiceItem>> GetOrderableServicesAsync(
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();
        return await db.Services
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Category)
            .ThenBy(s => s.Name)
            .Select(s => new OrderableServiceItem(
                s.ServiceId,
                VisitServiceRules.FormatServiceCode(s.ServiceId),
                s.Name,
                s.Category,
                s.Price,
                s.IsInsuranceCovered))
            .ToListAsync(cancellationToken);
    }

    public async Task<SaveVisitResult> SaveVisitAsync(
        SaveVisitRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.WriteClinicalRecords);
        ArgumentNullException.ThrowIfNull(request);

        var symptoms = request.Symptoms?.Trim() ?? string.Empty;
        var diagnosis = request.Diagnosis?.Trim() ?? string.Empty;
        var note = request.Note?.Trim() ?? string.Empty;

        if (symptoms.Length == 0)
        {
            return SaveVisitResult.Failure("Vui lòng nhập triệu chứng lâm sàng của bệnh nhân.");
        }

        if (diagnosis.Length == 0)
        {
            return SaveVisitResult.Failure("Vui lòng nhập chẩn đoán xác định bệnh.");
        }

        Dictionary<int, int>? requestedServices = null;
        if (request.Services is not null)
        {
            var mergeError = VisitServiceRules.TryMerge(request.Services, out requestedServices);
            if (mergeError is not null)
            {
                return SaveVisitResult.Failure(mergeError);
            }
        }

        await using var db = _dbContextFactory();
        var currentDoctorId = await ResolveCurrentDoctorIdAsync(db, cancellationToken);
        if (!currentDoctorId.HasValue)
        {
            return SaveVisitResult.Failure("Tài khoản hiện tại chưa được gắn với hồ sơ bác sĩ hợp lệ.");
        }

        // Serializable: trạng thái hóa đơn (BR-09) và danh sách dịch vụ đã đọc không đổi cho tới lúc commit.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var result = await SaveVisitCoreAsync(
                db, request, currentDoctorId.Value, symptoms, diagnosis, note, requestedServices, cancellationToken);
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
            return SaveVisitResult.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    private static async Task<SaveVisitResult> SaveVisitCoreAsync(
        ClinicDbContext db,
        SaveVisitRequest request,
        int currentDoctorId,
        string symptoms,
        string diagnosis,
        string note,
        IReadOnlyDictionary<int, int>? requestedServices,
        CancellationToken cancellationToken)
    {
        var appointment = await db.Appointments
            .Include(a => a.Visit)
            .FirstOrDefaultAsync(a => a.AppointmentId == request.AppointmentId, cancellationToken);

        if (appointment is null)
        {
            return SaveVisitResult.Failure("Không tìm thấy lịch hẹn tương ứng để lập hồ sơ bệnh án.");
        }

        // REC-03: Doctor can only create/edit clinical records belonging to their own appointments.
        if (appointment.DoctorId != currentDoctorId)
        {
            return SaveVisitResult.Failure("Bạn chỉ được lập hoặc chỉnh sửa hồ sơ bệnh án do chính mình phụ trách (REC-03).");
        }

        if (appointment.Status is AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow)
        {
            return SaveVisitResult.Failure("Không thể lập hồ sơ bệnh án cho lịch hẹn đã hủy hoặc vắng mặt.");
        }

        var visitDate = DateOnly.FromDateTime(appointment.StartTime);
        if (request.FollowUpDate.HasValue && request.FollowUpDate.Value < visitDate)
        {
            return SaveVisitResult.Failure("Ngày tái khám dự kiến không được nhỏ hơn ngày khám.");
        }

        Visit visit;
        if (appointment.Visit is null)
        {
            visit = new Visit
            {
                AppointmentId = appointment.AppointmentId,
                Symptoms = symptoms,
                Diagnosis = diagnosis,
                Note = note,
                FollowUpDate = request.FollowUpDate,
                CreatedAt = DateTime.UtcNow
            };
            db.Visits.Add(visit);
        }
        else
        {
            visit = appointment.Visit;
            visit.Symptoms = symptoms;
            visit.Diagnosis = diagnosis;
            visit.Note = note;
            visit.FollowUpDate = request.FollowUpDate;
        }

        if (requestedServices is not null)
        {
            var serviceError = await ApplyVisitServicesAsync(db, visit, requestedServices, cancellationToken);
            if (serviceError is not null)
            {
                return SaveVisitResult.Failure(serviceError);
            }
        }

        if (request.CompleteExamination)
        {
            appointment.Status = AppointmentStatuses.Examined;
        }
        else if (appointment.Status == AppointmentStatuses.Scheduled)
        {
            appointment.Status = AppointmentStatuses.CheckedIn;
        }

        await db.SaveChangesAsync(cancellationToken);

        var successMsg = request.CompleteExamination
            ? $"Đã lưu hồ sơ bệnh án ({FormatVisitCode(visit.CreatedAt, visit.VisitId)}) và hoàn tất lượt khám."
            : $"Đã lưu tạm hồ sơ bệnh án ({FormatVisitCode(visit.CreatedAt, visit.VisitId)}).";

        return SaveVisitResult.Success(successMsg, visit.VisitId);
    }

    /// <summary>
    /// Đồng bộ VisitService theo danh sách yêu cầu: dòng mới chốt giá danh mục hiện tại, dòng đã có giữ giá cũ.
    /// Trả về thông báo lỗi, hoặc null nếu hợp lệ. Người gọi chịu trách nhiệm SaveChanges.
    /// </summary>
    private static async Task<string?> ApplyVisitServicesAsync(
        ClinicDbContext db,
        Visit visit,
        IReadOnlyDictionary<int, int> requested,
        CancellationToken cancellationToken)
    {
        var isNewVisit = visit.VisitId == 0;
        List<VisitService> savedRows = isNewVisit
            ? []
            : await db.VisitServices
                .Where(vs => vs.VisitId == visit.VisitId)
                .OrderBy(vs => vs.VisitServiceId)
                .ToListAsync(cancellationToken);

        var savedQuantities = savedRows
            .GroupBy(vs => vs.ServiceId)
            .ToDictionary(g => g.Key, g => g.Sum(vs => vs.Quantity));
        if (VisitServiceRules.IsSame(savedQuantities, requested))
        {
            return null;
        }

        var invoiceStatus = isNewVisit
            ? null
            : await db.Invoices
                .Where(i => i.VisitId == visit.VisitId)
                .Select(i => i.Status)
                .FirstOrDefaultAsync(cancellationToken);

        var requestedIds = requested.Keys.ToList();
        var catalog = await db.Services
            .AsNoTracking()
            .Where(s => requestedIds.Contains(s.ServiceId))
            .Select(s => new { s.ServiceId, s.Name, s.Price, s.IsActive })
            .ToDictionaryAsync(s => s.ServiceId, cancellationToken);

        var error = VisitServiceRules.ValidateChange(
            savedQuantities,
            requested,
            VisitServiceRules.IsPaidInvoice(invoiceStatus),
            catalog.ToDictionary(pair => pair.Key, pair => (pair.Value.Name, pair.Value.IsActive)));
        if (error is not null)
        {
            return error;
        }

        foreach (var group in savedRows.GroupBy(vs => vs.ServiceId))
        {
            var rows = group.ToList();
            if (!requested.TryGetValue(group.Key, out var quantity))
            {
                db.VisitServices.RemoveRange(rows);
                continue;
            }

            rows[0].Quantity = quantity;
            db.VisitServices.RemoveRange(rows.Skip(1));
        }

        foreach (var (serviceId, quantity) in requested)
        {
            if (!savedQuantities.ContainsKey(serviceId))
            {
                db.VisitServices.Add(new VisitService
                {
                    Visit = visit,
                    ServiceId = serviceId,
                    Quantity = quantity,
                    UnitPrice = catalog[serviceId].Price
                });
            }
        }

        return null;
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

    // 1205 = nạn nhân deadlock; 2601/2627 = trùng khóa (hai cửa sổ cùng tạo hồ sơ cho một lịch hẹn, BR-03).
    private static bool IsConcurrencyConflict(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: 1205 or 2601 or 2627 })
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<VisitRecordDetail>> GetPatientClinicalHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default)
    {
        // Strict BR-13 enforcement: Receptionist has no ViewClinicalDetails permission.
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        await using var db = _dbContextFactory();
        var currentDoctorId = await ResolveCurrentDoctorIdAsync(db, cancellationToken);
        var canWrite = _authorizationService.HasPermission(ClinicPermission.WriteClinicalRecords);

        var visits = await db.Visits
            .AsNoTracking()
            .Include(v => v.Appointment).ThenInclude(a => a.Patient)
            .Include(v => v.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.Account)
            .Include(v => v.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.Specialty)
            .Include(v => v.Prescription!).ThenInclude(pr => pr.PrescriptionDetails).ThenInclude(d => d.Medicine)
            .Include(v => v.VisitServices).ThenInclude(vs => vs.Service)
            .Include(v => v.Invoice)
            .Where(v => v.Appointment.PatientId == patientId)
            .OrderByDescending(v => v.Appointment.StartTime)
            .ThenByDescending(v => v.VisitId)
            .ToListAsync(cancellationToken);

        return visits
            .Select(v => MapVisitDetail(v, v.Appointment, canWrite, currentDoctorId))
            .ToList();
    }

    public async Task<VisitRecordDetail?> GetVisitDetailAsync(
        int visitId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        await using var db = _dbContextFactory();
        var currentDoctorId = await ResolveCurrentDoctorIdAsync(db, cancellationToken);
        var canWrite = _authorizationService.HasPermission(ClinicPermission.WriteClinicalRecords);

        var visit = await db.Visits
            .AsNoTracking()
            .Include(v => v.Appointment).ThenInclude(a => a.Patient)
            .Include(v => v.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.Account)
            .Include(v => v.Appointment).ThenInclude(a => a.Doctor).ThenInclude(d => d.Specialty)
            .Include(v => v.Prescription!).ThenInclude(pr => pr.PrescriptionDetails).ThenInclude(d => d.Medicine)
            .Include(v => v.VisitServices).ThenInclude(vs => vs.Service)
            .Include(v => v.Invoice)
            .FirstOrDefaultAsync(v => v.VisitId == visitId, cancellationToken);

        return visit is null ? null : MapVisitDetail(visit, visit.Appointment, canWrite, currentDoctorId);
    }

    public async Task<IReadOnlyList<VisitAdministrativeSummary>> GetPatientAdministrativeHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        await using var db = _dbContextFactory();
        var rows = await db.Visits
            .AsNoTracking()
            .Where(v => v.Appointment.PatientId == patientId)
            .OrderByDescending(v => v.Appointment.StartTime)
            .ThenByDescending(v => v.VisitId)
            .Select(v => new VisitAdministrativeSummary(
                v.VisitId,
                DateOnly.FromDateTime(v.Appointment.StartTime),
                v.Appointment.Doctor.FullName,
                v.Appointment.Doctor.Specialty.Name,
                v.FollowUpDate))
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<IReadOnlyList<FollowUpDuePatientItem>> GetFollowUpDuePatientsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        await using var db = _dbContextFactory();
        var rows = await db.Visits
            .AsNoTracking()
            .Where(v => v.FollowUpDate.HasValue &&
                        v.FollowUpDate.Value >= fromDate &&
                        v.FollowUpDate.Value <= toDate &&
                        !v.Appointment.Patient.IsDeleted)
            .OrderBy(v => v.FollowUpDate)
            .Select(v => new FollowUpDuePatientItem(
                v.VisitId,
                v.Appointment.PatientId,
                $"BN{v.Appointment.PatientId:D4}",
                v.Appointment.Patient.FullName,
                v.Appointment.Patient.Phone,
                DateOnly.FromDateTime(v.Appointment.StartTime),
                v.Appointment.Doctor.FullName,
                v.Appointment.Doctor.Specialty.Name,
                v.FollowUpDate!.Value))
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<bool> HasClinicalDatabaseDataAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = _dbContextFactory();
            if (!await db.Database.CanConnectAsync(cancellationToken))
            {
                return false;
            }

            return await db.Appointments.AnyAsync(cancellationToken) ||
                   await db.Visits.AnyAsync(cancellationToken);
        }
        catch
        {
            return false;
        }
    }

    private async Task<Doctor?> ResolveCurrentDoctorAsync(ClinicDbContext db, CancellationToken cancellationToken)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return null;
        }

        if (session.DoctorId.HasValue)
        {
            return await db.Doctors
                .AsNoTracking()
                .Include(d => d.Account)
                .Include(d => d.Specialty)
                .FirstOrDefaultAsync(d => d.DoctorId == session.DoctorId.Value, cancellationToken);
        }

        return await db.Doctors
            .AsNoTracking()
            .Include(d => d.Account)
            .Include(d => d.Specialty)
            .FirstOrDefaultAsync(d => d.AccountId == session.AccountId, cancellationToken);
    }

    private async Task<int?> ResolveCurrentDoctorIdAsync(ClinicDbContext db, CancellationToken cancellationToken)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return null;
        }

        if (session.DoctorId.HasValue)
        {
            return session.DoctorId.Value;
        }

        return await db.Doctors
            .AsNoTracking()
            .Where(d => d.AccountId == session.AccountId)
            .Select(d => (int?)d.DoctorId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static VisitRecordDetail MapVisitDetail(
        Visit visit,
        Appointment appointment,
        bool canWrite,
        int? currentDoctorId)
    {
        var prescriptionItems = visit.Prescription?.PrescriptionDetails
            .Select(d => new VisitPrescriptionItem(
                d.Medicine.Name,
                d.Medicine.Unit,
                d.Quantity,
                d.Dosage))
            .ToList() ?? [];

        var services = visit.VisitServices
            .OrderBy(vs => vs.VisitServiceId)
            .Select(vs => new VisitServiceItem(
                vs.Service.Name,
                vs.Quantity,
                vs.UnitPrice,
                vs.ServiceId,
                VisitServiceRules.FormatServiceCode(vs.ServiceId),
                vs.Service.IsInsuranceCovered))
            .ToList();

        return new VisitRecordDetail(
            visit.VisitId,
            FormatVisitCode(visit.CreatedAt, visit.VisitId),
            appointment.AppointmentId,
            appointment.PatientId,
            FormatPatientCode(appointment.PatientId),
            appointment.Patient.FullName,
            appointment.DoctorId,
            appointment.Doctor.AccountId ?? 0,
            appointment.Doctor.FullName,
            appointment.Doctor.Specialty.Name,
            appointment.StartTime,
            appointment.Reason,
            visit.Symptoms,
            visit.Diagnosis,
            visit.Note,
            visit.FollowUpDate,
            visit.CreatedAt,
            canWrite && currentDoctorId.HasValue && appointment.DoctorId == currentDoctorId.Value,
            visit.Prescription?.PrescriptionId,
            prescriptionItems,
            services,
            visit.Invoice?.InvoiceId,
            visit.Invoice?.Status);
    }

    private static string DeriveExaminationState(Appointment appointment)
    {
        if (appointment.Status == AppointmentStatuses.Examined)
        {
            return ExaminationStates.Completed;
        }

        if (appointment.Status == AppointmentStatuses.NoShow)
        {
            return ExaminationStates.NoShow;
        }

        if (appointment.Visit is not null)
        {
            return ExaminationStates.InProgress;
        }

        return appointment.Status == AppointmentStatuses.CheckedIn
            ? ExaminationStates.Waiting
            : ExaminationStates.Scheduled;
    }

    private static int PriorityRank(string state) => state switch
    {
        ExaminationStates.InProgress => 0,
        ExaminationStates.Waiting => 1,
        ExaminationStates.Scheduled => 2,
        ExaminationStates.Completed => 3,
        ExaminationStates.NoShow => 4,
        _ => 5
    };

    private static string FormatPatientCode(int patientId) => $"BN{patientId:D4}";
    private static string FormatAppointmentCode(DateTime startTime, int appointmentId) => $"LH-{startTime:yyyyMMdd}-{appointmentId:D3}";
    private static string FormatVisitCode(DateTime createdAt, int visitId) => $"HS-{createdAt:yyyyMMdd}-{visitId:D3}";

    private static int CalculateAge(DateOnly dob, DateOnly today)
    {
        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }
}
