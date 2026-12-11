using ClinicManagement.App.Services.Billing;

namespace ClinicManagement.App.ViewModels.Billing;

public sealed record InvoiceStatusFilterOption(string? Status, string DisplayName);
public sealed record CashSuggestionOption(decimal Amount, string Label);

public sealed class InvoiceLineItemViewModel
{
    public InvoiceLineItemViewModel(InvoiceLineItem model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public InvoiceLineItem Model { get; }
    public int LineNumber => Model.LineNumber;
    public string ItemName => Model.ItemName;
    public string Category => Model.Category;
    public int Quantity => Model.Quantity;
    public string UnitPriceDisplay => $"{Model.UnitPrice:N0}";
    public string LineTotalDisplay => $"{Model.LineTotal:N0}";
    public bool HasInsuranceCoverage => Model.InsuranceCoveragePercent > 0;
    public string InsuranceBadge => HasInsuranceCoverage
        ? $"{Model.InsuranceCoveragePercent:0.#}%"
        : "0% (Ngoài BHYT)";
    public string PatientAmountDisplay => $"{Model.PatientAmount:N0} đ";

    public bool IsConsultation => Category == "Khám bệnh";
    public bool IsMedicine => Category == "Thuốc";
    public bool IsService => !IsConsultation && !IsMedicine;
}

public sealed class InvoiceSummaryRowViewModel
{
    public InvoiceSummaryRowViewModel(InvoiceDetail model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public InvoiceDetail Model { get; }
    public int InvoiceId => Model.InvoiceId;
    public string InvoiceCode => Model.InvoiceCode;
    public string PatientCode => Model.PatientCode;
    public string PatientName => Model.PatientName;
    public string PatientPhone => Model.PatientPhone;
    public string PatientTierName => Model.PatientTierName;
    public bool IsVipPatient => Model.PatientTierDiscountPercent > 0;
    public string SpecialtyName => Model.SpecialtyName;
    public string DoctorName => Model.DoctorName;
    public string CreatedAtDisplay => Model.CreatedAt.ToString("dd/MM/yyyy HH:mm");
    public string CreatedDateDisplay => Model.CreatedAt.ToString("dd/MM/yyyy");
    public string CreatedTimeDisplay => Model.CreatedAt.ToString("HH:mm");
    public string PaidAtDisplay => Model.PaidAt?.ToString("dd/MM/yyyy HH:mm") ?? "—";
    public string GrossTotalDisplay => $"{Model.GrossTotal:N0} đ";
    public string InsuranceAmountDisplay => Model.InsuranceAmount > 0 ? $"- {Model.InsuranceAmount:N0} đ" : "0 đ";
    public string DiscountTotalDisplay
    {
        get
        {
            var applied = Model.TierDiscount + (Model.ManualDiscountStatus == ManualDiscountStatuses.Approved ? Model.ManualDiscount : 0m);
            return applied > 0 ? $"- {applied:N0} đ" : "0 đ";
        }
    }

    public string PatientPayDisplay => $"{Model.PatientPay:N0} đ";
    public bool IsPaid => Model.Status == InvoiceStatuses.Paid;
    public bool IsUnpaid => !IsPaid;
    public string StatusDisplay => InvoiceStatuses.ToVietnamese(Model.Status);
    public string PaymentMethodDisplay => IsPaid ? Model.PaymentMethod : "—";
    public bool HasPendingDiscount => Model.ManualDiscountStatus == ManualDiscountStatuses.Pending;
}
