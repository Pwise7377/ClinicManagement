using System.Collections;
using System.ComponentModel;
using System.Security;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Settings;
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
    private bool _isNoticeError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    [NotifyPropertyChangedFor(nameof(LoginButtonText))]
    private bool _isBusy;

    public string LoginButtonText => IsBusy ? "Đang xác thực..." : "Đăng nhập";
    public string SupportPhoneDisplay => ClinicPrintProfile.ClinicPhone;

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
        IsNoticeError = false;
        if (hasPassword)
        {
            PasswordError = string.Empty;
        }
    }

    partial void OnUsernameChanged(string value)
    {
        Notice = string.Empty;
        IsNoticeError = false;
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
            IsNoticeError = false;
            return;
        }

        if (_authService is null)
        {
            IsNoticeError = true;
            Notice = "Chức năng xác thực chưa được kết nối.";
            return;
        }

        using var password = PasswordProvider?.Invoke();
        if (password is null || password.Length == 0)
        {
            PasswordError = "Vui lòng nhập mật khẩu.";
            Notice = string.Empty;
            IsNoticeError = false;
            return;
        }

        IsBusy = true;
        Notice = string.Empty;
        IsNoticeError = false;

        try
        {
            var result = await _authService.AuthenticateAsync(Username, password);
            if (result.Succeeded && result.Session is not null)
            {
                _onAuthenticated?.Invoke(result.Session);
                return;
            }

            IsNoticeError = true;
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
        IsNoticeError = false;
        Notice = $"Vui lòng liên hệ bộ phận hỗ trợ theo số {ClinicPrintProfile.ClinicPhone} để được cấp lại mật khẩu.";
    }
}
