namespace Qtkd.Api.Identity;

public record LoginRequest(string UsernameOrEmail, string Password, bool RememberMe = false);

public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    bool MustChangePassword,
    UserSummary User,
    bool RememberMe = false
);

public record ChangePasswordRequest(
    string? CurrentPassword,
    string? NewPassword,
    string? ConfirmPassword
);

public record ChangePasswordResponse(string Message);

public record RefreshTokenRequest(string RefreshToken);

public record RefreshTokenResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    bool RememberMe = false
);

public record LogoutRequest(string? RefreshToken);
