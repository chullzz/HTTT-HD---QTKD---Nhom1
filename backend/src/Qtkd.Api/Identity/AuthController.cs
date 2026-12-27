using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UsernameOrEmail) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu không hợp lệ",
                Detail = "Tên đăng nhập và mật khẩu không được để trống."
            });
        }

        var normalizedInput = request.UsernameOrEmail.Trim();
        var user = await db.Set<User>()
            .Include(u => u.Department)
            .Include(u => u.Role)
            .SingleOrDefaultAsync(
                u => (u.Username != null && u.Username.ToLower() == normalizedInput.ToLower())
                  || u.Email.ToLower() == normalizedInput.ToLower(),
                cancellationToken);

        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (user is null)
        {
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                Action = "LoginFailed",
                EntityType = "User",
                EntityId = Guid.Empty,
                Note = $"Đăng nhập thất bại: Tài khoản không tồn tại '{normalizedInput}'",
                IpAddress = clientIp
            });
            await db.SaveChangesAsync(cancellationToken);

            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Đăng nhập thất bại",
                Detail = "Tên đăng nhập hoặc mật khẩu không đúng."
            });
        }

        // Kiểm tra tài khoản bị quản trị viên khóa qua UC-22 (Status = Locked)
        if (UserStatuses.IsLocked(user.Status))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Tài khoản bị khóa",
                Detail = "Tài khoản đã bị khóa. Vui lòng liên hệ Quản trị hệ thống."
            });
        }

        var now = DateTimeOffset.UtcNow;

        // Kiểm tra tài khoản đang trong thời gian tạm khóa 15 phút (UC-07.2)
        var lockedUntil = user.LockedUntil;
        var failedCount = user.FailedLoginCount;
        if (!AuthSessionHelper.TryClearExpiredLock(ref lockedUntil, ref failedCount, now, out var activeLockUntil))
        {
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Tài khoản bị tạm khóa",
                Detail = $"Tài khoản đang bị tạm khóa đến {activeLockUntil.ToLocalTime():HH:mm:ss dd/MM/yyyy} do nhập sai mật khẩu quá 5 lần liên tiếp. Vui lòng thử lại sau."
            });
        }
        user.LockedUntil = lockedUntil;
        user.FailedLoginCount = failedCount;

        // Xác thực mật khẩu
        var isPasswordValid = !string.IsNullOrEmpty(user.PasswordHash)
            && passwordHasher.VerifyHashedPassword(user.PasswordHash, request.Password);

        if (!isPasswordValid)
        {
            if (AuthSessionHelper.RegisterFailedAttempt(ref failedCount, ref lockedUntil, now))
            {
                user.FailedLoginCount = failedCount;
                user.LockedUntil = lockedUntil;
                db.Add(new SystemAuditLog
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    Action = "AccountTemporarilyLocked",
                    EntityType = "User",
                    EntityId = user.Id,
                    EntityCode = user.Username,
                    StatusBefore = user.Status,
                    StatusAfter = "TemporarilyLocked",
                    Note = "Tài khoản bị tạm khóa 15 phút do nhập sai mật khẩu 5 lần liên tiếp.",
                    IpAddress = clientIp
                });
                await db.SaveChangesAsync(cancellationToken);

                return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
                {
                    Status = StatusCodes.Status423Locked,
                    Title = "Tài khoản bị tạm khóa",
                    Detail = "Bạn đã nhập sai mật khẩu 5 lần liên tiếp. Tài khoản bị tạm khóa trong 15 phút."
                });
            }

            user.FailedLoginCount = failedCount;
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Action = "LoginFailed",
                EntityType = "User",
                EntityId = user.Id,
                EntityCode = user.Username,
                Note = $"Đăng nhập thất bại: Sai mật khẩu (lần {user.FailedLoginCount}/5)",
                IpAddress = clientIp
            });
            await db.SaveChangesAsync(cancellationToken);

            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Đăng nhập thất bại",
                Detail = "Tên đăng nhập hoặc mật khẩu không đúng."
            });
        }

        // Khóa dòng Người dùng rồi đọc lại: Khóa/Đặt lại mật khẩu chen vào lúc đang kiểm mật khẩu thì không được cấp Phiên.
        var verifiedPasswordHash = user.PasswordHash;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserRowAsync(user.Id, cancellationToken);
        await db.Entry(user).ReloadAsync(cancellationToken);

        if (UserStatuses.IsLocked(user.Status))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Tài khoản bị khóa",
                Detail = "Tài khoản đã bị khóa. Vui lòng liên hệ Quản trị hệ thống."
            });
        }

        if (user.LockedUntil.HasValue && user.LockedUntil.Value > now)
        {
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Tài khoản bị tạm khóa",
                Detail = $"Tài khoản đang bị tạm khóa đến {user.LockedUntil.Value.ToLocalTime():HH:mm:ss dd/MM/yyyy} do nhập sai mật khẩu quá 5 lần liên tiếp. Vui lòng thử lại sau."
            });
        }

        if (!string.Equals(user.PasswordHash, verifiedPasswordHash, StringComparison.Ordinal))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Đăng nhập thất bại",
                Detail = "Tên đăng nhập hoặc mật khẩu không đúng."
            });
        }

        // Đăng nhập thành công: reset bộ đếm và cấp mã thông báo
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = now;

        var sessionId = Guid.NewGuid();
        var (accessToken, accessExpiresAt) = tokenService.GenerateAccessToken(user, sessionId);
        var (refreshToken, refreshExpiresAt) = tokenService.GenerateRefreshToken(request.RememberMe);

        var session = new UserSession
        {
            Id = sessionId,
            UserType = UserTypes.InternalUser,
            UserId = user.Id,
            AccessTokenHash = tokenService.HashToken(accessToken),
            RefreshTokenHash = tokenService.HashToken(refreshToken),
            IpAddress = clientIp,
            IsRevoked = false,
            RememberMe = request.RememberMe,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = now
        };
        db.Add(session);

        // Ghi log kiểm toán khi Quản trị hệ thống (Admin) đăng nhập
        var isAdmin = string.Equals(user.Username, "admin", StringComparison.OrdinalIgnoreCase)
            || user.Role?.Code == RoleCodes.QuanTri
            || (user.Role?.Permissions != null && user.Role.Permissions.Contains(Permissions.AuditLogView));

        if (isAdmin)
        {
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Action = "AdminLogin",
                EntityType = "User",
                EntityId = user.Id,
                EntityCode = user.Username,
                Note = $"Quản trị viên đăng nhập thành công vào hệ thống ({user.FullName})",
                IpAddress = clientIp,
                CreatedAt = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var userSummary = new UserSummary(
            user.Id,
            user.FullName,
            user.Email,
            user.Department?.Name ?? string.Empty,
            user.Role?.Code ?? string.Empty,
            user.Role?.Name ?? string.Empty,
            user.Role?.Permissions ?? [],
            user.MustChangePassword
        );

        return Ok(new LoginResponse(
            accessToken,
            refreshToken,
            (int)(accessExpiresAt - now).TotalSeconds,
            user.MustChangePassword,
            userSummary,
            request.RememberMe
        ));
    }

    /// <summary>
    /// Đổi mật khẩu cá nhân (UC-24, PB-26). Bắt buộc đúng mật khẩu hiện tại; mật khẩu mới phải khác
    /// mật khẩu cũ, đạt độ mạnh tối thiểu và khớp ô nhập lại. Các phiên đăng nhập khác bị thu hồi,
    /// cờ bắt buộc đổi mật khẩu được bỏ, nhật ký không lưu mật khẩu.
    /// </summary>
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.CurrentPassword))
        {
            errors["currentPassword"] = ["Vui lòng nhập mật khẩu hiện tại."];
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            errors["newPassword"] = ["Vui lòng nhập mật khẩu mới."];
        }
        else if (!PasswordPolicy.IsValid(request.NewPassword))
        {
            errors["newPassword"] = [PasswordPolicy.Message];
        }

        if (string.IsNullOrWhiteSpace(request.ConfirmPassword))
        {
            errors["confirmPassword"] = ["Vui lòng nhập lại mật khẩu mới."];
        }
        else if (!string.IsNullOrEmpty(request.NewPassword)
                 && !string.Equals(request.ConfirmPassword, request.NewPassword, StringComparison.Ordinal))
        {
            errors["confirmPassword"] = ["Mật khẩu nhập lại không khớp."];
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors)
            {
                Title = "Dữ liệu không hợp lệ"
            });
        }

        // Cùng khóa dòng với Đăng nhập, làm mới phiên, Khóa và Đặt lại mật khẩu để không có Phiên nào lọt qua lần thu hồi này.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserRowAsync(currentUser.Id, cancellationToken);

        var user = await db.Set<User>()
            .SingleOrDefaultAsync(u => u.Id == currentUser.Id, cancellationToken);

        if (user is null || string.IsNullOrEmpty(user.PasswordHash))
        {
            return Unauthorized();
        }

        // Khóa hoặc Đặt lại mật khẩu vừa commit thì Phiên hiện tại đã bị thu hồi.
        var currentSessionId = currentUser.SessionId;
        var currentSessionActive = await db.Set<UserSession>().AnyAsync(
            session => session.Id == currentSessionId
                       && session.UserId == user.Id
                       && session.UserType == UserTypes.InternalUser
                       && !session.IsRevoked,
            cancellationToken);

        if (!currentSessionActive)
        {
            return Unauthorized();
        }

        if (!passwordHasher.VerifyHashedPassword(user.PasswordHash, request.CurrentPassword!))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["currentPassword"] = ["Mật khẩu hiện tại không đúng."]
            })
            {
                Title = "Mật khẩu hiện tại không đúng"
            });
        }

        if (passwordHasher.VerifyHashedPassword(user.PasswordHash, request.NewPassword!))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["newPassword"] = ["Mật khẩu mới phải khác mật khẩu hiện tại."]
            })
            {
                Title = "Mật khẩu mới không hợp lệ"
            });
        }

        var now = DateTimeOffset.UtcNow;
        user.PasswordHash = passwordHasher.HashPassword(request.NewPassword!);
        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = now;

        // Giữ phiên hiện tại, thu hồi mọi phiên khác của cùng tài khoản (UC-24 hậu điều kiện).
        var otherSessions = await db.Set<UserSession>()
            .Where(session => session.UserId == user.Id
                              && session.UserType == UserTypes.InternalUser
                              && !session.IsRevoked
                              && (currentSessionId == null || session.Id != currentSessionId))
            .ToListAsync(cancellationToken);

        foreach (var session in otherSessions)
        {
            session.IsRevoked = true;
        }

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Action = "ChangePassword",
            EntityType = "User",
            EntityId = user.Id,
            EntityCode = user.Username,
            Note = "Người dùng tự đổi mật khẩu thành công.",
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            CreatedAt = now
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new ChangePasswordResponse("Đổi mật khẩu thành công."));
    }

    [HttpPost("refresh-token")]
    [AllowAnonymous]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Phiên làm việc hết hạn",
                Detail = "Refresh token không được để trống."
            });
        }

        var refreshHash = tokenService.HashToken(request.RefreshToken);
        var session = await db.Set<UserSession>()
            .SingleOrDefaultAsync(s => s.RefreshTokenHash == refreshHash, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        if (session is null || session.IsRevoked || session.ExpiresAt <= now
            || session.UserType != UserTypes.InternalUser || session.UserId is null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Phiên làm việc hết hạn",
                Detail = "Phiên làm việc không hợp lệ hoặc đã hết hạn. Vui lòng đăng nhập lại."
            });
        }

        // Khóa dòng Người dùng rồi đọc lại Phiên: Đổi mật khẩu, Khóa hay Đặt lại mật khẩu đang chạy thì chờ nó xong
        // và từ chối nếu Phiên vừa bị thu hồi.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserRowAsync(session.UserId.Value, cancellationToken);
        await db.Entry(session).ReloadAsync(cancellationToken);

        if (session.IsRevoked || session.ExpiresAt <= now)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Phiên làm việc hết hạn",
                Detail = "Phiên làm việc không hợp lệ hoặc đã hết hạn. Vui lòng đăng nhập lại."
            });
        }

        var user = await db.Set<User>()
            .Include(u => u.Department)
            .Include(u => u.Role)
            .SingleOrDefaultAsync(u => u.Id == session.UserId, cancellationToken);

        if (user is null || UserStatuses.IsLocked(user.Status)
            || (user.LockedUntil.HasValue && user.LockedUntil.Value > now))
        {
            session.IsRevoked = true;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Tài khoản không khả dụng",
                Detail = "Tài khoản người dùng đã bị khóa hoặc không tồn tại."
            });
        }

        // Token rotation: Thu hồi phiên cũ, giữ nguyên lựa chọn ghi nhớ đăng nhập
        session.IsRevoked = true;
        var rememberMe = session.RememberMe;

        var newSessionId = Guid.NewGuid();
        var (newAccessToken, accessExpiresAt) = tokenService.GenerateAccessToken(user, newSessionId);
        var (newRefreshToken, refreshExpiresAt) = tokenService.GenerateRefreshToken(rememberMe);

        var newSession = new UserSession
        {
            Id = newSessionId,
            UserType = UserTypes.InternalUser,
            UserId = user.Id,
            AccessTokenHash = tokenService.HashToken(newAccessToken),
            RefreshTokenHash = tokenService.HashToken(newRefreshToken),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            IsRevoked = false,
            RememberMe = rememberMe,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = now
        };
        db.Add(newSession);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new RefreshTokenResponse(
            newAccessToken,
            newRefreshToken,
            (int)(accessExpiresAt - now).TotalSeconds,
            rememberMe
        ));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest? request, CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        Guid? currentUserId = null;

        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdClaim, out var parsedId))
        {
            currentUserId = parsedId;
        }

        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            var refreshHash = tokenService.HashToken(request.RefreshToken);
            var session = await db.Set<UserSession>()
                .SingleOrDefaultAsync(s => s.RefreshTokenHash == refreshHash, cancellationToken);

            if (session is not null)
            {
                session.IsRevoked = true;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { message = "Đăng xuất thành công." });
    }
}
