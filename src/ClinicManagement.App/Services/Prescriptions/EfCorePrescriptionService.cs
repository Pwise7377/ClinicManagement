using System.Data;
using System.Data.Common;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Patients;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Prescriptions;

/// <summary>
/// EF Core SQL Server implementation of <see cref="IPrescriptionService"/>.
/// Enforces service-layer RBAC (<see cref="ClinicPermission"/>), doctor ownership (REC-03),
/// paid-invoice lock (BR-09), deterministic allergy checks against PatientAllergy (RX-06),
/// stock cap validation (RX-02), atomic stock deduction in a Serializable transaction (RX-03, BR-05),
/// and unpaid invoice MedicineTotal synchronization (RX-05).
/// </summary>
public sealed class EfCorePrescriptionService : IPrescriptionService
{
    private const int MaxDosageLength = 200;

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly ISessionContext _sessionContext;
    private readonly IAuthorizationService _authorizationService;

    public EfCorePrescriptionService(
        Func<ClinicDbContext> dbContextFactory,
        ISessionContext sessionContext,
        IAuthorizationService authorizationService)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
        _authorizationService = authorizationService ?? throw new ArgumentNullException(nameof(authorizationService));
    }

    public bool IsMockDataSource => false;

    /// <summary>
    /// Checks whether SQL Server already contains Appointment or Visit records so SmartPrescriptionService
    /// stays strictly synchronized with SmartMedicalRecordService.
    /// </summary>
    public async Task<bool> HasClinicalDatabaseDataAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = _dbContextFactory();
            return await db.Appointments.AsNoTracking().AnyAsync(cancellationToken)
                || await db.Visits.AsNoTracking().AnyAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<MedicineCatalogItem>> SearchMedicinesAsync(
        string? keyword,
        bool onlyInStock = false,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();
        IQueryable<Medicine> query = db.Medicines
            .AsNoTracking()
            .Where(m => m.IsActive);

        if (onlyInStock)
        {
            query = query.Where(m => m.StockQuantity > 0);
        }

        var term = keyword?.Trim() ?? string.Empty;
        if (term.Length > 0)
        {
            query = query.Where(m =>
                m.Name.Contains(term) ||
                m.ActiveIngredient.Contains(term));
        }

        var rows = await query
            .OrderByDescending(m => m.StockQuantity > 0)
            .ThenBy(m => m.Name)
            .Select(m => new MedicineCatalogItem(
                m.MedicineId,
                m.Name,
                m.ActiveIngredient,
                m.Unit,
                m.Price,
                m.StockQuantity,
                m.IsInsuranceCovered,
                m.IsActive,
                string.Empty))
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<PrescriptionDetailModel?> GetPrescriptionByAppointmentAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        await using var db = _dbContextFactory();
        var visit = await db.Visits
            .AsNoTracking()
            .Include(v => v.Invoice)
            .Include(v => v.Prescription!)
                .ThenInclude(p => p.PrescriptionDetails)
                    .ThenInclude(d => d.Medicine)
            .FirstOrDefaultAsync(v => v.AppointmentId == appointmentId, cancellationToken);

        if (visit?.Prescription is null)
        {
            return null;
        }

        return MapDetailModel(visit.Prescription, appointmentId, visit.Invoice);
    }

    public async Task<SavePrescriptionResult> SavePrescriptionAsync(
        SavePrescriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.PrescribeMedicine);
        ArgumentNullException.ThrowIfNull(request);

        if (request.Items.Count == 0)
        {
            return SavePrescriptionResult.Failure(
                "Đơn thuốc chưa có loại thuốc nào. Vui lòng thêm ít nhất 1 thuốc trước khi lưu.");
        }

        // Validate and merge duplicate medicine lines upfront before opening a DB transaction
        var mergedByMedicine = new Dictionary<int, (int Quantity, string Dosage)>();
        foreach (var item in request.Items)
        {
            if (item.Quantity <= 0)
            {
                return SavePrescriptionResult.Failure("Số lượng mỗi loại thuốc kê phải lớn hơn 0.");
            }

            var dosage = item.Dosage?.Trim() ?? string.Empty;
            if (dosage.Length == 0)
            {
                return SavePrescriptionResult.Failure(
                    "Vui lòng nhập đầy đủ liều dùng và cách dùng cho từng thuốc trong đơn (RX-01).");
            }

            if (dosage.Length > MaxDosageLength)
            {
                return SavePrescriptionResult.Failure(
                    $"Liều dùng & cách dùng tối đa {MaxDosageLength} ký tự.");
            }

            if (mergedByMedicine.TryGetValue(item.MedicineId, out var prev))
            {
                mergedByMedicine[item.MedicineId] = (prev.Quantity + item.Quantity, dosage);
            }
            else
            {
                mergedByMedicine[item.MedicineId] = (item.Quantity, dosage);
            }
        }

        await using var db = _dbContextFactory();
        var currentDoctorId = await ResolveCurrentDoctorIdAsync(db, cancellationToken);
        if (!currentDoctorId.HasValue)
        {
            return SavePrescriptionResult.Failure("Tài khoản hiện tại chưa được gắn với hồ sơ bác sĩ hợp lệ.");
        }

        // Use Serializable isolation to protect Medicine.StockQuantity against concurrent prescribing (BR-05, NFR-09)
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var appointment = await db.Appointments
                .Include(a => a.Patient).ThenInclude(p => p.PatientAllergies)
                .Include(a => a.Patient).ThenInclude(p => p.PatientTier)
                .Include(a => a.Visit!)
                    .ThenInclude(v => v.Prescription!)
                        .ThenInclude(p => p.PrescriptionDetails)
                .Include(a => a.Visit!)
                    .ThenInclude(v => v.VisitServices)
                        .ThenInclude(vs => vs.Service)
                .Include(a => a.Visit!)
                    .ThenInclude(v => v.Invoice!)
                        .ThenInclude(inv => inv.InsuranceCard!)
                            .ThenInclude(c => c.InsuranceLevel)
                .FirstOrDefaultAsync(a => a.AppointmentId == request.AppointmentId, cancellationToken);

            if (appointment is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return SavePrescriptionResult.Failure("Không tìm thấy lịch hẹn tương ứng để kê đơn thuốc.");
            }

            // REC-03: Only the owning doctor can prescribe or modify prescriptions for their appointment
            if (appointment.DoctorId != currentDoctorId.Value)
            {
                await transaction.RollbackAsync(cancellationToken);
                return SavePrescriptionResult.Failure(
                    "Bạn chỉ được kê đơn hoặc chỉnh sửa đơn thuốc cho lượt khám do chính mình phụ trách (REC-03).");
            }

            if (appointment.Status is AppointmentStatuses.Cancelled or AppointmentStatuses.NoShow)
            {
                await transaction.RollbackAsync(cancellationToken);
                return SavePrescriptionResult.Failure(
                    "Không thể kê đơn thuốc cho lịch hẹn đã hủy hoặc vắng mặt.");
            }

            // BR-09: Paid invoice locks the prescription permanently
            if (appointment.Visit?.Invoice is not null && IsPaidInvoice(appointment.Visit.Invoice.Status))
            {
                await transaction.RollbackAsync(cancellationToken);
                return SavePrescriptionResult.Failure(
                    "Hóa đơn của lượt khám này đã thanh toán — không được chỉnh sửa đơn thuốc (BR-09).");
            }

            var existingPrescription = appointment.Visit?.Prescription;
            var previousQuantities = existingPrescription?.PrescriptionDetails
                .GroupBy(d => d.MedicineId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity))
                ?? new Dictionary<int, int>();

            // Load every affected Medicine row (newly requested + previously reserved) inside the transaction
            var affectedMedicineIds = mergedByMedicine.Keys
                .Union(previousQuantities.Keys)
                .Distinct()
                .ToList();

            var medicinesById = await db.Medicines
                .Where(m => affectedMedicineIds.Contains(m.MedicineId))
                .ToDictionaryAsync(m => m.MedicineId, cancellationToken);

            // Authoritative patient allergies from SQL Server (RX-06 — never trust client list alone)
            var dbAllergies = appointment.Patient.PatientAllergies
                .Select(a => new PatientAllergyInput(a.ActiveIngredient, a.Note))
                .ToList();

            // Validate catalog status, stock cap (RX-02 / BR-05), and allergy conflicts (RX-06)
            foreach (var (medicineId, (requestedQty, _)) in mergedByMedicine)
            {
                if (!medicinesById.TryGetValue(medicineId, out var med) || !med.IsActive)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return SavePrescriptionResult.Failure(
                        $"Không tìm thấy thuốc #{medicineId} trong danh mục đang hoạt động.");
                }

                var previouslyReserved = previousQuantities.GetValueOrDefault(medicineId, 0);
                var maxAllowed = med.StockQuantity + previouslyReserved;
                if (requestedQty > maxAllowed)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return SavePrescriptionResult.Failure(
                        $"Thuốc \"{med.Name}\" yêu cầu kê {requestedQty} {med.Unit} vượt quá tồn kho khả dụng ({maxAllowed} {med.Unit}) (RX-02).");
                }

                if (!request.AllowAllergyOverride)
                {
                    var match = AllergyConflictDetector.Check(med.Name, med.ActiveIngredient, dbAllergies);
                    if (match.HasConflict)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return SavePrescriptionResult.Failure(
                            $"Cảnh báo dị ứng (RX-06): \"{med.Name}\" trùng tiền sử dị ứng \"{match.MatchedAllergyIngredient}\". Vui lòng gỡ hoặc đổi thuốc thay thế.");
                    }
                }
            }

            // Ensure a Visit exists (BR-03 1-to-1 Visit <-> Appointment) so Prescription.VisitId is always valid
            var visit = appointment.Visit;
            if (visit is null)
            {
                visit = new Visit
                {
                    AppointmentId = appointment.AppointmentId,
                    Symptoms = string.Empty,
                    Diagnosis = string.Empty,
                    Note = string.Empty,
                    CreatedAt = DateTime.UtcNow
                };
                db.Visits.Add(visit);
                await db.SaveChangesAsync(cancellationToken);
                appointment.Visit = visit;
            }

            // Atomic stock adjustment (RX-03 / BR-05): restore previous quantities first, then deduct new quantities
            foreach (var (medicineId, oldQty) in previousQuantities)
            {
                if (medicinesById.TryGetValue(medicineId, out var med))
                {
                    med.StockQuantity += oldQty;
                }
            }

            Prescription prescription;
            if (existingPrescription is null)
            {
                prescription = new Prescription
                {
                    VisitId = visit.VisitId,
                    CreatedAt = DateTime.UtcNow
                };
                db.Prescriptions.Add(prescription);
                await db.SaveChangesAsync(cancellationToken);
            }
            else
            {
                prescription = existingPrescription;
                if (prescription.PrescriptionDetails.Count > 0)
                {
                    db.PrescriptionDetails.RemoveRange(prescription.PrescriptionDetails);
                    prescription.PrescriptionDetails.Clear();
                }
            }

            var newDetails = new List<PrescriptionDetail>(mergedByMedicine.Count);
            foreach (var (medicineId, (requestedQty, dosage)) in mergedByMedicine)
            {
                var med = medicinesById[medicineId];
                med.StockQuantity -= requestedQty;

                var detail = new PrescriptionDetail
                {
                    PrescriptionId = prescription.PrescriptionId,
                    MedicineId = med.MedicineId,
                    Medicine = med,
                    Quantity = requestedQty,
                    UnitPrice = med.Price,
                    Dosage = dosage
                };
                prescription.PrescriptionDetails.Add(detail);
                newDetails.Add(detail);
            }

            // RX-05: Keep an existing unpaid Invoice synchronized with the updated prescription cost
            if (visit.Invoice is not null && !IsPaidInvoice(visit.Invoice.Status))
            {
                SyncUnpaidInvoiceTotals(visit.Invoice, appointment, visit, newDetails);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var savedModel = MapDetailModel(prescription, appointment.AppointmentId, visit.Invoice);
            return SavePrescriptionResult.Success(
                $"Đã lưu đơn thuốc #Đơn {prescription.PrescriptionId} ({newDetails.Count} khoản) và cập nhật tồn kho thành công.",
                savedModel);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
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

    private static PrescriptionDetailModel MapDetailModel(
        Prescription prescription,
        int appointmentId,
        Invoice? invoice)
    {
        var items = prescription.PrescriptionDetails
            .OrderBy(d => d.DetailId)
            .Select(d => new PrescriptionItemDetail(
                d.DetailId,
                d.MedicineId,
                d.Medicine.Name,
                d.Medicine.ActiveIngredient,
                d.Medicine.Unit,
                d.Quantity,
                d.UnitPrice,
                // Editable stock ceiling for this line includes the quantity already reserved by it
                d.Medicine.StockQuantity + d.Quantity,
                d.Medicine.IsInsuranceCovered,
                d.Dosage))
            .ToList();

        return new PrescriptionDetailModel(
            prescription.PrescriptionId,
            prescription.VisitId,
            appointmentId,
            prescription.CreatedAt,
            invoice is not null && IsPaidInvoice(invoice.Status),
            items);
    }

    private static void SyncUnpaidInvoiceTotals(
        Invoice invoice,
        Appointment appointment,
        Visit visit,
        IReadOnlyList<PrescriptionDetail> prescriptionDetails)
    {
        var medicineTotal = prescriptionDetails.Sum(d => d.Quantity * d.UnitPrice);
        invoice.MedicineTotal = medicineTotal;

        var grossTotal = invoice.ConsultationFee + invoice.ServiceTotal + invoice.MedicineTotal;

        // BR-07 & BR-14: BHYT applies only if card is valid on visit date, on BHYT-covered items
        var visitDate = DateOnly.FromDateTime(appointment.StartTime);
        decimal insuranceAmount = 0m;
        if (invoice.InsuranceCard is not null &&
            invoice.InsuranceCard.ExpiryDate >= visitDate &&
            invoice.InsuranceCard.InsuranceLevel is not null)
        {
            var coverageRate = invoice.InsuranceCard.InsuranceLevel.CoveragePercent / 100m;
            var coveredServices = visit.VisitServices
                .Where(vs => vs.Service is { IsInsuranceCovered: true })
                .Sum(vs => vs.Quantity * vs.UnitPrice);
            var coveredMedicines = prescriptionDetails
                .Where(d => d.Medicine is { IsInsuranceCovered: true })
                .Sum(d => d.Quantity * d.UnitPrice);

            insuranceAmount = Math.Round((coveredServices + coveredMedicines) * coverageRate, 0, MidpointRounding.AwayFromZero);
        }

        invoice.InsuranceAmount = insuranceAmount;

        // BR-15: VIP tier discount applies on the remaining self-pay amount after insurance
        var afterInsurance = Math.Max(0m, grossTotal - insuranceAmount);
        var tierPercent = appointment.Patient.PatientTier?.DiscountPercent ?? 0m;
        invoice.TierDiscount = tierPercent > 0m
            ? Math.Round(afterInsurance * (tierPercent / 100m), 0, MidpointRounding.AwayFromZero)
            : 0m;

        // BR-06: PatientPay is never negative
        var effectiveManualDiscount = string.Equals(invoice.ManualDiscountStatus, "Approved", StringComparison.OrdinalIgnoreCase)
            ? invoice.ManualDiscount
            : 0m;
        invoice.PatientPay = Math.Max(0m, afterInsurance - invoice.TierDiscount - effectiveManualDiscount);
    }

    private static bool IsPaidInvoice(string? status) =>
        string.Equals(status, "Paid", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status, "Đã thanh toán", StringComparison.OrdinalIgnoreCase);
}
