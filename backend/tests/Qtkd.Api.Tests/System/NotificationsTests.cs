using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.System;

/// <summary>Đọc và đánh dấu đã đọc Thông báo nội bộ (đề bài mục 4.9). Mỗi test dùng Người dùng riêng.</summary>
[Collection(ApiCollection.Name)]
public class NotificationsTests(ApiFactory api)
{
    private const string Endpoint = "/api/v1/notifications";

    [Fact]
    public async Task User_lists_newest_first_filters_unread_and_pages()
    {
        var userId = await SeedUser();
        var ids = await SeedNotifications(userId, 3);
        await SeedNotifications(await SeedUser(), 2);
        using var client = api.CreateClientAs(userId);

        var first = await List(client, "?pageSize=2");
        Assert.Equal((3, 2), (first.TotalCount, first.TotalPages));
        Assert.Equal([ids[0], ids[1]], first.Items.Select(n => n.Id));
        Assert.Equal(ids[2], Assert.Single((await List(client, "?pageSize=2&page=2")).Items).Id);
        Assert.Equal(3, await Unread(client));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"{Endpoint}/{ids[1]}/read", null)).StatusCode);

        Assert.Equal(2, await Unread(client));
        Assert.Equal([ids[0], ids[2]], (await List(client, "?unreadOnly=true")).Items.Select(n => n.Id));
        var read = (await List(client)).Items.Single(n => n.Id == ids[1]);
        Assert.True(read.IsRead);
        Assert.NotNull(read.ReadAt);
    }

    [Fact]
    public async Task Marking_read_twice_keeps_first_read_time_and_read_all_only_touches_own()
    {
        var userId = await SeedUser();
        var otherId = await SeedUser();
        var ids = await SeedNotifications(userId, 2);
        await SeedNotifications(otherId, 1);
        using var client = api.CreateClientAs(userId);
        using var other = api.CreateClientAs(otherId);

        await client.PostAsync($"{Endpoint}/{ids[0]}/read", null);
        var firstReadAt = await ReadAt(ids[0]);
        await client.PostAsync($"{Endpoint}/{ids[0]}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"{Endpoint}/read-all", null)).StatusCode);

        Assert.Equal(firstReadAt, await ReadAt(ids[0]));
        Assert.Equal(0, await Unread(client));
        Assert.Equal(1, await Unread(other));
    }

    [Fact]
    public async Task Reading_someone_elses_notification_returns_404_and_changes_nothing()
    {
        var id = (await SeedNotifications(await SeedUser(), 1))[0];
        using var client = api.CreateClientAs(await SeedUser());

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{Endpoint}/{id}/read", null)).StatusCode);
        Assert.Null(await ReadAt(id));

        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Endpoint)).StatusCode);
    }

    private static async Task<PagedResult<NotificationItem>> List(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<PagedResult<NotificationItem>>(Endpoint + query))!;

    private static async Task<int> Unread(HttpClient client) =>
        (await client.GetFromJsonAsync<UnreadNotificationCount>($"{Endpoint}/unread-count"))!.Count;

    private async Task<DateTimeOffset?> ReadAt(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Notification>().AsNoTracking()
            .Where(n => n.Id == id).Select(n => n.ReadAt).SingleAsync();
    }

    private async Task<Guid> SeedUser()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid();
        db.Add(new User
        {
            Id = id,
            FullName = "Người nhận thông báo",
            Email = $"{id:N}@abc.local",
            Username = $"notify_{id.ToString("N")[..12]}",
            PasswordHash = IdentitySeed.DefaultPasswordHash,
            Status = "Active",
            DepartmentId = IdentitySeed.Departments.BanGiamDoc.Id,
            RoleId = IdentitySeed.Roles.GiamDoc.Id,
        });
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>Trả mã các Thông báo theo thứ tự mới nhất trước.</summary>
    private async Task<List<Guid>> SeedNotifications(Guid userId, int count)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = Enumerable.Range(0, count).Select(i => new Notification
        {
            Id = Guid.NewGuid(),
            RecipientUserId = userId,
            Title = $"Thông báo {i}",
            Message = "Nội dung",
            NotificationType = "PaymentSheetApproved",
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-i),
        }).ToList();
        db.AddRange(rows);
        await db.SaveChangesAsync();
        return rows.Select(n => n.Id).ToList();
    }
}
