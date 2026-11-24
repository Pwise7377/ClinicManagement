namespace ClinicManagement.App.Models;

public class Account
{
    public int AccountId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; }
    public string Fullname { get; set; }

    public Doctor? Doctor { get; set; }
}
