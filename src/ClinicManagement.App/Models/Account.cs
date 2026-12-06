namespace ClinicManagement.App.Models;

public class Account
{
    public int AccountId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public Doctor? Doctor { get; set; }

    // FK
    public ICollection<Invoice> InvoicesCreated { get; set; } = new List<Invoice>();
    public ICollection<Invoice> InvoicesDiscountApproved { get; set; } = new List<Invoice>();
    public ICollection<WorkShift> WorkShiftsApproved { get; set;} = new List<WorkShift>();
}
