using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.Services.MedicalRecords;

/// <summary>
/// In-memory medical record data source enforcing the exact same RBAC and REC-01..REC-07 / BR-13 rules
/// used in Debug preview and when SQL Server has no seeded Appointment/Visit records yet.
/// </summary>
public sealed class InMemoryMedicalRecordService : IMedicalRecordService
{
    private const int DefaultDoctorId = 1;
    private const int DefaultDoctorAccountId = 2;
    private const string DefaultDoctorName = "BS. Nguyễn Văn An";
    private const string DefaultSpecialtyName = "Nội tổng quát";

    // Danh mục mẫu khớp với các dịch vụ xuất hiện trong hồ sơ mẫu; DV11 đã ngưng để xem thử luật dịch vụ ngưng sử dụng.
    private static readonly SampleCatalogService[] ServiceCatalog =
    [
        new(1, "Xét nghiệm công thức máu tổng quát", "Xét nghiệm", 150_000m, true, true),
        new(2, "Nội soi tiêu hóa trên", "Khám chuyên sâu", 350_000m, true, true),
        new(3, "Test hơi thở H. Pylori", "Xét nghiệm", 220_000m, false, true),
        new(4, "Nội soi Tai Mũi Họng", "Khám chuyên sâu", 180_000m, true, true),
        new(5, "Điện tâm đồ (ECG 12 chuyển đạo)", "Chẩn đoán hình ảnh", 120_000m, true, true),
        new(6, "Siêu âm tim Doppler màu", "Chẩn đoán hình ảnh", 300_000m, true, true),
        new(7, "Đo khúc xạ & soi đáy mắt", "Khám chuyên sâu", 150_000m, false, true),
        new(8, "Bộ xét nghiệm mỡ máu (Lipid Panel)", "Xét nghiệm", 240_000m, true, true),
        new(9, "Siêu âm ổ bụng", "Chẩn đoán hình ảnh", 200_000m, true, true),
        new(10, "Chụp X-quang ngực", "Chẩn đoán hình ảnh", 180_000m, true, true),
        new(11, "Test nhanh cúm A/B", "Xét nghiệm", 190_000m, false, false)
    ];

    private readonly ISessionContext? _sessionContext;
    private readonly IAuthorizationService? _authorizationService;
    private readonly object _sync = new();
    private readonly Dictionary<int, SamplePatient> _patients;
    private readonly List<SampleAppointment> _appointments;
    private readonly List<SampleVisit> _visits;
    private int _nextVisitId;

    public InMemoryMedicalRecordService(
        ISessionContext? sessionContext,
        IAuthorizationService? authorizationService)
    {
        _sessionContext = sessionContext;
        _authorizationService = authorizationService;
        _patients = CreateSamplePatients();
        (_appointments, _visits) = CreateSampleQueueAndHistory();
        _nextVisitId = _visits.Count == 0 ? 200 : _visits.Max(v => v.VisitId) + 1;
    }

    public bool IsMockDataSource => true;

    public Task<DoctorQueueSummary> GetDoctorQueueAsync(
        DateOnly date,
        string? statusFilter = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewOwnAppointments);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var currentDoctorId = ResolveCurrentDoctorId();
        var doctorName = ResolveCurrentDoctorName();

        lock (_sync)
        {
            var dayAppointments = _appointments
                .Where(a => a.DoctorId == currentDoctorId &&
                            DateOnly.FromDateTime(a.StartTime) == date &&
                            a.Status != AppointmentStatuses.Cancelled)
                .OrderBy(a => a.StartTime)
                .ToList();

            var mappedAll = dayAppointments.Select(a =>
            {
                var p = _patients[a.PatientId];
                var linkedVisit = _visits.FirstOrDefault(v => v.AppointmentId == a.AppointmentId);
                var priorCount = _visits.Count(v => v.PatientId == a.PatientId && v.AppointmentId != a.AppointmentId);
                var examState = DeriveExaminationState(a, linkedVisit);
                var insuranceBadge = p.InsuranceCardNumber is not null && p.InsuranceExpiryDate.HasValue && p.InsuranceExpiryDate.Value >= today
                    ? $"BHYT {p.InsuranceCoveragePercent:0.#}%"
                    : null;

                return new DoctorQueueItem(
                    a.AppointmentId,
                    $"LH-{a.StartTime:yyyyMMdd}-{a.AppointmentId:D3}",
                    linkedVisit?.VisitId,
                    p.PatientId,
                    $"BN{p.PatientId:D4}",
                    p.FullName,
                    CalculateAge(p.DateOfBirth, today),
                    p.Gender,
                    p.Phone,
                    p.TierName,
                    p.TierDiscountPercent,
                    insuranceBadge,
                    priorCount > 0,
                    a.Reason.Contains("tái khám", StringComparison.OrdinalIgnoreCase),
                    p.Allergies.Count > 0,
                    string.Join(", ", p.Allergies.Select(al => al.ActiveIngredient)),
                    a.DoctorId,
                    doctorName,
                    a.SpecialtyName,
                    a.StartTime,
                    a.EndTime,
                    a.Reason,
                    a.Status,
                    examState,
                    linkedVisit is not null);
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

            return Task.FromResult(new DoctorQueueSummary(
                date,
                currentDoctorId,
                doctorName,
                DefaultSpecialtyName,
                totalCount,
                waitingCount,
                inProgressCount,
                completedCount,
                noShowCount,
                ordered));
        }
    }

    public Task<ExaminationSessionDetail?> GetExaminationSessionAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var currentDoctorId = ResolveCurrentDoctorId();
        var canWrite = _authorizationService is null ||
                       _authorizationService.HasPermission(ClinicPermission.WriteClinicalRecords);

        lock (_sync)
        {
            var appointment = _appointments.FirstOrDefault(a => a.AppointmentId == appointmentId);
            if (appointment is null || !_patients.TryGetValue(appointment.PatientId, out var p))
            {
                return Task.FromResult<ExaminationSessionDetail?>(null);
            }

            var currentVisit = _visits.FirstOrDefault(v => v.AppointmentId == appointment.AppointmentId);
            var pastVisits = _visits
                .Where(v => v.PatientId == p.PatientId && v.AppointmentId != appointment.AppointmentId)
                .OrderByDescending(v => v.VisitDateTime)
                .ThenByDescending(v => v.VisitId)
                .Select(v => MapVisitDetail(v, p, canWrite, currentDoctorId))
                .ToList();

            var detail = new ExaminationSessionDetail(
                appointment.AppointmentId,
                $"LH-{appointment.StartTime:yyyyMMdd}-{appointment.AppointmentId:D3}",
                p.PatientId,
                $"BN{p.PatientId:D4}",
                p.FullName,
                p.DateOfBirth,
                CalculateAge(p.DateOfBirth, today),
                p.Gender,
                p.Phone,
                p.Address,
                p.TierName,
                p.TierDiscountPercent,
                p.InsuranceCardNumber,
                p.InsuranceCoveragePercent,
                p.InsuranceExpiryDate,
                p.InsuranceCardNumber is not null && p.InsuranceExpiryDate.HasValue && p.InsuranceExpiryDate.Value >= today,
                p.Allergies.ToList(),
                appointment.DoctorId,
                appointment.DoctorAccountId,
                appointment.DoctorName,
                appointment.SpecialtyName,
                appointment.StartTime,
                appointment.EndTime,
                appointment.Reason,
                appointment.Status,
                canWrite && appointment.DoctorId == currentDoctorId,
                currentVisit is null ? null : MapVisitDetail(currentVisit, p, canWrite, currentDoctorId),
                pastVisits);

            return Task.FromResult<ExaminationSessionDetail?>(detail);
        }
    }

    public Task<IReadOnlyList<OrderableServiceItem>> GetOrderableServicesAsync(
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        IReadOnlyList<OrderableServiceItem> result = ServiceCatalog
            .Where(s => s.IsActive)
            .OrderBy(s => s.Category, StringComparer.CurrentCulture)
            .ThenBy(s => s.Name, StringComparer.CurrentCulture)
            .Select(s => new OrderableServiceItem(
                s.ServiceId,
                VisitServiceRules.FormatServiceCode(s.ServiceId),
                s.Name,
                s.Category,
                s.Price,
                s.IsInsuranceCovered))
            .ToList();
        return Task.FromResult(result);
    }

    public Task<SaveVisitResult> SaveVisitAsync(
        SaveVisitRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.WriteClinicalRecords);
        ArgumentNullException.ThrowIfNull(request);

        var symptoms = request.Symptoms?.Trim() ?? string.Empty;
        var diagnosis = request.Diagnosis?.Trim() ?? string.Empty;
        var note = request.Note?.Trim() ?? string.Empty;

        if (symptoms.Length == 0)
        {
            return Task.FromResult(SaveVisitResult.Failure("Vui lòng nhập triệu chứng lâm sàng của bệnh nhân."));
        }

        if (diagnosis.Length == 0)
        {
            return Task.FromResult(SaveVisitResult.Failure("Vui lòng nhập chẩn đoán xác định bệnh."));
        }

        Dictionary<int, int>? requestedServices = null;
        if (request.Services is not null)
        {
            var mergeError = VisitServiceRules.TryMerge(request.Services, out requestedServices);
            if (mergeError is not null)
            {
                return Task.FromResult(SaveVisitResult.Failure(mergeError));
            }
        }

        var currentDoctorId = ResolveCurrentDoctorId();
        lock (_sync)
        {
            var appointment = _appointments.FirstOrDefault(a => a.AppointmentId == request.AppointmentId);
            if (appointment is null)
            {
                // Allow editing an existing standalone past visit owned by this doctor (REC-03)
                if (request.VisitId.HasValue)
                {
                    var standalone = _visits.FirstOrDefault(v => v.VisitId == request.VisitId.Value);
                    if (standalone is null)
                    {
                        return Task.FromResult(SaveVisitResult.Failure("Không tìm thấy hồ sơ bệnh án cần cập nhật."));
                    }

                    if (standalone.DoctorId != currentDoctorId)
                    {
                        return Task.FromResult(SaveVisitResult.Failure("Bạn chỉ được chỉnh sửa hồ sơ bệnh án do chính mình lập (REC-03)."));
                    }

                    var standaloneDate = DateOnly.FromDateTime(standalone.VisitDateTime);
                    if (request.FollowUpDate.HasValue && request.FollowUpDate.Value < standaloneDate)
                    {
                        return Task.FromResult(SaveVisitResult.Failure("Ngày tái khám dự kiến không được nhỏ hơn ngày khám."));
                    }

                    var standaloneServiceError = TryBuildServices(standalone, requestedServices, out var standaloneServices);
                    if (standaloneServiceError is not null)
                    {
                        return Task.FromResult(SaveVisitResult.Failure(standaloneServiceError));
                    }

                    standalone.Services = standaloneServices;
                    standalone.Symptoms = symptoms;
                    standalone.Diagnosis = diagnosis;
                    standalone.Note = note;
                    standalone.FollowUpDate = request.FollowUpDate;
                    return Task.FromResult(SaveVisitResult.Success(
                        $"Đã cập nhật hồ sơ bệnh án (HS-{standalone.CreatedAt:yyyyMMdd}-{standalone.VisitId:D3}).",
                        standalone.VisitId));
                }

                return Task.FromResult(SaveVisitResult.Failure("Không tìm thấy lịch hẹn tương ứng để lập hồ sơ bệnh án."));
            }

            if (appointment.DoctorId != currentDoctorId)
            {
                return Task.FromResult(SaveVisitResult.Failure("Bạn chỉ được lập hoặc chỉnh sửa hồ sơ bệnh án do chính mình phụ trách (REC-03)."));
            }

            if (appointment.Status is AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow)
            {
                return Task.FromResult(SaveVisitResult.Failure("Không thể lập hồ sơ bệnh án cho lịch hẹn đã hủy hoặc vắng mặt."));
            }

            var visitDate = DateOnly.FromDateTime(appointment.StartTime);
            if (request.FollowUpDate.HasValue && request.FollowUpDate.Value < visitDate)
            {
                return Task.FromResult(SaveVisitResult.Failure("Ngày tái khám dự kiến không được nhỏ hơn ngày khám."));
            }

            var existing = _visits.FirstOrDefault(v => v.AppointmentId == appointment.AppointmentId);
            var serviceError = TryBuildServices(existing, requestedServices, out var services);
            if (serviceError is not null)
            {
                return Task.FromResult(SaveVisitResult.Failure(serviceError));
            }

            if (existing is null)
            {
                existing = new SampleVisit
                {
                    VisitId = _nextVisitId++,
                    AppointmentId = appointment.AppointmentId,
                    PatientId = appointment.PatientId,
                    DoctorId = appointment.DoctorId,
                    DoctorAccountId = appointment.DoctorAccountId,
                    DoctorName = appointment.DoctorName,
                    SpecialtyName = appointment.SpecialtyName,
                    VisitDateTime = appointment.StartTime,
                    AppointmentReason = appointment.Reason,
                    Symptoms = symptoms,
                    Diagnosis = diagnosis,
                    Note = note,
                    FollowUpDate = request.FollowUpDate,
                    CreatedAt = DateTime.Now,
                    PrescriptionItems = [],
                    Services = services,
                    InvoiceStatus = "Unpaid"
                };
                _visits.Add(existing);
            }
            else
            {
                existing.Symptoms = symptoms;
                existing.Diagnosis = diagnosis;
                existing.Note = note;
                existing.FollowUpDate = request.FollowUpDate;
                existing.Services = services;
            }

            if (request.CompleteExamination)
            {
                appointment.Status = AppointmentStatuses.Examined;
            }
            else if (appointment.Status == AppointmentStatuses.Scheduled)
            {
                appointment.Status = AppointmentStatuses.CheckedIn;
            }

            var msg = request.CompleteExamination
                ? $"Đã lưu hồ sơ bệnh án (HS-{existing.CreatedAt:yyyyMMdd}-{existing.VisitId:D3}) và hoàn tất lượt khám."
                : $"Đã lưu tạm hồ sơ bệnh án (HS-{existing.CreatedAt:yyyyMMdd}-{existing.VisitId:D3}).";

            return Task.FromResult(SaveVisitResult.Success(msg, existing.VisitId));
        }
    }

    public Task<IReadOnlyList<VisitRecordDetail>> GetPatientClinicalHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        var currentDoctorId = ResolveCurrentDoctorId();
        var canWrite = _authorizationService is null ||
                       _authorizationService.HasPermission(ClinicPermission.WriteClinicalRecords);

        lock (_sync)
        {
            if (!_patients.TryGetValue(patientId, out var p))
            {
                return Task.FromResult<IReadOnlyList<VisitRecordDetail>>([]);
            }

            IReadOnlyList<VisitRecordDetail> result = _visits
                .Where(v => v.PatientId == patientId)
                .OrderByDescending(v => v.VisitDateTime)
                .ThenByDescending(v => v.VisitId)
                .Select(v => MapVisitDetail(v, p, canWrite, currentDoctorId))
                .ToList();

            return Task.FromResult(result);
        }
    }

    public Task<VisitRecordDetail?> GetVisitDetailAsync(
        int visitId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        var currentDoctorId = ResolveCurrentDoctorId();
        var canWrite = _authorizationService is null ||
                       _authorizationService.HasPermission(ClinicPermission.WriteClinicalRecords);

        lock (_sync)
        {
            var visit = _visits.FirstOrDefault(v => v.VisitId == visitId);
            if (visit is null || !_patients.TryGetValue(visit.PatientId, out var p))
            {
                return Task.FromResult<VisitRecordDetail?>(null);
            }

            return Task.FromResult<VisitRecordDetail?>(MapVisitDetail(visit, p, canWrite, currentDoctorId));
        }
    }

    public Task<IReadOnlyList<VisitAdministrativeSummary>> GetPatientAdministrativeHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        lock (_sync)
        {
            IReadOnlyList<VisitAdministrativeSummary> result = _visits
                .Where(v => v.PatientId == patientId)
                .OrderByDescending(v => v.VisitDateTime)
                .ThenByDescending(v => v.VisitId)
                .Select(v => new VisitAdministrativeSummary(
                    v.VisitId,
                    DateOnly.FromDateTime(v.VisitDateTime),
                    v.DoctorName,
                    v.SpecialtyName,
                    v.FollowUpDate))
                .ToList();

            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<FollowUpDuePatientItem>> GetFollowUpDuePatientsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        lock (_sync)
        {
            IReadOnlyList<FollowUpDuePatientItem> result = _visits
                .Where(v => v.FollowUpDate.HasValue &&
                            v.FollowUpDate.Value >= fromDate &&
                            v.FollowUpDate.Value <= toDate &&
                            _patients.ContainsKey(v.PatientId))
                .OrderBy(v => v.FollowUpDate)
                .Select(v =>
                {
                    var p = _patients[v.PatientId];
                    return new FollowUpDuePatientItem(
                        v.VisitId,
                        p.PatientId,
                        $"BN{p.PatientId:D4}",
                        p.FullName,
                        p.Phone,
                        DateOnly.FromDateTime(v.VisitDateTime),
                        v.DoctorName,
                        v.SpecialtyName,
                        v.FollowUpDate!.Value);
                })
                .ToList();

            return Task.FromResult(result);
        }
    }

    // Cùng luật với bản EF Core: dòng mới lấy giá danh mục, dòng đã có giữ giá cũ. Null = giữ nguyên danh sách.
    private static string? TryBuildServices(
        SampleVisit? visit,
        IReadOnlyDictionary<int, int>? requested,
        out List<VisitServiceItem> services)
    {
        services = visit?.Services ?? [];
        var saved = services.ToDictionary(s => s.ServiceId);
        var savedQuantities = saved.ToDictionary(pair => pair.Key, pair => pair.Value.Quantity);
        if (requested is null || VisitServiceRules.IsSame(savedQuantities, requested))
        {
            return null;
        }

        var error = VisitServiceRules.ValidateChange(
            savedQuantities,
            requested,
            VisitServiceRules.IsPaidInvoice(visit?.InvoiceStatus),
            ServiceCatalog.ToDictionary(s => s.ServiceId, s => (s.Name, s.IsActive)));
        if (error is not null)
        {
            return error;
        }

        services =
        [
            .. services
                .Where(s => requested.ContainsKey(s.ServiceId))
                .Select(s => s with { Quantity = requested[s.ServiceId] }),
            .. requested
                .Where(pair => !saved.ContainsKey(pair.Key))
                .Select(pair => SampleService(pair.Key, pair.Value))
        ];
        return null;
    }

    private static VisitServiceItem SampleService(int serviceId, int quantity = 1)
    {
        var service = ServiceCatalog.Single(s => s.ServiceId == serviceId);
        return new VisitServiceItem(
            service.Name,
            quantity,
            service.Price,
            service.ServiceId,
            VisitServiceRules.FormatServiceCode(service.ServiceId),
            service.IsInsuranceCovered);
    }

    private int ResolveCurrentDoctorId() => _sessionContext?.CurrentSession?.DoctorId ?? DefaultDoctorId;

    private string ResolveCurrentDoctorName()
    {
        var fullName = _sessionContext?.CurrentSession?.FullName;
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Contains("Xem thử", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultDoctorName;
        }

        return fullName.StartsWith("BS.", StringComparison.OrdinalIgnoreCase) ||
               fullName.StartsWith("Bác sĩ", StringComparison.OrdinalIgnoreCase)
            ? fullName
            : $"BS. {fullName}";
    }

    private static VisitRecordDetail MapVisitDetail(
        SampleVisit v,
        SamplePatient p,
        bool canWrite,
        int currentDoctorId) => new(
        v.VisitId,
        $"HS-{v.CreatedAt:yyyyMMdd}-{v.VisitId:D3}",
        v.AppointmentId,
        p.PatientId,
        $"BN{p.PatientId:D4}",
        p.FullName,
        v.DoctorId,
        v.DoctorAccountId,
        v.DoctorName,
        v.SpecialtyName,
        v.VisitDateTime,
        v.AppointmentReason,
        v.Symptoms,
        v.Diagnosis,
        v.Note,
        v.FollowUpDate,
        v.CreatedAt,
        canWrite && v.DoctorId == currentDoctorId,
        v.PrescriptionId,
        v.PrescriptionItems,
        v.Services,
        v.InvoiceId,
        v.InvoiceStatus);

    private static string DeriveExaminationState(SampleAppointment appointment, SampleVisit? visit)
    {
        if (appointment.Status == AppointmentStatuses.Examined)
        {
            return ExaminationStates.Completed;
        }

        if (appointment.Status == AppointmentStatuses.NoShow)
        {
            return ExaminationStates.NoShow;
        }

        if (visit is not null)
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

    private static int CalculateAge(DateOnly dob, DateOnly today)
    {
        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }

    private static Dictionary<int, SamplePatient> CreateSamplePatients()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var nextYear = today.AddMonths(10);
        var expired = today.AddMonths(-2);

        var list = new[]
        {
            new SamplePatient(1, "Nguyễn Minh Quân", new DateOnly(1992, 5, 14), "Nam", "0912345678",
                "128 Nguyễn Thị Minh Khai, Quận 3, TP.HCM", "VIP", 5m, "DN4791234567890", 80m, nextYear,
                [new("Penicillin", "Nổi mẩn đỏ nhẹ, nhóm Beta-lactam"), new("NSAID (Aspirin, Ibuprofen)", "Đau thượng vị nhẹ")]),
            new SamplePatient(2, "Trần Thị Thu Hà", new DateOnly(1987, 11, 22), "Nữ", "0987654321",
                "45 Võ Văn Ngân, TP. Thủ Đức, TP.HCM", "VVIP", 10m, "GD4799876543210", 100m, nextYear, []),
            new SamplePatient(3, "Lê Hoàng Phúc", new DateOnly(2001, 3, 8), "Nam", "0903112233",
                "19 Lý Thường Kiệt, Quận 10, TP.HCM", "Thường", 0m, null, null, null, []),
            new SamplePatient(4, "Phạm Ngọc Mai", new DateOnly(1995, 8, 30), "Nữ", "0934556677",
                "72 Phan Xích Long, Phú Nhuận, TP.HCM", "VIP", 5m, "HS4790011223344", 80m, expired,
                [new("Aspirin", "Khó thở nhẹ, co thắt phế quản")]),
            new SamplePatient(5, "Võ Thanh Tùng", new DateOnly(1979, 1, 19), "Nam", "0978223344",
                "310 Cách Mạng Tháng 8, Quận 3, TP.HCM", "Thường", 0m, "TE1795566778899", 50m, nextYear, []),
            new SamplePatient(6, "Đỗ Khánh Linh", new DateOnly(2004, 9, 12), "Nữ", "0909887766",
                "14 Nguyễn Huệ, Quận 1, TP.HCM", "Thường", 0m, null, null, null, []),
            new SamplePatient(7, "Bùi Quốc Bảo", new DateOnly(1983, 6, 4), "Nam", "0918776655",
                "88 Hoàng Diệu 2, TP. Thủ Đức, TP.HCM", "VIP", 5m, "DN4793344556677", 80m, nextYear,
                [new("Amoxicillin", "Ngứa da, nổi ban nhẹ")]),
            new SamplePatient(8, "Hoàng Mỹ Duyên", new DateOnly(1998, 12, 2), "Nữ", "0961239876",
                "52 Lê Văn Sỹ, Tân Bình, TP.HCM", "Thường", 0m, null, null, null, []),
            new SamplePatient(9, "Đặng Gia Huy", new DateOnly(1990, 4, 27), "Nam", "0932119988",
                "205 Điện Biên Phủ, Bình Thạnh, TP.HCM", "VVIP", 10m, "CC1798899001122", 100m, nextYear, []),
            new SamplePatient(10, "Lý Thanh Thảo", new DateOnly(2002, 7, 15), "Nữ", "0945667788",
                "99 Pasteur, Quận 1, TP.HCM", "Thường", 0m, null, null, null,
                [new("Ibuprofen", "Đau dạ dày")])
        };

        return list.ToDictionary(p => p.PatientId);
    }

    private static (List<SampleAppointment>, List<SampleVisit>) CreateSampleQueueAndHistory()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var todayDt = DateTime.Today;

        var appointments = new List<SampleAppointment>
        {
            // Today's queue for BS. Nguyễn Văn An (DoctorId = 1)
            new()
            {
                AppointmentId = 501, PatientId = 1, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(8).AddMinutes(0), EndTime = todayDt.AddHours(8).AddMinutes(20),
                Reason = "Đau thượng vị, ợ chua kéo dài — tái khám định kỳ",
                Status = AppointmentStatuses.CheckedIn
            },
            new()
            {
                AppointmentId = 502, PatientId = 5, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(8).AddMinutes(30), EndTime = todayDt.AddHours(8).AddMinutes(50),
                Reason = "Khám đau dạ dày âm ỉ sau ăn, đầy hơi",
                Status = AppointmentStatuses.CheckedIn
            },
            new()
            {
                AppointmentId = 503, PatientId = 7, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(9).AddMinutes(0), EndTime = todayDt.AddHours(9).AddMinutes(30),
                Reason = "Tái khám theo dõi huyết áp và mỡ máu",
                Status = AppointmentStatuses.CheckedIn
            },
            new()
            {
                AppointmentId = 504, PatientId = 3, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(9).AddMinutes(30), EndTime = todayDt.AddHours(9).AddMinutes(50),
                Reason = "Sốt nhẹ, mệt mỏi, đau đầu 2 ngày gần đây",
                Status = AppointmentStatuses.CheckedIn
            },
            new()
            {
                AppointmentId = 505, PatientId = 2, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(7).AddMinutes(30), EndTime = todayDt.AddHours(7).AddMinutes(50),
                Reason = "Khám tổng quát định kỳ & đánh giá giấc ngủ",
                Status = AppointmentStatuses.Examined
            },
            new()
            {
                AppointmentId = 506, PatientId = 8, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(7).AddMinutes(50), EndTime = todayDt.AddHours(8).AddMinutes(10),
                Reason = "Ho khan về đêm, rát họng nhẹ",
                Status = AppointmentStatuses.Examined
            },
            new()
            {
                AppointmentId = 507, PatientId = 6, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                StartTime = todayDt.AddHours(10).AddMinutes(0), EndTime = todayDt.AddHours(10).AddMinutes(20),
                Reason = "Khám sức khỏe tổng quát đầu kỳ",
                Status = AppointmentStatuses.NoShow
            }
        };

        var visits = new List<SampleVisit>
        {
            // Draft in-progress visit for BN0001 today (AppointmentId = 501)
            new()
            {
                VisitId = 101, AppointmentId = 501, PatientId = 1, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                VisitDateTime = todayDt.AddHours(8),
                AppointmentReason = "Đau thượng vị, ợ chua kéo dài — tái khám định kỳ",
                Symptoms = "Bệnh nhân đau âm ỉ vùng thượng vị trước ăn, ợ chua về đêm 3 ngày gần đây. Không nôn ói, không sốt. Bụng mềm, ấn đau nhẹ thượng vị.",
                Diagnosis = "Viêm dạ dày – thực quản trào ngược (GERD) mức độ nhẹ",
                Note = "Ăn đúng bữa, chia nhỏ bữa ăn, kiêng đồ chua cay, cà phê và rượu bia. Không nằm ngay sau ăn 2 giờ. Tái khám sau 5 ngày để đánh giá đáp ứng thuốc.",
                FollowUpDate = today.AddDays(5),
                CreatedAt = todayDt.AddHours(8).AddMinutes(10),
                PrescriptionId = 301,
                PrescriptionItems =
                [
                    new("Esomeprazole 40mg", "Viên", 14, "Uống 1 viên trước ăn sáng 30 phút"),
                    new("Gaviscon hỗn dịch", "Gói", 14, "Uống 1 gói sau ăn tối và trước khi ngủ")
                ],
                Services = [SampleService(2)],
                InvoiceId = 1, InvoiceStatus = "Unpaid"
            },
            // Past visits for BN0001 (includes visits by OTHER doctors to demonstrate REC-03 ownership lock!)
            new()
            {
                VisitId = 96, AppointmentId = 401, PatientId = 1, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                VisitDateTime = todayDt.AddDays(-35).AddHours(9),
                AppointmentReason = "Đau thượng vị, khó tiêu",
                Symptoms = "Đầy bụng sau ăn, ợ hơi, đau âm ỉ vùng thượng vị 1 tuần. Khám bụng mềm, ấn tức nhẹ thượng vị.",
                Diagnosis = "Viêm niêm mạc dạ dày cấp",
                Note = "Điều chỉnh chế độ ăn mềm, tránh NSAID do tiền sử dị ứng. Hẹn tái khám sau 1 tháng.",
                FollowUpDate = today,
                CreatedAt = todayDt.AddDays(-35).AddHours(9).AddMinutes(15),
                PrescriptionId = 290,
                PrescriptionItems =
                [
                    new("Omeprazole 20mg", "Viên", 28, "Sáng 1 viên, tối 1 viên trước ăn"),
                    new("Phosphalugel", "Gói", 20, "Uống 1 gói khi đau thượng vị")
                ],
                Services = [SampleService(3)],
                InvoiceId = 80, InvoiceStatus = "Paid"
            },
            new()
            {
                VisitId = 82, AppointmentId = 350, PatientId = 1, DoctorId = 5, DoctorAccountId = 15,
                DoctorName = "BS. Trần Minh Châu", SpecialtyName = "Tai Mũi Họng",
                VisitDateTime = todayDt.AddDays(-94).AddHours(10),
                AppointmentReason = "Nghẹt mũi, hắt hơi khi thay đổi thời tiết",
                Symptoms = "Chảy mũi trong, hắt hơi từng tràng vào sáng sớm, ngứa mũi. Niêm mạc mũi phù nề nhợt.",
                Diagnosis = "Viêm mũi dị ứng theo mùa",
                Note = "Rửa mũi nước muối sinh lý hằng ngày, đeo khẩu trang khi ra ngoài. Không dùng nhóm Beta-lactam (dị ứng Penicillin).",
                FollowUpDate = null,
                CreatedAt = todayDt.AddDays(-94).AddHours(10).AddMinutes(20),
                PrescriptionId = 245,
                PrescriptionItems =
                [
                    new("Fexofenadine 180mg", "Viên", 10, "Uống 1 viên/ngày sau ăn tối"),
                    new("Xịt mũi Fluticasone", "Lọ", 1, "Xịt 1 nhát mỗi bên mũi buổi sáng")
                ],
                Services = [SampleService(4)],
                InvoiceId = 62, InvoiceStatus = "Paid"
            },
            new()
            {
                VisitId = 65, AppointmentId = 301, PatientId = 1, DoctorId = 2, DoctorAccountId = 12,
                DoctorName = "BS. Lê Quốc Khánh", SpecialtyName = "Tim mạch",
                VisitDateTime = todayDt.AddDays(-180).AddHours(8).AddMinutes(30),
                AppointmentReason = "Hồi hộp nhẹ khi làm việc căng thẳng",
                Symptoms = "Hồi hộp thoáng qua, không đau ngực, không khó thở. Mạch 84 l/p đều, HA 120/75 mmHg, ECG nhịp xoang đều.",
                Diagnosis = "Nhịp nhanh xoang sinh lý do căng thẳng",
                Note = "Ngủ đủ 7–8 giờ/ngày, hạn chế caffeine, vận động nhẹ 30 phút mỗi ngày.",
                FollowUpDate = today.AddDays(-166),
                CreatedAt = todayDt.AddDays(-180).AddHours(8).AddMinutes(50),
                PrescriptionId = null,
                PrescriptionItems = [],
                Services = [SampleService(5)],
                InvoiceId = 41, InvoiceStatus = "Paid"
            },

            // Completed today visits for BS. Nguyễn Văn An (BN0002 & BN0008)
            new()
            {
                VisitId = 102, AppointmentId = 505, PatientId = 2, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                VisitDateTime = todayDt.AddHours(7).AddMinutes(30),
                AppointmentReason = "Khám tổng quát định kỳ & đánh giá giấc ngủ",
                Symptoms = "Khó vào giấc 2 tuần gần đây, mệt nhẹ buổi sáng. HA 118/72 mmHg, tim phổi bình thường.",
                Diagnosis = "Rối loạn giấc ngủ nhẹ không thực tổn",
                Note = "Tránh thiết bị điện tử trước khi ngủ 1 giờ, duy trì giờ ngủ cố định. Tái khám đánh giá lại sau 3 ngày.",
                FollowUpDate = today.AddDays(3),
                CreatedAt = todayDt.AddHours(7).AddMinutes(48),
                PrescriptionId = 302,
                PrescriptionItems = [new("Magne B6", "Viên", 20, "Uống 1 viên sáng, 1 viên chiều sau ăn")],
                Services = [SampleService(1), SampleService(11, 2)],
                InvoiceId = 2, InvoiceStatus = "Unpaid"
            },
            new()
            {
                VisitId = 89, AppointmentId = 410, PatientId = 2, DoctorId = 2, DoctorAccountId = 12,
                DoctorName = "BS. Lê Quốc Khánh", SpecialtyName = "Tim mạch",
                VisitDateTime = todayDt.AddDays(-28).AddHours(9),
                AppointmentReason = "Kiểm tra huyết áp định kỳ",
                Symptoms = "Không đau đầu, không chóng mặt. HA 122/78 mmHg, nhịp tim 74 l/p đều.",
                Diagnosis = "Theo dõi tiền tăng huyết áp — ổn định",
                Note = "Tiếp tục chế độ ăn nhạt, tập thể dục đều đặn.",
                FollowUpDate = today,
                CreatedAt = todayDt.AddDays(-28).AddHours(9).AddMinutes(20),
                PrescriptionId = null,
                PrescriptionItems = [],
                Services = [SampleService(6)],
                InvoiceId = 71, InvoiceStatus = "Paid"
            },
            new()
            {
                VisitId = 87, AppointmentId = 506, PatientId = 8, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                VisitDateTime = todayDt.AddHours(7).AddMinutes(50),
                AppointmentReason = "Ho khan về đêm, rát họng nhẹ",
                Symptoms = "Ho khan từng cơn về đêm 4 ngày, họng đỏ nhẹ, không sốt, phổi trong không rale.",
                Diagnosis = "Viêm họng cấp do kích ứng thời tiết",
                Note = "Súc họng nước muối ấm sáng tối, uống đủ nước ấm, tránh nước đá.",
                FollowUpDate = null,
                CreatedAt = todayDt.AddHours(8).AddMinutes(5),
                PrescriptionId = 303,
                PrescriptionItems =
                [
                    new("Acetylcysteine 200mg", "Gói", 10, "Pha nước ấm uống 1 gói x 2 lần/ngày"),
                    new("Viên ngậm thảo dược", "Viên", 12, "Ngậm khi rát họng, tối đa 4 viên/ngày")
                ],
                Services = [],
                InvoiceId = 4, InvoiceStatus = "Paid"
            },

            // Additional historical visits aligned with InMemoryPatientService IDs (for Admin clinical lookup!)
            new()
            {
                VisitId = 103, AppointmentId = 420, PatientId = 4, DoctorId = 4, DoctorAccountId = 14,
                DoctorName = "BS. Võ Hoàng Nam", SpecialtyName = "Mắt",
                VisitDateTime = todayDt.AddDays(-14).AddHours(10),
                AppointmentReason = "Khô mắt, mỏi mắt khi làm việc máy tính",
                Symptoms = "Cộm xốn hai mắt chiều tối, giảm tiết phim nước mắt, giác mạc trong.",
                Diagnosis = "Hội chứng khô mắt mức độ trung bình",
                Note = "Nhỏ nước mắt nhân tạo 4–6 lần/ngày, áp dụng quy tắc 20-20-20. Tái khám sau 14 ngày.",
                FollowUpDate = today,
                CreatedAt = todayDt.AddDays(-14).AddHours(10).AddMinutes(20),
                PrescriptionId = 304,
                PrescriptionItems = [new("Natri Hyaluronate 0.1% (Nhỏ mắt)", "Lọ", 2, "Nhỏ 1 giọt mỗi mắt x 4 lần/ngày")],
                Services = [SampleService(7)],
                InvoiceId = 75, InvoiceStatus = "Paid"
            },
            new()
            {
                VisitId = 91, AppointmentId = 415, PatientId = 5, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                VisitDateTime = todayDt.AddDays(-22).AddHours(14),
                AppointmentReason = "Đầy hơi, ăn chậm tiêu",
                Symptoms = "Nặng bụng sau bữa ăn nhiều dầu mỡ, không sốt, không vàng da.",
                Diagnosis = "Rối loạn tiêu hóa chức năng",
                Note = "Ăn chín uống sôi, bổ sung chất xơ hòa tan, hẹn kiểm tra lại sau 6 tuần nếu còn triệu chứng.",
                FollowUpDate = today.AddDays(18),
                CreatedAt = todayDt.AddDays(-22).AddHours(14).AddMinutes(25),
                PrescriptionId = 295,
                PrescriptionItems = [new("Domperidone 10mg", "Viên", 14, "Uống 1 viên trước ăn 15 phút")],
                Services = [],
                InvoiceId = 68, InvoiceStatus = "Paid"
            },
            new()
            {
                VisitId = 98, AppointmentId = 418, PatientId = 7, DoctorId = 1, DoctorAccountId = 2,
                DoctorName = DefaultDoctorName, SpecialtyName = DefaultSpecialtyName,
                VisitDateTime = todayDt.AddDays(-10).AddHours(8).AddMinutes(30),
                AppointmentReason = "Khám định kỳ tăng huyết áp & mỡ máu",
                Symptoms = "Bệnh nhân tỉnh, không chóng mặt. HA 135/85 mmHg, LDL-C tăng nhẹ.",
                Diagnosis = "Tăng huyết áp nguyên phát độ I — Rối loạn lipid máu nhẹ",
                Note = "Duy trì thuốc hạ áp đều đặn mỗi sáng, đo huyết áp tại nhà. Tái khám sau 12 ngày.",
                FollowUpDate = today.AddDays(2),
                CreatedAt = todayDt.AddDays(-10).AddHours(8).AddMinutes(55),
                PrescriptionId = 299,
                PrescriptionItems =
                [
                    new("Amlodipine 5mg", "Viên", 14, "Uống 1 viên buổi sáng sau ăn"),
                    new("Atorvastatin 10mg", "Viên", 14, "Uống 1 viên buổi tối trước khi ngủ")
                ],
                Services = [SampleService(8)],
                InvoiceId = 73, InvoiceStatus = "Paid"
            },
            new()
            {
                VisitId = 95, AppointmentId = 416, PatientId = 9, DoctorId = 2, DoctorAccountId = 12,
                DoctorName = "BS. Lê Quốc Khánh", SpecialtyName = "Tim mạch",
                VisitDateTime = todayDt.AddDays(-18).AddHours(15),
                AppointmentReason = "Tái khám tim mạch định kỳ",
                Symptoms = "Sinh hiệu ổn định, HA 120/76 mmHg, không đau ngực gắng sức.",
                Diagnosis = "Sức khỏe tim mạch ổn định — theo dõi định kỳ",
                Note = "Tiếp tục chế độ vận động aerobic 150 phút/tuần.",
                FollowUpDate = today.AddDays(24),
                CreatedAt = todayDt.AddDays(-18).AddHours(15).AddMinutes(20),
                PrescriptionId = null,
                PrescriptionItems = [],
                Services = [SampleService(5)],
                InvoiceId = 70, InvoiceStatus = "Paid"
            }
        };

        return (appointments, visits);
    }

    private sealed record SampleCatalogService(
        int ServiceId,
        string Name,
        string Category,
        decimal Price,
        bool IsInsuranceCovered,
        bool IsActive);

    private sealed record SamplePatient(
        int PatientId,
        string FullName,
        DateOnly DateOfBirth,
        string Gender,
        string Phone,
        string Address,
        string TierName,
        decimal TierDiscountPercent,
        string? InsuranceCardNumber,
        decimal? InsuranceCoveragePercent,
        DateOnly? InsuranceExpiryDate,
        List<PatientAllergyInput> Allergies);

    private sealed class SampleAppointment
    {
        public int AppointmentId { get; init; }
        public int PatientId { get; init; }
        public int DoctorId { get; init; }
        public int DoctorAccountId { get; init; }
        public string DoctorName { get; init; } = string.Empty;
        public string SpecialtyName { get; init; } = string.Empty;
        public DateTime StartTime { get; init; }
        public DateTime EndTime { get; init; }
        public string Reason { get; init; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }

    private sealed class SampleVisit
    {
        public int VisitId { get; init; }
        public int AppointmentId { get; init; }
        public int PatientId { get; init; }
        public int DoctorId { get; init; }
        public int DoctorAccountId { get; init; }
        public string DoctorName { get; init; } = string.Empty;
        public string SpecialtyName { get; init; } = string.Empty;
        public DateTime VisitDateTime { get; init; }
        public string AppointmentReason { get; init; } = string.Empty;
        public string Symptoms { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public DateOnly? FollowUpDate { get; set; }
        public DateTime CreatedAt { get; init; }
        public int? PrescriptionId { get; init; }
        public List<VisitPrescriptionItem> PrescriptionItems { get; init; } = [];
        public List<VisitServiceItem> Services { get; set; } = [];
        public int? InvoiceId { get; init; }
        public string? InvoiceStatus { get; init; }
    }
}
