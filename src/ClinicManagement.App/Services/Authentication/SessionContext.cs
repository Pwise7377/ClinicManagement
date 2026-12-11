namespace ClinicManagement.App.Services.Authentication;

public sealed class SessionContext : ISessionContext
{
    private readonly object _sync = new();
    private UserSession? _currentSession;

    public UserSession? CurrentSession
    {
        get
        {
            lock (_sync)
            {
                return _currentSession;
            }
        }
    }

    public bool IsAuthenticated => CurrentSession is not null;

    public event EventHandler? SessionChanged;

    public void SetSession(UserSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        lock (_sync)
        {
            _currentSession = session;
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearSession()
    {
        lock (_sync)
        {
            _currentSession = null;
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
    }
}
