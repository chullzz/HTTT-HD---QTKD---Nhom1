using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Customers;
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
    public async Task Interceptor_prevents_updating_and_deleting_customer_audit_log_in_ef_core()
    {
        await using var db = CreateDbContext();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..10],
            Name = "Customer Audit EF Test",
            TaxCode = $"TX-{Guid.NewGuid():N}"[..10],
            Address = "Address",
            Representative = "Rep",
            ContactPerson = "Contact",
            Phone = "0901234567"
        };
        db.Add(customer);
        var audit = new AuditLog
        {
            Id = Guid.NewGuid(),
            Customer = customer,
            UserId = IdentitySeed.Users.MinhAnh.Id,
            OccurredAt = DateTimeOffset.UtcNow
        };
        db.Add(audit);
        await db.SaveChangesAsync();

        // 1. Cố tình sửa Action của AuditLog
        audit.Action = "Hacked";
        var updateEx = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa", updateEx.Message);

        // 2. Cố tình xóa AuditLog
        db.ChangeTracker.Clear();
        var attached = await db.Set<AuditLog>().FindAsync(audit.Id);
        Assert.NotNull(attached);
        db.Set<AuditLog>().Remove(attached);
        var deleteEx = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa", deleteEx.Message);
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

        Assert.Contains("là bất biến (append-only), không được phép sửa hoặc xóa!", ex.MessageText);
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

        Assert.Contains("là bất biến (append-only), không được phép sửa hoặc xóa!", ex.MessageText);
    }

    [Fact]
    public async Task Database_trigger_prevents_sql_update_and_delete_on_customer_audit_logs()
    {
        await using var db = CreateDbContext();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..10],
            Name = "Customer For Audit Trigger Test",
            TaxCode = $"TX-{Guid.NewGuid():N}"[..10],
            Address = "Address",
            Representative = "Rep",
            ContactPerson = "Contact",
            Phone = "0901234567"
        };
        db.Add(customer);
        var audit = new AuditLog
        {
            Id = Guid.NewGuid(),
            Customer = customer,
            UserId = IdentitySeed.Users.MinhAnh.Id,
            OccurredAt = DateTimeOffset.UtcNow
        };
        db.Add(audit);
        await db.SaveChangesAsync();

        // 1. Thử UPDATE câu lệnh SQL
        var updateEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                "UPDATE customer_audit_logs SET action = 'Hacked' WHERE id = {0}", audit.Id));
        Assert.Contains("là bất biến (append-only), không được phép sửa hoặc xóa!", updateEx.MessageText);

        // 2. Thử DELETE câu lệnh SQL
        var deleteEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                "DELETE FROM customer_audit_logs WHERE id = {0}", audit.Id));
        Assert.Contains("là bất biến (append-only), không được phép sửa hoặc xóa!", deleteEx.MessageText);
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

    [Fact]
    public async Task Customer_creation_is_recorded_in_shared_system_audit_logs()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = new
        {
            name = $"Khách hàng Test Audit {Guid.NewGuid():N}"[..25],
            taxCode = Random.Shared.NextInt64(1000000000L, 9999999999L).ToString(),
            address = "Địa chỉ thử nghiệm",
            representative = "Nguyễn Văn Đại Diện",
            contactPerson = "Trần Thị Liên Hệ",
            phone = "0901234567"
        };

        var response = await client.PostAsJsonAsync("/api/v1/customers", input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var customerId = body.GetProperty("id").GetGuid();

        await using var db = CreateDbContext();
        var audit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == customerId && a.Action == "CreateCustomer");

        Assert.NotNull(audit);
        Assert.Equal("Customer", audit.EntityType);
        Assert.Equal("Active", audit.StatusAfter);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, audit.UserId);

        // Đảm bảo bảng cũ customer_audit_logs vẫn ghi nhận đồng thời để tương thích
        var legacyAudit = await db.Set<AuditLog>().SingleOrDefaultAsync(a => a.CustomerId == customerId);
        Assert.NotNull(legacyAudit);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, legacyAudit.UserId);
    }

    [Fact]
    public async Task Approval_decisions_are_recorded_in_shared_system_audit_logs()
    {
        var documentId = Guid.NewGuid();
        using var scope = api.Services.CreateScope();
        var approvalService = scope.ServiceProvider.GetRequiredService<IApprovalService>();

        // 1. Submit duyệt
        var instance = await approvalService.SubmitAsync(
            ApprovalSeed.ContractDocumentType, documentId, IdentitySeed.Users.MinhAnh.Id);

        await using var db = CreateDbContext();
        var submitAudit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == documentId && a.Action == "SubmitApproval");
        Assert.NotNull(submitAudit);
        Assert.Equal(ApprovalSeed.ContractDocumentType, submitAudit.EntityType);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, submitAudit.UserId);

        // 2. Quyết định duyệt (Đồng ý)
        var step = instance.Steps.OrderBy(s => s.OrderNo).First();
        var approver = step.Approvers.First().UserId;
        await approvalService.ApproveAsync(instance.Id, approver, "Đồng ý chuyển bước tiếp theo");

        var approveAudit = await db.Set<SystemAuditLog>()
            .SingleOrDefaultAsync(a => a.EntityId == documentId && a.Action == "Approve");
        Assert.NotNull(approveAudit);
        Assert.Equal("Đồng ý chuyển bước tiếp theo", approveAudit.Note);
        Assert.Equal(approver, approveAudit.UserId);
    }
}
