namespace ClinicManagement.App.Services.Authentication;

public enum AuthFailureReason
{
    None,
    InvalidInput,
    InvalidCredentials,
    AccountInactive,
    UnsupportedRole,
    ServiceUnavailable
}

public sealed record AuthResult(
    bool Succeeded,
    UserSession? Session,
    AuthFailureReason FailureReason,
    string ErrorMessage)
{
    public static AuthResult Success(UserSession session) =>
        new(true, session, AuthFailureReason.None, string.Empty);

    public static AuthResult Failure(AuthFailureReason reason, string errorMessage) =>
        new(false, null, reason, errorMessage);
}
