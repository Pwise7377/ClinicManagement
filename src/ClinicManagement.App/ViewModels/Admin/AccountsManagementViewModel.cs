using System.Collections.ObjectModel;
using System.Data.Common;
using ClinicManagement.App.Services.Authentication;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Admin;

public partial class AccountsManagementViewModel : ObservableObject
{
    private readonly IAccountManagementService _accountManagementService;
    private readonly ISessionContext _sessionContext;
    private readonly Func<string?> _openCreateAccountDialog;
    private readonly Func<string, string, bool> _confirmAction;

    public AccountsManagementViewModel(
        IAccountManagementService accountManagementService,
        ISessionContext sessionContext,
        Func<string?> openCreateAccountDialog,
        Func<string, string, bool> confirmAction)
    {
        _accountManagementService = accountManagementService ?? throw new ArgumentNullException(nameof(accountManagementService));
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
        _openCreateAccountDialog = openCreateAccountDialog ?? throw new ArgumentNullException(nameof(openCreateAccountDialog));
        _confirmAction = confirmAction ?? throw new ArgumentNullException(nameof(confirmAction));

        RoleFilterOptions =
        [
            new RoleOption(string.Empty, "Tất cả vai trò"),
            new RoleOption(AccountRoles.Admin, "Quản trị viên"),
            new RoleOption(AccountRoles.Doctor, "Bác sĩ"),
            new RoleOption(AccountRoles.Receptionist, "Lễ tân")
        ];
        _selectedRoleFilter = RoleFilterOptions[0];
    }

    public ObservableCollection<AccountItemViewModel> Accounts { get; } = [];
    public IReadOnlyList<RoleOption> RoleFilterOptions { get; }

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private RoleOption? _selectedRoleFilter;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadAccountsCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleAccountStatusCommand))]
    private bool _isBusy;

    public int TotalCount => Accounts.Count;

    partial void OnSelectedRoleFilterChanged(RoleOption? value)
    {
        if (LoadAccountsCommand.CanExecute(null))
        {
            _ = LoadAccountsCommand.ExecuteAsync(null);
        }
    }

    private bool CanExecuteActions() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private async Task LoadAccountsAsync()
    {
        await ReloadAccountsAsync(clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private async Task CreateAccountAsync()
    {
        var createdMessage = _openCreateAccountDialog();
        if (string.IsNullOrWhiteSpace(createdMessage))
        {
            return;
        }

        IsError = false;
        StatusMessage = createdMessage;
        await ReloadAccountsAsync(clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private async Task ToggleAccountStatusAsync(AccountItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        var nextActive = !item.IsActive;
        var title = nextActive ? "Xác nhận mở khóa tài khoản" : "Xác nhận khóa tài khoản";
        var question = nextActive
            ? $"Bạn có chắc chắn muốn mở khóa tài khoản \"{item.Username}\" ({item.FullName})?"
            : $"Bạn có chắc chắn muốn khóa tài khoản \"{item.Username}\" ({item.FullName})? Tài khoản bị khóa sẽ không thể đăng nhập.";

        if (!_confirmAction(title, question))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _accountManagementService.SetAccountActiveAsync(item.AccountId, nextActive);
            IsError = !result.Succeeded;
            StatusMessage = result.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        await ReloadAccountsAsync(clearStatus: false);
    }

    private async Task ReloadAccountsAsync(bool clearStatus)
    {
        IsBusy = true;
        if (clearStatus)
        {
            StatusMessage = string.Empty;
            IsError = false;
        }

        try
        {
            var currentAccountId = _sessionContext.CurrentSession?.AccountId;
            var items = await _accountManagementService.GetAccountsAsync(
                SearchText,
                SelectedRoleFilter?.Value);

            Accounts.Clear();
            foreach (var summary in items)
            {
                Accounts.Add(new AccountItemViewModel(summary, summary.AccountId == currentAccountId));
            }

            OnPropertyChanged(nameof(TotalCount));
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
            Accounts.Clear();
            OnPropertyChanged(nameof(TotalCount));
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsError = true;
            StatusMessage = "Không thể tải danh sách tài khoản từ cơ sở dữ liệu. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
