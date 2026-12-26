using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data.Common;
using System.Globalization;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Prescriptions;
using ClinicManagement.App.ViewModels.Prescriptions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.ViewModels.MedicalRecords;

public partial class ExaminationViewModel : ObservableObject, INotifyDataErrorInfo
{
    private const int DiagnosisTabIndex = 0;
    private const int ServicesTabIndex = 1;
    private const int PrescriptionTabIndex = 2;
    private const int FollowUpTabIndex = 3;

    private static readonly CultureInfo ViCulture = new("vi-VN");

    private readonly IMedicalRecordService _medicalRecordService;
    private readonly Action<VisitRecordDetail> _openVisitDetailDialog;
    private readonly Action<ExaminationSessionDetail, string, string, DateOnly> _openFollowUpPrintPreview;
    private readonly Func<string, string, bool> _confirmAction;
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

    private bool _isHydrating;

    public ExaminationViewModel(
        IMedicalRecordService medicalRecordService,
        IPrescriptionService prescriptionService,
        Action<VisitRecordDetail> openVisitDetailDialog,
        Action<ExaminationSessionDetail, string, string, DateOnly> openFollowUpPrintPreview,
        Action<ExaminationSessionDetail, int?, string, string, DateOnly?, IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine>> openPrescriptionPrintPreview,
        Func<string, string, bool> confirmAction)
    {
        _medicalRecordService = medicalRecordService ?? throw new ArgumentNullException(nameof(medicalRecordService));
        ArgumentNullException.ThrowIfNull(prescriptionService);
        _openVisitDetailDialog = openVisitDetailDialog ?? throw new ArgumentNullException(nameof(openVisitDetailDialog));
        _openFollowUpPrintPreview = openFollowUpPrintPreview ?? throw new ArgumentNullException(nameof(openFollowUpPrintPreview));
        ArgumentNullException.ThrowIfNull(openPrescriptionPrintPreview);
        _confirmAction = confirmAction ?? throw new ArgumentNullException(nameof(confirmAction));

        Prescription = new PrescriptionTabViewModel(
            prescriptionService,
            openPrescriptionPrintPreview,
            confirmAction,
            HandlePrescriptionSaved,
            HandlePrescriptionDirtyChanged);
        VisitServices = new VisitServicesTabViewModel(medicalRecordService, HandleServicesChanged);
    }

    public PrescriptionTabViewModel Prescription { get; }
    public VisitServicesTabViewModel VisitServices { get; }

    public bool IsMockDataSource => _medicalRecordService.IsMockDataSource;

    public ObservableCollection<DoctorQueueRowViewModel> QueueItems { get; } = [];
    public ObservableCollection<ClinicalHistoryCardViewModel> PastVisits { get; } = [];
    public ObservableCollection<PatientAllergyInput> ActiveAllergies { get; } = [];

    // =========================================================================
    // MODE & QUEUE PROPERTIES
    // =========================================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExamView))]
    [NotifyCanExecuteChangedFor(nameof(CallNextPatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveDraftCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompleteExaminationCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintFollowUpSlipCommand))]
    private bool _isQueueView = true;

    public bool IsExamView => !IsQueueView;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DateHeading))]
    private DateTime _selectedDate = DateTime.Today;

    [ObservableProperty]
    private string _doctorHeaderBadge = "Bác sĩ khám bệnh";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll))]
    [NotifyPropertyChangedFor(nameof(IsFilterWaiting))]
    [NotifyPropertyChangedFor(nameof(IsFilterInProgress))]
    [NotifyPropertyChangedFor(nameof(IsFilterCompleted))]
    private string _activeStatusFilter = "Tất cả";

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private DoctorQueueRowViewModel? _selectedQueueItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQueueItems))]
    private int _totalCount;

    [ObservableProperty]
    private int _waitingCount;

    [ObservableProperty]
    private int _inProgressCount;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    private int _noShowCount;

    [ObservableProperty]
    private string _queueStatusMessage = string.Empty;

    [ObservableProperty]
    private bool _isQueueError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadQueueCommand))]
    [NotifyCanExecuteChangedFor(nameof(CallNextPatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveDraftCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompleteExaminationCommand))]
    private bool _isBusy;

    public bool HasQueueItems => QueueItems.Count > 0;
    public bool IsFilterAll => ActiveStatusFilter == "Tất cả";
    public bool IsFilterWaiting => ActiveStatusFilter == ExaminationStates.Waiting;
    public bool IsFilterInProgress => ActiveStatusFilter == ExaminationStates.InProgress;
    public bool IsFilterCompleted => ActiveStatusFilter == ExaminationStates.Completed;

    public string DateHeading
    {
        get
        {
            var raw = SelectedDate.ToString("dddd, dd/MM/yyyy", ViCulture);
            return raw.Length > 0 ? char.ToUpper(raw[0], ViCulture) + raw[1..] : raw;
        }
    }

    // =========================================================================
    // EXAMINATION SESSION PROPERTIES (REC-01 .. REC-05)
    // =========================================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveSession))]
    [NotifyPropertyChangedFor(nameof(CanEditCurrentSession))]
    [NotifyPropertyChangedFor(nameof(IsCurrentSessionReadOnly))]
    [NotifyPropertyChangedFor(nameof(SessionStateBadge))]
    [NotifyPropertyChangedFor(nameof(VisitCodeDisplay))]
    [NotifyPropertyChangedFor(nameof(PatientSummaryLine))]
    [NotifyPropertyChangedFor(nameof(InsuranceBadgeText))]
    [NotifyPropertyChangedFor(nameof(HasInsuranceCard))]
    [NotifyPropertyChangedFor(nameof(IsInsuranceValid))]
    [NotifyPropertyChangedFor(nameof(HasVipTier))]
    [NotifyPropertyChangedFor(nameof(TierBadgeText))]
    [NotifyPropertyChangedFor(nameof(PrescriptionLinkSummary))]
    [NotifyPropertyChangedFor(nameof(InvoiceLinkSummary))]
    [NotifyPropertyChangedFor(nameof(ServicesLinkSummary))]
    [NotifyPropertyChangedFor(nameof(ReadOnlyOwnershipNotice))]
    [NotifyCanExecuteChangedFor(nameof(SaveDraftCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompleteExaminationCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintFollowUpSlipCommand))]
    private ExaminationSessionDetail? _activeSession;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDiagnosisTab))]
    [NotifyPropertyChangedFor(nameof(IsServicesTab))]
    [NotifyPropertyChangedFor(nameof(IsPrescriptionTab))]
    [NotifyPropertyChangedFor(nameof(IsFollowUpTab))]
    [NotifyPropertyChangedFor(nameof(SessionStateBadge))]
    private int _activeTabIndex;

    public bool IsDiagnosisTab => ActiveTabIndex == DiagnosisTabIndex;
    public bool IsServicesTab => ActiveTabIndex == ServicesTabIndex;
    public bool IsPrescriptionTab => ActiveTabIndex == PrescriptionTabIndex;
    public bool IsFollowUpTab => ActiveTabIndex == FollowUpTabIndex;

    [ObservableProperty]
    private string _symptoms = string.Empty;

    [ObservableProperty]
    private string _diagnosis = string.Empty;

    [ObservableProperty]
    private string _note = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowUpOffsetSummary))]
    [NotifyCanExecuteChangedFor(nameof(PrintFollowUpSlipCommand))]
    private bool _hasFollowUpDate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowUpOffsetSummary))]
    [NotifyPropertyChangedFor(nameof(ActiveFollowUpOffsetDays))]
    [NotifyCanExecuteChangedFor(nameof(PrintFollowUpSlipCommand))]
    private DateTime? _followUpDate;

    [ObservableProperty]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private string _examFooterMessage = "Sẵn sàng ghi nhận hồ sơ khám lâm sàng.";

    [ObservableProperty]
    private bool _isExamFooterError;

    [ObservableProperty]
    private bool _isExamFooterSuccess;

    public bool HasActiveSession => ActiveSession is not null;
    public bool CanEditCurrentSession => ActiveSession?.CanCurrentDoctorEdit == true;
    public bool IsCurrentSessionReadOnly => !CanEditCurrentSession;
    public bool HasPastVisits => PastVisits.Count > 0;
    public bool HasAllergies => ActiveAllergies.Count > 0;
    public bool HasInsuranceCard => !string.IsNullOrWhiteSpace(ActiveSession?.InsuranceCardNumber);
    public bool IsInsuranceValid => ActiveSession?.IsInsuranceValid == true;
    public bool HasVipTier => (ActiveSession?.PatientTierDiscountPercent ?? 0m) > 0m;

    public string SessionStateBadge => ActiveSession switch
    {
        null => string.Empty,
        { CanCurrentDoctorEdit: false } => "CHỈ XEM (BÁC SĨ KHÁC)",
        { AppointmentStatus: "Đã khám" } => "ĐÃ KHÁM XONG",
        _ when IsServicesTab => "ĐANG KHÁM (CHỈ ĐỊNH DỊCH VỤ)",
        _ when IsPrescriptionTab => "ĐANG KHÁM (KÊ ĐƠN THUỐC)",
        _ when IsFollowUpTab => "ĐANG KHÁM (HẸN TÁI KHÁM)",
        _ => "ĐANG KHÁM LÂM SÀNG"
    };

    public string VisitCodeDisplay => ActiveSession?.CurrentVisit is not null
        ? $"{ActiveSession.CurrentVisit.VisitCode} • Đã lưu lúc {ActiveSession.CurrentVisit.CreatedAt:HH:mm dd/MM/yyyy}"
        : ActiveSession is not null
            ? $"{ActiveSession.AppointmentCode} • Hồ sơ mới chưa lưu"
            : string.Empty;

    public string PatientSummaryLine => ActiveSession is null
        ? string.Empty
        : $"{ActiveSession.PatientAge} tuổi ({ActiveSession.PatientDateOfBirth:yyyy}) / {ActiveSession.PatientGender} • SĐT: {ActiveSession.PatientPhone}";

    public string InsuranceBadgeText => ActiveSession is null || string.IsNullOrWhiteSpace(ActiveSession.InsuranceCardNumber)
        ? "Tự túc (Không BHYT)"
        : ActiveSession.IsInsuranceValid
            ? $"{ActiveSession.InsuranceCardNumber} • Hưởng {ActiveSession.InsuranceCoveragePercent:0.#}%"
            : $"{ActiveSession.InsuranceCardNumber} • Hết hạn (BR-07)";

    public string TierBadgeText => ActiveSession is null
        ? string.Empty
        : ActiveSession.PatientTierDiscountPercent > 0m
            ? $"{ActiveSession.PatientTierName} (-{ActiveSession.PatientTierDiscountPercent:0.#}%)"
            : ActiveSession.PatientTierName;

    public string PrescriptionLinkSummary
    {
        get
        {
            if (Prescription.HasItems)
            {
                return Prescription.HasSavedPrescription && !Prescription.HasUnsavedPrescriptionChanges
                    ? $"Đã kê {Prescription.ItemCount} thuốc (Đơn #{Prescription.PrescriptionId})"
                    : $"Đang soạn {Prescription.ItemCount} thuốc (chưa lưu)";
            }

            var visit = ActiveSession?.CurrentVisit;
            if (visit is null || visit.PrescriptionItems.Count == 0)
            {
                return "Chưa kê đơn thuốc";
            }

            return $"Đã kê {visit.PrescriptionItems.Count} thuốc (Đơn #{visit.PrescriptionId})";
        }
    }

    public string ServicesLinkSummary
    {
        get
        {
            var names = string.Join(", ", VisitServices.Items.Select(s => s.ServiceName));
            if (VisitServices.HasUnsavedServiceChanges)
            {
                return names.Length == 0 ? "Đã gỡ hết dịch vụ (chưa lưu)" : $"{names} (chưa lưu)";
            }

            return names.Length == 0 ? "Chưa chỉ định dịch vụ cận lâm sàng" : names;
        }
    }

    public string InvoiceLinkSummary
    {
        get
        {
            var visit = ActiveSession?.CurrentVisit;
            if (visit is null || !visit.InvoiceId.HasValue)
            {
                return "Chưa lập hóa đơn";
            }

            var status = string.Equals(visit.InvoiceStatus, "Paid", StringComparison.OrdinalIgnoreCase)
                ? "Đã thanh toán"
                : "Chưa thanh toán";
            return $"HĐ #{visit.InvoiceId.Value} ({status})";
        }
    }

    public string ReadOnlyOwnershipNotice => ActiveSession is { CanCurrentDoctorEdit: false }
        ? $"Hồ sơ này thuộc lịch hẹn của {ActiveSession.DoctorName} — bạn chỉ có quyền xem (REC-03)."
        : string.Empty;

    public int ActiveFollowUpOffsetDays
    {
        get
        {
            if (!HasFollowUpDate || !FollowUpDate.HasValue || ActiveSession is null)
            {
                return 0;
            }

            var visitDate = DateOnly.FromDateTime(ActiveSession.AppointmentStartTime);
            var target = DateOnly.FromDateTime(FollowUpDate.Value);
            return target.DayNumber - visitDate.DayNumber;
        }
    }

    public string FollowUpOffsetSummary
    {
        get
        {
            if (!HasFollowUpDate || !FollowUpDate.HasValue || ActiveSession is null)
            {
                return "Chưa đặt lịch hẹn tái khám cho lượt khám này.";
            }

            var visitDate = DateOnly.FromDateTime(ActiveSession.AppointmentStartTime);
            var target = DateOnly.FromDateTime(FollowUpDate.Value);
            var diff = target.DayNumber - visitDate.DayNumber;
            var dayName = FollowUpDate.Value.ToString("dddd", ViCulture);
            if (dayName.Length > 0)
            {
                dayName = char.ToUpper(dayName[0], ViCulture) + dayName[1..];
            }

            return diff switch
            {
                < 0 => "Ngày tái khám không được nhỏ hơn ngày khám.",
                0 => $"Cùng ngày khám ({dayName}, {target:dd/MM/yyyy}).",
                _ => $"Cách ngày khám {diff} ngày ({dayName}, {target:dd/MM/yyyy})."
            };
        }
    }

    public string SymptomsError => GetFieldError(nameof(Symptoms));
    public string DiagnosisError => GetFieldError(nameof(Diagnosis));
    public string FollowUpDateError => GetFieldError(nameof(FollowUpDate));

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

    partial void OnSelectedDateChanged(DateTime value)
    {
        if (LoadQueueCommand.CanExecute(null))
        {
            _ = LoadQueueCommand.ExecuteAsync(null);
        }
    }

    partial void OnSymptomsChanged(string value)
    {
        ClearFieldError(nameof(Symptoms), nameof(SymptomsError));
        MarkDirtyIfUserEdit();
    }

    partial void OnDiagnosisChanged(string value)
    {
        ClearFieldError(nameof(Diagnosis), nameof(DiagnosisError));
        Prescription.SyncClinicalContext(value, Note, HasFollowUpDate && FollowUpDate.HasValue ? DateOnly.FromDateTime(FollowUpDate.Value) : null);
        MarkDirtyIfUserEdit();
    }

    partial void OnNoteChanged(string value)
    {
        Prescription.SyncClinicalContext(Diagnosis, value, HasFollowUpDate && FollowUpDate.HasValue ? DateOnly.FromDateTime(FollowUpDate.Value) : null);
        MarkDirtyIfUserEdit();
    }

    partial void OnHasFollowUpDateChanged(bool value)
    {
        if (!_isHydrating)
        {
            if (value && !FollowUpDate.HasValue)
            {
                var baseDate = ActiveSession?.AppointmentStartTime.Date ?? DateTime.Today;
                FollowUpDate = baseDate.AddDays(5);
            }
            else if (!value)
            {
                ClearFieldError(nameof(FollowUpDate), nameof(FollowUpDateError));
            }

            Prescription.SyncClinicalContext(Diagnosis, Note, value && FollowUpDate.HasValue ? DateOnly.FromDateTime(FollowUpDate.Value) : null);
            MarkDirtyIfUserEdit();
        }
    }

    partial void OnFollowUpDateChanged(DateTime? value)
    {
        ClearFieldError(nameof(FollowUpDate), nameof(FollowUpDateError));
        Prescription.SyncClinicalContext(Diagnosis, Note, HasFollowUpDate && value.HasValue ? DateOnly.FromDateTime(value.Value) : null);
        MarkDirtyIfUserEdit();
    }

    private void MarkDirtyIfUserEdit()
    {
        if (_isHydrating || ActiveSession is null || !CanEditCurrentSession)
        {
            return;
        }

        HasUnsavedChanges = true;
        IsExamFooterError = false;
        IsExamFooterSuccess = false;
        ExamFooterMessage = "Có thay đổi chưa lưu.";
    }

    // =========================================================================
    // QUEUE COMMANDS
    // =========================================================================

    private bool CanRunQueueAction() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRunQueueAction))]
    private async Task LoadQueueAsync()
    {
        IsBusy = true;
        IsQueueError = false;
        try
        {
            var summary = await _medicalRecordService.GetDoctorQueueAsync(
                DateOnly.FromDateTime(SelectedDate),
                ActiveStatusFilter,
                SearchText);

            DoctorHeaderBadge = $"{summary.DoctorName} • {summary.SpecialtyName}";
            TotalCount = summary.TotalCount;
            WaitingCount = summary.WaitingCount;
            InProgressCount = summary.InProgressCount;
            CompletedCount = summary.CompletedCount;
            NoShowCount = summary.NoShowCount;

            QueueItems.Clear();
            for (var i = 0; i < summary.Items.Count; i++)
            {
                QueueItems.Add(new DoctorQueueRowViewModel(summary.Items[i], i + 1));
            }

            OnPropertyChanged(nameof(HasQueueItems));
            OnPropertyChanged(nameof(IsMockDataSource));
            SelectedQueueItem = QueueItems.FirstOrDefault();
        }
        catch (UnauthorizedAccessException ex)
        {
            IsQueueError = true;
            QueueStatusMessage = ex.Message;
            QueueItems.Clear();
            OnPropertyChanged(nameof(HasQueueItems));
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsQueueError = true;
            QueueStatusMessage = "Không thể tải danh sách bệnh nhân chờ khám. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SetStatusFilterAsync(string? filter)
    {
        ActiveStatusFilter = string.IsNullOrWhiteSpace(filter) ? "Tất cả" : filter;
        await LoadQueueAsync();
    }

    [RelayCommand]
    private async Task SearchAsync() => await LoadQueueAsync();

    private bool CanCallNextPatient() => !IsBusy && IsQueueView;

    [RelayCommand(CanExecute = nameof(CanCallNextPatient))]
    private async Task CallNextPatientAsync()
    {
        var next = QueueItems.FirstOrDefault(i => i.IsInProgress)
                   ?? QueueItems.FirstOrDefault(i => i.IsWaiting);

        if (next is null)
        {
            IsQueueError = false;
            QueueStatusMessage = "Hiện không còn bệnh nhân nào đang chờ khám trong danh sách.";
            return;
        }

        await OpenExaminationAsync(next);
    }

    [RelayCommand]
    private async Task OpenExaminationAsync(DoctorQueueRowViewModel? row)
    {
        var target = row ?? SelectedQueueItem;
        if (target is null || !target.CanOpen)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var session = await _medicalRecordService.GetExaminationSessionAsync(target.AppointmentId);
            if (session is null)
            {
                IsQueueError = true;
                QueueStatusMessage = "Không thể mở hồ sơ lượt khám đã chọn.";
                return;
            }

            await VisitServices.LoadCatalogAsync();
            HydrateSession(session);
            await Prescription.LoadForSessionAsync(
                session,
                Diagnosis,
                Note,
                HasFollowUpDate && FollowUpDate.HasValue ? DateOnly.FromDateTime(FollowUpDate.Value) : null);
            OnPropertyChanged(nameof(PrescriptionLinkSummary));
            IsQueueView = false;
            ActiveTabIndex = DiagnosisTabIndex;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsQueueError = true;
            QueueStatusMessage = ex.Message;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsQueueError = true;
            QueueStatusMessage = "Không thể tải chi tiết hồ sơ khám bệnh.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // =========================================================================
    // EXAMINATION COMMANDS
    // =========================================================================

    [RelayCommand]
    private async Task BackToQueueAsync()
    {
        if (HasUnsavedChanges || Prescription.HasUnsavedPrescriptionChanges)
        {
            var discard = _confirmAction(
                "Thay đổi chưa được lưu",
                "Hồ sơ bệnh án, dịch vụ chỉ định hoặc đơn thuốc hiện tại có nội dung chưa lưu. Bạn có chắc muốn quay lại danh sách chờ khám và bỏ các thay đổi này?");
            if (!discard)
            {
                return;
            }
        }

        HasUnsavedChanges = false;
        Prescription.ClearSession();
        VisitServices.ClearSession();
        IsQueueView = true;
        await LoadQueueAsync();
    }

    [RelayCommand]
    private void SwitchToDiagnosisTab() => ActiveTabIndex = DiagnosisTabIndex;

    [RelayCommand]
    private void SwitchToServicesTab() => ActiveTabIndex = ServicesTabIndex;

    [RelayCommand]
    private void SwitchToPrescriptionTab() => ActiveTabIndex = PrescriptionTabIndex;

    [RelayCommand]
    private void SwitchToFollowUpTab() => ActiveTabIndex = FollowUpTabIndex;

    [RelayCommand]
    private void AppendSymptomTemplate(string? snippet)
    {
        if (!CanEditCurrentSession || string.IsNullOrWhiteSpace(snippet))
        {
            return;
        }

        Symptoms = string.IsNullOrWhiteSpace(Symptoms)
            ? snippet.Trim()
            : $"{Symptoms.TrimEnd().TrimEnd('.')}. {snippet.Trim()}";
    }

    [RelayCommand]
    private void AppendAdviceTemplate(string? snippet)
    {
        if (!CanEditCurrentSession || string.IsNullOrWhiteSpace(snippet))
        {
            return;
        }

        Note = string.IsNullOrWhiteSpace(Note)
            ? snippet.Trim()
            : $"{Note.TrimEnd().TrimEnd('.')}. {snippet.Trim()}";
    }

    [RelayCommand]
    private void SetFollowUpOffsetDays(string? daysText)
    {
        if (!CanEditCurrentSession || ActiveSession is null || !int.TryParse(daysText, out var days) || days <= 0)
        {
            return;
        }

        HasFollowUpDate = true;
        FollowUpDate = ActiveSession.AppointmentStartTime.Date.AddDays(days);
    }

    [RelayCommand]
    private void ViewHistoryRecord(ClinicalHistoryCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        _openVisitDetailDialog(card.Model);
    }

    private bool CanSaveSession() => !IsBusy && IsExamView && ActiveSession is not null && CanEditCurrentSession;

    [RelayCommand(CanExecute = nameof(CanSaveSession))]
    private async Task SaveDraftAsync() => await SaveVisitInternalAsync(completeExamination: false);

    [RelayCommand(CanExecute = nameof(CanSaveSession))]
    private async Task CompleteExaminationAsync() => await SaveVisitInternalAsync(completeExamination: true);

    private bool CanPrintFollowUp() => IsExamView && ActiveSession is not null && HasFollowUpDate && FollowUpDate.HasValue;

    [RelayCommand(CanExecute = nameof(CanPrintFollowUp))]
    private void PrintFollowUpSlip()
    {
        if (ActiveSession is null || !HasFollowUpDate || !FollowUpDate.HasValue)
        {
            return;
        }

        _openFollowUpPrintPreview(
            ActiveSession,
            Diagnosis,
            Note,
            DateOnly.FromDateTime(FollowUpDate.Value));
    }

    private async Task SaveVisitInternalAsync(bool completeExamination)
    {
        if (ActiveSession is null)
        {
            return;
        }

        IsExamFooterError = false;
        IsExamFooterSuccess = false;

        if (!ValidateExamFields())
        {
            ActiveTabIndex = DiagnosisTabIndex;
            IsExamFooterError = true;
            ExamFooterMessage = "Vui lòng nhập đầy đủ triệu chứng, chẩn đoán và kiểm tra ngày tái khám.";
            return;
        }

        if (completeExamination && Prescription.HasUnsavedPrescriptionChanges && Prescription.HasItems)
        {
            var rxSaved = await Prescription.SavePrescriptionAsync();
            if (!rxSaved)
            {
                ActiveTabIndex = PrescriptionTabIndex;
                IsExamFooterError = true;
                ExamFooterMessage = string.IsNullOrWhiteSpace(Prescription.StatusMessage)
                    ? "Vui lòng xử lý cảnh báo đơn thuốc trước khi hoàn tất khám."
                    : Prescription.StatusMessage;
                return;
            }
        }

        IsBusy = true;
        try
        {
            var request = new SaveVisitRequest(
                ActiveSession.AppointmentId,
                ActiveSession.CurrentVisit?.VisitId,
                Symptoms.Trim(),
                Diagnosis.Trim(),
                Note.Trim(),
                HasFollowUpDate && FollowUpDate.HasValue ? DateOnly.FromDateTime(FollowUpDate.Value) : null,
                completeExamination,
                VisitServices.GetChangedInputs());

            var result = await _medicalRecordService.SaveVisitAsync(request);
            if (!result.Succeeded)
            {
                IsExamFooterError = true;
                ExamFooterMessage = result.Message;
                if (request.Services is not null)
                {
                    await LockServicesIfInvoicePaidAsync(request.AppointmentId);
                }

                return;
            }

            var refreshed = await _medicalRecordService.GetExaminationSessionAsync(ActiveSession.AppointmentId);
            if (refreshed is not null)
            {
                HydrateSession(refreshed);
            }

            HasUnsavedChanges = false;
            IsExamFooterSuccess = true;
            ExamFooterMessage = result.Message;
            QueueStatusMessage = result.Message;
            IsQueueError = false;

            if (completeExamination)
            {
                // Hoàn tất khám xong thì lượt khám đã đóng: quay về hàng đợi (giống nút "Quay lại") để chọn bệnh nhân tiếp theo.
                Prescription.ClearSession();
                VisitServices.ClearSession();
                IsQueueView = true;
                await LoadQueueAsync();
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            IsExamFooterError = true;
            ExamFooterMessage = ex.Message;
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or TimeoutException)
        {
            IsExamFooterError = true;
            ExamFooterMessage = "Không thể lưu hồ sơ bệnh án vào cơ sở dữ liệu. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Hóa đơn được thanh toán trong lúc bác sĩ đang mở hồ sơ: trả danh sách dịch vụ về bản đã lưu và khóa lại,
    // giữ nguyên phần triệu chứng / chẩn đoán đang gõ để bác sĩ bấm lưu lần nữa.
    private async Task LockServicesIfInvoicePaidAsync(int appointmentId)
    {
        var latest = await _medicalRecordService.GetExaminationSessionAsync(appointmentId);
        if (latest is null || !VisitServiceRules.IsPaidInvoice(latest.CurrentVisit?.InvoiceStatus))
        {
            return;
        }

        ActiveSession = latest;
        VisitServices.LoadSession(latest);
        OnPropertyChanged(nameof(ServicesLinkSummary));
        ExamFooterMessage += " Đã khôi phục danh sách dịch vụ; bấm lưu lại để lưu phần còn lại.";
    }

    private void HydrateSession(ExaminationSessionDetail session)
    {
        ClearAllFieldErrors();
        _isHydrating = true;
        try
        {
            ActiveSession = session;
            VisitServices.LoadSession(session);
            OnPropertyChanged(nameof(ServicesLinkSummary));

            ActiveAllergies.Clear();
            foreach (var allergy in session.Allergies)
            {
                ActiveAllergies.Add(allergy);
            }
            OnPropertyChanged(nameof(HasAllergies));

            PastVisits.Clear();
            for (var i = 0; i < session.PastVisits.Count; i++)
            {
                PastVisits.Add(new ClinicalHistoryCardViewModel(session.PastVisits[i], isLatest: i == 0));
            }
            OnPropertyChanged(nameof(HasPastVisits));

            if (session.CurrentVisit is not null)
            {
                Symptoms = session.CurrentVisit.Symptoms;
                Diagnosis = session.CurrentVisit.Diagnosis;
                Note = session.CurrentVisit.Note;
                HasFollowUpDate = session.CurrentVisit.FollowUpDate.HasValue;
                FollowUpDate = session.CurrentVisit.FollowUpDate?.ToDateTime(TimeOnly.MinValue);
            }
            else
            {
                Symptoms = string.Empty;
                Diagnosis = string.Empty;
                Note = string.Empty;
                HasFollowUpDate = false;
                FollowUpDate = null;
            }

            HasUnsavedChanges = false;
            IsExamFooterError = false;
            IsExamFooterSuccess = false;
            ExamFooterMessage = session.CanCurrentDoctorEdit
                ? "Sẵn sàng ghi nhận và lưu hồ sơ bệnh án."
                : ReadOnlyOwnershipNotice;

            OnPropertyChanged(nameof(FollowUpOffsetSummary));
            OnPropertyChanged(nameof(ActiveFollowUpOffsetDays));
        }
        finally
        {
            _isHydrating = false;
        }
    }

    private void HandleServicesChanged()
    {
        OnPropertyChanged(nameof(ServicesLinkSummary));
        MarkDirtyIfUserEdit();
    }

    private void HandlePrescriptionSaved(PrescriptionDetailModel saved)
    {
        OnPropertyChanged(nameof(PrescriptionLinkSummary));
        IsExamFooterError = false;
        IsExamFooterSuccess = true;
        ExamFooterMessage = $"Đã lưu đơn thuốc #Đơn {saved.PrescriptionId} ({saved.Items.Count} thuốc) và cập nhật tồn kho.";
    }

    private void HandlePrescriptionDirtyChanged()
    {
        OnPropertyChanged(nameof(PrescriptionLinkSummary));
        if (Prescription.HasUnsavedPrescriptionChanges)
        {
            IsExamFooterError = false;
            IsExamFooterSuccess = false;
            ExamFooterMessage = "Đơn thuốc có thay đổi chưa lưu.";
        }
    }

    private bool ValidateExamFields()
    {
        var symptoms = Symptoms?.Trim() ?? string.Empty;
        SetFieldError(
            nameof(Symptoms),
            nameof(SymptomsError),
            symptoms.Length == 0 ? "Vui lòng nhập triệu chứng lâm sàng của bệnh nhân." : string.Empty);

        var diagnosis = Diagnosis?.Trim() ?? string.Empty;
        SetFieldError(
            nameof(Diagnosis),
            nameof(DiagnosisError),
            diagnosis.Length == 0 ? "Vui lòng nhập chẩn đoán xác định bệnh." : string.Empty);

        if (HasFollowUpDate && ActiveSession is not null)
        {
            var visitDate = DateOnly.FromDateTime(ActiveSession.AppointmentStartTime);
            SetFieldError(
                nameof(FollowUpDate),
                nameof(FollowUpDateError),
                !FollowUpDate.HasValue
                    ? "Vui lòng chọn ngày tái khám dự kiến."
                    : DateOnly.FromDateTime(FollowUpDate.Value) < visitDate
                        ? "Ngày tái khám dự kiến không được nhỏ hơn ngày khám."
                        : string.Empty);
        }
        else
        {
            ClearFieldError(nameof(FollowUpDate), nameof(FollowUpDateError));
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

        OnPropertyChanged(nameof(SymptomsError));
        OnPropertyChanged(nameof(DiagnosisError));
        OnPropertyChanged(nameof(FollowUpDateError));
        OnPropertyChanged(nameof(HasErrors));
    }
}
