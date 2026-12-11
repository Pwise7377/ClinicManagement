namespace ClinicManagement.App.Services.Authentication;

public interface IPasswordHasher
{
    string Hash(ReadOnlySpan<char> password);
    bool Verify(ReadOnlySpan<char> password, string storedHash);
}
