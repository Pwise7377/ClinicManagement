using System.Globalization;
using System.Text.RegularExpressions;
using ClinicManagement.App.Services.Staff;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Staff;

public sealed partial class DoctorFormViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IStaffManagementService _staffService;
    private readonly int? _editingDoctorId;
    private readonly Action<DoctorListItem, string> _onSaved;

    public DoctorFormViewModel(
        IStaffManagementService staffService,
        DoctorListItem? existing,
        IReadOnlyList<StaffSpecialtyOption> specialties,
        IReadOnlyList<LinkableAccountOption> linkableAccounts,
        Action<DoctorListItem, string> onSaved)
    {
        _staffService = staffService ?? throw new ArgumentNullException(nameof(staffService));
        _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
        _editingDoctorId = existing?.DoctorId;

        Specialties = specialties;
        var accountOptions = new List<AccountPickerOption>
        {
            new(null, "— Chưa gắn tài khoản đăng nhập —")
        };
        foreach (var acc in linkableAccounts)
        {
            accountOptions.Add(new(acc.AccountId, acc.DisplayLabel));
        }

        AccountOptions = accountOptions;

        if (existing is not null)
        {
            DialogTitle = $"Chỉnh sửa hồ sơ bác sĩ — {existing.Code}";
            CodeDisplay = existing.Code;
            FullName = existing.FullName;
            Phone = existing.Phone;
            SelectedSpecialty = Specialties.FirstOrDefault(s => s.SpecialtyId == existing.SpecialtyId) ?? Specialties.FirstOrDefault();
            BaseSalaryText = ((long)Math.Round(existing.BaseSalary, 0)).ToString(CultureInfo.InvariantCulture);
            RevenueShareText = existing.RevenueShareRate.ToString("0.##", CultureInfo.InvariantCulture);
            SelectedAccount = AccountOptions.FirstOrDefault(a => a.AccountId == existing.AccountId) ?? AccountOptions[0];
            IsActive = existing.IsActive;
        }
        else
        {
            DialogTitle = "Thêm bác sĩ chuyên khoa mới";
            CodeDisplay = "Tự động tạo (BSxx)";
            SelectedSpecialty = Specialties.FirstOrDefault();
            BaseSalaryText = "20000000";
            RevenueShareText = "15";
            SelectedAccount = AccountOptions[0];
            IsActive = true;
        }
    }

    public string DialogTitle { get; }
    public string CodeDisplay { get; }
    public IReadOnlyList<StaffSpecialtyOption> Specialties { get; }
    public IReadOnlyList<AccountPickerOption> AccountOptions { get; }

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private StaffSpecialtyOption? _selectedSpecialty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SalaryPreview))]
    [NotifyPropertyChangedFor(nameof(CompensationFormulaPreview))]
    private string _baseSalaryText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompensationFormulaPreview))]
    private string _revenueShareText = string.Empty;

    [ObservableProperty]
    private AccountPickerOption? _selectedAccount;

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _fullNameError = string.Empty;

    [ObservableProperty]
    private string _phoneError = string.Empty;

    [ObservableProperty]
    private string _specialtyError = string.Empty;

    [ObservableProperty]
    private string _salaryError = string.Empty;

    [ObservableProperty]
    private string _revenueShareError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    public string SalaryPreview =>
        TryParseMoney(BaseSalaryText, out var amount) && amount >= 0
            ? string.Format(ViCulture, "Lương cứng: {0:N0} VNĐ / tháng", amount)
            : "Nhập số nguyên dương (VD: 20000000)";

    public string CompensationFormulaPreview
    {
        get
        {
            var salaryText = TryParseMoney(BaseSalaryText, out var amount) && amount >= 0
                ? string.Format(ViCulture, "{0:N0} đ", amount)
                : "Lương cứng";
            var rateText = TryParsePercent(RevenueShareText, out var rate) && rate is >= 0 and <= 100
                ? $"{rate:0.##}%"
                : "0%";
            return $"Công thức BR-17: Thu nhập tháng = {salaryText} + {rateText} × doanh thu hóa đơn đã thanh toán.";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        FullNameError = string.Empty;
        PhoneError = string.Empty;
        SpecialtyError = string.Empty;
        SalaryError = string.Empty;
        RevenueShareError = string.Empty;
        FormError = string.Empty;

        var valid = true;
        if (string.IsNullOrWhiteSpace(FullName))
        {
            FullNameError = "Vui lòng nhập họ tên bác sĩ.";
            valid = false;
        }

        var normalizedPhone = Regex.Replace(Phone?.Trim() ?? string.Empty, @"[\s\-\.]", string.Empty);
        if (!Regex.IsMatch(normalizedPhone, @"^0\d{9}$"))
        {
            PhoneError = "Số điện thoại phải gồm 10 chữ số và bắt đầu bằng 0.";
            valid = false;
        }

        if (SelectedSpecialty is null)
        {
            SpecialtyError = "Vui lòng chọn chuyên khoa chính của bác sĩ (BR-04).";
            valid = false;
        }

        if (!TryParseMoney(BaseSalaryText, out var baseSalary) || baseSalary < 0)
        {
            SalaryError = "Lương cứng phải là số hợp lệ lớn hơn hoặc bằng 0.";
            valid = false;
        }

        if (!TryParsePercent(RevenueShareText, out var shareRate) || shareRate < 0 || shareRate > 100)
        {
            RevenueShareError = "Tỷ lệ chia doanh thu phải nằm trong khoảng 0 – 100%.";
            valid = false;
        }

        if (!valid)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _staffService.SaveDoctorAsync(new DoctorSaveRequest(
                DoctorId: _editingDoctorId,
                FullName: FullName.Trim(),
                Phone: normalizedPhone,
                SpecialtyId: SelectedSpecialty!.SpecialtyId,
                BaseSalary: baseSalary,
                RevenueShareRate: shareRate,
                AccountId: SelectedAccount?.AccountId,
                IsActive: IsActive));

            if (!result.Succeeded || result.Data is null)
            {
                FormError = result.Message;
                return;
            }

            _onSaved(result.Data, result.Message);
        }
        catch (Exception ex)
        {
            FormError = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static bool TryParseMoney(string? raw, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Replace(".", string.Empty, StringComparison.Ordinal)
                         .Replace(",", string.Empty, StringComparison.Ordinal)
                         .Replace(" ", string.Empty, StringComparison.Ordinal)
                         .Replace("đ", string.Empty, StringComparison.OrdinalIgnoreCase);

        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private static bool TryParsePercent(string? raw, out decimal percent)
    {
        percent = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Trim().Replace("%", string.Empty, StringComparison.Ordinal).Replace(",", ".", StringComparison.Ordinal);
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out percent);
    }
}
