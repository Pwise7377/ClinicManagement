using System.Globalization;
using ClinicManagement.App.Services.Billing;

namespace ClinicManagement.App.Services.Finance;

public sealed record DiscountApprovalItem(
    int InvoiceId,
    string InvoiceCode,
    string PatientCode,
    string PatientName,
    string PatientTierName,
    string DoctorName,
    string SpecialtyName,
    decimal GrossTotal,
    decimal InsuranceAmount,
    decimal TierDiscount,
    decimal ProposedManualDiscount,
    string Reason,
    string Status,
    string InvoiceStatus,
    string RequestedByName,
    DateTime RequestedAt,
    string? ReviewedByName,
    DateTime? ReviewedAt,
    string? ReviewNote)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public decimal SubtotalAfterInsuranceAndTier => Math.Max(0m, GrossTotal - InsuranceAmount - TierDiscount);
    public decimal PatientPayBeforeManualDiscount => SubtotalAfterInsuranceAndTier;
    public decimal ProjectedPatientPay => Math.Max(0m, SubtotalAfterInsuranceAndTier - ProposedManualDiscount);
    public decimal EffectivePatientPay => IsApproved ? ProjectedPatientPay : PatientPayBeforeManualDiscount;

    public bool IsPending => string.Equals(Status, ManualDiscountStatuses.Pending, StringComparison.Ordinal);
    public bool IsApproved => string.Equals(Status, ManualDiscountStatuses.Approved, StringComparison.Ordinal);
    public bool IsRejected => string.Equals(Status, ManualDiscountStatuses.Rejected, StringComparison.Ordinal);
    public bool IsInvoicePaid => string.Equals(InvoiceStatus, InvoiceStatuses.Paid, StringComparison.Ordinal);
    public bool CanDecide => IsPending && !IsInvoicePaid;

    public string StatusDisplay => Status switch
    {
        ManualDiscountStatuses.Pending => "Chờ duyệt",
        ManualDiscountStatuses.Approved => "Đã duyệt",
        ManualDiscountStatuses.Rejected => "Từ chối",
        _ => "Không áp dụng"
    };

    public string InvoiceStatusDisplay => InvoiceStatuses.ToVietnamese(InvoiceStatus);
    public string GrossTotalDisplay => string.Format(ViCulture, "{0:N0} đ", GrossTotal);
    public string InsuranceAmountDisplay => string.Format(ViCulture, "-{0:N0} đ", InsuranceAmount);
    public string TierDiscountDisplay => string.Format(ViCulture, "-{0:N0} đ", TierDiscount);
    public string ProposedDiscountDisplay => string.Format(ViCulture, "-{0:N0} đ", ProposedManualDiscount);
    public string PatientPayBeforeDisplay => string.Format(ViCulture, "{0:N0} đ", PatientPayBeforeManualDiscount);
    public string ProjectedPatientPayDisplay => string.Format(ViCulture, "{0:N0} đ", ProjectedPatientPay);
    public string RequestedAtDisplay => RequestedAt.ToString("dd/MM/yyyy HH:mm");
    public string ReviewedAtDisplay => ReviewedAt.HasValue ? ReviewedAt.Value.ToString("dd/MM/yyyy HH:mm") : "—";
    public string DiscountPercentDisplay => SubtotalAfterInsuranceAndTier > 0m
        ? $"{Math.Min(100m, Math.Round(ProposedManualDiscount / SubtotalAfterInsuranceAndTier * 100m, 1)):0.#}%"
        : "0%";
}

public sealed record DiscountApprovalQuery(
    string? SearchTerm = null,
    string? StatusFilter = null);

public sealed record DiscountApprovalStats(
    int TotalCount,
    int PendingCount,
    int ApprovedCount,
    int RejectedCount,
    decimal PendingDiscountTotal,
    decimal ApprovedDiscountTotal)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    public string PendingDiscountTotalDisplay => string.Format(ViCulture, "{0:N0} đ", PendingDiscountTotal);
    public string ApprovedDiscountTotalDisplay => string.Format(ViCulture, "{0:N0} đ", ApprovedDiscountTotal);
}

public sealed record DiscountDecisionRequest(
    int InvoiceId,
    string ReviewerName,
    string ReviewNote);

public sealed record IncomeSpecialtyOption(
    int SpecialtyId,
    string Name);

public sealed record DoctorIncomeInvoiceBreakdown(
    string InvoiceCode,
    DateTime PaidAt,
    string PatientName,
    decimal ConsultationAndServiceTotal,
    decimal MedicineTotal,
    decimal ShareableAmount,
    decimal DoctorShareAmount)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    public string PaidAtDisplay => PaidAt.ToString("dd/MM HH:mm");
    public string ShareableAmountDisplay => string.Format(ViCulture, "{0:N0} đ", ShareableAmount);
    public string DoctorShareAmountDisplay => string.Format(ViCulture, "+{0:N0} đ", DoctorShareAmount);
}

public sealed record DoctorIncomeItem(
    int DoctorId,
    string DoctorCode,
    string DoctorName,
    int SpecialtyId,
    string SpecialtyName,
    int PaidInvoiceCount,
    decimal BaseSalary,
    decimal ShareableRevenue,
    decimal RevenueShareRate,
    decimal CommissionAmount,
    decimal TotalIncome,
    IReadOnlyList<DoctorIncomeInvoiceBreakdown> Invoices)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public string BaseSalaryDisplay => string.Format(ViCulture, "{0:N0} đ", BaseSalary);
    public string ShareableRevenueDisplay => string.Format(ViCulture, "{0:N0} đ", ShareableRevenue);
    public string RevenueShareRateDisplay => $"{RevenueShareRate:0.##}%";
    public string CommissionAmountDisplay => string.Format(ViCulture, "{0:N0} đ", CommissionAmount);
    public string TotalIncomeDisplay => string.Format(ViCulture, "{0:N0} đ", TotalIncome);
    public string PaidInvoiceCountDisplay => $"{PaidInvoiceCount} HĐ";
    public double BaseSalaryRatioPercent => TotalIncome > 0m ? Math.Round((double)(BaseSalary / TotalIncome * 100m), 1) : 100.0;
    public double CommissionRatioPercent => Math.Max(0.0, Math.Round(100.0 - BaseSalaryRatioPercent, 1));
    public string FormulaBreakdownText =>
        $"{BaseSalaryDisplay} + {RevenueShareRateDisplay} × {ShareableRevenueDisplay} = {TotalIncomeDisplay}";
}

public sealed record DoctorIncomeReportSnapshot(
    int Year,
    int Month,
    int TotalDoctors,
    int TotalPaidInvoices,
    decimal TotalBaseSalary,
    decimal TotalShareableRevenue,
    decimal TotalCommission,
    decimal GrandTotalIncome,
    IReadOnlyList<DoctorIncomeItem> Doctors)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public string MonthDisplay => $"Tháng {Month:D2}/{Year}";
    public string TotalBaseSalaryDisplay => string.Format(ViCulture, "{0:N0} đ", TotalBaseSalary);
    public string TotalShareableRevenueDisplay => string.Format(ViCulture, "{0:N0} đ", TotalShareableRevenue);
    public string TotalCommissionDisplay => string.Format(ViCulture, "{0:N0} đ", TotalCommission);
    public string GrandTotalIncomeDisplay => string.Format(ViCulture, "{0:N0} đ", GrandTotalIncome);
}

public sealed record FinanceOperationResult<T>(
    bool Succeeded,
    string Message,
    T? Data = default)
{
    public static FinanceOperationResult<T> Success(string message, T? data = default) => new(true, message, data);
    public static FinanceOperationResult<T> Failure(string message) => new(false, message, default);
}
