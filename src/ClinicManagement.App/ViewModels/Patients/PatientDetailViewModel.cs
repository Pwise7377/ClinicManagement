using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using ClinicManagement.App.Services.Patients;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Patients;

public enum InsuranceBannerKind
{
    None,
    Valid,
    Expired,
    Error
}

public partial class PatientDetailViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly IPatientService _patientService;
    private readonly IInsuranceLookupService _insuranceLookupService;
    private readonly string _currentUserDisplayName;
    private readonly Func<int, string, Task> _onSavedAsync;
    private readonly Func<int, Task>? _onViewClinicalVisitAsync;
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

    private PatientListItem? _loadedPatient;
    private bool _isHydrating;

    public PatientDetailViewModel(
        IPatientService patientService,
        IInsuranceLookupService insuranceLookupService,
        bool canManagePatients,
        bool canEditTier,
        bool canViewClinicalDetails,
        string currentUserDisplayName,
        Func<int, string, Task> onSavedAsync,
        Func<int, Task>? onViewClinicalVisitAsync = null)
    {
        _patientService = patientService ?? throw new ArgumentNullException(nameof(patientService));
        _insuranceLookupService = insuranceLookupService ?? throw new ArgumentNullException(nameof(insuranceLookupService));
        CanManagePatients = canManagePatients;
        CanEditTier = canEditTier;
        CanViewClinicalDetails = canViewClinicalDetails;
        _currentUserDisplayName = string.IsNullOrWhiteSpace(currentUserDisplayName)
            ? "Nhân viên tiếp đón"
            : currentUserDisplayName;
        _onSavedAsync = onSavedAsync ?? throw new ArgumentNullException(nameof(onSavedAsync));
        _onViewClinicalVisitAsync = canViewClinicalDetails ? onViewClinicalVisitAsync : null;

        Genders = ["Nam", "Nữ", "Khác"];
    }

    public bool CanManagePatients { get; }
    public bool IsReadOnlyMode => !CanManagePatients;
    public bool CanEditTier { get; }
    public bool CanViewClinicalDetails { get; }
    public bool CanInspectClinicalVisits => CanViewClinicalDetails && _onViewClinicalVisitAsync is not null;
    public bool IsReceptionistPrivacyMode => !CanViewClinicalDetails;

    public IReadOnlyList<string> Genders { get; }
    public ObservableCollection<PatientTierOption> Tiers { get; } = [];
    public ObservableCollection<InsuranceLevelOption> InsuranceLevels { get; } = [];
    public ObservableCollection<AllergyDraftItem> Allergies { get; } = [];
    public ObservableCollection<PatientVisitRowViewModel> Visits { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckInsuranceCommand))]
    private bool _hasPatient;

    [ObservableProperty]
    private int _patientId;

    [ObservableProperty]
    private string _patientCode = string.Empty;

    [ObservableProperty]
    private string _patientTypeBadge = string.Empty;

    [ObservableProperty]
    private bool _isReturningPatient;

    [ObservableProperty]
    private string _lastUpdatedSummary = string.Empty;

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AgeLabel))]
    private DateTime? _dateOfBirth;

    [ObservableProperty]
    private string _gender = "Nam";

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadOnlyTierDisplay))]
    private PatientTierOption? _selectedTier;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoInsuranceMessageVisible))]
    [NotifyCanExecuteChangedFor(nameof(CheckInsuranceCommand))]
    private bool _hasInsuranceCard;

    [ObservableProperty]
    private string _insuranceCardNumber = string.Empty;

    [ObservableProperty]
    private InsuranceLevelOption? _selectedInsuranceLevel;

    [ObservableProperty]
    private DateTime? _insuranceExpiryDate;

    [ObservableProperty]
    private string _insuranceBannerMessage = string.Empty;

    [ObservableProperty]
    private string _insuranceCheckedTimestamp = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInsuranceBanner))]
    [NotifyPropertyChangedFor(nameof(IsInsuranceBannerValid))]
    [NotifyPropertyChangedFor(nameof(IsInsuranceBannerExpired))]
    [NotifyPropertyChangedFor(nameof(IsInsuranceBannerError))]
    private InsuranceBannerKind _insuranceBannerKind = InsuranceBannerKind.None;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckInsuranceCommand))]
    private bool _isCheckingInsurance;

    [ObservableProperty]
    private bool _isAddingAllergy;

    [ObservableProperty]
    private string _newAllergyIngredient = string.Empty;

    [ObservableProperty]
    private string _newAllergyNote = string.Empty;

    [ObservableProperty]
    private string _allergyError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAllergies))]
    private int _allergyCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVisits))]
    private int _visitCount;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckInsuranceCommand))]
    private bool _isSaving;

    [ObservableProperty]
    private string _footerMessage = "Chọn một bệnh nhân ở danh sách để xem hoặc cập nhật hồ sơ.";

    [ObservableProperty]
    private bool _isFooterError;

    [ObservableProperty]
    private bool _isFooterSuccess;

    public string AgeLabel
    {
        get
        {
            if (!DateOfBirth.HasValue)
            {
                return "Ngày sinh *";
            }

            var today = DateOnly.FromDateTime(DateTime.Today);
            var dob = DateOnly.FromDateTime(DateOfBirth.Value);
            var age = today.Year - dob.Year;
            if (dob > today.AddYears(-age))
            {
                age--;
            }

            age = Math.Max(0, age);
            return $"Ngày sinh * ({age} tuổi)";
        }
    }

    public string ReadOnlyTierDisplay => SelectedTier?.DisplayName ?? "Thường";
    public bool NoInsuranceMessageVisible => !HasInsuranceCard;
    public bool ShowInsuranceBanner => HasInsuranceCard && InsuranceBannerKind != InsuranceBannerKind.None;
    public bool IsInsuranceBannerValid => InsuranceBannerKind == InsuranceBannerKind.Valid;
    public bool IsInsuranceBannerExpired => InsuranceBannerKind == InsuranceBannerKind.Expired;
    public bool IsInsuranceBannerError => InsuranceBannerKind == InsuranceBannerKind.Error;
    public bool HasAllergies => AllergyCount > 0;
    public bool HasVisits => VisitCount > 0;

    public string FullNameError => GetFieldError(nameof(FullName));
    public string DateOfBirthError => GetFieldError(nameof(DateOfBirth));
    public string GenderError => GetFieldError(nameof(Gender));
    public string PhoneError => GetFieldError(nameof(Phone));
    public string AddressError => GetFieldError(nameof(Address));
    public string InsuranceCardNumberError => GetFieldError(nameof(InsuranceCardNumber));
    public string InsuranceLevelError => GetFieldError(nameof(SelectedInsuranceLevel));
    public string InsuranceExpiryDateError => GetFieldError(nameof(InsuranceExpiryDate));

    public string AllergySectionNote => IsReceptionistPrivacyMode
        ? "Bác sĩ phụ trách lưu ý khi kê đơn. Lễ tân chỉ ghi nhận hoạt chất dị ứng (bảo mật chi tiết lâm sàng — BR-13)."
        : "Cảnh báo phản vệ sẽ hiển thị cho bác sĩ khi kê đơn thuốc (RX-06).";

    public string VisitSectionNote => IsReceptionistPrivacyMode
        ? "* Tóm tắt lượt khám hành chính phục vụ tiếp đón & hỗ trợ hẹn tái khám (không hiển thị chẩn đoán, triệu chứng và đơn thuốc — BR-13)."
        : CanInspectClinicalVisits
            ? "* Lịch sử các lượt khám của bệnh nhân — nhấn \"Xem\" để tra cứu chi tiết hồ sơ bệnh án lâm sàng (REC-02, REC-06)."
            : "* Lịch sử các lượt khám và lịch tái khám dự kiến của bệnh nhân (REC-02, REC-06).";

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

    public void UpdateLookups(PatientLookups lookups)
    {
        ArgumentNullException.ThrowIfNull(lookups);

        _isHydrating = true;
        try
        {
            var currentTierId = SelectedTier?.TierId;
            var currentLevelId = SelectedInsuranceLevel?.LevelId;

            Tiers.Clear();
            foreach (var tier in lookups.Tiers)
            {
                Tiers.Add(tier);
            }

            InsuranceLevels.Clear();
            foreach (var level in lookups.InsuranceLevels)
            {
                InsuranceLevels.Add(level);
            }

            if (HasPatient)
            {
                SelectedTier = Tiers.FirstOrDefault(t => t.TierId == currentTierId) ?? Tiers.FirstOrDefault();
                SelectedInsuranceLevel = InsuranceLevels.FirstOrDefault(l => l.LevelId == currentLevelId) ?? InsuranceLevels.FirstOrDefault();
            }
        }
        finally
        {
            _isHydrating = false;
        }
    }

    public void LoadPatient(PatientListItem? patient)
    {
        _loadedPatient = patient;
        ClearAllFieldErrors();

        _isHydrating = true;
        try
        {
            Allergies.Clear();
            Visits.Clear();
            IsAddingAllergy = false;
            NewAllergyIngredient = string.Empty;
            NewAllergyNote = string.Empty;
            AllergyError = string.Empty;
            IsFooterError = false;
            IsFooterSuccess = false;

            if (patient is null)
            {
                HasPatient = false;
                PatientId = 0;
                PatientCode = string.Empty;
                PatientTypeBadge = string.Empty;
                IsReturningPatient = false;
                LastUpdatedSummary = string.Empty;
                FullName = string.Empty;
                DateOfBirth = null;
                Gender = Genders[0];
                Phone = string.Empty;
                Address = string.Empty;
                SelectedTier = Tiers.FirstOrDefault();
                HasInsuranceCard = false;
                InsuranceCardNumber = string.Empty;
                SelectedInsuranceLevel = InsuranceLevels.FirstOrDefault();
                InsuranceExpiryDate = null;
                InsuranceBannerKind = InsuranceBannerKind.None;
                InsuranceBannerMessage = string.Empty;
                InsuranceCheckedTimestamp = string.Empty;
                AllergyCount = 0;
                VisitCount = 0;
                HasUnsavedChanges = false;
                FooterMessage = "Chưa có hồ sơ bệnh nhân nào được chọn.";
                return;
            }

            HasPatient = true;
            PatientId = patient.PatientId;
            PatientCode = patient.PatientCode;
            IsReturningPatient = patient.IsReturningPatient;
            PatientTypeBadge = patient.IsReturningPatient
                ? $"BN cũ • {patient.VisitCount} lượt"
                : "BN mới";
            LastUpdatedSummary = $"Cập nhật cuối: {patient.EffectiveLastUpdatedAt:dd/MM/yyyy HH:mm} • {patient.EffectiveLastUpdatedBy}";

            FullName = patient.FullName;
            DateOfBirth = patient.DateOfBirth.ToDateTime(TimeOnly.MinValue);
            Gender = Genders.Contains(patient.Gender) ? patient.Gender : Genders[0];
            Phone = patient.Phone;
            Address = patient.Address;
            SelectedTier = Tiers.FirstOrDefault(t => t.TierId == patient.TierId) ?? Tiers.FirstOrDefault();

            HasInsuranceCard = !string.IsNullOrWhiteSpace(patient.InsuranceCardNumber);
            InsuranceCardNumber = patient.InsuranceCardNumber ?? string.Empty;
            SelectedInsuranceLevel = patient.InsuranceLevelId.HasValue
                ? InsuranceLevels.FirstOrDefault(l => l.LevelId == patient.InsuranceLevelId.Value) ?? InsuranceLevels.FirstOrDefault()
                : InsuranceLevels.FirstOrDefault();
            InsuranceExpiryDate = patient.InsuranceExpiryDate?.ToDateTime(TimeOnly.MinValue);

            UpdateDefaultInsuranceBanner(patient);

            foreach (var allergy in patient.Allergies)
            {
                Allergies.Add(new AllergyDraftItem(allergy.ActiveIngredient, allergy.Note));
            }
            AllergyCount = Allergies.Count;

            for (var i = 0; i < patient.Visits.Count; i++)
            {
                Visits.Add(new PatientVisitRowViewModel(patient.Visits[i], isLatest: i == 0));
            }
            VisitCount = Visits.Count;

            HasUnsavedChanges = false;
            FooterMessage = "Sẵn sàng lưu trữ";
        }
        finally
        {
            _isHydrating = false;
        }
    }

    private void UpdateDefaultInsuranceBanner(PatientListItem patient)
    {
        if (string.IsNullOrWhiteSpace(patient.InsuranceCardNumber))
        {
            InsuranceBannerKind = InsuranceBannerKind.None;
            InsuranceBannerMessage = string.Empty;
            InsuranceCheckedTimestamp = string.Empty;
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (patient.InsuranceExpiryDate.HasValue && patient.InsuranceExpiryDate.Value < today)
        {
            InsuranceBannerKind = InsuranceBannerKind.Expired;
            InsuranceBannerMessage = $"Thẻ hết hạn từ {patient.InsuranceExpiryDate.Value:dd/MM/yyyy} — không áp dụng BHYT (BR-07).";
            InsuranceCheckedTimestamp = "Hết hạn";
        }
        else if (patient.InsuranceExpiryDate.HasValue)
        {
            var coverage = patient.InsuranceCoveragePercent.HasValue
                ? $"mức hưởng {patient.InsuranceCoveragePercent.Value:0.#}%"
                : "còn hiệu lực";
            InsuranceBannerKind = InsuranceBannerKind.Valid;
            InsuranceBannerMessage = $"Thẻ BHYT còn hiệu lực ({coverage}) — nhấn Kiểm tra để đối chiếu BHXH.";
            InsuranceCheckedTimestamp = $"HSD: {patient.InsuranceExpiryDate.Value:dd/MM/yyyy}";
        }
        else
        {
            InsuranceBannerKind = InsuranceBannerKind.None;
            InsuranceBannerMessage = string.Empty;
            InsuranceCheckedTimestamp = string.Empty;
        }
    }

    partial void OnFullNameChanged(string value)
    {
        ClearFieldError(nameof(FullName), nameof(FullNameError));
        MarkDirtyIfUserEdit();
    }

    partial void OnDateOfBirthChanged(DateTime? value)
    {
        ClearFieldError(nameof(DateOfBirth), nameof(DateOfBirthError));
        MarkDirtyIfUserEdit();
    }

    partial void OnGenderChanged(string value)
    {
        ClearFieldError(nameof(Gender), nameof(GenderError));
        MarkDirtyIfUserEdit();
    }

    partial void OnPhoneChanged(string value)
    {
        ClearFieldError(nameof(Phone), nameof(PhoneError));
        MarkDirtyIfUserEdit();
    }

    partial void OnAddressChanged(string value)
    {
        ClearFieldError(nameof(Address), nameof(AddressError));
        MarkDirtyIfUserEdit();
    }

    partial void OnSelectedTierChanged(PatientTierOption? value)
    {
        MarkDirtyIfUserEdit();
    }

    partial void OnHasInsuranceCardChanged(bool value)
    {
        if (!_isHydrating)
        {
            if (!value)
            {
                ClearFieldError(nameof(InsuranceCardNumber), nameof(InsuranceCardNumberError));
                ClearFieldError(nameof(SelectedInsuranceLevel), nameof(InsuranceLevelError));
                ClearFieldError(nameof(InsuranceExpiryDate), nameof(InsuranceExpiryDateError));
                InsuranceBannerKind = InsuranceBannerKind.None;
                InsuranceBannerMessage = string.Empty;
                InsuranceCheckedTimestamp = string.Empty;
            }
            else
            {
                SelectedInsuranceLevel ??= InsuranceLevels.FirstOrDefault();
                InsuranceExpiryDate ??= DateTime.Today.AddYears(1);
            }

            MarkDirtyIfUserEdit();
        }
    }

    partial void OnInsuranceCardNumberChanged(string value)
    {
        ClearFieldError(nameof(InsuranceCardNumber), nameof(InsuranceCardNumberError));
        MarkDirtyIfUserEdit();
    }

    partial void OnSelectedInsuranceLevelChanged(InsuranceLevelOption? value)
    {
        ClearFieldError(nameof(SelectedInsuranceLevel), nameof(InsuranceLevelError));
        MarkDirtyIfUserEdit();
    }

    partial void OnInsuranceExpiryDateChanged(DateTime? value)
    {
        ClearFieldError(nameof(InsuranceExpiryDate), nameof(InsuranceExpiryDateError));
        if (!_isHydrating && HasInsuranceCard && value.HasValue)
        {
            var expiry = DateOnly.FromDateTime(value.Value);
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (expiry < today)
            {
                InsuranceBannerKind = InsuranceBannerKind.Expired;
                InsuranceBannerMessage = $"Thẻ BHYT đã hết hạn từ {expiry:dd/MM/yyyy} — hệ thống không áp dụng miễn giảm BHYT (BR-07).";
                InsuranceCheckedTimestamp = "Hết hạn";
            }
            else if (InsuranceBannerKind == InsuranceBannerKind.Expired)
            {
                InsuranceBannerKind = InsuranceBannerKind.Valid;
                InsuranceBannerMessage = $"Hạn thẻ mới ({expiry:dd/MM/yyyy}) còn hiệu lực — lưu hồ sơ để áp dụng.";
                InsuranceCheckedTimestamp = $"HSD: {expiry:dd/MM/yyyy}";
            }
        }

        MarkDirtyIfUserEdit();
    }

    partial void OnNewAllergyIngredientChanged(string value) => AllergyError = string.Empty;

    private void MarkDirtyIfUserEdit()
    {
        if (_isHydrating || !HasPatient)
        {
            return;
        }

        HasUnsavedChanges = true;
        IsFooterError = false;
        IsFooterSuccess = false;
        FooterMessage = "Có thay đổi chưa lưu";
    }

    private bool CanCheckInsurance() => HasPatient && HasInsuranceCard && !IsCheckingInsurance && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanCheckInsurance))]
    private async Task CheckInsuranceAsync()
    {
        IsCheckingInsurance = true;
        try
        {
            var result = await _insuranceLookupService.LookupAsync(InsuranceCardNumber);
            if (!string.IsNullOrWhiteSpace(result.NormalizedCardNumber) && CanManagePatients)
            {
                InsuranceCardNumber = result.NormalizedCardNumber;
            }

            if (result.SuggestedLevelId.HasValue && CanManagePatients)
            {
                var matchedLevel = InsuranceLevels.FirstOrDefault(l => l.LevelId == result.SuggestedLevelId.Value);
                if (matchedLevel is not null)
                {
                    SelectedInsuranceLevel = matchedLevel;
                }
            }

            if (result.ExpiryDate.HasValue && CanManagePatients)
            {
                InsuranceExpiryDate = result.ExpiryDate.Value.ToDateTime(TimeOnly.MinValue);
            }

            InsuranceBannerMessage = string.IsNullOrWhiteSpace(result.BenefitGroupLabel)
                ? result.Message
                : $"{result.Message} ({result.BenefitGroupLabel})";
            InsuranceCheckedTimestamp = $"Đồng bộ lúc {result.CheckedAt:HH:mm:ss}";
            InsuranceBannerKind = result.IsValid
                ? InsuranceBannerKind.Valid
                : result.IsExpired
                    ? InsuranceBannerKind.Expired
                    : InsuranceBannerKind.Error;
        }
        finally
        {
            IsCheckingInsurance = false;
        }
    }

    [RelayCommand]
    private void ToggleAddAllergy()
    {
        if (!CanManagePatients)
        {
            return;
        }

        IsAddingAllergy = !IsAddingAllergy;
        AllergyError = string.Empty;
        if (!IsAddingAllergy)
        {
            NewAllergyIngredient = string.Empty;
            NewAllergyNote = string.Empty;
        }
    }

    [RelayCommand]
    private void AddAllergy()
    {
        if (!CanManagePatients || !HasPatient)
        {
            return;
        }

        var ingredient = NewAllergyIngredient?.Trim() ?? string.Empty;
        var note = NewAllergyNote?.Trim() ?? string.Empty;

        if (ingredient.Length == 0 || ingredient.Length > 100)
        {
            AllergyError = "Vui lòng nhập tên hoạt chất gây dị ứng (tối đa 100 ký tự).";
            return;
        }

        if (note.Length > 200)
        {
            AllergyError = "Ghi chú phản ứng tối đa 200 ký tự.";
            return;
        }

        if (Allergies.Any(a => string.Equals(a.ActiveIngredient, ingredient, StringComparison.OrdinalIgnoreCase)))
        {
            AllergyError = "Hoạt chất này đã có trong danh sách dị ứng.";
            return;
        }

        Allergies.Add(new AllergyDraftItem(ingredient, note));
        AllergyCount = Allergies.Count;
        NewAllergyIngredient = string.Empty;
        NewAllergyNote = string.Empty;
        AllergyError = string.Empty;
        IsAddingAllergy = false;
        MarkDirtyIfUserEdit();
    }

    [RelayCommand]
    private void RemoveAllergy(AllergyDraftItem? item)
    {
        if (!CanManagePatients || item is null)
        {
            return;
        }

        if (Allergies.Remove(item))
        {
            AllergyCount = Allergies.Count;
            MarkDirtyIfUserEdit();
        }
    }

    [RelayCommand]
    private async Task ViewClinicalVisitAsync(PatientVisitRowViewModel? row)
    {
        if (!CanInspectClinicalVisits || row is null || _onViewClinicalVisitAsync is null)
        {
            return;
        }

        try
        {
            await _onViewClinicalVisitAsync(row.VisitId);
        }
        catch (UnauthorizedAccessException ex)
        {
            IsFooterError = true;
            IsFooterSuccess = false;
            FooterMessage = ex.Message;
        }
    }

    private bool CanRevert() => HasPatient && HasUnsavedChanges && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanRevert))]
    private void Revert()
    {
        LoadPatient(_loadedPatient);
        FooterMessage = "Đã hoàn tác các thay đổi chưa lưu.";
    }

    private bool CanSave() => HasPatient && CanManagePatients && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (_loadedPatient is null)
        {
            return;
        }

        IsFooterError = false;
        IsFooterSuccess = false;

        if (!ValidateAll())
        {
            IsFooterError = true;
            FooterMessage = "Vui lòng kiểm tra lại các trường thông tin còn thiếu hoặc chưa hợp lệ.";
            return;
        }

        IsSaving = true;
        try
        {
            var normalizedPhone = (Phone ?? string.Empty).Trim().Replace(".", string.Empty).Replace(" ", string.Empty);
            var request = new PatientSaveRequest(
                _loadedPatient.PatientId,
                FullName.Trim(),
                DateOnly.FromDateTime(DateOfBirth!.Value),
                Gender.Trim(),
                normalizedPhone,
                Address.Trim(),
                SelectedTier?.TierId ?? _loadedPatient.TierId,
                HasInsuranceCard ? InsuranceCardNumber.Trim().Replace(" ", string.Empty).ToUpperInvariant() : null,
                HasInsuranceCard ? SelectedInsuranceLevel?.LevelId : null,
                HasInsuranceCard && InsuranceExpiryDate.HasValue
                    ? DateOnly.FromDateTime(InsuranceExpiryDate.Value)
                    : null,
                Allergies.Select(a => new PatientAllergyInput(a.ActiveIngredient, a.Note)).ToList(),
                _currentUserDisplayName);

            var result = await _patientService.SaveAsync(request);
            if (!result.Succeeded)
            {
                IsFooterError = true;
                FooterMessage = result.Message;
                return;
            }

            HasUnsavedChanges = false;
            await _onSavedAsync(_loadedPatient.PatientId, result.Message);
            IsFooterSuccess = true;
            FooterMessage = result.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsFooterError = true;
            FooterMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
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

        var phone = (Phone ?? string.Empty).Trim().Replace(".", string.Empty).Replace(" ", string.Empty);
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
            var cardNumber = (InsuranceCardNumber ?? string.Empty).Trim().Replace(" ", string.Empty);
            SetFieldError(
                nameof(InsuranceCardNumber),
                nameof(InsuranceCardNumberError),
                cardNumber.Length == 0
                    ? "Vui lòng nhập mã thẻ BHYT."
                    : cardNumber.Length < 10 || cardNumber.Length > 15 || !cardNumber.All(char.IsAsciiLetterOrDigit)
                        ? "Mã thẻ BHYT gồm 10 đến 15 ký tự chữ hoặc số."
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
    }

    private void ClearAllFieldErrors()
    {
        var keys = _errors.Keys.ToList();
        _errors.Clear();
        foreach (var key in keys)
        {
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(key));
        }

        OnPropertyChanged(nameof(FullNameError));
        OnPropertyChanged(nameof(DateOfBirthError));
        OnPropertyChanged(nameof(GenderError));
        OnPropertyChanged(nameof(PhoneError));
        OnPropertyChanged(nameof(AddressError));
        OnPropertyChanged(nameof(InsuranceCardNumberError));
        OnPropertyChanged(nameof(InsuranceLevelError));
        OnPropertyChanged(nameof(InsuranceExpiryDateError));
        OnPropertyChanged(nameof(HasErrors));
    }
}
