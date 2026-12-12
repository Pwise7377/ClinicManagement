using ClinicManagement.App.Services.Authorization;

namespace ClinicManagement.App.Services.Prescriptions;

/// <summary>
/// In-memory prescription service used on feature/ui-prescriptions (and Debug previews).
/// Mirrors the exact validation, RBAC, allergy check (RX-06), stock cap (RX-02),
/// atomic stock adjustment (RX-03), and paid-invoice lock (BR-09) rules of EfCorePrescriptionService.
/// </summary>
public sealed class InMemoryPrescriptionService : IPrescriptionService
{
    private readonly IAuthorizationService? _authorizationService;
    private readonly object _sync = new();
    private readonly List<MedicineEntry> _medicines;
    private readonly Dictionary<int, PrescriptionRecord> _prescriptionsByAppointment;
    private int _nextPrescriptionId = 320;
    private int _nextDetailId = 900;

    public InMemoryPrescriptionService(IAuthorizationService? authorizationService = null)
    {
        _authorizationService = authorizationService;
        _medicines = SeedMedicines();
        _prescriptionsByAppointment = SeedPrescriptions(_medicines);
    }

    public bool IsMockDataSource => true;

    public Task<IReadOnlyList<MedicineCatalogItem>> SearchMedicinesAsync(
        string? keyword,
        bool onlyInStock = false,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        var term = keyword?.Trim() ?? string.Empty;
        lock (_sync)
        {
            IEnumerable<MedicineEntry> query = _medicines.Where(m => m.IsActive);

            if (onlyInStock)
            {
                query = query.Where(m => m.StockQuantity > 0);
            }

            if (term.Length > 0)
            {
                query = query.Where(m =>
                    m.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    m.ActiveIngredient.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            IReadOnlyList<MedicineCatalogItem> items = query
                .OrderByDescending(m => m.StockQuantity > 0)
                .ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(ToCatalogItem)
                .ToList();

            return Task.FromResult(items);
        }
    }

    public Task<PrescriptionDetailModel?> GetPrescriptionByAppointmentAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);

        lock (_sync)
        {
            if (!_prescriptionsByAppointment.TryGetValue(appointmentId, out var record))
            {
                return Task.FromResult<PrescriptionDetailModel?>(null);
            }

            return Task.FromResult<PrescriptionDetailModel?>(ToDetailModel(record));
        }
    }

    public Task<SavePrescriptionResult> SavePrescriptionAsync(
        SavePrescriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.PrescribeMedicine);
        ArgumentNullException.ThrowIfNull(request);

        lock (_sync)
        {
            _prescriptionsByAppointment.TryGetValue(request.AppointmentId, out var existing);

            if (existing is not null && existing.IsLockedByPaidInvoice)
            {
                return Task.FromResult(SavePrescriptionResult.Failure(
                    "Hóa đơn của lượt khám này đã thanh toán — không được chỉnh sửa đơn thuốc (BR-09)."));
            }

            if (request.Items.Count == 0)
            {
                return Task.FromResult(SavePrescriptionResult.Failure(
                    "Đơn thuốc chưa có loại thuốc nào. Vui lòng thêm ít nhất 1 thuốc trước khi lưu."));
            }

            // Aggregate quantities per medicine to prevent duplicate-row bypass
            var mergedByMedicine = new Dictionary<int, (int Quantity, string Dosage)>();
            foreach (var item in request.Items)
            {
                if (item.Quantity <= 0)
                {
                    return Task.FromResult(SavePrescriptionResult.Failure(
                        "Số lượng mỗi loại thuốc kê phải lớn hơn 0."));
                }

                var dosage = item.Dosage?.Trim() ?? string.Empty;
                if (dosage.Length == 0)
                {
                    return Task.FromResult(SavePrescriptionResult.Failure(
                        "Vui lòng nhập đầy đủ liều dùng và cách dùng cho từng thuốc trong đơn (RX-01)."));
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

            // Compute previously reserved quantities for this prescription (edit support)
            var previousQuantities = existing?.Items
                .GroupBy(i => i.MedicineId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity))
                ?? new Dictionary<int, int>();

            // Validate catalog existence, stock cap (RX-02 / BR-05), and allergy safety (RX-06)
            foreach (var (medicineId, (requestedQty, _)) in mergedByMedicine)
            {
                var med = _medicines.FirstOrDefault(m => m.MedicineId == medicineId && m.IsActive);
                if (med is null)
                {
                    return Task.FromResult(SavePrescriptionResult.Failure(
                        $"Không tìm thấy thuốc #{medicineId} trong danh mục đang hoạt động."));
                }

                var reserved = previousQuantities.GetValueOrDefault(medicineId, 0);
                var maxAllowed = med.StockQuantity + reserved;
                if (requestedQty > maxAllowed)
                {
                    return Task.FromResult(SavePrescriptionResult.Failure(
                        $"Thuốc \"{med.Name}\" yêu cầu kê {requestedQty} {med.Unit} vượt quá tồn kho khả dụng ({maxAllowed} {med.Unit}) (RX-02)."));
                }

                if (!request.AllowAllergyOverride)
                {
                    var match = AllergyConflictDetector.Check(med.Name, med.ActiveIngredient, request.PatientAllergies);
                    if (match.HasConflict)
                    {
                        return Task.FromResult(SavePrescriptionResult.Failure(
                            $"Cảnh báo dị ứng (RX-06): \"{med.Name}\" trùng tiền sử dị ứng \"{match.MatchedAllergyIngredient}\". Vui lòng gỡ hoặc đổi thuốc thay thế."));
                    }
                }
            }

            // Apply atomic stock delta (RX-03 / BR-05): restore previous quantities then deduct new ones
            foreach (var (medicineId, oldQty) in previousQuantities)
            {
                var med = _medicines.FirstOrDefault(m => m.MedicineId == medicineId);
                if (med is not null)
                {
                    med.StockQuantity += oldQty;
                }
            }

            var savedLines = new List<PrescriptionLineRecord>();
            foreach (var (medicineId, (qty, dosage)) in mergedByMedicine)
            {
                var med = _medicines.First(m => m.MedicineId == medicineId);
                med.StockQuantity -= qty;
                savedLines.Add(new PrescriptionLineRecord
                {
                    DetailId = _nextDetailId++,
                    MedicineId = med.MedicineId,
                    Quantity = qty,
                    UnitPrice = med.Price,
                    Dosage = dosage
                });
            }

            if (existing is null)
            {
                existing = new PrescriptionRecord
                {
                    PrescriptionId = _nextPrescriptionId++,
                    VisitId = request.VisitId ?? (100 + request.AppointmentId),
                    AppointmentId = request.AppointmentId,
                    CreatedAt = DateTime.Now,
                    IsLockedByPaidInvoice = false,
                    Items = savedLines
                };
                _prescriptionsByAppointment[request.AppointmentId] = existing;
            }
            else
            {
                existing.Items = savedLines;
            }

            var detail = ToDetailModel(existing);
            return Task.FromResult(SavePrescriptionResult.Success(
                $"Đã lưu đơn thuốc #Đơn {existing.PrescriptionId} ({savedLines.Count} khoản) và cập nhật tồn kho thành công.",
                detail));
        }
    }

    private PrescriptionDetailModel ToDetailModel(PrescriptionRecord record)
    {
        var items = new List<PrescriptionItemDetail>(record.Items.Count);
        foreach (var line in record.Items)
        {
            var med = _medicines.FirstOrDefault(m => m.MedicineId == line.MedicineId);
            // Available stock for editing this existing line includes its currently reserved qty
            var editableStock = (med?.StockQuantity ?? 0) + line.Quantity;
            items.Add(new PrescriptionItemDetail(
                line.DetailId,
                line.MedicineId,
                med?.Name ?? $"Thuốc #{line.MedicineId}",
                med?.ActiveIngredient ?? string.Empty,
                med?.Unit ?? "Viên",
                line.Quantity,
                line.UnitPrice,
                editableStock,
                med?.IsInsuranceCovered ?? false,
                line.Dosage));
        }

        return new PrescriptionDetailModel(
            record.PrescriptionId,
            record.VisitId,
            record.AppointmentId,
            record.CreatedAt,
            record.IsLockedByPaidInvoice,
            items);
    }

    private static MedicineCatalogItem ToCatalogItem(MedicineEntry m) => new(
        m.MedicineId,
        m.Name,
        m.ActiveIngredient,
        m.Unit,
        m.Price,
        m.StockQuantity,
        m.IsInsuranceCovered,
        m.IsActive,
        m.DefaultDosage);

    private static List<MedicineEntry> SeedMedicines() =>
    [
        new(1, "Esomeprazole 40mg", "Esomeprazole (nhóm PPI)", "Viên", 12000m, 140, true, true, "Uống 1 viên trước ăn sáng 30 phút"),
        new(2, "Phosphalugel (Gel dạ dày)", "Nhôm phosphat dạng keo 20%", "Gói", 4500m, 95, false, true, "Uống 1 gói khi đau thượng vị hoặc sau ăn 1 giờ"),
        new(3, "Domperidone 10mg", "Domperidone maleat", "Viên", 3500m, 110, true, true, "Uống 1 viên/lần × 2 lần/ngày trước ăn 15 phút"),
        new(4, "Amoxicillin 500mg", "Amoxicillin trihydrat (nhóm Penicillin)", "Viên", 3000m, 150, true, true, "Uống 1 viên/lần × 2 lần/ngày sau ăn"),
        new(5, "Azithromycin 500mg", "Azithromycin (nhóm Macrolid)", "Viên", 15000m, 80, true, true, "Uống 1 viên/ngày sau ăn (liệu trình 3–5 ngày)"),
        new(6, "Paracetamol 500mg", "Paracetamol", "Viên", 1500m, 12, true, true, "Uống 1 viên khi sốt trên 38.5°C, cách nhau 4–6 giờ"),
        new(7, "Ibuprofen 400mg", "Ibuprofen (nhóm NSAID)", "Viên", 3500m, 65, false, true, "Uống 1 viên/lần × 2 lần/ngày ngay sau ăn"),
        new(8, "Loratadin 10mg", "Loratadin", "Viên", 2500m, 85, true, true, "Uống 1 viên vào buổi tối trước khi ngủ"),
        new(9, "Fexofenadine 180mg", "Fexofenadine HCl", "Viên", 8500m, 72, false, true, "Uống 1 viên/ngày vào buổi sáng"),
        new(10, "Natri clorid 0,9% nhỏ mũi (10ml)", "Natri clorid 0,9%", "Lọ", 10000m, 45, true, true, "Nhỏ mũi 2–3 giọt/lần × 3 lần/ngày"),
        new(11, "Amlodipine 5mg", "Amlodipine besylat", "Viên", 4000m, 160, true, true, "Uống 1 viên buổi sáng cố định mỗi ngày"),
        new(12, "Atorvastatin 10mg", "Atorvastatin calci", "Viên", 6500m, 120, true, true, "Uống 1 viên buổi tối trước khi ngủ"),
        new(13, "Alpha Chymotrypsin 4.2mg", "Chymotrypsin", "Viên", 2500m, 60, false, true, "Ngậm dưới lưỡi 2 viên/lần × 2 lần/ngày"),
        new(14, "Natri Hyaluronate 0.1% (Nhỏ mắt)", "Natri Hyaluronate", "Lọ", 85000m, 30, false, true, "Nhỏ 1 giọt mỗi mắt × 4 lần/ngày"),
        new(15, "Oresol (Bù điện giải)", "Natri clorid + Kali clorid + Glucose", "Gói", 3000m, 0, true, true, "Pha 1 gói với 200ml nước đun sôi để nguội, uống từng ngụm")
    ];

    private static Dictionary<int, PrescriptionRecord> SeedPrescriptions(List<MedicineEntry> medicines)
    {
        decimal PriceOf(int id) => medicines.First(m => m.MedicineId == id).Price;
        var today = DateTime.Today;

        return new Dictionary<int, PrescriptionRecord>
        {
            // Appointment 501 (BN0001 Nguyễn Minh Quân — Đang khám, unpaid invoice)
            [501] = new PrescriptionRecord
            {
                PrescriptionId = 301,
                VisitId = 101,
                AppointmentId = 501,
                CreatedAt = today.AddHours(8).AddMinutes(10),
                IsLockedByPaidInvoice = false,
                Items =
                [
                    new PrescriptionLineRecord
                    {
                        DetailId = 801,
                        MedicineId = 1,
                        Quantity = 14,
                        UnitPrice = PriceOf(1),
                        Dosage = "Uống 1 viên trước ăn sáng 30 phút"
                    },
                    new PrescriptionLineRecord
                    {
                        DetailId = 802,
                        MedicineId = 2,
                        Quantity = 20,
                        UnitPrice = PriceOf(2),
                        Dosage = "Uống 1 gói khi đau thượng vị hoặc sau ăn 1 giờ"
                    }
                ]
            },
            // Appointment 505 (BN0002 Trần Thị Thu Hà — Đã khám, Paid invoice -> demonstrates BR-09 lock!)
            [505] = new PrescriptionRecord
            {
                PrescriptionId = 302,
                VisitId = 102,
                AppointmentId = 505,
                CreatedAt = today.AddHours(7).AddMinutes(55),
                IsLockedByPaidInvoice = true,
                Items =
                [
                    new PrescriptionLineRecord
                    {
                        DetailId = 803,
                        MedicineId = 8,
                        Quantity = 10,
                        UnitPrice = PriceOf(8),
                        Dosage = "Uống 1 viên vào buổi tối trước khi ngủ"
                    }
                ]
            },
            // Appointment 506 (BN0008 Hoàng Mỹ Duyên — Đã khám, unpaid invoice)
            [506] = new PrescriptionRecord
            {
                PrescriptionId = 303,
                VisitId = 104,
                AppointmentId = 506,
                CreatedAt = today.AddHours(8).AddMinutes(12),
                IsLockedByPaidInvoice = false,
                Items =
                [
                    new PrescriptionLineRecord
                    {
                        DetailId = 804,
                        MedicineId = 5,
                        Quantity = 5,
                        UnitPrice = PriceOf(5),
                        Dosage = "Uống 1 viên/ngày sau ăn tối trong 5 ngày"
                    },
                    new PrescriptionLineRecord
                    {
                        DetailId = 805,
                        MedicineId = 10,
                        Quantity = 2,
                        UnitPrice = PriceOf(10),
                        Dosage = "Nhỏ mũi 2–3 giọt/lần × 3 lần/ngày"
                    }
                ]
            }
        };
    }

    private sealed class MedicineEntry(
        int medicineId,
        string name,
        string activeIngredient,
        string unit,
        decimal price,
        int stockQuantity,
        bool isInsuranceCovered,
        bool isActive,
        string defaultDosage)
    {
        public int MedicineId { get; } = medicineId;
        public string Name { get; } = name;
        public string ActiveIngredient { get; } = activeIngredient;
        public string Unit { get; } = unit;
        public decimal Price { get; } = price;
        public int StockQuantity { get; set; } = stockQuantity;
        public bool IsInsuranceCovered { get; } = isInsuranceCovered;
        public bool IsActive { get; } = isActive;
        public string DefaultDosage { get; } = defaultDosage;
    }

    private sealed class PrescriptionRecord
    {
        public int PrescriptionId { get; init; }
        public int VisitId { get; init; }
        public int AppointmentId { get; init; }
        public DateTime CreatedAt { get; init; }
        public bool IsLockedByPaidInvoice { get; init; }
        public List<PrescriptionLineRecord> Items { get; set; } = [];
    }

    private sealed class PrescriptionLineRecord
    {
        public int DetailId { get; init; }
        public int MedicineId { get; init; }
        public int Quantity { get; init; }
        public decimal UnitPrice { get; init; }
        public string Dosage { get; init; } = string.Empty;
    }
}
