namespace ClinicManagement.App.Services.Billing;

public static class InvoiceStatuses
{
    public const string Unpaid = "Unpaid";
    public const string Paid = "Paid";

    public static string ToVietnamese(string status) => status switch
    {
        Paid => "Đã thanh toán",
        _ => "Chưa thanh toán"
    };
}

public static class ManualDiscountStatuses
{
    public const string None = "None";
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

public static class PaymentMethods
{
    public const string Cash = "Tiền mặt";
    public const string BankTransfer = "Chuyển khoản";
}

public sealed record InvoiceLineItem(
    int LineNumber,
    string ItemName,
    string Category,
    int Quantity,
    decimal UnitPrice,
    bool IsInsuranceCovered,
    decimal InsuranceCoveragePercent,
    decimal InsuranceAmount,
    decimal PatientAmount)
{
    public decimal LineTotal => UnitPrice * Quantity;
}

public sealed record InvoiceDetail(
    int InvoiceId,
    string InvoiceCode,
    int VisitId,
    int PatientId,
    string PatientCode,
    string PatientName,
    int PatientAge,
    string PatientGender,
    string PatientPhone,
    string PatientTierName,
    decimal PatientTierDiscountPercent,
    string? InsuranceCardNumber,
    string? InsuranceLevelName,
    decimal InsuranceCoveragePercent,
    DateOnly? InsuranceExpiryDate,
    bool IsInsuranceValidAtVisit,
    string DoctorName,
    string SpecialtyName,
    decimal ConsultationFee,
    decimal ServiceTotal,
    decimal MedicineTotal,
    decimal GrossTotal,
    decimal InsuranceAmount,
    decimal SubtotalAfterInsurance,
    decimal TierDiscount,
    decimal ManualDiscount,
    string? ManualDiscountReason,
    string ManualDiscountStatus,
    decimal PatientPay,
    decimal ProjectedPatientPayIfDiscountApproved,
    string Status,
    string PaymentMethod,
    DateTime? PaidAt,
    DateTime CreatedAt,
    string CashierName,
    IReadOnlyList<InvoiceLineItem> LineItems);

public sealed record InvoiceQuery(
    string? SearchTerm = null,
    string? Status = null,
    DateOnly? Date = null);

public sealed record ProcessPaymentRequest(
    int InvoiceId,
    string PaymentMethod,
    decimal? CashReceived,
    string CashierName);

public sealed record ProposeManualDiscountRequest(
    int InvoiceId,
    decimal Amount,
    string Reason);
