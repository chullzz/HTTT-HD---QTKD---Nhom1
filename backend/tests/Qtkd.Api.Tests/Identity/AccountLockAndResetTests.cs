using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Kiểm thử Khóa/Mở khóa tài khoản và Đặt lại mật khẩu tạm (TASK-28, UC-22, UC-23, PB-24, PB-25).
/// Mỗi test tự tạo nhân viên của mình, không sửa user seed. Nhật ký thao tác là bất biến nên không xóa
/// Người dùng đã có nhật ký (giống các test Identity khác); chỉ dọn Hồ sơ chờ duyệt dựng cho test và mở khóa
/// lại tài khoản seed đã tạm khóa.
/// </summary>
[Collection(ApiCollection.Name)]
public class AccountLockAndResetTests(ApiFactory api) : IAsyncLifetime
{
    private const string Reason = "Nhân viên nghỉ việc";
    private readonly List<Guid> _approvalInstances = [];
    private readonly List<Guid> _lockedSeedUsers = [];
    private readonly List<Guid> _workflowDefinitions = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var id in _lockedSeedUsers)
            await db.Database.ExecuteSqlRawAsync("UPDATE users SET status = 'Active' WHERE id = {0}", id);
        if (_approvalInstances.Count > 0)
            await db.Set<ApprovalInstance>().Where(i => _approvalInstances.Contains(i.Id)).ExecuteDeleteAsync();
        // Lượt duyệt đã xóa ở trên nên Quy trình riêng của test không còn bị tham chiếu.
        if (_workflowDefinitions.Count > 0)
            await db.Set<WorkflowDefinition>().Where(w => _workflowDefinitions.Contains(w.Id)).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Locked_account_cannot_login_and_open_sessions_are_revoked_immediately()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        var login = await Login(user.Email, IdentitySeed.DefaultPassword);
        Assert.Equal(HttpStatusCode.OK, (await Get(login.AccessToken, "/api/me")).StatusCode);

        var response = await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = Reason });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Locked", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        var relogin = await PostLogin(user.Email, IdentitySeed.DefaultPassword);
        Assert.Equal(HttpStatusCode.Forbidden, relogin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(login.AccessToken, "/api/me")).StatusCode);
        var refresh = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Unlocked_account_can_login_again_but_sessions_from_before_the_lock_stay_revoked()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        var oldLogin = await Login(user.Email, IdentitySeed.DefaultPassword);
        (await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = Reason })).EnsureSuccessStatusCode();

        var response = await admin.PostAsJsonAsync(UnlockUrl(user.Id), new { reason = "Đã xác minh lại" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Active", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        var newLogin = await Login(user.Email, IdentitySeed.DefaultPassword);
        Assert.Equal(HttpStatusCode.OK, (await Get(newLogin.AccessToken, "/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(oldLogin.AccessToken, "/api/me")).StatusCode);
    }

    [Fact]
    public async Task Unlock_resets_failed_login_counter_and_temporary_lock()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        await UpdateUser(user.Id, u =>
        {
            u.FailedLoginCount = 4;
            u.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(10);
        });
        (await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = Reason })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync(UnlockUrl(user.Id), new { reason = Reason })).EnsureSuccessStatusCode();

        var saved = await GetUser(user.Id);

        Assert.Equal(0, saved.FailedLoginCount);
        Assert.Null(saved.LockedUntil);
        Assert.Equal(HttpStatusCode.OK, (await PostLogin(user.Email, IdentitySeed.DefaultPassword)).StatusCode);
    }

    [Fact]
    public async Task Lock_and_unlock_validate_reason_and_account_state()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();

        foreach (var reason in new[] { null, "  ", new string('a', 501) })
        {
            var invalid = await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var body = await invalid.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("user.validation_failed", body.GetProperty("code").GetString());
            Assert.True(body.GetProperty("errors").TryGetProperty("reason", out _));
        }

        await AssertConflict(admin, UnlockUrl(user.Id), "user.not_locked");
        await AssertConflict(admin, LockUrl(IdentitySeed.Users.QuanTriVien.Id), "user.self_lock");
        (await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = Reason })).EnsureSuccessStatusCode();
        await AssertConflict(admin, LockUrl(user.Id), "user.already_locked");
        Assert.Equal("Locked", (await GetUser(user.Id)).Status);
    }

    [Fact]
    public async Task Last_administrator_cannot_be_locked_even_by_a_role_that_only_manages_users()
    {
        var role = await CreateRole(Permissions.UserView, Permissions.UserManage);
        var manager = await CreateUser(role.Id);
        // Seed có hai quản trị (Admin và QuanTriVien): tạm khóa QuanTriVien để Admin là người cuối cùng.
        await UpdateUser(IdentitySeed.Users.QuanTriVien.Id, u => u.Status = UserStatuses.Locked);
        _lockedSeedUsers.Add(IdentitySeed.Users.QuanTriVien.Id);
        using var client = api.CreateClientAs(manager.Id);

        await AssertConflict(client, LockUrl(IdentitySeed.Users.Admin.Id), "user.last_admin");

        Assert.Equal(UserStatuses.Active, (await GetUser(IdentitySeed.Users.Admin.Id)).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Last_eligible_approver_of_a_pending_document_blocks_the_lock(bool hasReplacement)
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var role = await CreateRole(Permissions.ApprovalView, Permissions.ApprovalReview);
        var reviewer = await CreateUser(role.Id);
        var approvalId = await CreatePendingApproval(reviewer.Id, hasReplacement ? IdentitySeed.Users.QuocMinh.Id : null);

        var precheck = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/users/{reviewer.Id}/lock-precheck");
        var pending = Assert.Single(precheck.GetProperty("pendingApprovals").EnumerateArray());
        Assert.Equal(approvalId, pending.GetProperty("approvalInstanceId").GetGuid());
        Assert.Equal(hasReplacement, pending.GetProperty("hasOtherApprover").GetBoolean());
        Assert.Equal(ApprovalSeed.ContractDocumentType, pending.GetProperty("documentType").GetString());
        Assert.False(string.IsNullOrEmpty(pending.GetProperty("documentTypeName").GetString()));
        // Hồ sơ giả của test không có Hợp đồng thật nên không đọc được mã Hồ sơ.
        Assert.Equal(JsonValueKind.Null, pending.GetProperty("documentCode").ValueKind);
        Assert.False(string.IsNullOrEmpty(pending.GetProperty("stepName").GetString()));
        Assert.Empty(precheck.GetProperty("workflowSteps").EnumerateArray());

        var response = await admin.PostAsJsonAsync(LockUrl(reviewer.Id), new { reason = Reason });

        if (hasReplacement)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(UserStatuses.Locked, (await GetUser(reviewer.Id)).Status);
            return;
        }

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.last_approver", body.GetProperty("code").GetString());
        var affected = Assert.Single(body.GetProperty("affected").EnumerateArray());
        Assert.Equal(approvalId, affected.GetProperty("approvalInstanceId").GetGuid());
        Assert.Equal(UserStatuses.Active, (await GetUser(reviewer.Id)).Status);
    }

    [Fact]
    public async Task Approver_who_can_no_longer_decide_does_not_block_the_lock()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var role = await CreateRole(Permissions.ApprovalView);
        var formerReviewer = await CreateUser(role.Id);
        await CreatePendingApproval(formerReviewer.Id);

        var precheck = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/users/{formerReviewer.Id}/lock-precheck");
        Assert.Empty(precheck.GetProperty("pendingApprovals").EnumerateArray());

        var response = await admin.PostAsJsonAsync(LockUrl(formerReviewer.Id), new { reason = Reason });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(UserStatuses.Locked, (await GetUser(formerReviewer.Id)).Status);
    }

    [Fact]
    public async Task Administrator_cannot_reset_their_own_password()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var hashBefore = (await GetUser(IdentitySeed.Users.QuanTriVien.Id)).PasswordHash;

        await AssertConflict(admin, ResetUrl(IdentitySeed.Users.QuanTriVien.Id), "user.self_reset");

        Assert.Equal(hashBefore, (await GetUser(IdentitySeed.Users.QuanTriVien.Id)).PasswordHash);
    }

    [Fact]
    public async Task Reset_password_issues_a_temporary_password_that_must_be_changed_at_next_login()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();

        var response = await admin.PostAsync(ResetUrl(user.Id), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var temporary = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("temporaryPassword").GetString()!;
        Assert.True(PasswordPolicy.IsValid(temporary));
        Assert.Equal(12, temporary.Length);

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostLogin(user.Email, IdentitySeed.DefaultPassword)).StatusCode);
        var login = await Login(user.Email, temporary);
        Assert.True(login.MustChangePassword);

        var blocked = await Get(login.AccessToken, "/api/v1/customers");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("auth.must_change_password",
            (await blocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        const string newPassword = "MatKhauMoi@456";
        using var client = Bearer(login.AccessToken);
        var change = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(temporary, newPassword, newPassword));
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(login.AccessToken, "/api/v1/customers")).StatusCode);
        Assert.False((await GetUser(user.Id)).MustChangePassword);
    }

    [Fact]
    public async Task Reset_password_revokes_open_sessions_and_clears_the_failed_login_counter()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        var login = await Login(user.Email, IdentitySeed.DefaultPassword);
        await UpdateUser(user.Id, u =>
        {
            u.FailedLoginCount = 3;
            u.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(10);
        });

        (await admin.PostAsync(ResetUrl(user.Id), null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(login.AccessToken, "/api/me")).StatusCode);
        var saved = await GetUser(user.Id);
        Assert.Equal(0, saved.FailedLoginCount);
        Assert.Null(saved.LockedUntil);
    }

    [Fact]
    public async Task Reset_password_is_refused_for_a_locked_account_and_keeps_the_password()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        (await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = Reason })).EnsureSuccessStatusCode();
        var hashBefore = (await GetUser(user.Id)).PasswordHash;

        await AssertConflict(admin, ResetUrl(user.Id), "user.locked");

        var after = await GetUser(user.Id);
        Assert.Equal(hashBefore, after.PasswordHash);
        Assert.False(after.MustChangePassword);
    }

    [Fact]
    public async Task Lock_unlock_and_reset_are_audited_without_the_temporary_password()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        (await admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = "Lý do khóa" })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync(UnlockUrl(user.Id), new { reason = "Lý do mở" })).EnsureSuccessStatusCode();
        var reset = await admin.PostAsync(ResetUrl(user.Id), null);
        var temporary = (await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("temporaryPassword").GetString()!;

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == user.Id && l.Action != "CreateUser").ToListAsync();

        // Đúng 3 dòng thủ công (bỏ dòng tự động lúc test dựng user); interceptor không sinh dòng UpdateUser trùng.
        Assert.Equal(3, logs.Count);
        var locked = Assert.Single(logs, l => l.Action == "LockUser");
        Assert.Equal("Lý do khóa", locked.Note);
        Assert.Equal(("Active", "Locked"), (locked.StatusBefore, locked.StatusAfter));
        var unlocked = Assert.Single(logs, l => l.Action == "UnlockUser");
        Assert.Equal("Lý do mở", unlocked.Note);
        Assert.Equal(("Locked", "Active"), (unlocked.StatusBefore, unlocked.StatusAfter));
        Assert.Single(logs, l => l.Action == "ResetPassword");
        Assert.All(logs, log =>
        {
            Assert.Equal(IdentitySeed.Users.QuanTriVien.Id, log.UserId);
            Assert.Equal("User", log.EntityType);
            Assert.DoesNotContain(temporary, log.ChangesJson ?? "");
            Assert.DoesNotContain(temporary, log.Note ?? "");
        });
    }

    [Fact]
    public async Task Only_users_with_manage_permission_can_lock_unlock_or_reset_and_unknown_ids_return_404()
    {
        var user = await CreateUser();
        using var employee = api.CreateClientAs(user.Id);
        var target = IdentitySeed.Users.QuocMinh.Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"/api/v1/users/{target}/lock-precheck")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync(LockUrl(target), new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync(UnlockUrl(target), new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsync(ResetUrl(target), null)).StatusCode);
        Assert.Equal(UserStatuses.Active, (await GetUser(target)).Status);

        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var missing = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/users/{missing}/lock-precheck")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(LockUrl(missing), new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(UnlockUrl(missing), new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync(ResetUrl(missing), null)).StatusCode);
    }

    [Fact]
    public async Task Login_that_waits_for_a_concurrent_lock_is_refused_and_issues_no_session()
    {
        var user = await CreateUser();
        await using var held = await HoldUserRowLock(user.Id);

        var login = Task.Run(() => PostLogin(user.Email, IdentitySeed.DefaultPassword));
        await WaitUntilBlocked(login);
        await held.Execute("UPDATE users SET status = 'Locked' WHERE id = @id", user.Id);
        await held.Commit();

        Assert.Equal(HttpStatusCode.Forbidden, (await login).StatusCode);
        Assert.Equal(0, await CountOpenSessions(user.Id));
    }

    [Fact]
    public async Task Login_with_the_old_password_while_it_is_being_reset_is_refused()
    {
        var user = await CreateUser();
        await using var held = await HoldUserRowLock(user.Id);

        var login = Task.Run(() => PostLogin(user.Email, IdentitySeed.DefaultPassword));
        await WaitUntilBlocked(login);
        using (var scope = api.Services.CreateScope())
        {
            var newHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("MatKhauTam@123");
            await held.Execute("UPDATE users SET password_hash = @hash WHERE id = @id", user.Id, ("hash", newHash));
        }

        await held.Commit();

        Assert.Equal(HttpStatusCode.Unauthorized, (await login).StatusCode);
        Assert.Equal(0, await CountOpenSessions(user.Id));
    }

    [Fact]
    public async Task Refresh_that_waits_for_a_concurrent_lock_is_refused_and_issues_no_session()
    {
        var user = await CreateUser();
        var login = await Login(user.Email, IdentitySeed.DefaultPassword);
        await using var held = await HoldUserRowLock(user.Id);

        var refresh = Task.Run(async () =>
        {
            using var client = api.CreateClient();
            return await client.PostAsJsonAsync("/api/v1/auth/refresh-token", new RefreshTokenRequest(login.RefreshToken));
        });
        await WaitUntilBlocked(refresh);
        await held.Execute("UPDATE users SET status = 'Locked' WHERE id = @id", user.Id);
        await held.Commit();

        Assert.Equal(HttpStatusCode.Unauthorized, (await refresh).StatusCode);
        Assert.Equal(0, await CountOpenSessions(user.Id));
    }

    [Fact]
    public async Task Lock_waits_for_a_session_being_issued_and_revokes_it_even_after_unlock()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var user = await CreateUser();
        await using var held = await HoldUserRowLock(user.Id);
        string accessToken;
        using (var scope = api.Services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
            accessToken = tokens.GenerateAccessToken(user).Token;
            // Mô phỏng một lần đăng nhập đã cấp Phiên nhưng chưa commit.
            await held.Execute(
                "INSERT INTO user_sessions (id, user_type, user_id, access_token_hash, refresh_token_hash, is_revoked, expires_at, created_at) "
                + "VALUES (@session, 'InternalUser', @id, @access, @refresh, false, now() + interval '1 day', now())",
                user.Id, ("session", Guid.NewGuid()), ("access", tokens.HashToken(accessToken)),
                ("refresh", tokens.HashToken(Guid.NewGuid().ToString())));
        }

        var locking = Task.Run(() => admin.PostAsJsonAsync(LockUrl(user.Id), new { reason = Reason }));
        await WaitUntilBlocked(locking);
        await held.Commit();

        Assert.Equal(HttpStatusCode.OK, (await locking).StatusCode);
        Assert.Equal(0, await CountOpenSessions(user.Id));
        (await admin.PostAsJsonAsync(UnlockUrl(user.Id), new { reason = Reason })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(accessToken, "/api/me")).StatusCode);
    }

    [Fact]
    public async Task Role_change_waits_for_a_concurrent_lock_and_keeps_the_last_administrator()
    {
        var actorRole = await CreateRole(Permissions.UserView, Permissions.UserManage);
        var actor = await CreateUser(actorRole.Id);
        var adminA = await CreateUser(IdentitySeed.Roles.QuanTriHeThong.Id);
        var adminB = await CreateUser(IdentitySeed.Roles.QuanTriHeThong.Id);
        foreach (var seed in new[] { IdentitySeed.Users.Admin.Id, IdentitySeed.Users.QuanTriVien.Id })
        {
            await UpdateUser(seed, u => u.Status = UserStatuses.Locked);
            _lockedSeedUsers.Add(seed);
        }

        using var client = api.CreateClientAs(actor.Id);
        await using var held = await HoldUserRowLock(adminA.Id);
        // Giữ khóa bảng roles như một Lock đang chạy, rồi khóa adminA trong cùng transaction.
        await held.Execute("LOCK TABLE roles IN SHARE ROW EXCLUSIVE MODE");
        await held.Execute("UPDATE users SET status = 'Locked' WHERE id = @id", adminA.Id);

        var update = Task.Run(() => client.PutAsJsonAsync($"/api/v1/users/{adminB.Id}", new
        {
            adminB.FullName,
            adminB.Email,
            adminB.Phone,
            adminB.DepartmentId,
            RoleId = IdentitySeed.Roles.NhanVienKinhDoanh.Id,
            adminB.JobTitle
        }));
        await WaitUntilBlocked(update);
        await held.Commit();

        var response = await update;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("user.last_admin",
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(IdentitySeed.Roles.QuanTriHeThong.Id, (await GetUser(adminB.Id)).RoleId);
    }

    [Fact]
    public async Task Change_password_that_waits_for_a_concurrent_reset_is_refused_and_keeps_the_temporary_password()
    {
        var user = await CreateUser();
        var login = await Login(user.Email, IdentitySeed.DefaultPassword);
        await using var held = await HoldUserRowLock(user.Id);

        var changing = Task.Run(async () =>
        {
            using var client = Bearer(login.AccessToken);
            return await client.PostAsJsonAsync("/api/v1/auth/change-password",
                new ChangePasswordRequest(IdentitySeed.DefaultPassword, "MatKhauMoi@123", "MatKhauMoi@123"));
        });
        await WaitUntilBlocked(changing);
        string temporaryHash;
        using (var scope = api.Services.CreateScope())
        {
            temporaryHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("MatKhauTam@123");
            // Mô phỏng Đặt lại mật khẩu đã commit: mật khẩu tạm, cờ bắt buộc đổi, mọi Phiên bị thu hồi.
            await held.Execute(
                "UPDATE users SET password_hash = @hash, must_change_password = true WHERE id = @id", user.Id, ("hash", temporaryHash));
            await held.Execute("UPDATE user_sessions SET is_revoked = true WHERE user_id = @id", user.Id);
        }

        await held.Commit();

        Assert.Equal(HttpStatusCode.Unauthorized, (await changing).StatusCode);
        var after = await GetUser(user.Id);
        Assert.Equal(temporaryHash, after.PasswordHash);
        Assert.True(after.MustChangePassword);
    }

    [Fact]
    public async Task Change_password_waits_for_a_session_being_issued_and_revokes_it()
    {
        var user = await CreateUser();
        var login = await Login(user.Email, IdentitySeed.DefaultPassword);
        await using var held = await HoldUserRowLock(user.Id);
        var concurrentSessionId = Guid.NewGuid();
        using (var scope = api.Services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
            // Mô phỏng một lần đăng nhập đã cấp Phiên nhưng chưa commit.
            await held.Execute(
                "INSERT INTO user_sessions (id, user_type, user_id, access_token_hash, refresh_token_hash, is_revoked, expires_at, created_at) "
                + "VALUES (@session, 'InternalUser', @id, @access, @refresh, false, now() + interval '1 day', now())",
                user.Id, ("session", concurrentSessionId), ("access", tokens.HashToken(Guid.NewGuid().ToString())),
                ("refresh", tokens.HashToken(Guid.NewGuid().ToString())));
        }

        var changing = Task.Run(async () =>
        {
            using var client = Bearer(login.AccessToken);
            return await client.PostAsJsonAsync("/api/v1/auth/change-password",
                new ChangePasswordRequest(IdentitySeed.DefaultPassword, "MatKhauMoi@123", "MatKhauMoi@123"));
        });
        await WaitUntilBlocked(changing);
        await held.Commit();

        Assert.Equal(HttpStatusCode.OK, (await changing).StatusCode);
        using var verify = api.Services.CreateScope();
        var sessions = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Set<UserSession>()
            .AsNoTracking().Where(session => session.UserId == user.Id && !session.IsRevoked).ToListAsync();
        Assert.DoesNotContain(sessions, session => session.Id == concurrentSessionId);
        var remaining = Assert.Single(sessions);
        Assert.Equal(verify.ServiceProvider.GetRequiredService<ITokenService>().HashToken(login.AccessToken), remaining.AccessTokenHash);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sole_approver_of_an_upcoming_step_blocks_the_lock(bool hasReplacement)
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var role = await CreateRole(Permissions.ApprovalView, Permissions.ApprovalReview);
        var reviewer = await CreateUser(role.Id);
        if (hasReplacement)
            await CreateUser(role.Id);
        // Có người thay thì bước 2 chỉ định theo Vai trò; không thì chỉ định đích danh một người.
        var approvalId = await CreateApprovalWithUpcomingStep(hasReplacement ? role.Code : null, reviewer.Id);

        var precheck = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/users/{reviewer.Id}/lock-precheck");
        var pending = Assert.Single(precheck.GetProperty("pendingApprovals").EnumerateArray());
        Assert.Equal(approvalId, pending.GetProperty("approvalInstanceId").GetGuid());
        Assert.Equal("Bước chưa tới", pending.GetProperty("stepName").GetString());
        Assert.Equal(hasReplacement, pending.GetProperty("hasOtherApprover").GetBoolean());

        var response = await admin.PostAsJsonAsync(LockUrl(reviewer.Id), new { reason = Reason });

        if (hasReplacement)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(UserStatuses.Locked, (await GetUser(reviewer.Id)).Status);
            return;
        }

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.last_approver", body.GetProperty("code").GetString());
        Assert.Equal(UserStatuses.Active, (await GetUser(reviewer.Id)).Status);
    }

    /// <summary>Giữ khóa dòng Người dùng từ một kết nối riêng, như một Lock/Đặt lại mật khẩu đang chạy dở.</summary>
    private static async Task<HeldTransaction> HoldUserRowLock(Guid userId)
    {
        var held = await HeldTransaction.Begin(TestConnectionString());
        try
        {
            await held.Execute("SELECT 1 FROM users WHERE id = @id FOR UPDATE", userId);
            return held;
        }
        catch
        {
            await held.DisposeAsync();
            throw;
        }
    }

    private static string TestConnectionString() => Environment.GetEnvironmentVariable("ConnectionStrings__Test")!;

    /// <summary>Chờ tới khi có một kết nối của database test đang đợi khóa, tức request đã chạm vào khóa của test.</summary>
    private static async Task WaitUntilBlocked(Task request)
    {
        await using var connection = new NpgsqlConnection(TestConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
            connection);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (request.IsCompleted)
                Assert.Fail("Request kết thúc mà không bị chặn bởi khóa của test.");
            if ((long)(await command.ExecuteScalarAsync())! > 0)
                return;
            await Task.Delay(50);
        }

        Assert.Fail("Hết 10 giây mà không có kết nối nào đang đợi khóa.");
    }

    private async Task<int> CountOpenSessions(Guid userId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<UserSession>().CountAsync(s => s.UserId == userId && !s.IsRevoked);
    }

    private sealed class HeldTransaction : IAsyncDisposable
    {
        private readonly NpgsqlConnection _connection;
        private readonly NpgsqlTransaction _transaction;

        private HeldTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        public static async Task<HeldTransaction> Begin(string connectionString)
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            return new(connection, await connection.BeginTransactionAsync());
        }

        public async Task Execute(string sql, Guid? id = null, params (string Name, object Value)[] parameters)
        {
            await using var command = new NpgsqlCommand(sql, _connection, _transaction);
            if (id is not null)
                command.Parameters.AddWithValue("id", id.Value);
            foreach (var (name, value) in parameters)
                command.Parameters.AddWithValue(name, value);
            await command.ExecuteNonQueryAsync();
        }

        public Task Commit() => _transaction.CommitAsync();

        // Chưa commit thì hủy, để test lỗi không bao giờ để lại khóa.
        public async ValueTask DisposeAsync()
        {
            await _transaction.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private static string LockUrl(Guid id) => $"/api/v1/users/{id}/lock";

    private static string UnlockUrl(Guid id) => $"/api/v1/users/{id}/unlock";

    private static string ResetUrl(Guid id) => $"/api/v1/users/{id}/reset-password";

    private static async Task AssertConflict(HttpClient client, string url, string code)
    {
        var response = await client.PostAsJsonAsync(url, new { reason = Reason });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    private HttpClient Bearer(string token)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<HttpResponseMessage> Get(string token, string url)
    {
        using var client = Bearer(token);
        return await client.GetAsync(url);
    }

    private async Task<HttpResponseMessage> PostLogin(string email, string password)
    {
        using var client = api.CreateClient();
        return await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
    }

    private async Task<LoginResponse> Login(string email, string password)
    {
        var response = await PostLogin(email, password);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private async Task<User> CreateUser(Guid? roleId = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Nhân viên khóa thử nghiệm",
            Email = $"{Guid.NewGuid():N}@test.local",
            DepartmentId = IdentitySeed.Departments.KinhDoanh.Id,
            RoleId = roleId ?? IdentitySeed.Roles.NhanVienKinhDoanh.Id,
            PasswordHash = IdentitySeed.DefaultPasswordHash,
            Status = UserStatuses.Active
        };
        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<Role> CreateRole(params string[] permissions)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var role = new Role
        {
            Id = Guid.NewGuid(),
            Code = $"TEST_{Guid.NewGuid():N}".ToUpperInvariant(),
            Name = "Vai trò khóa thử nghiệm",
            Permissions = permissions
        };
        db.Add(role);
        await db.SaveChangesAsync();
        return role;
    }

    private async Task<User> GetUser(Guid id)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == id);
    }

    private async Task UpdateUser(Guid id, Action<User> change)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Set<User>().SingleAsync(u => u.Id == id);
        change(user);
        await db.SaveChangesAsync();
    }

    /// <summary>Hồ sơ đang chờ duyệt ở bước đầu của Quy trình Hợp đồng, với Người duyệt đã chốt danh sách.</summary>
    private async Task<Guid> CreatePendingApproval(params Guid?[] approverIds)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workflow = await db.Set<WorkflowDefinition>().Include(item => item.Steps)
            .SingleAsync(item => item.DocumentType == ApprovalSeed.ContractDocumentType);
        var firstStep = workflow.Steps.MinBy(step => step.OrderNo)!;
        var approvalId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        db.Add(new ApprovalInstance
        {
            Id = approvalId,
            DocumentId = Guid.NewGuid(),
            DocumentType = workflow.DocumentType,
            WorkflowDefinitionId = workflow.Id,
            SubmittedByUserId = IdentitySeed.Users.MinhAnh.Id,
            SubmittedAtUtc = DateTimeOffset.UtcNow,
            Status = ApprovalInstanceStatus.Running,
            Steps =
            [
                new ApprovalInstanceStep
                {
                    Id = stepId,
                    WorkflowStepId = firstStep.Id,
                    OrderNo = firstStep.OrderNo,
                    Status = ApprovalStepStatus.InProgress,
                    Approvers = approverIds.Where(id => id is not null)
                        .Select(id => new ApprovalStepApprover { Id = Guid.NewGuid(), ApprovalInstanceStepId = stepId, UserId = id!.Value })
                        .ToList()
                }
            ]
        });
        await db.SaveChangesAsync();
        _approvalInstances.Add(approvalId);
        return approvalId;
    }

    /// <summary>
    /// Lượt duyệt đang chạy trên Quy trình riêng của test (không kích hoạt): bước 1 đang xử lý bởi Quốc Minh, bước 2 chưa tới.
    /// Bước 2 chỉ định theo Vai trò nếu có <paramref name="roleCode"/>, ngược lại đích danh <paramref name="userId"/>.
    /// </summary>
    private async Task<Guid> CreateApprovalWithUpcomingStep(string? roleCode, Guid userId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workflowId = Guid.NewGuid();
        // document_type là duy nhất nên dùng một Loại hồ sơ riêng để không đụng Quy trình Hợp đồng.
        var documentType = $"TestLock{workflowId:N}"[..24];
        var step1 = new WorkflowStep
        {
            Id = Guid.NewGuid(),
            WorkflowDefinitionId = workflowId,
            OrderNo = 1,
            Name = "Bước đang xử lý",
            ApproverUserId = IdentitySeed.Users.QuocMinh.Id
        };
        var step2 = new WorkflowStep
        {
            Id = Guid.NewGuid(),
            WorkflowDefinitionId = workflowId,
            OrderNo = 2,
            Name = "Bước chưa tới",
            ApproverRoleCode = roleCode,
            ApproverUserId = roleCode is null ? userId : null
        };
        db.Add(new WorkflowDefinition
        {
            Id = workflowId,
            Name = "Quy trình thử nghiệm khóa",
            DocumentType = documentType,
            Status = WorkflowDefinitionStatus.Inactive,
            Steps = [step1, step2]
        });
        _workflowDefinitions.Add(workflowId);
        var approvalId = Guid.NewGuid();
        var instanceStep1Id = Guid.NewGuid();
        db.Add(new ApprovalInstance
        {
            Id = approvalId,
            DocumentId = Guid.NewGuid(),
            DocumentType = documentType,
            WorkflowDefinitionId = workflowId,
            SubmittedByUserId = IdentitySeed.Users.MinhAnh.Id,
            SubmittedAtUtc = DateTimeOffset.UtcNow,
            Status = ApprovalInstanceStatus.Running,
            Steps =
            [
                new ApprovalInstanceStep
                {
                    Id = instanceStep1Id, WorkflowStepId = step1.Id, OrderNo = 1, Status = ApprovalStepStatus.InProgress,
                    Approvers = [new ApprovalStepApprover
                    {
                        Id = Guid.NewGuid(), ApprovalInstanceStepId = instanceStep1Id, UserId = IdentitySeed.Users.QuocMinh.Id
                    }]
                },
                new ApprovalInstanceStep
                {
                    Id = Guid.NewGuid(), WorkflowStepId = step2.Id, OrderNo = 2, Status = ApprovalStepStatus.Pending
                }
            ]
        });
        _approvalInstances.Add(approvalId);
        await db.SaveChangesAsync();
        return approvalId;
    }
}
