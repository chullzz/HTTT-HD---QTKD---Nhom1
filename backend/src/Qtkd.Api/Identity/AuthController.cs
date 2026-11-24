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
    ITokenService tokenService) : ControllerBase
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
        if (string.Equals(user.Status, UserStatuses.Locked, StringComparison.OrdinalIgnoreCase))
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
        if (user.LockedUntil.HasValue)
        {
            if (user.LockedUntil.Value > now)
            {
                return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
                {
                    Status = StatusCodes.Status423Locked,
                    Title = "Tài khoản bị tạm khóa",
                    Detail = $"Tài khoản đang bị tạm khóa đến {user.LockedUntil.Value.ToLocalTime():HH:mm:ss dd/MM/yyyy} do nhập sai mật khẩu quá 5 lần liên tiếp. Vui lòng thử lại sau."
                });
            }

            // Hết hạn tạm khóa: tự động mở khóa và reset bộ đếm
            user.LockedUntil = null;
            user.FailedLoginCount = 0;
        }

        // Xác thực mật khẩu
        var isPasswordValid = !string.IsNullOrEmpty(user.PasswordHash)
            && passwordHasher.VerifyHashedPassword(user.PasswordHash, request.Password);

        if (!isPasswordValid)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= AccountPolicy.MaxFailedLogins)
            {
                user.LockedUntil = now.AddMinutes(AccountPolicy.TemporaryLockMinutes);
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

        // Đăng nhập thành công: reset bộ đếm và cấp mã thông báo
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = now;

        var (accessToken, accessExpiresAt) = tokenService.GenerateAccessToken(user);
        var (refreshToken, refreshExpiresAt) = tokenService.GenerateRefreshToken();

        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserType = UserTypes.InternalUser,
            UserId = user.Id,
            AccessTokenHash = tokenService.HashToken(accessToken),
            RefreshTokenHash = tokenService.HashToken(refreshToken),
            IpAddress = clientIp,
            IsRevoked = false,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = now
        };
        db.Add(session);

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Action = "LoginSuccess",
            EntityType = "User",
            EntityId = user.Id,
            EntityCode = user.Username,
            Note = "Đăng nhập thành công",
            IpAddress = clientIp
        });

        await db.SaveChangesAsync(cancellationToken);

        var userSummary = new UserSummary(
            user.Id,
            user.FullName,
            user.Email,
            user.Department?.Name ?? string.Empty,
            user.Role?.Code ?? string.Empty,
            user.Role?.Name ?? string.Empty,
            Permissions.Read(user.Role?.Permissions)
        );

        return Ok(new LoginResponse(
            accessToken,
            refreshToken,
            (int)(accessExpiresAt - now).TotalSeconds,
            user.MustChangePassword,
            userSummary
        ));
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

        var user = await db.Set<User>()
            .Include(u => u.Department)
            .Include(u => u.Role)
            .SingleOrDefaultAsync(u => u.Id == session.UserId, cancellationToken);

        if (user is null || string.Equals(user.Status, UserStatuses.Locked, StringComparison.OrdinalIgnoreCase)
            || (user.LockedUntil.HasValue && user.LockedUntil.Value > now))
        {
            session.IsRevoked = true;
            await db.SaveChangesAsync(cancellationToken);
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Tài khoản không khả dụng",
                Detail = "Tài khoản người dùng đã bị khóa hoặc không tồn tại."
            });
        }

        // Token rotation: Thu hồi phiên cũ
        session.IsRevoked = true;

        var (newAccessToken, accessExpiresAt) = tokenService.GenerateAccessToken(user);
        var (newRefreshToken, refreshExpiresAt) = tokenService.GenerateRefreshToken();

        var newSession = new UserSession
        {
            Id = Guid.NewGuid(),
            UserType = UserTypes.InternalUser,
            UserId = user.Id,
            AccessTokenHash = tokenService.HashToken(newAccessToken),
            RefreshTokenHash = tokenService.HashToken(newRefreshToken),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            IsRevoked = false,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = now
        };
        db.Add(newSession);

        await db.SaveChangesAsync(cancellationToken);

        return Ok(new RefreshTokenResponse(
            newAccessToken,
            newRefreshToken,
            (int)(accessExpiresAt - now).TotalSeconds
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
                currentUserId ??= session.UserId;
            }
        }

        if (currentUserId.HasValue)
        {
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUserId.Value,
                Action = "Logout",
                EntityType = "User",
                EntityId = currentUserId.Value,
                Note = "Đăng xuất thành công",
                IpAddress = clientIp
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { message = "Đăng xuất thành công." });
    }
}
