using System.Net;
using System.Net.Http.Json;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Tests.Identity;

[Collection(ApiCollection.Name)]
public class CurrentUserTests(ApiFactory api)
{
    [Fact]
    public async Task Me_without_dev_user_is_unauthorized()
    {
        var response = await api.CreateClient().GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_unknown_user_is_unauthorized()
    {
        var response = await api.CreateClientAs(Guid.NewGuid()).GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_returns_the_user_being_played()
    {
        var quocMinh = IdentitySeed.Users.QuocMinh;

        var me = await api.CreateClientAs(quocMinh.Id).GetFromJsonAsync<UserSummary>("/api/me");

        Assert.NotNull(me);
        Assert.Equal(quocMinh.Id, me.Id);
        Assert.Equal("Phạm Quốc Minh", me.FullName);
        Assert.Equal("Pháp chế", me.DepartmentName);
        Assert.Equal("NV_PHAP_CHE", me.RoleCode);
    }

    [Fact]
    public async Task Dev_users_lists_every_seeded_user_without_login()
    {
        var users = await api.CreateClient().GetFromJsonAsync<List<UserSummary>>("/api/dev/users");

        Assert.NotNull(users);
        Assert.Equal(
            IdentitySeed.Users.All.Select(u => u.Id).Order(),
            users.Select(u => u.Id).Order());
    }
}
