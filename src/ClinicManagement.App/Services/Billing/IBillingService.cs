using ClinicManagement.App.Services.Authentication;

namespace ClinicManagement.App.Services.Billing;

public interface IBillingService
{
    bool IsMockDataSource { get; }
    Task<IReadOnlyList<InvoiceDetail>> SearchInvoicesAsync(InvoiceQuery query, CancellationToken cancellationToken = default);
    Task<InvoiceDetail?> GetByIdAsync(int invoiceId, CancellationToken cancellationToken = default);
    Task<OperationResult> ProcessPaymentAsync(ProcessPaymentRequest request, CancellationToken cancellationToken = default);
    Task<OperationResult> ProposeManualDiscountAsync(ProposeManualDiscountRequest request, CancellationToken cancellationToken = default);
}
