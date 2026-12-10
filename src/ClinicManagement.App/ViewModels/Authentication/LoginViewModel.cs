using System.Collections;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Authentication;

public partial class LoginViewModel : ObservableObject, INotifyDataErrorInfo
{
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

    [RelayCommand]
    private void Login()
    {
        UsernameError = string.IsNullOrWhiteSpace(Username) ? "Vui lòng nhập tên đăng nhập." : string.Empty;
        PasswordError = HasPassword ? string.Empty : "Vui lòng nhập mật khẩu.";
        Notice = UsernameError.Length == 0 && PasswordError.Length == 0
            ? "Chức năng xác thực chưa được kết nối."
            : string.Empty;
    }

    [RelayCommand]
    private void ForgotPassword()
    {
        Notice = "Vui lòng liên hệ bộ phận hỗ trợ theo số 1900 6868 để được cấp lại mật khẩu.";
    }
}
