using ClinicManagement.App.Services.Staff;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Staff;

public sealed partial class LinkAccountViewModel : ObservableObject
{
    private readonly IStaffManagementService _staffService;
    private readonly bool _isDoctor;
    private readonly int _targetId;
    private readonly Action<string> _onSaved;

    public LinkAccountViewModel(
        IStaffManagementService staffService,
        bool isDoctor,
        int targetId,
        string code,
        string fullName,
        string requiredRole,
        int? currentAccountId,
        string? currentUsername,
        IReadOnlyList<LinkableAccountOption> availableAccounts,
        Action<string> onSaved)
    {
        _staffService = staffService ?? throw new ArgumentNullException(nameof(staffService));
        _isDoctor = isDoctor;
        _targetId = targetId;
        _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));

        TargetCode = code;
        TargetFullName = fullName;
        RoleDisplay = requiredRole switch
        {
            "Admin" => "Quản trị viên",
            "Doctor" => "Bác sĩ",
            "Receptionist" => "Lễ tân",
            _ => requiredRole
        };
        CurrentLinkDisplay = string.IsNullOrWhiteSpace(currentUsername)
            ? "Chưa gắn tài khoản đăng nhập"
            : $"Đang gắn với @{currentUsername}";

        var options = new List<AccountPickerOption>
        {
            new(null, "— Gỡ liên kết (chưa gắn tài khoản) —")
        };
        foreach (var acc in availableAccounts)
        {
            options.Add(new(acc.AccountId, acc.DisplayLabel));
        }

        AccountOptions = options;
        SelectedAccount = currentAccountId.HasValue
            ? AccountOptions.FirstOrDefault(a => a.AccountId == currentAccountId.Value) ?? AccountOptions[0]
            : AccountOptions.Count > 1 ? AccountOptions[1] : AccountOptions[0];
    }

    public string DialogTitle => $"Gắn tài khoản đăng nhập — {TargetCode}";
    public string TargetCode { get; }
    public string TargetFullName { get; }
    public string RoleDisplay { get; }
    public string CurrentLinkDisplay { get; }
    public IReadOnlyList<AccountPickerOption> AccountOptions { get; }
    public bool HasAvailableAccounts => AccountOptions.Count > 1;

    [ObservableProperty]
    private AccountPickerOption? _selectedAccount;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        FormError = string.Empty;
        IsSaving = true;
        try
        {
            if (_isDoctor)
            {
                var result = await _staffService.LinkDoctorAccountAsync(_targetId, SelectedAccount?.AccountId);
                if (!result.Succeeded)
                {
                    FormError = result.Message;
                    return;
                }

                _onSaved(result.Message);
            }
            else
            {
                var result = await _staffService.LinkStaffAccountAsync(_targetId, SelectedAccount?.AccountId);
                if (!result.Succeeded)
                {
                    FormError = result.Message;
                    return;
                }

                _onSaved(result.Message);
            }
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
