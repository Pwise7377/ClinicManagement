using System.Collections;
using System.ComponentModel;
using System.Security;
using ClinicManagement.App.Services.Authentication;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Authentication;

public partial class LoginViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly IAuthService? _authService;
    private readonly Action<UserSession>? _onAuthenticated;

    public LoginViewModel() : this(null, null)
    {
    }

    public LoginViewModel(IAuthService? authService, Action<UserSession>? onAuthenticated)
    {
        _authService = authService;
        _onAuthenticated = onAuthenticated;
    }

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private bool _rememberWorkstation = true;

    [ObservableProperty]
    private string _usernameError = string.Empty;

    [ObservableProperty]
    private string _passwordError = string.Empty;

    [ObservableProperty]
    private string _notice = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private bool _isBusy;

    public Func<SecureString?>? PasswordProvider { get; set; }

    private bool _hasPasswordPresent;
    public bool HasPassword => _hasPasswordPresent;
    public bool HasErrors => UsernameError.Length != 0 || PasswordError.Length != 0;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName) => propertyName switch
    {
        nameof(Username) when UsernameError.Length > 0 => new[] { UsernameError },
        nameof(HasPassword) when PasswordError.Length > 0 => new[] { PasswordError },
        null or "" => new[] { UsernameError, PasswordError }.Where(message => message.Length > 0),
        _ => Array.Empty<string>()
    };

    partial void OnUsernameErrorChanged(string value) =>
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(Username)));

    partial void OnPasswordErrorChanged(string value) =>
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(HasPassword)));

    public void UpdatePasswordPresence(bool hasPassword)
    {
        SetProperty(ref _hasPasswordPresent, hasPassword, nameof(HasPassword));
        Notice = string.Empty;
        if (hasPassword)
        {
            PasswordError = string.Empty;
        }
    }

    partial void OnUsernameChanged(string value)
    {
        Notice = string.Empty;
        if (!string.IsNullOrWhiteSpace(value))
        {
            UsernameError = string.Empty;
        }
    }

    private bool CanLogin() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        UsernameError = string.IsNullOrWhiteSpace(Username) ? "Vui lòng nhập tên đăng nhập." : string.Empty;
        PasswordError = HasPassword ? string.Empty : "Vui lòng nhập mật khẩu.";

        if (UsernameError.Length != 0 || PasswordError.Length != 0)
        {
            Notice = string.Empty;
            return;
        }

        if (_authService is null)
        {
            Notice = "Chức năng xác thực chưa được kết nối.";
            return;
        }

        using var password = PasswordProvider?.Invoke();
        if (password is null || password.Length == 0)
        {
            PasswordError = "Vui lòng nhập mật khẩu.";
            Notice = string.Empty;
            return;
        }

        IsBusy = true;
        Notice = string.Empty;

        try
        {
            var result = await _authService.AuthenticateAsync(Username, password);
            if (result.Succeeded && result.Session is not null)
            {
                _onAuthenticated?.Invoke(result.Session);
                return;
            }

            Notice = result.ErrorMessage;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ForgotPassword()
    {
        Notice = "Vui lòng liên hệ bộ phận hỗ trợ theo số 1900 6868 để được cấp lại mật khẩu.";
    }
}
