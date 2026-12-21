using ClinicManagement.App.Services.Authentication;

namespace ClinicManagement.App.Models;

public class StaffMember
{
    public int StaffId { get; set; }

    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;

    // Chỉ nhận AccountRoles.Admin / AccountRoles.Receptionist
    public string Role { get; set; } = AccountRoles.Receptionist;
    public string Note { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // Tài khoản đăng nhập là tùy chọn (null = chưa gắn tài khoản)
    public int? AccountId { get; set; }
    public Account? Account { get; set; }
}
