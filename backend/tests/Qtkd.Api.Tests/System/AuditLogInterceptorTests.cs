using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.System;

[Collection(ApiCollection.Name)]
public class AuditLogInterceptorTests(ApiFactory api)
{
    private AppDbContext CreateDbContext() =>
        api.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    [Fact]
    public async Task Interceptor_prevents_updating_system_audit_log_in_ef_core()
    {
        await using var db = CreateDbContext();
        var log = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "TestCreate",
            EntityType = "TestEntity",
            EntityId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(log);
        await db.SaveChangesAsync();

        // Cố tình sửa thuộc tính của SystemAuditLog rồi SaveChanges
        log.Action = "TamperedAction";
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa", ex.Message);
    }

    [Fact]
    public async Task Interceptor_prevents_deleting_system_audit_log_in_ef_core()
    {
        await using var db = CreateDbContext();
        var log = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "TestDeletePrevention",
            EntityType = "TestEntity",
            EntityId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(log);
        await db.SaveChangesAsync();

        // Cố tình xóa SystemAuditLog rồi SaveChanges
        db.Set<SystemAuditLog>().Remove(log);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa", ex.Message);
    }

    [Fact]
    public async Task Database_trigger_prevents_sql_update_on_system_audit_logs()
    {
        await using var db = CreateDbContext();
        var log = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "TestSqlUpdate",
            EntityType = "TestEntity",
            EntityId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(log);
        await db.SaveChangesAsync();

        // Cố tình chạy lệnh UPDATE SQL trực tiếp tới cơ sở dữ liệu
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                "UPDATE system_audit_logs SET action = 'Hacked' WHERE id = {0}", log.Id));

        Assert.Contains("Bảng system_audit_logs là bất biến (append-only), không được phép sửa hoặc xóa!", ex.MessageText);
    }

    [Fact]
    public async Task Database_trigger_prevents_sql_delete_on_system_audit_logs()
    {
        await using var db = CreateDbContext();
        var log = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "TestSqlDelete",
            EntityType = "TestEntity",
            EntityId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(log);
        await db.SaveChangesAsync();

        // Cố tình chạy lệnh DELETE SQL trực tiếp tới cơ sở dữ liệu
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                "DELETE FROM system_audit_logs WHERE id = {0}", log.Id));

        Assert.Contains("Bảng system_audit_logs là bất biến (append-only), không được phép sửa hoặc xóa!", ex.MessageText);
    }

    [Fact]
    public async Task Automatic_auditing_tracks_entity_lifecycle_with_diff()
    {
        await using var db = CreateDbContext();

        // 1. Thêm mới thực thể
        var docType = new DocumentType
        {
            Id = Guid.NewGuid(),
            Code = $"DT-{Guid.NewGuid():N}"[..10],
            Name = "Hợp đồng thử nghiệm",
            NumberPrefix = "HD-TEST"
        };
        db.Add(docType);
        await db.SaveChangesAsync();

        var createAudit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == docType.Id && a.Action == "CreateDocumentType");
        Assert.NotNull(createAudit);
        Assert.Equal("DocumentType", createAudit.EntityType);
        Assert.Equal(docType.Code, createAudit.EntityCode);

        // 2. Chỉnh sửa thực thể -> tự sinh diff trong ChangesJson
        docType.Name = "Hợp đồng cập nhật tên";
        docType.RequiresEsign = true;
        await db.SaveChangesAsync();

        var updateAudit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == docType.Id && a.Action == "UpdateDocumentType");
        Assert.NotNull(updateAudit);
        Assert.NotNull(updateAudit.ChangesJson);

        using var jsonDoc = JsonDocument.Parse(updateAudit.ChangesJson);
        var before = jsonDoc.RootElement.GetProperty("before");
        var after = jsonDoc.RootElement.GetProperty("after");

        Assert.Equal("Hợp đồng thử nghiệm", before.GetProperty("name").GetString());
        Assert.Equal("Hợp đồng cập nhật tên", after.GetProperty("name").GetString());
        Assert.False(before.GetProperty("requiresEsign").GetBoolean());
        Assert.True(after.GetProperty("requiresEsign").GetBoolean());

        // 3. Xóa thực thể
        db.Set<DocumentType>().Remove(docType);
        await db.SaveChangesAsync();

        var deleteAudit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == docType.Id && a.Action == "DeleteDocumentType");
        Assert.NotNull(deleteAudit);
    }

    [Fact]
    public async Task Interceptor_does_not_duplicate_when_manual_system_audit_log_exists()
    {
        await using var db = CreateDbContext();

        var docType = new DocumentType
        {
            Id = Guid.NewGuid(),
            Code = $"DT-{Guid.NewGuid():N}"[..10],
            Name = "Manual Audit Doc",
            NumberPrefix = "HD-MAN"
        };
        db.Add(docType);

        // Thêm thủ công SystemAuditLog trong cùng transaction
        var manualLog = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "CustomCreateDocumentType",
            EntityType = "DocumentType",
            EntityId = docType.Id,
            EntityCode = docType.Code,
            Note = "Ghi chú thủ công từ controller"
        };
        db.Add(manualLog);

        await db.SaveChangesAsync();

        // Phải có đúng 1 bản ghi SystemAuditLog cho EntityId này (chính là manual log)
        var logs = await db.Set<SystemAuditLog>().Where(a => a.EntityId == docType.Id).ToListAsync();
        Assert.Single(logs);
        Assert.Equal("CustomCreateDocumentType", logs[0].Action);
        Assert.Equal("Ghi chú thủ công từ controller", logs[0].Note);
    }

    [Fact]
    public async Task Audit_log_rolls_back_when_transaction_fails_atomicity()
    {
        await using var db = CreateDbContext();
        var targetId = Guid.NewGuid();

        await using var transaction = await db.Database.BeginTransactionAsync();

        var docType = new DocumentType
        {
            Id = targetId,
            Code = $"DT-{Guid.NewGuid():N}"[..10],
            Name = "Atomic Test",
            NumberPrefix = "HD-ATOM"
        };
        db.Add(docType);
        await db.SaveChangesAsync();

        // Rollback giao dịch
        await transaction.RollbackAsync();

        // Kiểm tra sau khi rollback: Cả entity và SystemAuditLog đều KHÔNG tồn tại trong DB
        await using var verifyDb = CreateDbContext();
        Assert.Null(await verifyDb.Set<DocumentType>().FindAsync(targetId));
        Assert.False(await verifyDb.Set<SystemAuditLog>().AnyAsync(a => a.EntityId == targetId));
    }

    [Fact]
    public async Task Interceptor_captures_user_id_and_ip_address_from_http_context()
    {
        var userId = IdentitySeed.Users.QuanTriVien.Id;
        const string clientIp = "192.168.1.100";

        var claims = new[]
        {
            new global::System.Security.Claims.Claim(AppClaimTypes.UserId, userId.ToString()),
            new global::System.Security.Claims.Claim(AppClaimTypes.UserType, "Internal")
        };
        var identity = new global::System.Security.Claims.ClaimsIdentity(claims, "TestAuth");
        var principal = new global::System.Security.Claims.ClaimsPrincipal(identity);

        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            User = principal,
            Connection = { RemoteIpAddress = global::System.Net.IPAddress.Parse(clientIp) }
        };

        var accessor = new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = httpContext };
        var interceptor = new AuditLogInterceptor(accessor);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Test")!)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(interceptor)
            .Options;

        await using var db = new AppDbContext(options);

        var docType = new DocumentType
        {
            Id = Guid.NewGuid(),
            Code = $"DT-{Guid.NewGuid():N}"[..10],
            Name = "HTTP Context Test",
            NumberPrefix = "HD-HTTP"
        };
        db.Add(docType);
        await db.SaveChangesAsync();

        var audit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == docType.Id && a.Action == "CreateDocumentType");

        Assert.NotNull(audit);
        Assert.Equal(userId, audit.UserId);
        Assert.Equal(clientIp, audit.IpAddress);
    }
}
