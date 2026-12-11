namespace ClinicManagement.App.Services.Authentication;

public interface ISessionContext
{
    UserSession? CurrentSession { get; }
    bool IsAuthenticated { get; }
    event EventHandler? SessionChanged;

    void SetSession(UserSession session);
    void ClearSession();
}
