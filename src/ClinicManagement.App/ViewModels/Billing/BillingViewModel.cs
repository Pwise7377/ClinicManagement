using System.Collections.ObjectModel;
using System.Data.Common;
using System.Globalization;
using ClinicManagement.App.Services.Billing;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Billing;

public partial class BillingViewModel : ObservableObject
{
    private readonly IBillingService _billingService;
    private readonly string _cashierName;
    private readonly Action<InvoiceDetail> _openPrintPreview;
    private readonly Func<InvoiceDetail, string?> _openProposeDiscountDialog;
    private readonly Func<string, string, bool> _confirmAction;
    private bool _isInitialized;

    public BillingViewModel(
        IBillingService billingService,
        string cashierName,
        Action<InvoiceDetail> openPrintPreview,
        Func<InvoiceDetail, string?> openProposeDiscountDialog,
        Func<string, string, bool> confirmAction)
    {
        _billingService = billingService ?? throw new ArgumentNullException(nameof(billingService));
        _cashierName = string.IsNullOrWhiteSpace(cashierName) ? "Thu ngân" : cashierName;
        _openPrintPreview = openPrintPreview ?? throw new ArgumentNullException(nameof(openPrintPreview));
        _openProposeDiscountDialog = openProposeDiscountDialog ?? throw new ArgumentNullException(nameof(openProposeDiscountDialog));
        _confirmAction = confirmAction ?? throw new ArgumentNullException(nameof(confirmAction));

        StatusFilterOptions =
        [
            new InvoiceStatusFilterOption(null, "Tất cả trạng thái"),
            new InvoiceStatusFilterOption(InvoiceStatuses.Unpaid, "Chưa thanh toán"),
            new InvoiceStatusFilterOption(InvoiceStatuses.Paid, "Đã thanh toán")
        ];
        _selectedStatusFilter = StatusFilterOptions[0];
    }

    public bool IsMockDataSource => _billingService.IsMockDataSource;
    public IReadOnlyList<InvoiceStatusFilterOption> StatusFilterOptions { get; }
    public ObservableCollection<InvoiceSummaryRowViewModel> Invoices { get; } = [];
    public ObservableCollection<InvoiceLineItemViewModel> ActiveLineItems { get; } = [];
    public ObservableCollection<CashSuggestionOption> CashSuggestions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListView))]
    private bool _isCashierView = true;

    public bool IsListView => !IsCashierView;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private InvoiceStatusFilterOption? _selectedStatusFilter;

    [ObservableProperty]
    private DateTime? _filterDate;

    [ObservableProperty]
    private InvoiceSummaryRowViewModel? _selectedInvoiceRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveInvoice))]
    [NotifyPropertyChangedFor(nameof(HasNoActiveInvoice))]
    [NotifyPropertyChangedFor(nameof(IsActivePaid))]
    [NotifyPropertyChangedFor(nameof(IsActiveUnpaid))]
    [NotifyPropertyChangedFor(nameof(PatientInitials))]
    [NotifyPropertyChangedFor(nameof(PatientNameUpper))]
    [NotifyPropertyChangedFor(nameof(PatientMetaLine))]
    [NotifyPropertyChangedFor(nameof(HasVipTier))]
    [NotifyPropertyChangedFor(nameof(VipTierBadge))]
    [NotifyPropertyChangedFor(nameof(HasInsuranceCard))]
    [NotifyPropertyChangedFor(nameof(InsuranceBadgeText))]
    [NotifyPropertyChangedFor(nameof(InsuranceExpiryRangeText))]
    [NotifyPropertyChangedFor(nameof(InsuranceStatusText))]
    [NotifyPropertyChangedFor(nameof(InvoiceStatusBadgeText))]
    [NotifyPropertyChangedFor(nameof(CreatedAtText))]
    [NotifyPropertyChangedFor(nameof(PaidInfoText))]
    [NotifyPropertyChangedFor(nameof(ItemCountBadge))]
    [NotifyPropertyChangedFor(nameof(GrossTotalDisplay))]
    [NotifyPropertyChangedFor(nameof(InsuranceHeaderText))]
    [NotifyPropertyChangedFor(nameof(InsuranceAmountDisplay))]
    [NotifyPropertyChangedFor(nameof(SubtotalAfterInsuranceDisplay))]
    [NotifyPropertyChangedFor(nameof(TierDiscountHeaderText))]
    [NotifyPropertyChangedFor(nameof(TierDiscountDisplay))]
    [NotifyPropertyChangedFor(nameof(HasPendingManualDiscount))]
    [NotifyPropertyChangedFor(nameof(HasApprovedManualDiscount))]
    [NotifyPropertyChangedFor(nameof(ShowProposeDiscountButton))]
    [NotifyPropertyChangedFor(nameof(ManualDiscountDisplay))]
    [NotifyPropertyChangedFor(nameof(ManualDiscountAppliedDisplay))]
    [NotifyPropertyChangedFor(nameof(PatientPayDisplay))]
    [NotifyPropertyChangedFor(nameof(ProjectedDiscountNote))]
    [NotifyPropertyChangedFor(nameof(HeroBannerTitle))]
    [NotifyPropertyChangedFor(nameof(TransferContentText))]
    [NotifyPropertyChangedFor(nameof(CashChangeDisplay))]
    [NotifyPropertyChangedFor(nameof(IsCashShortage))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmPaymentCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintInvoiceCommand))]
    [NotifyCanExecuteChangedFor(nameof(ProposeDiscountCommand))]
    private InvoiceDetail? _activeInvoice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCashMethod))]
    [NotifyPropertyChangedFor(nameof(IsBankTransferMethod))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmPaymentCommand))]
    private string _selectedPaymentMethod = PaymentMethods.Cash;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashChangeDisplay))]
    [NotifyPropertyChangedFor(nameof(IsCashShortage))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmPaymentCommand))]
    private string _cashReceivedText = string.Empty;

    [ObservableProperty]
    private int _totalInvoicesCount;

    [ObservableProperty]
    private int _unpaidInvoicesCount;

    [ObservableProperty]
    private int _paidInvoicesCount;

    [ObservableProperty]
    private string _collectedRevenueDisplay = "0 đ";

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private bool _isListEmpty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearFiltersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmPaymentCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintInvoiceCommand))]
    [NotifyCanExecuteChangedFor(nameof(ProposeDiscountCommand))]
    private bool _isBusy;

    public bool HasActiveInvoice => ActiveInvoice is not null;
    public bool HasNoActiveInvoice => ActiveInvoice is null;
    public bool IsActivePaid => ActiveInvoice?.Status == InvoiceStatuses.Paid;
    public bool IsActiveUnpaid => ActiveInvoice is not null && !IsActivePaid;
    public bool IsCashMethod => SelectedPaymentMethod == PaymentMethods.Cash;
    public bool IsBankTransferMethod => SelectedPaymentMethod == PaymentMethods.BankTransfer;

    public string PatientNameUpper => ActiveInvoice?.PatientName.ToUpperInvariant() ?? string.Empty;
    public string PatientInitials
    {
        get
        {
            if (ActiveInvoice is null)
            {
                return string.Empty;
            }

            var words = ActiveInvoice.PatientName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return (words.Length switch
            {
                0 => string.Empty,
                1 => words[0][0].ToString(),
                _ => $"{words[0][0]}{words[^1][0]}"
            }).ToUpperInvariant();
        }
    }

    public string PatientMetaLine => ActiveInvoice is null
        ? string.Empty
        : $"Tuổi: {ActiveInvoice.PatientAge}  •  Giới tính: {ActiveInvoice.PatientGender}  •  SĐT: {ActiveInvoice.PatientPhone}  •  {ActiveInvoice.DoctorName} ({ActiveInvoice.SpecialtyName})";

    public bool HasVipTier => ActiveInvoice is { PatientTierDiscountPercent: > 0 };
    public string VipTierBadge => ActiveInvoice is null
        ? string.Empty
        : $"{ActiveInvoice.PatientTierName.ToUpperInvariant()} (-{ActiveInvoice.PatientTierDiscountPercent:0.#}%)";

    public bool HasInsuranceCard => !string.IsNullOrWhiteSpace(ActiveInvoice?.InsuranceCardNumber);
    public string InsuranceBadgeText => ActiveInvoice is null || !HasInsuranceCard
        ? "Không sử dụng BHYT"
        : $"Mức hưởng {ActiveInvoice.InsuranceCoveragePercent:0.#}% ({ActiveInvoice.InsuranceLevelName})";

    public string InsuranceExpiryRangeText => ActiveInvoice?.InsuranceExpiryDate is DateOnly expiry
        ? $"Hạn dùng đến: {expiry:dd/MM/yyyy}"
        : string.Empty;

    public string InsuranceStatusText => ActiveInvoice is null || !HasInsuranceCard
        ? "Không có thẻ"
        : ActiveInvoice.IsInsuranceValidAtVisit
            ? "✓ Thẻ hợp lệ"
            : "✕ Thẻ đã hết hạn (BR-07)";

    public string InvoiceStatusBadgeText => ActiveInvoice is null
        ? string.Empty
        : IsActivePaid ? "ĐÃ THANH TOÁN" : "CHƯA THANH TOÁN";

    public string CreatedAtText => ActiveInvoice is null
        ? string.Empty
        : $"Lập lúc: {ActiveInvoice.CreatedAt:dd/MM/yyyy HH:mm}";

    public string PaidInfoText => ActiveInvoice is not null && IsActivePaid
        ? $"Đã thu {ActiveInvoice.PatientPay:N0} đ bằng {ActiveInvoice.PaymentMethod} lúc {ActiveInvoice.PaidAt:dd/MM/yyyy HH:mm} • Thu ngân: {ActiveInvoice.CashierName}"
        : string.Empty;

    public string ItemCountBadge => $"{ActiveLineItems.Count} khoản";
    public string GrossTotalDisplay => ActiveInvoice is null ? "0 đ" : $"{ActiveInvoice.GrossTotal:N0} đ";
    public string InsuranceHeaderText => ActiveInvoice is not null && ActiveInvoice.IsInsuranceValidAtVisit
        ? $"Quỹ BHYT chi trả ({ActiveInvoice.InsuranceCoveragePercent:0.#}%):"
        : "Quỹ BHYT chi trả (0%):";
    public string InsuranceAmountDisplay => ActiveInvoice is null || ActiveInvoice.InsuranceAmount == 0
        ? "0 đ"
        : $"- {ActiveInvoice.InsuranceAmount:N0} đ";
    public string SubtotalAfterInsuranceDisplay => ActiveInvoice is null ? "0 đ" : $"{ActiveInvoice.SubtotalAfterInsurance:N0} đ";
    public string TierDiscountHeaderText => ActiveInvoice is not null && ActiveInvoice.PatientTierDiscountPercent > 0
        ? $"Ưu đãi {ActiveInvoice.PatientTierName} ({ActiveInvoice.PatientTierDiscountPercent:0.#}% BN tự trả):"
        : "Ưu đãi hạng khách hàng:";
    public string TierDiscountDisplay => ActiveInvoice is null || ActiveInvoice.TierDiscount == 0
        ? "0 đ"
        : $"- {ActiveInvoice.TierDiscount:N0} đ";

    public bool HasPendingManualDiscount => ActiveInvoice?.ManualDiscountStatus == ManualDiscountStatuses.Pending;
    public bool HasApprovedManualDiscount => ActiveInvoice?.ManualDiscountStatus == ManualDiscountStatuses.Approved && ActiveInvoice.ManualDiscount > 0;
    public bool ShowProposeDiscountButton => IsActiveUnpaid && !HasApprovedManualDiscount;
    public string ManualDiscountDisplay => ActiveInvoice is null ? "0 đ" : $"{ActiveInvoice.ManualDiscount:N0} đ";
    public string ManualDiscountAppliedDisplay => ActiveInvoice is null ? "0 đ" : $"- {ActiveInvoice.ManualDiscount:N0} đ";
    public string PatientPayDisplay => ActiveInvoice is null ? "0 đ" : $"{ActiveInvoice.PatientPay:N0} đ";
    public string ProjectedDiscountNote => ActiveInvoice is not null && HasPendingManualDiscount
        ? $"Còn {ActiveInvoice.ProjectedPatientPayIfDiscountApproved:N0} đ nếu Admin duyệt khoản {ActiveInvoice.ManualDiscount:N0} đ"
        : string.Empty;
    public string HeroBannerTitle => IsActivePaid ? "ĐÃ THANH TOÁN HOÀN TẤT" : "BỆNH NHÂN PHẢI TRẢ HIỆN TẠI";
    public string TransferContentText => ActiveInvoice is null
        ? string.Empty
        : $"{ActiveInvoice.InvoiceCode} {ActiveInvoice.PatientCode}";

    public bool IsCashShortage =>
        IsActiveUnpaid &&
        IsCashMethod &&
        ActiveInvoice is not null &&
        TryParseCashInput(out var cash) &&
        cash < ActiveInvoice.PatientPay;

    public string CashChangeDisplay
    {
        get
        {
            if (ActiveInvoice is null)
            {
                return "0 đ";
            }

            if (!TryParseCashInput(out var cash))
            {
                return "Nhập tiền khách đưa";
            }

            var diff = cash - ActiveInvoice.PatientPay;
            return diff >= 0 ? $"{diff:N0} đ" : $"Còn thiếu {Math.Abs(diff):N0} đ";
        }
    }

    partial void OnSelectedStatusFilterChanged(InvoiceStatusFilterOption? value)
    {
        if (_isInitialized && SearchCommand.CanExecute(null))
        {
            _ = SearchCommand.ExecuteAsync(null);
        }
    }

    partial void OnFilterDateChanged(DateTime? value)
    {
        if (_isInitialized && SearchCommand.CanExecute(null))
        {
            _ = SearchCommand.ExecuteAsync(null);
        }
    }

    partial void OnSelectedInvoiceRowChanged(InvoiceSummaryRowViewModel? value)
    {
        if (value is not null && value.InvoiceId != ActiveInvoice?.InvoiceId)
        {
            SetActiveInvoice(value.Model);
        }
    }

    private bool CanExecuteSearch() => !IsBusy;
    private bool CanPrint(InvoiceSummaryRowViewModel? row = null) => !IsBusy && (row is not null || ActiveInvoice is not null);
    private bool CanProposeDiscount() => !IsBusy && IsActiveUnpaid && !HasApprovedManualDiscount;

    private bool CanConfirmPayment()
    {
        if (IsBusy || !IsActiveUnpaid || ActiveInvoice is null)
        {
            return false;
        }

        if (IsCashMethod)
        {
            return TryParseCashInput(out var cash) && cash >= ActiveInvoice.PatientPay;
        }

        return true;
    }

    [RelayCommand]
    private void SwitchToCashierView() => IsCashierView = true;

    [RelayCommand]
    private void SwitchToListView() => IsCashierView = false;

    [RelayCommand]
    private void OpenInvoiceInCashier(InvoiceSummaryRowViewModel? row)
    {
        var target = row ?? SelectedInvoiceRow;
        if (target is null)
        {
            return;
        }

        SelectedInvoiceRow = target;
        SetActiveInvoice(target.Model);
        IsCashierView = true;
    }

    [RelayCommand]
    private void SelectPaymentMethod(string? method)
    {
        if (IsActivePaid || string.IsNullOrWhiteSpace(method))
        {
            return;
        }

        SelectedPaymentMethod = method;
    }

    [RelayCommand]
    private void ApplyCashSuggestion(CashSuggestionOption? option)
    {
        if (option is null || IsActivePaid)
        {
            return;
        }

        SelectedPaymentMethod = PaymentMethods.Cash;
        CashReceivedText = option.Amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"));
    }

    [RelayCommand(CanExecute = nameof(CanExecuteSearch))]
    private async Task LoadAsync()
    {
        await ReloadInvoicesAsync(clearStatus: false);
        _isInitialized = true;
    }

    [RelayCommand(CanExecute = nameof(CanExecuteSearch))]
    private async Task SearchAsync()
    {
        await ReloadInvoicesAsync(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteSearch))]
    private async Task ClearFiltersAsync()
    {
        _isInitialized = false;
        SearchText = string.Empty;
        SelectedStatusFilter = StatusFilterOptions[0];
        FilterDate = null;
        _isInitialized = true;

        await ReloadInvoicesAsync(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanConfirmPayment))]
    private async Task ConfirmPaymentAsync()
    {
        if (ActiveInvoice is null)
        {
            return;
        }

        var cashReceived = IsCashMethod && TryParseCashInput(out var parsedCash) ? parsedCash : (decimal?)null;
        var summary = IsCashMethod && cashReceived.HasValue
            ? $"Xác nhận thu {ActiveInvoice.PatientPay:N0} đ bằng Tiền mặt?\nKhách đưa: {cashReceived.Value:N0} đ • Thối lại: {(cashReceived.Value - ActiveInvoice.PatientPay):N0} đ.\n\nLưu ý: Sau khi thanh toán, hóa đơn sẽ được khóa chỉnh sửa (BR-09)."
            : $"Xác nhận thanh toán {ActiveInvoice.PatientPay:N0} đ bằng Chuyển khoản cho hóa đơn {ActiveInvoice.InvoiceCode}?\n\nLưu ý: Sau khi thanh toán, hóa đơn sẽ được khóa chỉnh sửa (BR-09).";

        if (!_confirmAction("Xác nhận thanh toán", summary))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _billingService.ProcessPaymentAsync(new ProcessPaymentRequest(
                ActiveInvoice.InvoiceId,
                SelectedPaymentMethod,
                cashReceived,
                _cashierName));

            IsError = !result.Succeeded;
            StatusMessage = result.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        await ReloadInvoicesAsync(clearStatus: false, keepInvoiceId: ActiveInvoice.InvoiceId);
    }

    [RelayCommand(CanExecute = nameof(CanProposeDiscount))]
    private async Task ProposeDiscountAsync()
    {
        if (ActiveInvoice is null)
        {
            return;
        }

        var message = _openProposeDiscountDialog(ActiveInvoice);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        IsError = false;
        StatusMessage = message;
        await ReloadInvoicesAsync(clearStatus: false, keepInvoiceId: ActiveInvoice.InvoiceId);
    }

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private void PrintInvoice(InvoiceSummaryRowViewModel? row = null)
    {
        var invoice = row?.Model ?? ActiveInvoice;
        if (invoice is null)
        {
            return;
        }

        _openPrintPreview(invoice);
    }

    private async Task ReloadInvoicesAsync(bool clearStatus, int? keepInvoiceId = null)
    {
        IsBusy = true;
        if (clearStatus)
        {
            StatusMessage = string.Empty;
            IsError = false;
        }

        try
        {
            var targetId = keepInvoiceId ?? ActiveInvoice?.InvoiceId;
            var query = new InvoiceQuery(
                SearchText,
                SelectedStatusFilter?.Status,
                FilterDate.HasValue ? DateOnly.FromDateTime(FilterDate.Value) : null);

            var items = await _billingService.SearchInvoicesAsync(query);

            Invoices.Clear();
            foreach (var detail in items)
            {
                Invoices.Add(new InvoiceSummaryRowViewModel(detail));
            }

            IsListEmpty = Invoices.Count == 0;
            TotalInvoicesCount = Invoices.Count;
            UnpaidInvoicesCount = Invoices.Count(x => x.IsUnpaid);
            PaidInvoicesCount = Invoices.Count(x => x.IsPaid);
            var collected = items.Where(x => x.Status == InvoiceStatuses.Paid).Sum(x => x.PatientPay);
            CollectedRevenueDisplay = $"{collected:N0} đ";

            var nextRow = Invoices.FirstOrDefault(r => r.InvoiceId == targetId) ?? Invoices.FirstOrDefault();
            SelectedInvoiceRow = nextRow;
            SetActiveInvoice(nextRow?.Model);
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
            Invoices.Clear();
            SetActiveInvoice(null);
            IsListEmpty = true;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsError = true;
            StatusMessage = "Không thể tải danh sách hóa đơn. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetActiveInvoice(InvoiceDetail? invoice)
    {
        ActiveLineItems.Clear();
        CashSuggestions.Clear();

        if (invoice is not null)
        {
            foreach (var line in invoice.LineItems)
            {
                ActiveLineItems.Add(new InvoiceLineItemViewModel(line));
            }

            SelectedPaymentMethod = invoice.PaymentMethod is PaymentMethods.BankTransfer
                ? PaymentMethods.BankTransfer
                : PaymentMethods.Cash;

            BuildCashSuggestions(invoice.PatientPay);
            CashReceivedText = invoice.Status == InvoiceStatuses.Unpaid
                ? (CashSuggestions.FirstOrDefault()?.Amount ?? invoice.PatientPay).ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))
                : string.Empty;
        }
        else
        {
            CashReceivedText = string.Empty;
        }

        ActiveInvoice = invoice;
    }

    private void BuildCashSuggestions(decimal amount)
    {
        if (amount <= 0)
        {
            CashSuggestions.Add(new CashSuggestionOption(0, "0 đ"));
            return;
        }

        var candidates = new SortedSet<decimal> { amount };

        static decimal RoundUp(decimal value, decimal step) =>
            Math.Ceiling(value / step) * step;

        candidates.Add(RoundUp(amount, 10_000m));
        candidates.Add(RoundUp(amount, 50_000m));
        candidates.Add(RoundUp(amount, 100_000m));
        if (amount < 500_000m)
        {
            candidates.Add(500_000m);
        }
        else if (amount < 1_000_000m)
        {
            candidates.Add(1_000_000m);
        }

        foreach (var value in candidates.Take(4))
        {
            var label = value == amount
                ? "Đủ tiền"
                : value >= 1_000_000m
                    ? $"{value / 1_000_000m:0.##}tr"
                    : $"{value / 1_000m:0}k";
            CashSuggestions.Add(new CashSuggestionOption(value, label));
        }
    }

    private bool TryParseCashInput(out decimal value)
    {
        var digits = new string((CashReceivedText ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
        {
            value = 0m;
            return false;
        }

        return decimal.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
