using System.Security;
using ClinicManagement.App.Services.Authentication;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Admin;

public partial class CreateAccountViewModel : ObservableObject
{
    private readonly IAccountManagementService _accountManagementService;
    private readonly Action<string>? _onCreated;

    public CreateAccountViewModel(
        IAccountManagementService accountManagementService,
        Action<string>? onCreated = null)
    {
        _accountManagementService = accountManagementService ?? throw new ArgumentNullException(nameof(accountManagementService));
        _onCreated = onCreated;

        AvailableRoles =
        [
            new RoleOption(AccountRoles.Admin, "Quản trị viên (Admin)"),
            new RoleOption(AccountRoles.Doctor, "Bác sĩ (Doctor)"),
            new RoleOption(AccountRoles.Receptionist, "Lễ tân (Receptionist)")
        ];
        _selectedRole = AvailableRoles[2];
    }

    public IReadOnlyList<RoleOption> AvailableRoles { get; }

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private RoleOption? _selectedRole;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isBusy;

    public Func<SecureString?>? PasswordProvider { get; set; }
    public Func<SecureString?>? ConfirmPasswordProvider { get; set; }

    public void ClearFeedback() => ErrorMessage = string.Empty;

    partial void OnUsernameChanged(string value) => ClearFeedback();
    partial void OnFullNameChanged(string value) => ClearFeedback();
    partial void OnPhoneChanged(string value) => ClearFeedback();
    partial void OnSelectedRoleChanged(RoleOption? value) => ClearFeedback();

    private bool CanSubmit() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        if (SelectedRole is null)
        {
            ErrorMessage = "Vui lòng chọn vai trò cho tài khoản.";
            return;
        }

        using var password = PasswordProvider?.Invoke();
        using var confirmPassword = ConfirmPasswordProvider?.Invoke();

        if (password is null || password.Length == 0)
        {
            ErrorMessage = "Vui lòng nhập mật khẩu.";
            return;
        }

        if (confirmPassword is null || confirmPassword.Length == 0)
        {
            ErrorMessage = "Vui lòng xác nhận mật khẩu.";
            return;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            var request = new CreateAccountRequest(Username, FullName, Phone, SelectedRole.Value);
            var result = await _accountManagementService.CreateAccountAsync(request, password, confirmPassword);
            if (result.Succeeded)
            {
                _onCreated?.Invoke(result.Message);
                return;
            }

            ErrorMessage = result.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
