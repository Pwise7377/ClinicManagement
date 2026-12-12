using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using ClinicManagement.App.Services.Patients;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Patients;

public partial class PatientFormViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly IPatientService _patientService;
    private readonly Action<string>? _onSaved;
    private readonly int? _patientId;
    private readonly string? _updatedBy;
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

    public PatientFormViewModel(
        IPatientService patientService,
        PatientLookups lookups,
        bool canEditTier,
        PatientListItem? existing = null,
        Action<string>? onSaved = null,
        string? updatedBy = null)
    {
        _patientService = patientService ?? throw new ArgumentNullException(nameof(patientService));
        ArgumentNullException.ThrowIfNull(lookups);

        _onSaved = onSaved;
        _patientId = existing?.PatientId;
        _updatedBy = updatedBy;
        IsEditMode = existing is not null;
        CanEditTier = canEditTier;
        PatientCodeDisplay = existing?.PatientCode ?? "Tự sinh sau khi lưu";

        Genders = ["Nam", "Nữ", "Khác"];
        Tiers = lookups.Tiers;
        InsuranceLevels = lookups.InsuranceLevels;

        if (existing is not null)
        {
            _fullName = existing.FullName;
            _dateOfBirth = existing.DateOfBirth.ToDateTime(TimeOnly.MinValue);
            _gender = Genders.Contains(existing.Gender) ? existing.Gender : Genders[0];
            _phone = existing.Phone;
            _address = existing.Address;
            _selectedTier = Tiers.FirstOrDefault(t => t.TierId == existing.TierId) ?? Tiers.FirstOrDefault();

            _hasInsuranceCard = !string.IsNullOrWhiteSpace(existing.InsuranceCardNumber);
            _insuranceCardNumber = existing.InsuranceCardNumber ?? string.Empty;
            _selectedInsuranceLevel = existing.InsuranceLevelId.HasValue
                ? InsuranceLevels.FirstOrDefault(l => l.LevelId == existing.InsuranceLevelId.Value)
                : InsuranceLevels.FirstOrDefault();
            _insuranceExpiryDate = existing.InsuranceExpiryDate?.ToDateTime(TimeOnly.MinValue);

            foreach (var allergy in existing.Allergies)
            {
                Allergies.Add(new AllergyDraftItem(allergy.ActiveIngredient, allergy.Note));
            }
        }
        else
        {
            _dateOfBirth = new DateTime(1995, 1, 1);
            _gender = Genders[0];
            _selectedTier = Tiers.FirstOrDefault(t => t.TierId == 1) ?? Tiers.FirstOrDefault();
            _selectedInsuranceLevel = InsuranceLevels.FirstOrDefault();
            _insuranceExpiryDate = DateTime.Today.AddYears(1);
        }
    }

    public bool IsEditMode { get; }
    public bool CanEditTier { get; }
    public string DialogTitle => IsEditMode ? $"Chỉnh sửa bệnh nhân — {PatientCodeDisplay}" : "Thêm bệnh nhân mới";
    public string SubmitButtonText => IsEditMode ? "Lưu thay đổi" : "Thêm bệnh nhân";
    public string PatientCodeDisplay { get; }
    public string TierHint => CanEditTier
        ? "Admin có thể thiết lập hạng Thường / VIP / VVIP cho bệnh nhân."
        : "Chỉ Quản trị viên (Admin) được thay đổi hạng khách hàng.";

    public IReadOnlyList<string> Genders { get; }
    public IReadOnlyList<PatientTierOption> Tiers { get; }
    public IReadOnlyList<InsuranceLevelOption> InsuranceLevels { get; }
    public ObservableCollection<AllergyDraftItem> Allergies { get; } = [];

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private DateTime? _dateOfBirth;

    [ObservableProperty]
    private string _gender = "Nam";

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    private PatientTierOption? _selectedTier;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InsuranceExpiryWarning))]
    private bool _hasInsuranceCard;

    [ObservableProperty]
    private string _insuranceCardNumber = string.Empty;

    [ObservableProperty]
    private InsuranceLevelOption? _selectedInsuranceLevel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InsuranceExpiryWarning))]
    private DateTime? _insuranceExpiryDate;

    [ObservableProperty]
    private string _newAllergyIngredient = string.Empty;

    [ObservableProperty]
    private string _newAllergyNote = string.Empty;

    [ObservableProperty]
    private string _allergyError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isBusy;

    public string FullNameError => GetFieldError(nameof(FullName));
    public string DateOfBirthError => GetFieldError(nameof(DateOfBirth));
    public string GenderError => GetFieldError(nameof(Gender));
    public string PhoneError => GetFieldError(nameof(Phone));
    public string AddressError => GetFieldError(nameof(Address));
    public string InsuranceCardNumberError => GetFieldError(nameof(InsuranceCardNumber));
    public string InsuranceLevelError => GetFieldError(nameof(SelectedInsuranceLevel));
    public string InsuranceExpiryDateError => GetFieldError(nameof(InsuranceExpiryDate));

    public string InsuranceExpiryWarning =>
        HasInsuranceCard && InsuranceExpiryDate.HasValue && InsuranceExpiryDate.Value.Date < DateTime.Today
            ? "Lưu ý: Thẻ BHYT đã hết hạn tại ngày hôm nay, hệ thống sẽ không áp dụng quyền lợi BHYT (BR-07)."
            : string.Empty;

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

    partial void OnFullNameChanged(string value) => ClearFieldError(nameof(FullName), nameof(FullNameError));
    partial void OnDateOfBirthChanged(DateTime? value) => ClearFieldError(nameof(DateOfBirth), nameof(DateOfBirthError));
    partial void OnGenderChanged(string value) => ClearFieldError(nameof(Gender), nameof(GenderError));
    partial void OnPhoneChanged(string value) => ClearFieldError(nameof(Phone), nameof(PhoneError));
    partial void OnAddressChanged(string value) => ClearFieldError(nameof(Address), nameof(AddressError));
    partial void OnInsuranceCardNumberChanged(string value) => ClearFieldError(nameof(InsuranceCardNumber), nameof(InsuranceCardNumberError));
    partial void OnSelectedInsuranceLevelChanged(InsuranceLevelOption? value) => ClearFieldError(nameof(SelectedInsuranceLevel), nameof(InsuranceLevelError));
    partial void OnInsuranceExpiryDateChanged(DateTime? value) => ClearFieldError(nameof(InsuranceExpiryDate), nameof(InsuranceExpiryDateError));
    partial void OnNewAllergyIngredientChanged(string value) => AllergyError = string.Empty;

    partial void OnHasInsuranceCardChanged(bool value)
    {
        if (!value)
        {
            ClearFieldError(nameof(InsuranceCardNumber), nameof(InsuranceCardNumberError));
            ClearFieldError(nameof(SelectedInsuranceLevel), nameof(InsuranceLevelError));
            ClearFieldError(nameof(InsuranceExpiryDate), nameof(InsuranceExpiryDateError));
        }
        else
        {
            SelectedInsuranceLevel ??= InsuranceLevels.FirstOrDefault();
            InsuranceExpiryDate ??= DateTime.Today.AddYears(1);
        }
    }

    [RelayCommand]
    private void AddAllergy()
    {
        var ingredient = NewAllergyIngredient?.Trim() ?? string.Empty;
        var note = NewAllergyNote?.Trim() ?? string.Empty;

        if (ingredient.Length == 0 || ingredient.Length > 100)
        {
            AllergyError = "Vui lòng nhập tên hoạt chất gây dị ứng (tối đa 100 ký tự).";
            return;
        }

        if (note.Length > 200)
        {
            AllergyError = "Ghi chú dị ứng tối đa 200 ký tự.";
            return;
        }

        if (Allergies.Any(a => string.Equals(a.ActiveIngredient, ingredient, StringComparison.OrdinalIgnoreCase)))
        {
            AllergyError = "Hoạt chất này đã có trong danh sách dị ứng.";
            return;
        }

        Allergies.Add(new AllergyDraftItem(ingredient, note));
        NewAllergyIngredient = string.Empty;
        NewAllergyNote = string.Empty;
        AllergyError = string.Empty;
    }

    [RelayCommand]
    private void RemoveAllergy(AllergyDraftItem? item)
    {
        if (item is not null)
        {
            Allergies.Remove(item);
        }
    }

    private bool CanSave() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        FormError = string.Empty;
        if (!ValidateAll())
        {
            FormError = "Vui lòng kiểm tra lại các trường thông tin còn thiếu hoặc chưa hợp lệ.";
            return;
        }

        IsBusy = true;
        try
        {
            var request = new PatientSaveRequest(
                _patientId,
                FullName.Trim(),
                DateOnly.FromDateTime(DateOfBirth!.Value),
                Gender.Trim(),
                Phone.Trim(),
                Address.Trim(),
                SelectedTier?.TierId ?? 1,
                HasInsuranceCard ? InsuranceCardNumber.Trim().ToUpperInvariant() : null,
                HasInsuranceCard ? SelectedInsuranceLevel?.LevelId : null,
                HasInsuranceCard && InsuranceExpiryDate.HasValue
                    ? DateOnly.FromDateTime(InsuranceExpiryDate.Value)
                    : null,
                Allergies.Select(a => new PatientAllergyInput(a.ActiveIngredient, a.Note)).ToList(),
                _updatedBy);

            var result = await _patientService.SaveAsync(request);
            if (result.Succeeded)
            {
                _onSaved?.Invoke(result.Message);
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

    private bool ValidateAll()
    {
        var fullName = FullName?.Trim() ?? string.Empty;
        SetFieldError(
            nameof(FullName),
            nameof(FullNameError),
            fullName.Length == 0
                ? "Vui lòng nhập họ và tên bệnh nhân."
                : fullName.Length > 100
                    ? "Họ và tên tối đa 100 ký tự."
                    : string.Empty);

        SetFieldError(
            nameof(DateOfBirth),
            nameof(DateOfBirthError),
            !DateOfBirth.HasValue
                ? "Vui lòng chọn ngày sinh."
                : DateOfBirth.Value.Date > DateTime.Today
                    ? "Ngày sinh không được ở tương lai."
                    : DateOfBirth.Value.Year < 1900
                        ? "Ngày sinh không hợp lệ."
                        : string.Empty);

        SetFieldError(
            nameof(Gender),
            nameof(GenderError),
            Gender is "Nam" or "Nữ" or "Khác" ? string.Empty : "Vui lòng chọn giới tính.");

        var phone = Phone?.Trim() ?? string.Empty;
        SetFieldError(
            nameof(Phone),
            nameof(PhoneError),
            phone.Length == 0
                ? "Vui lòng nhập số điện thoại."
                : phone.Length < 9 || phone.Length > 15 || !phone.All(char.IsAsciiDigit)
                    ? "Số điện thoại phải gồm 9 đến 15 chữ số."
                    : string.Empty);

        var address = Address?.Trim() ?? string.Empty;
        SetFieldError(
            nameof(Address),
            nameof(AddressError),
            address.Length == 0
                ? "Vui lòng nhập địa chỉ."
                : address.Length > 200
                    ? "Địa chỉ tối đa 200 ký tự."
                    : string.Empty);

        if (HasInsuranceCard)
        {
            var cardNumber = InsuranceCardNumber?.Trim() ?? string.Empty;
            SetFieldError(
                nameof(InsuranceCardNumber),
                nameof(InsuranceCardNumberError),
                cardNumber.Length == 0
                    ? "Vui lòng nhập mã thẻ BHYT."
                    : cardNumber.Length < 10 || cardNumber.Length > 15 || !cardNumber.All(char.IsAsciiLetterOrDigit)
                        ? "Mã thẻ BHYT gồm 10 đến 15 ký tự chữ hoặc số, không có khoảng trắng."
                        : string.Empty);

            SetFieldError(
                nameof(SelectedInsuranceLevel),
                nameof(InsuranceLevelError),
                SelectedInsuranceLevel is null ? "Vui lòng chọn mức hưởng BHYT." : string.Empty);

            SetFieldError(
                nameof(InsuranceExpiryDate),
                nameof(InsuranceExpiryDateError),
                !InsuranceExpiryDate.HasValue ? "Vui lòng chọn hạn sử dụng thẻ BHYT." : string.Empty);
        }
        else
        {
            ClearFieldError(nameof(InsuranceCardNumber), nameof(InsuranceCardNumberError));
            ClearFieldError(nameof(SelectedInsuranceLevel), nameof(InsuranceLevelError));
            ClearFieldError(nameof(InsuranceExpiryDate), nameof(InsuranceExpiryDateError));
        }

        return !HasErrors;
    }

    private string GetFieldError(string propertyName) =>
        _errors.TryGetValue(propertyName, out var message) ? message : string.Empty;

    private void SetFieldError(string propertyName, string errorPropertyName, string errorMessage)
    {
        if (string.IsNullOrEmpty(errorMessage))
        {
            ClearFieldError(propertyName, errorPropertyName);
            return;
        }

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
