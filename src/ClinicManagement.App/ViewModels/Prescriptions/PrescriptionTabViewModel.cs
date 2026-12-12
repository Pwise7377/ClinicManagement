using System.Collections.ObjectModel;
using System.Data.Common;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Prescriptions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Prescriptions;

/// <summary>
/// ViewModel for Tab 2 ("2. Kê đơn thuốc") inside the Doctor's Examination workspace (RX-01..RX-06, NFR-08).
/// Cleanly separated from ExaminationViewModel so branch feature/prescriptions-backend only swaps IPrescriptionService.
/// </summary>
public partial class PrescriptionTabViewModel : ObservableObject
{
    private readonly IPrescriptionService _prescriptionService;
    private readonly Action<ExaminationSessionDetail, int?, string, string, DateOnly?, IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine>> _openPrintPreview;
    private readonly Func<string, string, bool> _confirmAction;
    private readonly Action<PrescriptionDetailModel> _onPrescriptionSaved;
    private readonly Action _onDirtyStateChanged;

    private ExaminationSessionDetail? _session;
    private List<MedicineCatalogItem> _allCatalogMedicines = [];
    private bool _isHydrating;
    private bool _isSelectingFromDropdown;
    private string _lastAppliedDefaultDosage = string.Empty;

    public PrescriptionTabViewModel(
        IPrescriptionService prescriptionService,
        Action<ExaminationSessionDetail, int?, string, string, DateOnly?, IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine>> openPrintPreview,
        Func<string, string, bool> confirmAction,
        Action<PrescriptionDetailModel> onPrescriptionSaved,
        Action onDirtyStateChanged)
    {
        _prescriptionService = prescriptionService ?? throw new ArgumentNullException(nameof(prescriptionService));
        _openPrintPreview = openPrintPreview ?? throw new ArgumentNullException(nameof(openPrintPreview));
        _confirmAction = confirmAction ?? throw new ArgumentNullException(nameof(confirmAction));
        _onPrescriptionSaved = onPrescriptionSaved ?? throw new ArgumentNullException(nameof(onPrescriptionSaved));
        _onDirtyStateChanged = onDirtyStateChanged ?? throw new ArgumentNullException(nameof(onDirtyStateChanged));
    }

    public bool IsMockDataSource => _prescriptionService.IsMockDataSource;

    public ObservableCollection<MedicinePickerOptionViewModel> FilteredMedicines { get; } = [];
    public ObservableCollection<PrescriptionItemRowViewModel> Items { get; } = [];

    // =========================================================================
    // SESSION CONTEXT & LOCK STATE
    // =========================================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagnosis))]
    [NotifyPropertyChangedFor(nameof(DiagnosisDisplay))]
    private string _diagnosisSnapshot = string.Empty;

    [ObservableProperty]
    private string _doctorNoteSnapshot = string.Empty;

    [ObservableProperty]
    private DateOnly? _followUpDateSnapshot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSavedPrescription))]
    [NotifyPropertyChangedFor(nameof(PrescriptionBadgeLabel))]
    private int? _prescriptionId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditPrescription))]
    [NotifyPropertyChangedFor(nameof(IsPrescriptionReadOnly))]
    [NotifyPropertyChangedFor(nameof(ReadOnlyNotice))]
    [NotifyCanExecuteChangedFor(nameof(AddMedicineCommand))]
    [NotifyCanExecuteChangedFor(nameof(SavePrescriptionCommand))]
    private bool _canDoctorEditSession;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditPrescription))]
    [NotifyPropertyChangedFor(nameof(IsPrescriptionReadOnly))]
    [NotifyPropertyChangedFor(nameof(ReadOnlyNotice))]
    [NotifyCanExecuteChangedFor(nameof(AddMedicineCommand))]
    [NotifyCanExecuteChangedFor(nameof(SavePrescriptionCommand))]
    private bool _isLockedByPaidInvoice;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddMedicineCommand))]
    [NotifyCanExecuteChangedFor(nameof(SavePrescriptionCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintPrescriptionCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _hasUnsavedPrescriptionChanges;

    // =========================================================================
    // MEDICINE QUICK-ADD PICKER STATE
    // =========================================================================

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isDropdownOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedMedicine))]
    [NotifyPropertyChangedFor(nameof(SelectedMedicineSummary))]
    [NotifyPropertyChangedFor(nameof(SelectedMedicineHasAllergy))]
    [NotifyPropertyChangedFor(nameof(SelectedMedicineAllergyNotice))]
    [NotifyPropertyChangedFor(nameof(SelectedMedicineOutOfStock))]
    [NotifyCanExecuteChangedFor(nameof(AddMedicineCommand))]
    private MedicinePickerOptionViewModel? _selectedMedicine;

    [ObservableProperty]
    private string _draftQuantityText = "1";

    [ObservableProperty]
    private string _draftDosage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPickerError))]
    private string _pickerError = string.Empty;

    // =========================================================================
    // LIVE TOTALS, SAFETY COUNTS & FEEDBACK
    // =========================================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems))]
    [NotifyPropertyChangedFor(nameof(ItemCountBadge))]
    [NotifyCanExecuteChangedFor(nameof(SavePrescriptionCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintPrescriptionCommand))]
    private int _itemCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAllergyConflicts))]
    [NotifyPropertyChangedFor(nameof(HasAnyAlert))]
    [NotifyPropertyChangedFor(nameof(SafetyAlertSummary))]
    private int _allergyConflictCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStockErrors))]
    [NotifyPropertyChangedFor(nameof(HasAnyAlert))]
    [NotifyPropertyChangedFor(nameof(SafetyAlertSummary))]
    [NotifyCanExecuteChangedFor(nameof(SavePrescriptionCommand))]
    private int _stockExceededCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalMedicineCostDisplay))]
    private decimal _totalMedicineCost;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedBhytCoverageDisplay))]
    [NotifyPropertyChangedFor(nameof(HasEstimatedBhytCoverage))]
    private decimal _estimatedBhytCoverage;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isStatusError;

    [ObservableProperty]
    private bool _isStatusSuccess;

    // =========================================================================
    // COMPUTED PROPERTIES
    // =========================================================================

    public bool CanEditPrescription => CanDoctorEditSession && !IsLockedByPaidInvoice;
    public bool IsPrescriptionReadOnly => !CanEditPrescription;

    public string ReadOnlyNotice => IsLockedByPaidInvoice
        ? "Hóa đơn của lượt khám này đã thanh toán — đơn thuốc được khóa chỉ đọc để bảo toàn chứng từ tài chính (BR-09)."
        : !CanDoctorEditSession
            ? "Hồ sơ thuộc bác sĩ phụ trách khác — bạn chỉ có quyền xem đơn thuốc (REC-03)."
            : string.Empty;

    public bool HasDiagnosis => !string.IsNullOrWhiteSpace(DiagnosisSnapshot);
    public string DiagnosisDisplay => HasDiagnosis
        ? DiagnosisSnapshot.Trim()
        : "Chưa nhập chẩn đoán — vui lòng bổ sung ở Tab 1 (Khám & Chẩn đoán)";

    public bool HasSavedPrescription => PrescriptionId.HasValue;
    public string PrescriptionBadgeLabel => PrescriptionId.HasValue ? $"Đơn #{PrescriptionId.Value}" : "Chưa lưu đơn";

    public bool HasSelectedMedicine => SelectedMedicine is not null;
    public bool SelectedMedicineHasAllergy => SelectedMedicine?.HasAllergyConflict == true;
    public bool SelectedMedicineOutOfStock => SelectedMedicine?.IsOutOfStock == true;

    public string SelectedMedicineSummary => SelectedMedicine is null
        ? string.Empty
        : $"{SelectedMedicine.ActiveIngredient} • {SelectedMedicine.PriceDisplay} • {SelectedMedicine.StockBadgeText}";

    public string SelectedMedicineAllergyNotice => SelectedMedicine?.HasAllergyConflict == true
        ? $"⚠ CẢNH BÁO DỊ ỨNG (RX-06): {SelectedMedicine.AllergyTooltip}"
        : string.Empty;

    public bool HasPickerError => !string.IsNullOrWhiteSpace(PickerError);
    public bool HasItems => ItemCount > 0;
    public string ItemCountBadge => ItemCount.ToString();

    public bool HasAllergyConflicts => AllergyConflictCount > 0;
    public bool HasStockErrors => StockExceededCount > 0;
    public bool HasAnyAlert => HasAllergyConflicts || HasStockErrors;

    public string SafetyAlertSummary
    {
        get
        {
            if (!HasAnyAlert)
            {
                return string.Empty;
            }

            List<string> parts = [];
            if (AllergyConflictCount > 0)
            {
                parts.Add($"{AllergyConflictCount} thuốc cảnh báo dị ứng nguy hiểm (RX-06)");
            }
            if (StockExceededCount > 0)
            {
                parts.Add($"{StockExceededCount} thuốc vượt tồn kho (RX-02)");
            }

            return $"Cần xử lý: {string.Join(" • ", parts)}";
        }
    }

    public string TotalMedicineCostDisplay => $"{TotalMedicineCost:N0} đ";
    public bool HasEstimatedBhytCoverage => EstimatedBhytCoverage > 0;
    public string EstimatedBhytCoverageDisplay => $"BHYT hỗ trợ dự kiến: ~{EstimatedBhytCoverage:N0} đ";

    // =========================================================================
    // LIFECYCLE / SYNC FROM EXAMINATION VIEWMODEL
    // =========================================================================

    public async Task LoadForSessionAsync(
        ExaminationSessionDetail session,
        string currentDiagnosis,
        string currentNote,
        DateOnly? currentFollowUpDate)
    {
        ArgumentNullException.ThrowIfNull(session);

        _isHydrating = true;
        IsBusy = true;
        try
        {
            _session = session;
            CanDoctorEditSession = session.CanCurrentDoctorEdit;
            DiagnosisSnapshot = currentDiagnosis;
            DoctorNoteSnapshot = currentNote;
            FollowUpDateSnapshot = currentFollowUpDate;

            SearchText = string.Empty;
            IsDropdownOpen = false;
            SelectedMedicine = null;
            DraftQuantityText = "1";
            DraftDosage = string.Empty;
            _lastAppliedDefaultDosage = string.Empty;
            PickerError = string.Empty;
            IsStatusError = false;
            IsStatusSuccess = false;

            var catalog = await _prescriptionService.SearchMedicinesAsync(keyword: null);
            _allCatalogMedicines = catalog.ToList();
            RebuildFilteredMedicines(string.Empty);

            var existing = await _prescriptionService.GetPrescriptionByAppointmentAsync(session.AppointmentId);
            ApplyLoadedPrescription(existing);

            HasUnsavedPrescriptionChanges = false;
            StatusMessage = existing is not null
                ? $"Đã tải đơn thuốc #{existing.PrescriptionId} ({existing.Items.Count} khoản)."
                : "Chưa có đơn thuốc cho lượt khám này. Chọn thuốc ở khung trên để bắt đầu kê đơn.";
        }
        catch (UnauthorizedAccessException ex)
        {
            IsStatusError = true;
            StatusMessage = ex.Message;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsStatusError = true;
            StatusMessage = "Không thể tải danh mục thuốc hoặc đơn thuốc hiện tại.";
        }
        finally
        {
            IsBusy = false;
            _isHydrating = false;
        }
    }

    public void SyncClinicalContext(string diagnosis, string note, DateOnly? followUpDate)
    {
        DiagnosisSnapshot = diagnosis;
        DoctorNoteSnapshot = note;
        FollowUpDateSnapshot = followUpDate;
    }

    public void ClearSession()
    {
        _isHydrating = true;
        try
        {
            _session = null;
            Items.Clear();
            FilteredMedicines.Clear();
            PrescriptionId = null;
            IsLockedByPaidInvoice = false;
            CanDoctorEditSession = false;
            HasUnsavedPrescriptionChanges = false;
            SelectedMedicine = null;
            SearchText = string.Empty;
            IsDropdownOpen = false;
            DraftQuantityText = "1";
            DraftDosage = string.Empty;
            PickerError = string.Empty;
            RecalculateSummary();
        }
        finally
        {
            _isHydrating = false;
        }
    }

    // =========================================================================
    // SEARCH & PICKER HANDLERS
    // =========================================================================

    partial void OnSearchTextChanged(string value)
    {
        PickerError = string.Empty;
        if (_isHydrating || _isSelectingFromDropdown)
        {
            return;
        }

        if (SelectedMedicine is not null &&
            !string.Equals(SelectedMedicine.Name, value.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            SelectedMedicine = null;
        }

        RebuildFilteredMedicines(value);
        IsDropdownOpen = FilteredMedicines.Count > 0;
    }

    partial void OnDraftQuantityTextChanged(string value) => PickerError = string.Empty;
    partial void OnDraftDosageChanged(string value) => PickerError = string.Empty;

    public void OpenMedicineSuggestions()
    {
        if (!CanEditPrescription)
        {
            return;
        }

        RebuildFilteredMedicines(SelectedMedicine is not null &&
            string.Equals(SelectedMedicine.Name, SearchText.Trim(), StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : SearchText);
        IsDropdownOpen = FilteredMedicines.Count > 0;
    }

    [RelayCommand]
    private void SelectMedicine(MedicinePickerOptionViewModel? option)
    {
        if (option is null)
        {
            return;
        }

        _isSelectingFromDropdown = true;
        try
        {
            SelectedMedicine = option;
            SearchText = option.Name;
            IsDropdownOpen = false;
            PickerError = string.Empty;

            if (string.IsNullOrWhiteSpace(DraftDosage) ||
                string.Equals(DraftDosage.Trim(), _lastAppliedDefaultDosage, StringComparison.Ordinal))
            {
                DraftDosage = option.DefaultDosage;
                _lastAppliedDefaultDosage = option.DefaultDosage;
            }
        }
        finally
        {
            _isSelectingFromDropdown = false;
        }
    }

    [RelayCommand]
    private void ApplyDosageChip(string? template)
    {
        if (!CanEditPrescription || string.IsNullOrWhiteSpace(template))
        {
            return;
        }

        DraftDosage = string.IsNullOrWhiteSpace(DraftDosage)
            ? template.Trim()
            : $"{DraftDosage.Trim()}, {template.Trim()}";
    }

    private bool CanAddMedicine() => CanEditPrescription && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAddMedicine))]
    private void AddMedicine()
    {
        PickerError = string.Empty;

        var chosen = SelectedMedicine;
        if (chosen is null && !string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            chosen = FilteredMedicines.FirstOrDefault(m =>
                string.Equals(m.Name, term, StringComparison.OrdinalIgnoreCase))
                ?? (FilteredMedicines.Count == 1 ? FilteredMedicines[0] : null);
        }

        if (chosen is null)
        {
            PickerError = "Vui lòng chọn một loại thuốc từ danh sách gợi ý trước khi thêm.";
            OpenMedicineSuggestions();
            return;
        }

        if (!int.TryParse(DraftQuantityText?.Trim(), out var quantity) || quantity <= 0)
        {
            PickerError = "Số lượng kê phải là số nguyên lớn hơn 0.";
            return;
        }

        var dosage = string.IsNullOrWhiteSpace(DraftDosage)
            ? chosen.DefaultDosage
            : DraftDosage.Trim();

        if (string.IsNullOrWhiteSpace(dosage))
        {
            PickerError = "Vui lòng nhập liều dùng và cách dùng cho thuốc (RX-01).";
            return;
        }

        var existingRow = Items.FirstOrDefault(i => i.MedicineId == chosen.MedicineId);
        if (existingRow is not null)
        {
            existingRow.Quantity += quantity;
            existingRow.Dosage = dosage;
            IsStatusError = false;
            IsStatusSuccess = false;
            StatusMessage = $"Đã cộng thêm {quantity} {chosen.Unit} vào \"{chosen.Name}\" (tổng: {existingRow.Quantity} {chosen.Unit}).";
        }
        else
        {
            var row = new PrescriptionItemRowViewModel(
                Items.Count + 1,
                chosen.MedicineId,
                chosen.Name,
                chosen.ActiveIngredient,
                chosen.Unit,
                chosen.Price,
                chosen.StockQuantity,
                chosen.IsInsuranceCovered,
                quantity,
                dosage,
                _session?.Allergies,
                HandleRowEdited);

            Items.Add(row);
            IsStatusError = row.HasAnyIssue;
            IsStatusSuccess = false;
            StatusMessage = row.HasAllergyConflict
                ? $"Cảnh báo dị ứng (RX-06): \"{row.MedicineName}\" trùng tiền sử dị ứng của bệnh nhân!"
                : row.IsStockExceeded
                    ? $"Cảnh báo tồn kho (RX-02): \"{row.MedicineName}\" vượt tồn kho khả dụng ({row.AvailableStock} {row.Unit})."
                    : $"Đã thêm \"{row.MedicineName}\" ({row.Quantity} {row.Unit}) vào đơn thuốc.";
        }

        // Reset quick-add inputs cleanly for rapid multi-drug entry
        _isSelectingFromDropdown = true;
        try
        {
            SelectedMedicine = null;
            SearchText = string.Empty;
            DraftQuantityText = "1";
            DraftDosage = string.Empty;
            _lastAppliedDefaultDosage = string.Empty;
            IsDropdownOpen = false;
            RebuildFilteredMedicines(string.Empty);
        }
        finally
        {
            _isSelectingFromDropdown = false;
        }

        MarkPrescriptionDirty();
        RecalculateSummary();
    }

    // =========================================================================
    // ROW INLINE ACTIONS
    // =========================================================================

    [RelayCommand]
    private void IncrementRowQuantity(PrescriptionItemRowViewModel? row)
    {
        if (!CanEditPrescription || row is null)
        {
            return;
        }

        row.Increment();
    }

    [RelayCommand]
    private void DecrementRowQuantity(PrescriptionItemRowViewModel? row)
    {
        if (!CanEditPrescription || row is null)
        {
            return;
        }

        row.Decrement();
    }

    [RelayCommand]
    private void ClampRowStock(PrescriptionItemRowViewModel? row)
    {
        if (!CanEditPrescription || row is null)
        {
            return;
        }

        row.ClampToAvailableStock();
        IsStatusError = false;
        StatusMessage = $"Đã điều chỉnh \"{row.MedicineName}\" về mức tối đa theo tồn kho ({row.Quantity} {row.Unit}).";
    }

    [RelayCommand]
    private void RemoveItem(PrescriptionItemRowViewModel? row)
    {
        if (!CanEditPrescription || row is null)
        {
            return;
        }

        if (Items.Remove(row))
        {
            ReindexItems();
            MarkPrescriptionDirty();
            RecalculateSummary();
            IsStatusError = false;
            IsStatusSuccess = false;
            StatusMessage = $"Đã gỡ \"{row.MedicineName}\" khỏi đơn thuốc.";
        }
    }

    // =========================================================================
    // SAVE & PRINT COMMANDS (RX-01..RX-06, NFR-08)
    // =========================================================================

    private bool CanSavePrescription() =>
        CanEditPrescription && !IsBusy && HasItems && !HasStockErrors;

    [RelayCommand(CanExecute = nameof(CanSavePrescription))]
    public async Task<bool> SavePrescriptionAsync()
    {
        if (_session is null || !CanEditPrescription)
        {
            return false;
        }

        IsStatusError = false;
        IsStatusSuccess = false;

        if (Items.Count == 0)
        {
            IsStatusError = true;
            StatusMessage = "Đơn thuốc chưa có loại thuốc nào. Vui lòng thêm thuốc trước khi lưu.";
            return false;
        }

        if (HasStockErrors)
        {
            IsStatusError = true;
            StatusMessage = "Còn thuốc có số lượng vượt quá tồn kho (RX-02). Vui lòng giảm số lượng hoặc gỡ thuốc trước khi lưu.";
            return false;
        }

        var missingDosage = Items.FirstOrDefault(i => i.IsDosageMissing);
        if (missingDosage is not null)
        {
            IsStatusError = true;
            StatusMessage = $"Vui lòng nhập liều dùng & cách dùng cho \"{missingDosage.MedicineName}\" (RX-01).";
            return false;
        }

        var allowAllergyOverride = false;
        if (HasAllergyConflicts)
        {
            var conflictDrugs = string.Join(", ", Items.Where(i => i.HasAllergyConflict).Select(i => i.MedicineName));
            var confirmed = _confirmAction(
                "Cảnh báo dị ứng thuốc nguy hiểm (RX-06)",
                $"Đơn thuốc đang chứa thuốc có nguy cơ dị ứng với bệnh nhân: {conflictDrugs}.\n\nKhuyến cáo: KHÔNG kê đơn các hoạt chất trùng tiền sử dị ứng.\nBạn có CHẮC CHẮN muốn xác nhận lưu ngoại lệ lâm sàng cho đơn thuốc này không?");

            if (!confirmed)
            {
                IsStatusError = true;
                StatusMessage = "Đã hủy lưu đơn thuốc để bác sĩ gỡ hoặc đổi thuốc gây dị ứng (RX-06).";
                return false;
            }

            allowAllergyOverride = true;
        }

        IsBusy = true;
        try
        {
            var inputs = Items
                .Select(i => new PrescriptionItemInput(i.MedicineId, i.Quantity, i.Dosage.Trim()))
                .ToList();

            var request = new SavePrescriptionRequest(
                _session.AppointmentId,
                _session.CurrentVisit?.VisitId,
                _session.PatientId,
                _session.Allergies,
                inputs,
                allowAllergyOverride);

            var result = await _prescriptionService.SavePrescriptionAsync(request);
            if (!result.Succeeded || result.Prescription is null)
            {
                IsStatusError = true;
                StatusMessage = result.Message;
                return false;
            }

            // Refresh catalog stocks after deduction (RX-03)
            var refreshedCatalog = await _prescriptionService.SearchMedicinesAsync(keyword: null);
            _allCatalogMedicines = refreshedCatalog.ToList();
            RebuildFilteredMedicines(SearchText);

            _isHydrating = true;
            try
            {
                ApplyLoadedPrescription(result.Prescription);
                HasUnsavedPrescriptionChanges = false;
            }
            finally
            {
                _isHydrating = false;
            }

            IsStatusSuccess = true;
            StatusMessage = result.Message;
            _onPrescriptionSaved(result.Prescription);
            _onDirtyStateChanged();
            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsStatusError = true;
            StatusMessage = ex.Message;
            return false;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsStatusError = true;
            StatusMessage = "Không thể lưu đơn thuốc. Vui lòng kiểm tra kết nối và thử lại.";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanPrintPrescription() => _session is not null && !IsBusy && HasItems;

    [RelayCommand(CanExecute = nameof(CanPrintPrescription))]
    private void PrintPrescription()
    {
        if (_session is null || Items.Count == 0)
        {
            return;
        }

        var printableLines = Items.Select(i => i.ToPrintableLine()).ToList();
        _openPrintPreview(
            _session,
            PrescriptionId,
            DiagnosisSnapshot,
            DoctorNoteSnapshot,
            FollowUpDateSnapshot,
            printableLines);
    }

    // =========================================================================
    // INTERNAL HELPERS
    // =========================================================================

    private void ApplyLoadedPrescription(PrescriptionDetailModel? detail)
    {
        Items.Clear();

        if (detail is null)
        {
            PrescriptionId = null;
            IsLockedByPaidInvoice = false;
            RecalculateSummary();
            return;
        }

        PrescriptionId = detail.PrescriptionId;
        IsLockedByPaidInvoice = detail.IsLockedByPaidInvoice;

        var idx = 1;
        foreach (var item in detail.Items)
        {
            Items.Add(new PrescriptionItemRowViewModel(
                idx++,
                item.MedicineId,
                item.MedicineName,
                item.ActiveIngredient,
                item.Unit,
                item.UnitPrice,
                item.StockQuantity,
                item.IsInsuranceCovered,
                item.Quantity,
                item.Dosage,
                _session?.Allergies,
                HandleRowEdited));
        }

        RecalculateSummary();
    }

    private void RebuildFilteredMedicines(string? keyword)
    {
        var term = keyword?.Trim() ?? string.Empty;
        IEnumerable<MedicineCatalogItem> source = _allCatalogMedicines;

        if (term.Length > 0)
        {
            source = source.Where(m =>
                m.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                m.ActiveIngredient.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        FilteredMedicines.Clear();
        foreach (var med in source.Take(50))
        {
            FilteredMedicines.Add(new MedicinePickerOptionViewModel(med, _session?.Allergies));
        }
    }

    private void HandleRowEdited()
    {
        if (_isHydrating)
        {
            return;
        }

        MarkPrescriptionDirty();
        RecalculateSummary();
    }

    private void MarkPrescriptionDirty()
    {
        if (_isHydrating)
        {
            return;
        }

        HasUnsavedPrescriptionChanges = true;
        _onDirtyStateChanged();
    }

    private void ReindexItems()
    {
        for (var i = 0; i < Items.Count; i++)
        {
            Items[i].Index = i + 1;
        }
    }

    private void RecalculateSummary()
    {
        ItemCount = Items.Count;
        AllergyConflictCount = Items.Count(i => i.HasAllergyConflict);
        StockExceededCount = Items.Count(i => i.IsStockExceeded);
        TotalMedicineCost = Items.Sum(i => i.LineTotal);

        if (_session is { IsInsuranceValid: true, InsuranceCoveragePercent: > 0 } s)
        {
            var bhytSubtotal = Items.Where(i => i.IsInsuranceCovered).Sum(i => i.LineTotal);
            EstimatedBhytCoverage = Math.Round(bhytSubtotal * (s.InsuranceCoveragePercent.Value / 100m), 0);
        }
        else
        {
            EstimatedBhytCoverage = 0m;
        }
    }
}
