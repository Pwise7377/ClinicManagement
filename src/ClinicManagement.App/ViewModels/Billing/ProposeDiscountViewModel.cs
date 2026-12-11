using System.Collections;
using System.ComponentModel;
using System.Globalization;
using ClinicManagement.App.Services.Billing;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Billing;

public partial class ProposeDiscountViewModel : ObservableObject, INotifyDataErrorInfo
{
    private const int MaxReasonLength = 200;
    private readonly IBillingService _billingService;
    private readonly InvoiceDetail _invoice;
    private readonly Action<string>? _onSubmitted;
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

    public ProposeDiscountViewModel(
        IBillingService billingService,
        InvoiceDetail invoice,
        Action<string>? onSubmitted = null)
    {
        _billingService = billingService ?? throw new ArgumentNullException(nameof(billingService));
        _invoice = invoice ?? throw new ArgumentNullException(nameof(invoice));
        _onSubmitted = onSubmitted;

        MaxAllowedAmount = Math.Max(0m, invoice.SubtotalAfterInsurance - invoice.TierDiscount);
        if (invoice.ManualDiscount > 0)
        {
            _amountText = invoice.ManualDiscount.ToString("0", CultureInfo.InvariantCulture);
            _reason = invoice.ManualDiscountReason ?? string.Empty;
        }
    }

    public string InvoiceCode => _invoice.InvoiceCode;
    public string PatientSummary => $"{_invoice.PatientName} ({_invoice.PatientCode})";
    public decimal MaxAllowedAmount { get; }
    public string MaxAllowedDisplay => $"{MaxAllowedAmount:N0} đ";

    [ObservableProperty]
    private string _amountText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CharCountDisplay))]
    private string _reason = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isBusy;

    public string AmountError => GetFieldError(nameof(AmountText));
    public string ReasonError => GetFieldError(nameof(Reason));
    public string CharCountDisplay => $"{(Reason?.Length ?? 0)} / {MaxReasonLength} ký tự";

    public bool HasErrors => _errors.Count > 0;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return _errors.Values.ToArray();
        }

        return _errors.TryGetValue(propertyName, out var message)
            ? new[] { message }
            : Array.Empty<string>();
    }

    partial void OnAmountTextChanged(string value) => ClearFieldError(nameof(AmountText), nameof(AmountError));
    partial void OnReasonChanged(string value) => ClearFieldError(nameof(Reason), nameof(ReasonError));

    private bool CanSubmit() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        FormError = string.Empty;

        var digits = new string((AmountText ?? string.Empty).Where(char.IsDigit).ToArray());
        if (!decimal.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            SetFieldError(nameof(AmountText), nameof(AmountError), "Vui lòng nhập số tiền giảm giá hợp lệ lớn hơn 0.");
        }
        else if (amount > MaxAllowedAmount)
        {
            SetFieldError(nameof(AmountText), nameof(AmountError), $"Số tiền giảm giá không được vượt quá {MaxAllowedDisplay}.");
        }
        else
        {
            ClearFieldError(nameof(AmountText), nameof(AmountError));
        }

        var trimmedReason = Reason?.Trim() ?? string.Empty;
        if (trimmedReason.Length == 0)
        {
            SetFieldError(nameof(Reason), nameof(ReasonError), "Vui lòng nhập lý do giảm giá (bắt buộc theo BR-08).");
        }
        else if (trimmedReason.Length > MaxReasonLength)
        {
            SetFieldError(nameof(Reason), nameof(ReasonError), $"Lý do tối đa {MaxReasonLength} ký tự.");
        }
        else
        {
            ClearFieldError(nameof(Reason), nameof(ReasonError));
        }

        if (HasErrors)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _billingService.ProposeManualDiscountAsync(
                new ProposeManualDiscountRequest(_invoice.InvoiceId, amount, trimmedReason));

            if (result.Succeeded)
            {
                _onSubmitted?.Invoke(result.Message);
                return;
            }

            FormError = result.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            FormError = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string GetFieldError(string propertyName) =>
        _errors.TryGetValue(propertyName, out var message) ? message : string.Empty;

    private void SetFieldError(string propertyName, string errorPropertyName, string errorMessage)
    {
        _errors[propertyName] = errorMessage;
        OnPropertyChanged(errorPropertyName);
        OnPropertyChanged(nameof(HasErrors));
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
    }

    private void ClearFieldError(string propertyName, string errorPropertyName)
    {
        if (_errors.Remove(propertyName))
        {
            OnPropertyChanged(errorPropertyName);
            OnPropertyChanged(nameof(HasErrors));
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
        }

        FormError = string.Empty;
    }
}
