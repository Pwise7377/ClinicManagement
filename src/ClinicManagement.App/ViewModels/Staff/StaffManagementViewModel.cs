using System.Collections.ObjectModel;
using System.Globalization;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Staff;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Staff;

public sealed record StaffFilterOption<T>(string Label, T Value);

public sealed record AccountPickerOption(int? AccountId, string DisplayLabel);

public sealed partial class StaffManagementViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IStaffManagementService _staffService;
    private readonly Func<DoctorListItem?, (DoctorListItem? Saved, string? Message)> _openDoctorDialog;
    private readonly Func<StaffMemberListItem?, (StaffMemberListItem? Saved, string? Message)> _openStaffDialog;
    private readonly Func<bool, int, string, string, string, int?, string?, (bool Saved, string? Message)> _openLinkAccountDialog;
    private readonly Func<string, string, bool>? _confirmAction;
    private readonly Func<IReadOnlyList<DoctorListItem>, string?>? _exportDoctorsCsv;
    private readonly Func<IReadOnlyList<StaffMemberListItem>, string?>? _exportStaffCsv;
    private bool _isInitializingFilters;

    public StaffManagementViewModel(
        IStaffManagementService staffService,
        Func<DoctorListItem?, (DoctorListItem? Saved, string? Message)> openDoctorDialog,
        Func<StaffMemberListItem?, (StaffMemberListItem? Saved, string? Message)> openStaffDialog,
        Func<bool, int, string, string, string, int?, string?, (bool Saved, string? Message)> openLinkAccountDialog,
        Func<string, string, bool>? confirmAction = null,
        Func<IReadOnlyList<DoctorListItem>, string?>? exportDoctorsCsv = null,
        Func<IReadOnlyList<StaffMemberListItem>, string?>? exportStaffCsv = null)
    {
        _staffService = staffService ?? throw new ArgumentNullException(nameof(staffService));
        _openDoctorDialog = openDoctorDialog ?? throw new ArgumentNullException(nameof(openDoctorDialog));
        _openStaffDialog = openStaffDialog ?? throw new ArgumentNullException(nameof(openStaffDialog));
        _openLinkAccountDialog = openLinkAccountDialog ?? throw new ArgumentNullException(nameof(openLinkAccountDialog));
        _confirmAction = confirmAction;
        _exportDoctorsCsv = exportDoctorsCsv;
        _exportStaffCsv = exportStaffCsv;

        StatusFilters =
        [
            new("Tất cả trạng thái", null),
            new("Đang làm việc", true),
            new("Đã khóa", false)
        ];

        RoleFilters =
        [
            new("Tất cả vai trò", null),
            new("Lễ tân", AccountRoles.Receptionist),
            new("Quản trị viên", AccountRoles.Admin)
        ];

        SpecialtyFilters = [new("Tất cả chuyên khoa", 0)];

        _isInitializingFilters = true;
        _selectedSpecialtyFilter = SpecialtyFilters[0];
        _selectedDoctorStatusFilter = StatusFilters[0];
        _selectedRoleFilter = RoleFilters[0];
        _selectedStaffStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;

        Doctors = [];
        StaffMembers = [];
    }

    public ObservableCollection<DoctorListItem> Doctors { get; }
    public ObservableCollection<StaffMemberListItem> StaffMembers { get; }
    public ObservableCollection<StaffFilterOption<int>> SpecialtyFilters { get; }
    public IReadOnlyList<StaffFilterOption<bool?>> StatusFilters { get; }
    public IReadOnlyList<StaffFilterOption<string?>> RoleFilters { get; }

    public bool IsMockDataSource => _staffService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDoctorsTab))]
    [NotifyPropertyChangedFor(nameof(IsStaffTab))]
    [NotifyPropertyChangedFor(nameof(PrimaryAddButtonText))]
    [NotifyPropertyChangedFor(nameof(PrimaryAddTooltip))]
    [NotifyCanExecuteChangedFor(nameof(LinkSelectedAccountCommand))]
    private int _selectedTabIndex;

    // Doctor filters
    [ObservableProperty]
    private string _doctorSearchTerm = string.Empty;

    [ObservableProperty]
    private StaffFilterOption<int>? _selectedSpecialtyFilter;

    [ObservableProperty]
    private StaffFilterOption<bool?>? _selectedDoctorStatusFilter;

    // Staff filters
    [ObservableProperty]
    private string _staffSearchTerm = string.Empty;

    [ObservableProperty]
    private StaffFilterOption<string?>? _selectedRoleFilter;

    [ObservableProperty]
    private StaffFilterOption<bool?>? _selectedStaffStatusFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderCountPillText))]
    [NotifyPropertyChangedFor(nameof(UnlinkedWarningText))]
    [NotifyPropertyChangedFor(nameof(HasUnlinkedPersonnel))]
    [NotifyPropertyChangedFor(nameof(DoctorSummaryText))]
    [NotifyPropertyChangedFor(nameof(StaffSummaryText))]
    private StaffOverviewStats _stats = new(0, 0, 0, 0, 0, 0, 0m);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkSelectedAccountCommand))]
    private DoctorListItem? _selectedDoctor;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkSelectedAccountCommand))]
    private StaffMemberListItem? _selectedStaffMember;

    public bool IsDoctorsTab => SelectedTabIndex == 0;
    public bool IsStaffTab => SelectedTabIndex == 1;
    public string PrimaryAddButtonText => IsDoctorsTab ? "+ Thêm bác sĩ" : "+ Thêm nhân viên";
    public string PrimaryAddTooltip => IsDoctorsTab ? "Thêm hồ sơ bác sĩ mới (F2)" : "Thêm nhân viên lễ tân / quản trị mới (F2)";
    public string HeaderCountPillText => $"{Stats.ActiveDoctors} bác sĩ · {Stats.ActiveStaffMembers} nhân viên";
    public bool HasUnlinkedPersonnel => Stats.UnlinkedPersonnelCount > 0;
    public string UnlinkedWarningText => $"{Stats.UnlinkedPersonnelCount} chưa gắn tài khoản";

    public string DoctorSummaryText
    {
        get
        {
            var avgShare = Doctors.Count > 0 ? Doctors.Average(d => d.RevenueShareRate) : 0m;
            var sumSalary = Doctors.Sum(d => d.BaseSalary);
            return $"Hiển thị {Doctors.Count} / {Stats.TotalDoctors} bác sĩ · Tổng lương lọc: {string.Format(ViCulture, "{0:N0} đ", sumSalary)} · Chia DT TB: {avgShare:0.#}%";
        }
    }

    public string StaffSummaryText => $"Hiển thị {StaffMembers.Count} / {Stats.TotalStaffMembers} nhân viên · Đã gắn TK: {StaffMembers.Count(s => s.HasLinkedAccount)}";
    public bool IsDoctorsEmpty => !IsLoading && Doctors.Count == 0;
    public bool IsStaffEmpty => !IsLoading && StaffMembers.Count == 0;
    private bool CanLinkSelectedAccount => IsDoctorsTab ? SelectedDoctor is not null : SelectedStaffMember is not null;

    partial void OnSelectedSpecialtyFilterChanged(StaffFilterOption<int>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadDoctorsAsync();
        }
    }

    partial void OnSelectedDoctorStatusFilterChanged(StaffFilterOption<bool?>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadDoctorsAsync();
        }
    }

    partial void OnSelectedRoleFilterChanged(StaffFilterOption<string?>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadStaffMembersAsync();
        }
    }

    partial void OnSelectedStaffStatusFilterChanged(StaffFilterOption<bool?>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadStaffMembersAsync();
        }
    }

    [RelayCommand]
    public async Task LoadAllAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var specialties = await _staffService.GetSpecialtyOptionsAsync();
            SyncSpecialtyFilters(specialties);

            await LoadDoctorsCoreAsync();
            await LoadStaffCoreAsync();
            Stats = await _staffService.GetOverviewStatsAsync();
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsDoctorsEmpty));
            OnPropertyChanged(nameof(IsStaffEmpty));
        }
    }

    [RelayCommand]
    private async Task LoadDoctorsAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            await LoadDoctorsCoreAsync();
            Stats = await _staffService.GetOverviewStatsAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsDoctorsEmpty));
        }
    }

    [RelayCommand]
    private async Task LoadStaffMembersAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            await LoadStaffCoreAsync();
            Stats = await _staffService.GetOverviewStatsAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsStaffEmpty));
        }
    }

    [RelayCommand]
    private async Task ClearDoctorFiltersAsync()
    {
        _isInitializingFilters = true;
        DoctorSearchTerm = string.Empty;
        SelectedSpecialtyFilter = SpecialtyFilters[0];
        SelectedDoctorStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;
        ClearStatus();
        await LoadDoctorsAsync();
    }

    [RelayCommand]
    private async Task ClearStaffFiltersAsync()
    {
        _isInitializingFilters = true;
        StaffSearchTerm = string.Empty;
        SelectedRoleFilter = RoleFilters[0];
        SelectedStaffStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;
        ClearStatus();
        await LoadStaffMembersAsync();
    }

    [RelayCommand]
    private async Task AddActiveRoleAsync()
    {
        if (IsDoctorsTab)
        {
            await AddDoctorAsync();
        }
        else
        {
            await AddStaffMemberAsync();
        }
    }

    [RelayCommand]
    private async Task AddDoctorAsync()
    {
        var (saved, message) = _openDoctorDialog(null);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã thêm bác sĩ {saved.FullName}.", isError: false);
        await LoadAllAsync();
        SelectedTabIndex = 0;
        SelectedDoctor = Doctors.FirstOrDefault(d => d.DoctorId == saved.DoctorId) ?? Doctors.FirstOrDefault();
    }

    [RelayCommand]
    private async Task EditDoctorAsync(DoctorListItem? item)
    {
        var target = item ?? SelectedDoctor;
        if (target is null)
        {
            return;
        }

        var (saved, message) = _openDoctorDialog(target);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã cập nhật bác sĩ {saved.FullName}.", isError: false);
        await LoadAllAsync();
        SelectedDoctor = Doctors.FirstOrDefault(d => d.DoctorId == saved.DoctorId) ?? Doctors.FirstOrDefault();
    }

    [RelayCommand]
    private async Task ToggleDoctorStatusAsync(DoctorListItem? item)
    {
        var target = item ?? SelectedDoctor;
        if (target is null || IsLoading)
        {
            return;
        }

        var verb = target.IsActive ? "khóa hoạt động" : "mở khóa";
        var note = target.HasLinkedAccount
            ? $"\n(Tài khoản liên kết {target.AccountDisplay} cũng sẽ được đồng bộ trạng thái.)"
            : string.Empty;

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận đổi trạng thái bác sĩ",
                $"Bạn có chắc muốn {verb} hồ sơ \"{target.FullName}\" ({target.Code})?{note}"))
        {
            return;
        }

        try
        {
            var result = await _staffService.ToggleDoctorStatusAsync(target.DoctorId);
            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                await LoadAllAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task LinkDoctorAccountAsync(DoctorListItem? item)
    {
        var target = item ?? SelectedDoctor;
        if (target is null)
        {
            return;
        }

        var (saved, message) = _openLinkAccountDialog(
            true,
            target.DoctorId,
            target.Code,
            target.FullName,
            AccountRoles.Doctor,
            target.AccountId,
            target.Username);

        if (!saved)
        {
            return;
        }

        SetStatus(message ?? "Đã cập nhật liên kết tài khoản.", isError: false);
        await LoadAllAsync();
        SelectedDoctor = Doctors.FirstOrDefault(d => d.DoctorId == target.DoctorId) ?? Doctors.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AddStaffMemberAsync()
    {
        var (saved, message) = _openStaffDialog(null);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã thêm nhân viên {saved.FullName}.", isError: false);
        await LoadAllAsync();
        SelectedTabIndex = 1;
        SelectedStaffMember = StaffMembers.FirstOrDefault(s => s.StaffId == saved.StaffId) ?? StaffMembers.FirstOrDefault();
    }

    [RelayCommand]
    private async Task EditStaffMemberAsync(StaffMemberListItem? item)
    {
        var target = item ?? SelectedStaffMember;
        if (target is null)
        {
            return;
        }

        var (saved, message) = _openStaffDialog(target);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã cập nhật nhân viên {saved.FullName}.", isError: false);
        await LoadAllAsync();
        SelectedStaffMember = StaffMembers.FirstOrDefault(s => s.StaffId == saved.StaffId) ?? StaffMembers.FirstOrDefault();
    }

    [RelayCommand]
    private async Task ToggleStaffMemberStatusAsync(StaffMemberListItem? item)
    {
        var target = item ?? SelectedStaffMember;
        if (target is null || IsLoading)
        {
            return;
        }

        var verb = target.IsActive ? "khóa hoạt động" : "mở khóa";
        var note = target.HasLinkedAccount
            ? $"\n(Tài khoản liên kết {target.AccountDisplay} cũng sẽ được đồng bộ trạng thái.)"
            : string.Empty;

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận đổi trạng thái nhân viên",
                $"Bạn có chắc muốn {verb} nhân viên \"{target.FullName}\" ({target.Code})?{note}"))
        {
            return;
        }

        try
        {
            var result = await _staffService.ToggleStaffMemberStatusAsync(target.StaffId);
            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                await LoadAllAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task LinkStaffAccountAsync(StaffMemberListItem? item)
    {
        var target = item ?? SelectedStaffMember;
        if (target is null)
        {
            return;
        }

        var (saved, message) = _openLinkAccountDialog(
            false,
            target.StaffId,
            target.Code,
            target.FullName,
            target.Role,
            target.AccountId,
            target.Username);

        if (!saved)
        {
            return;
        }

        SetStatus(message ?? "Đã cập nhật liên kết tài khoản.", isError: false);
        await LoadAllAsync();
        SelectedStaffMember = StaffMembers.FirstOrDefault(s => s.StaffId == target.StaffId) ?? StaffMembers.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanLinkSelectedAccount))]
    private async Task LinkSelectedAccountAsync()
    {
        if (IsDoctorsTab)
        {
            await LinkDoctorAccountAsync(SelectedDoctor);
        }
        else
        {
            await LinkStaffAccountAsync(SelectedStaffMember);
        }
    }

    [RelayCommand]
    private void ExportExcel()
    {
        try
        {
            if (IsDoctorsTab)
            {
                if (_exportDoctorsCsv is null)
                {
                    SetStatus("Chức năng xuất CSV chưa được kết nối trong chế độ xem thử.", isError: true);
                    return;
                }

                if (Doctors.Count == 0)
                {
                    SetStatus("Không có dữ liệu bác sĩ để xuất.", isError: true);
                    return;
                }

                var file = _exportDoctorsCsv(Doctors.ToList());
                if (!string.IsNullOrWhiteSpace(file))
                {
                    SetStatus($"Đã xuất danh sách bác sĩ ra tệp: {file}", isError: false);
                }
            }
            else
            {
                if (_exportStaffCsv is null)
                {
                    SetStatus("Chức năng xuất CSV chưa được kết nối trong chế độ xem thử.", isError: true);
                    return;
                }

                if (StaffMembers.Count == 0)
                {
                    SetStatus("Không có dữ liệu nhân viên để xuất.", isError: true);
                    return;
                }

                var file = _exportStaffCsv(StaffMembers.ToList());
                if (!string.IsNullOrWhiteSpace(file))
                {
                    SetStatus($"Đã xuất danh sách nhân viên ra tệp: {file}", isError: false);
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private async Task LoadDoctorsCoreAsync()
    {
        var prevId = SelectedDoctor?.DoctorId;
        var items = await _staffService.GetDoctorsAsync(new DoctorQuery(
            SearchTerm: DoctorSearchTerm,
            SpecialtyId: SelectedSpecialtyFilter?.Value is > 0 ? SelectedSpecialtyFilter.Value : null,
            IsActiveFilter: SelectedDoctorStatusFilter?.Value));

        Doctors.Clear();
        foreach (var item in items)
        {
            Doctors.Add(item);
        }

        SelectedDoctor = prevId.HasValue
            ? Doctors.FirstOrDefault(d => d.DoctorId == prevId.Value) ?? Doctors.FirstOrDefault()
            : Doctors.FirstOrDefault();

        OnPropertyChanged(nameof(DoctorSummaryText));
        OnPropertyChanged(nameof(IsDoctorsEmpty));
    }

    private async Task LoadStaffCoreAsync()
    {
        var prevId = SelectedStaffMember?.StaffId;
        var items = await _staffService.GetStaffMembersAsync(new StaffMemberQuery(
            SearchTerm: StaffSearchTerm,
            RoleFilter: SelectedRoleFilter?.Value,
            IsActiveFilter: SelectedStaffStatusFilter?.Value));

        StaffMembers.Clear();
        foreach (var item in items)
        {
            StaffMembers.Add(item);
        }

        SelectedStaffMember = prevId.HasValue
            ? StaffMembers.FirstOrDefault(s => s.StaffId == prevId.Value) ?? StaffMembers.FirstOrDefault()
            : StaffMembers.FirstOrDefault();

        OnPropertyChanged(nameof(StaffSummaryText));
        OnPropertyChanged(nameof(IsStaffEmpty));
    }

    private void SyncSpecialtyFilters(IReadOnlyList<StaffSpecialtyOption> options)
    {
        var prevValue = SelectedSpecialtyFilter?.Value ?? 0;
        _isInitializingFilters = true;
        SpecialtyFilters.Clear();
        SpecialtyFilters.Add(new("Tất cả chuyên khoa", 0));
        foreach (var opt in options)
        {
            SpecialtyFilters.Add(new(opt.Name, opt.SpecialtyId));
        }

        SelectedSpecialtyFilter = SpecialtyFilters.FirstOrDefault(f => f.Value == prevValue) ?? SpecialtyFilters[0];
        _isInitializingFilters = false;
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
