using ClinicManagement.App.Services.Authentication;

namespace ClinicManagement.App.ViewModels.Admin;

public sealed class AccountItemViewModel
{
    public AccountItemViewModel(AccountSummary summary, bool isCurrentAccount)
    {
        AccountId = summary.AccountId;
        Username = summary.Username;
        FullName = summary.FullName;
        Phone = summary.Phone;
        Role = summary.Role;
        IsActive = summary.IsActive;
        CreatedAtDisplay = summary.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        IsCurrentAccount = isCurrentAccount;
    }

    public int AccountId { get; }
    public string Username { get; }
    public string FullName { get; }
    public string Phone { get; }
    public string Role { get; }
    public bool IsActive { get; }
    public string CreatedAtDisplay { get; }
    public bool IsCurrentAccount { get; }

    public string RoleDisplay => Role switch
    {
        AccountRoles.Admin => "Quản trị viên",
        AccountRoles.Doctor => "Bác sĩ",
        AccountRoles.Receptionist => "Lễ tân",
        _ => Role
    };

    public string StatusDisplay => IsActive ? "Đang hoạt động" : "Đã khóa";
    public string ToggleActionLabel => IsActive ? "Khóa" : "Mở khóa";
    public bool CanToggleActive => !IsCurrentAccount || !IsActive;
}
