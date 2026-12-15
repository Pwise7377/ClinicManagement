using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Staff;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Staff;

public sealed partial class StaffMemberFormViewModel : ObservableObject
{
    private readonly IStaffManagementService _staffService;
    private readonly int? _editingStaffId;
    private readonly int? _originalAccountId;
    private readonly Action<StaffMemberListItem, string> _onSaved;
    private bool _isInitializing;

    public StaffMemberFormViewModel(
        IStaffManagementService staffService,
        StaffMemberListItem? existing,
        IReadOnlyList<LinkableAccountOption> initialAccounts,
        Action<StaffMemberListItem, string> onSaved)
    {
        _staffService = staffService ?? throw new ArgumentNullException(nameof(staffService));
        _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
        _editingStaffId = existing?.StaffId;
        _originalAccountId = existing?.AccountId;

        RoleOptions =
        [
            new("Lễ tân", AccountRoles.Receptionist),
            new("Quản trị viên", AccountRoles.Admin)
        ];

        AccountOptions = [];

        _isInitializing = true;
        if (existing is not null)
        {
            DialogTitle = $"Chỉnh sửa hồ sơ nhân viên — {existing.Code}";
            CodeDisplay = existing.Code;
            FullName = existing.FullName;
            Phone = existing.Phone;
            SelectedRole = RoleOptions.FirstOrDefault(r => string.Equals(r.Value, existing.Role, StringComparison.Ordinal)) ?? RoleOptions[0];
            Note = existing.Note;
            IsActive = existing.IsActive;
        }
        else
        {
            DialogTitle = "Thêm nhân viên mới";
            CodeDisplay = "Tự động tạo (NVxx)";
            SelectedRole = RoleOptions[0];
            IsActive = true;
        }

        PopulateAccounts(initialAccounts, existing?.AccountId);
        _isInitializing = false;
    }

    public string DialogTitle { get; }
    public string CodeDisplay { get; }
    public IReadOnlyList<StaffFilterOption<string>> RoleOptions { get; }
    public ObservableCollection<AccountPickerOption> AccountOptions { get; }

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private StaffFilterOption<string>? _selectedRole;

    [ObservableProperty]
    private AccountPickerOption? _selectedAccount;

    [ObservableProperty]
    private string _note = string.Empty;

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _fullNameError = string.Empty;

    [ObservableProperty]
    private string _phoneError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    partial void OnSelectedRoleChanged(StaffFilterOption<string>? value)
    {
        if (_isInitializing || value is null)
        {
            return;
        }

        _ = RefreshAccountsForRoleAsync(value.Value);
    }

    private async Task RefreshAccountsForRoleAsync(string role)
    {
        try
        {
            var accounts = await _staffService.GetLinkableAccountsAsync(role, _originalAccountId);
            PopulateAccounts(accounts, _originalAccountId);
        }
        catch (Exception ex)
        {
            FormError = ex.Message;
        }
    }

    private void PopulateAccounts(IReadOnlyList<LinkableAccountOption> accounts, int? preferredAccountId)
    {
        AccountOptions.Clear();
        AccountOptions.Add(new(null, "— Chưa gắn tài khoản đăng nhập —"));
        foreach (var acc in accounts)
        {
            AccountOptions.Add(new(acc.AccountId, acc.DisplayLabel));
        }

        SelectedAccount = preferredAccountId.HasValue
            ? AccountOptions.FirstOrDefault(a => a.AccountId == preferredAccountId.Value) ?? AccountOptions[0]
            : AccountOptions[0];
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
        FormError = string.Empty;

        var valid = true;
        if (string.IsNullOrWhiteSpace(FullName))
        {
            FullNameError = "Vui lòng nhập họ tên nhân viên.";
            valid = false;
        }

        var normalizedPhone = Regex.Replace(Phone?.Trim() ?? string.Empty, @"[\s\-\.]", string.Empty);
        if (!Regex.IsMatch(normalizedPhone, @"^0\d{9}$"))
        {
            PhoneError = "Số điện thoại phải gồm 10 chữ số và bắt đầu bằng 0.";
            valid = false;
        }

        if (!valid)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var role = SelectedRole?.Value ?? AccountRoles.Receptionist;
            var result = await _staffService.SaveStaffMemberAsync(new StaffMemberSaveRequest(
                StaffId: _editingStaffId,
                FullName: FullName.Trim(),
                Phone: normalizedPhone,
                Role: role,
                AccountId: SelectedAccount?.AccountId,
                Note: Note.Trim(),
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
}
