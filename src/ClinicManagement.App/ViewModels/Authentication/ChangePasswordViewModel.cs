using System.Security;
using ClinicManagement.App.Services.Authentication;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Authentication;

public partial class ChangePasswordViewModel : ObservableObject
{
    private readonly IAuthService _authService;
    private readonly Action<string>? _onSucceeded;

    public ChangePasswordViewModel(IAuthService authService, string username, Action<string>? onSucceeded = null)
    {
        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        Username = username;
        _onSucceeded = onSucceeded;
    }

    public string Username { get; }

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isBusy;

    public Func<SecureString?>? CurrentPasswordProvider { get; set; }
    public Func<SecureString?>? NewPasswordProvider { get; set; }
    public Func<SecureString?>? ConfirmPasswordProvider { get; set; }

    public void ClearFeedback() => ErrorMessage = string.Empty;

    private bool CanSubmit() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        using var currentPassword = CurrentPasswordProvider?.Invoke();
        using var newPassword = NewPasswordProvider?.Invoke();
        using var confirmPassword = ConfirmPasswordProvider?.Invoke();

        if (currentPassword is null || currentPassword.Length == 0)
        {
            ErrorMessage = "Vui lòng nhập mật khẩu hiện tại.";
            return;
        }

        if (newPassword is null || newPassword.Length == 0)
        {
            ErrorMessage = "Vui lòng nhập mật khẩu mới.";
            return;
        }

        if (confirmPassword is null || confirmPassword.Length == 0)
        {
            ErrorMessage = "Vui lòng xác nhận mật khẩu mới.";
            return;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            var result = await _authService.ChangePasswordAsync(currentPassword, newPassword, confirmPassword);
            if (result.Succeeded)
            {
                _onSucceeded?.Invoke(result.Message);
                return;
            }

            ErrorMessage = result.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
