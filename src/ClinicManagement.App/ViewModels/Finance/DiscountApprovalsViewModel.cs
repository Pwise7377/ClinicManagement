using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Finance;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Finance;

public sealed record FinanceFilterOption<T>(string Label, T Value);

public sealed partial class DiscountApprovalsViewModel : ObservableObject
{
    private readonly IFinanceService _financeService;
    private readonly string _reviewerName;
    private readonly Func<DiscountApprovalItem, string?> _openRejectDialog;
    private readonly Func<string, string, bool>? _confirmAction;
    private readonly Func<IReadOnlyList<DiscountApprovalItem>, string?>? _exportCsv;
    private bool _isInitializing;

    public DiscountApprovalsViewModel(
        IFinanceService financeService,
        string reviewerName,
        Func<DiscountApprovalItem, string?> openRejectDialog,
        Func<string, string, bool>? confirmAction = null,
        Func<IReadOnlyList<DiscountApprovalItem>, string?>? exportCsv = null)
    {
        _financeService = financeService ?? throw new ArgumentNullException(nameof(financeService));
        _reviewerName = reviewerName;
        _openRejectDialog = openRejectDialog ?? throw new ArgumentNullException(nameof(openRejectDialog));
        _confirmAction = confirmAction;
        _exportCsv = exportCsv;

        StatusFilters =
        [
            new("Tất cả trạng thái", null),
            new("Chờ duyệt", ManualDiscountStatuses.Pending),
            new("Đã duyệt", ManualDiscountStatuses.Approved),
            new("Từ chối", ManualDiscountStatuses.Rejected)
        ];

        _isInitializing = true;
        _selectedStatusFilter = StatusFilters[0];
        _isInitializing = false;

        Requests = [];
    }

    public ObservableCollection<DiscountApprovalItem> Requests { get; }
    public IReadOnlyList<FinanceFilterOption<string?>> StatusFilters { get; }

    public bool IsMockDataSource => _financeService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private string _searchTerm = string.Empty;

    [ObservableProperty]
    private FinanceFilterOption<string?>? _selectedStatusFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRequests))]
    [NotifyPropertyChangedFor(nameof(PendingBadgeText))]
    [NotifyPropertyChangedFor(nameof(ResultSummaryText))]
    private DiscountApprovalStats _stats = new(0, 0, 0, 0, 0m, 0m);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(CanDecideSelected))]
    [NotifyPropertyChangedFor(nameof(HasReviewHistory))]
    [NotifyCanExecuteChangedFor(nameof(ApproveSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(RejectSelectedCommand))]
    private DiscountApprovalItem? _selectedRequest;

    [ObservableProperty]
    private string _approvalNote = string.Empty;

    public bool HasPendingRequests => Stats.PendingCount > 0;
    public string PendingBadgeText => $"{Stats.PendingCount} chờ duyệt";
    public bool HasSelection => SelectedRequest is not null;
    public bool CanDecideSelected => SelectedRequest is { CanDecide: true };
    public bool HasReviewHistory => SelectedRequest is { IsPending: false };
    public string ResultSummaryText => $"Hiển thị {Requests.Count} / {Stats.TotalCount} đề xuất giảm giá · Chờ duyệt: {Stats.PendingCount} · Đã duyệt: {Stats.ApprovedCount}";
    public bool IsEmpty => !IsLoading && Requests.Count == 0;

    partial void OnSelectedStatusFilterChanged(FinanceFilterOption<string?>? value)
    {
        if (!_isInitializing)
        {
            _ = LoadAsync();
        }
    }

    partial void OnSelectedRequestChanged(DiscountApprovalItem? value)
    {
        ApprovalNote = string.Empty;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var prevId = SelectedRequest?.InvoiceId;
            var items = await _financeService.GetDiscountRequestsAsync(new DiscountApprovalQuery(
                SearchTerm: SearchTerm,
                StatusFilter: SelectedStatusFilter?.Value));
            var stats = await _financeService.GetDiscountStatsAsync();

            Requests.Clear();
            foreach (var item in items)
            {
                Requests.Add(item);
            }

            Stats = stats;
            SelectedRequest = prevId.HasValue
                ? Requests.FirstOrDefault(r => r.InvoiceId == prevId.Value) ?? Requests.FirstOrDefault()
                : Requests.FirstOrDefault();

            OnPropertyChanged(nameof(ResultSummaryText));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    private async Task FilterPendingOnlyAsync()
    {
        _isInitializing = true;
        SelectedStatusFilter = StatusFilters[1];
        _isInitializing = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ClearFiltersAsync()
    {
        _isInitializing = true;
        SearchTerm = string.Empty;
        SelectedStatusFilter = StatusFilters[0];
        _isInitializing = false;
        ClearStatus();
        await LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanDecideSelected))]
    private async Task ApproveSelectedAsync()
    {
        await ApproveAsync(SelectedRequest);
    }

    [RelayCommand]
    private async Task ApproveAsync(DiscountApprovalItem? item)
    {
        var target = item ?? SelectedRequest;
        if (target is null || !target.CanDecide || IsLoading)
        {
            return;
        }

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận phê duyệt giảm giá",
                $"Phê duyệt giảm {target.ProposedManualDiscount:N0} đ cho hóa đơn {target.InvoiceCode} ({target.PatientName})?\nSố tiền bệnh nhân trả sau duyệt: {target.ProjectedPatientPayDisplay}"))
        {
            return;
        }

        try
        {
            var note = ReferenceEquals(target, SelectedRequest) ? ApprovalNote.Trim() : string.Empty;
            var result = await _financeService.ApproveDiscountAsync(new DiscountDecisionRequest(
                InvoiceId: target.InvoiceId,
                ReviewerName: _reviewerName,
                ReviewNote: note));

            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                ApprovalNote = string.Empty;
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanDecideSelected))]
    private async Task RejectSelectedAsync()
    {
        await RejectAsync(SelectedRequest);
    }

    [RelayCommand]
    private async Task RejectAsync(DiscountApprovalItem? item)
    {
        var target = item ?? SelectedRequest;
        if (target is null || !target.CanDecide || IsLoading)
        {
            return;
        }

        var rejectReason = _openRejectDialog(target);
        if (string.IsNullOrWhiteSpace(rejectReason))
        {
            return;
        }

        try
        {
            var result = await _financeService.RejectDiscountAsync(new DiscountDecisionRequest(
                InvoiceId: target.InvoiceId,
                ReviewerName: _reviewerName,
                ReviewNote: rejectReason.Trim()));

            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private void ExportExcel()
    {
        if (_exportCsv is null)
        {
            SetStatus("Chức năng xuất CSV chưa khả dụng trong chế độ xem thử.", isError: true);
            return;
        }

        if (Requests.Count == 0)
        {
            SetStatus("Không có đề xuất giảm giá nào để xuất.", isError: true);
            return;
        }

        try
        {
            var file = _exportCsv(Requests.ToList());
            if (!string.IsNullOrWhiteSpace(file))
            {
                SetStatus($"Đã xuất danh sách duyệt giảm giá ra tệp: {file}", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        IsError = isError;
        StatusMessage = message;
    }

    private void ClearStatus()
    {
        IsError = false;
        StatusMessage = string.Empty;
    }
}
