using System.Globalization;

namespace ClinicManagement.App.Services.Catalogs;

public sealed record SpecialtyItem(
    int SpecialtyId,
    string Code,
    string Name,
    decimal ConsultationFee,
    string LeadDoctorName,
    int DoctorCount,
    int VisitCount,
    string Description,
    bool IsActive)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public string FeeDisplay => string.Format(ViCulture, "{0:N0} đ", ConsultationFee);
    public string StatusDisplay => IsActive ? "Đang hoạt động" : "Ngưng sử dụng";
    public string ToggleActionText => IsActive ? "Ngưng" : "Mở lại";
    public bool HasLinkedData => DoctorCount > 0 || VisitCount > 0;
    public bool CanHardDelete => !HasLinkedData;
    public string DoctorCountDisplay => $"{DoctorCount} bác sĩ";
    public string LeadDoctorDisplay => string.IsNullOrWhiteSpace(LeadDoctorName) ? "Chưa phân công" : LeadDoctorName;
    public string IntegrityNotice => HasLinkedData
        ? $"Đang liên kết với {DoctorCount} bác sĩ và {VisitCount} lượt khám. Theo quy tắc SPC-04, không thể xóa cứng; hãy chuyển trạng thái sang \"Ngưng sử dụng\" để bảo toàn lịch sử khám."
        : "Chưa phát sinh bác sĩ hoặc lượt khám liên kết. Có thể chỉnh sửa tự do hoặc xóa khỏi danh mục.";
}

public sealed record SpecialtyQuery(
    string? SearchTerm = null,
    bool? IsActiveFilter = null);

public sealed record SpecialtySaveRequest(
    int? SpecialtyId,
    string Name,
    decimal ConsultationFee,
    string LeadDoctorName,
    string Description,
    bool IsActive);

public sealed record SpecialtyOverviewStats(
    int TotalCount,
    int ActiveCount,
    int InactiveCount,
    int TotalDoctors,
    decimal AverageFee)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    public string AverageFeeDisplay => string.Format(ViCulture, "{0:N0} đ", AverageFee);
}

public sealed record ClinicServiceItem(
    int ServiceId,
    string Code,
    string Name,
    string Category,
    decimal Price,
    bool IsInsuranceCovered,
    int UsageCount,
    string Description,
    bool IsActive)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public string PriceDisplay => string.Format(ViCulture, "{0:N0} đ", Price);
    public string InsuranceDisplay => IsInsuranceCovered ? "Có BHYT" : "Không BHYT";
    public string StatusDisplay => IsActive ? "Đang áp dụng" : "Ngưng áp dụng";
    public string ToggleActionText => IsActive ? "Ngưng" : "Mở lại";
    public string UsageCountDisplay => $"{UsageCount} lượt";
}

public sealed record ClinicServiceQuery(
    string? SearchTerm = null,
    string? Category = null,
    bool? IsInsuranceCoveredFilter = null,
    bool? IsActiveFilter = null);

public sealed record ClinicServiceSaveRequest(
    int? ServiceId,
    string Name,
    string Category,
    decimal Price,
    bool IsInsuranceCovered,
    string Description,
    bool IsActive);

public sealed record ClinicServiceOverviewStats(
    int TotalCount,
    int ActiveCount,
    int InsuranceCoveredCount,
    decimal AveragePrice)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    public string AveragePriceDisplay => string.Format(ViCulture, "{0:N0} đ", AveragePrice);
}

public enum MedicineStockFilter
{
    All = 0,
    LowOrOut = 1,
    OutOfStock = 2,
    InStock = 3
}

public sealed record StockEntryRecord(
    int EntryId,
    int MedicineId,
    int Quantity,
    DateTime ReceivedAt,
    string Note)
{
    public string QuantityDisplay => $"+{Quantity:N0}";
    public string ReceivedAtDisplay => ReceivedAt.ToString("dd/MM/yyyy HH:mm");
}

public sealed record MedicineInventoryItem(
    int MedicineId,
    string Code,
    string Name,
    string ActiveIngredient,
    string Unit,
    decimal Price,
    int StockQuantity,
    int LowStockThreshold,
    bool IsInsuranceCovered,
    bool IsActive,
    DateTime? LastRestockedAt,
    IReadOnlyList<StockEntryRecord> StockHistory)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public string PriceDisplay => string.Format(ViCulture, "{0:N0} đ", Price);
    public decimal InventoryValue => Price * StockQuantity;
    public string InventoryValueDisplay => string.Format(ViCulture, "{0:N0} đ", InventoryValue);
    public bool IsOutOfStock => StockQuantity <= 0;
    public bool IsLowStock => StockQuantity > 0 && StockQuantity <= LowStockThreshold;
    public bool NeedsRestockAlert => IsActive && StockQuantity <= LowStockThreshold;
    public string StockLevelKey => IsOutOfStock ? "Out" : IsLowStock ? "Low" : "Ok";
    public string StockStatusDisplay => IsOutOfStock
        ? "Hết hàng"
        : IsLowStock
            ? "Sắp hết"
            : "Còn đủ";
    public string StockQuantityDisplay => $"{StockQuantity:N0}";
    public string InsuranceDisplay => IsInsuranceCovered ? "Có BHYT" : "Không BHYT";
    public string StatusDisplay => IsActive ? "Đang dùng" : "Ngưng dùng";
    public string ToggleActionText => IsActive ? "Ngưng" : "Mở lại";
    public string LastRestockedDisplay => LastRestockedAt.HasValue
        ? LastRestockedAt.Value.ToString("dd/MM/yyyy")
        : "Chưa nhập thêm";
}

public sealed record MedicineCatalogQuery(
    string? SearchTerm = null,
    string? UnitFilter = null,
    bool? IsInsuranceCoveredFilter = null,
    MedicineStockFilter StockFilter = MedicineStockFilter.All,
    bool? IsActiveFilter = null);

public sealed record MedicineSaveRequest(
    int? MedicineId,
    string Name,
    string ActiveIngredient,
    string Unit,
    decimal Price,
    int InitialStockQuantity,
    int LowStockThreshold,
    bool IsInsuranceCovered,
    bool IsActive);

public sealed record StockInRequest(
    int MedicineId,
    int Quantity,
    DateTime ReceivedAt,
    string Note);

public sealed record MedicineOverviewStats(
    int TotalCount,
    int ActiveCount,
    int LowStockCount,
    int OutOfStockCount,
    decimal TotalInventoryValue)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    public int AlertCount => LowStockCount + OutOfStockCount;
    public string TotalInventoryValueDisplay => string.Format(ViCulture, "{0:N0} đ", TotalInventoryValue);
}

public sealed record CatalogOperationResult<T>(
    bool Succeeded,
    string Message,
    T? Data = default)
{
    public static CatalogOperationResult<T> Success(string message, T? data = default) => new(true, message, data);
    public static CatalogOperationResult<T> Failure(string message) => new(false, message, default);
}
