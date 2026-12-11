namespace ClinicManagement.App.Services.Authentication;

public interface IAccountSeeder
{
    Task EnsureSeededAsync(CancellationToken cancellationToken = default);
}
