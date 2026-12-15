using System.Globalization;

namespace ClinicManagement.App.Services.Staff;

public sealed record StaffSpecialtyOption(
    int SpecialtyId,
    string Code,
    string Name);

public sealed record LinkableAccountOption(
    int AccountId,
    string Username,
    string FullName,
    string Role,
    bool IsActive,
    string? AssignedToName)
{
    public bool IsAssigned => !string.IsNullOrWhiteSpace(AssignedToName);
    public string RoleDisplay => Role switch
    {
        "Admin" => "Quản trị viên",
        "Doctor" => "Bác sĩ",
        "Receptionist" => "Lễ tân",
        _ => Role
    };

    public string DisplayLabel => IsAssigned
        ? $"@{Username} — {FullName} (đang gắn: {AssignedToName})"
        : $"@{Username} — {FullName} ({RoleDisplay})";
}

public sealed record DoctorListItem(
    int DoctorId,
    string Code,
    string FullName,
    string Phone,
    int SpecialtyId,
    string SpecialtyName,
    decimal BaseSalary,
    decimal RevenueShareRate,
    int? AccountId,
    string? Username,
    bool IsActive,
    DateTime JoinedAt)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public string BaseSalaryDisplay => string.Format(ViCulture, "{0:N0} đ", BaseSalary);
    public string RevenueShareDisplay => $"{RevenueShareRate:0.##}%";
    public bool HasLinkedAccount => AccountId.HasValue && !string.IsNullOrWhiteSpace(Username);
    public string AccountDisplay => HasLinkedAccount ? $"@{Username}" : "Chưa gắn TK";
    public string StatusDisplay => IsActive ? "Đang làm việc" : "Đã khóa";
    public string ToggleActionText => IsActive ? "Khóa" : "Mở khóa";
    public string JoinedAtDisplay => JoinedAt.ToString("dd/MM/yyyy");
}

public sealed record StaffMemberListItem(
    int StaffId,
    string Code,
    string FullName,
    string Phone,
    string Role,
    int? AccountId,
    string? Username,
    string Note,
    bool IsActive,
    DateTime CreatedAt)
{
    public string RoleDisplay => Role switch
    {
        "Admin" => "Quản trị viên",
        "Receptionist" => "Lễ tân",
        _ => Role
    };

    public bool IsAdminRole => string.Equals(Role, "Admin", StringComparison.Ordinal);
    public bool HasLinkedAccount => AccountId.HasValue && !string.IsNullOrWhiteSpace(Username);
    public string AccountDisplay => HasLinkedAccount ? $"@{Username}" : "Chưa gắn TK";
    public string StatusDisplay => IsActive ? "Đang làm việc" : "Đã khóa";
    public string ToggleActionText => IsActive ? "Khóa" : "Mở khóa";
    public string CreatedAtDisplay => CreatedAt.ToString("dd/MM/yyyy");
}

public sealed record DoctorQuery(
    string? SearchTerm = null,
    int? SpecialtyId = null,
    bool? IsActiveFilter = null);

public sealed record StaffMemberQuery(
    string? SearchTerm = null,
    string? RoleFilter = null,
    bool? IsActiveFilter = null);

public sealed record DoctorSaveRequest(
    int? DoctorId,
    string FullName,
    string Phone,
    int SpecialtyId,
    decimal BaseSalary,
    decimal RevenueShareRate,
    int? AccountId,
    bool IsActive);

public sealed record StaffMemberSaveRequest(
    int? StaffId,
    string FullName,
    string Phone,
    string Role,
    int? AccountId,
    string Note,
    bool IsActive);

public sealed record StaffOverviewStats(
    int TotalDoctors,
    int ActiveDoctors,
    int TotalStaffMembers,
    int ActiveStaffMembers,
    int LinkedAccountsCount,
    int UnlinkedPersonnelCount,
    decimal TotalActiveDoctorBaseSalary)
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    public string TotalSalaryDisplay => string.Format(ViCulture, "{0:N0} đ", TotalActiveDoctorBaseSalary);
    public int TotalPersonnel => TotalDoctors + TotalStaffMembers;
}

public sealed record StaffOperationResult<T>(
    bool Succeeded,
    string Message,
    T? Data = default)
{
    public static StaffOperationResult<T> Success(string message, T? data = default) => new(true, message, data);
    public static StaffOperationResult<T> Failure(string message) => new(false, message, default);
}
