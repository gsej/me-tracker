using System.Net;
using System.Net.Http.Json;
using Api.Controllers;
using AwesomeAssertions;

namespace Tests.Integration;

public class UserApiTests : IDisposable
{
    // Admin:InitialUser is alice (the factory's default), so alice is the admin.
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Me_ForTheInitialAdmin_ReturnsAdmin()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var me = await client.GetFromJsonAsync<UserDetails>("/api/me");

        me!.UserId.Should().Be(ApiTestFactory.AliceUserId);
        me.IsAdmin.Should().BeTrue();
    }

    [Fact]
    public async Task Me_ForAnotherUser_ReturnsNotAdmin()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.BobKey);

        var me = await client.GetFromJsonAsync<UserDetails>("/api/me");

        me!.UserId.Should().Be(ApiTestFactory.BobUserId);
        me.IsAdmin.Should().BeFalse();
    }

    [Fact]
    public async Task Me_WithoutAnApiKey_IsUnauthorized()
    {
        var client = _factory.CreateClientWithKey(null);

        var response = await client.GetAsync("/api/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Me_WithABlankApiKey_IsUnauthorized_EvenWhenAUserHasABlankKey(string key)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", key);

        var response = await client.GetAsync("/api/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithNoInitialAdminSetting_NobodyIsAdmin()
    {
        using var factory = new ApiTestFactory(initialAdmin: null);
        var client = factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var me = await client.GetFromJsonAsync<UserDetails>("/api/me");

        me!.IsAdmin.Should().BeFalse();
    }

    [Fact]
    public async Task Users_ForANonAdmin_IsForbidden()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.BobKey);

        var get = await client.GetAsync("/api/users");
        var put = await client.PutAsJsonAsync($"/api/users/{ApiTestFactory.BobUserId}",
            new UpdateUserRequest(180, true, false));

        get.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var me = await client.GetFromJsonAsync<UserDetails>("/api/me");
        me!.IsAdmin.Should().BeFalse();
    }

    [Fact]
    public async Task Users_ForAnAdmin_ListsEveryUser()
    {
        await _factory.CreateClientWithKey(ApiTestFactory.BobKey).GetAsync("/api/me");
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var users = await client.GetFromJsonAsync<List<UserDetails>>("/api/users");

        users!.Select(u => u.UserId).Should().Equal(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId);
    }

    [Fact]
    public async Task Update_ByAnAdmin_ChangesTheUser()
    {
        await _factory.CreateClientWithKey(ApiTestFactory.BobKey).GetAsync("/api/me");
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PutAsJsonAsync($"/api/users/{ApiTestFactory.BobUserId}",
            new UpdateUserRequest(175, true, true));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var bob = await _factory.CreateClientWithKey(ApiTestFactory.BobKey).GetFromJsonAsync<UserDetails>("/api/me");
        bob!.HeightInCm.Should().Be(175);
        bob.IsAdmin.Should().BeTrue();
        bob.WithingsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Update_ForAnUnknownUser_IsNotFound()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PutAsJsonAsync("/api/users/nobody", new UpdateUserRequest(175, false, false));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_RemovingYourOwnAdmin_IsRefused()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PutAsJsonAsync($"/api/users/{ApiTestFactory.AliceUserId}",
            new UpdateUserRequest(180, false, false));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var me = await client.GetFromJsonAsync<UserDetails>("/api/me");
        me!.IsAdmin.Should().BeTrue();
    }

    [Fact]
    public async Task Update_WithAZeroHeight_IsRefused()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PutAsJsonAsync($"/api/users/{ApiTestFactory.AliceUserId}",
            new UpdateUserRequest(0, true, false));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<HttpClient> AdminWithBobSeeded()
    {
        // Bob's row exists only once he has authenticated.
        await _factory.CreateClientWithKey(ApiTestFactory.BobKey).GetAsync("/api/me");
        return _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
    }

    private static string ManagesUrl(string managerId, string managedId) =>
        $"/api/users/{managerId}/manages/{managedId}";

    [Fact]
    public async Task AddManages_ByAnAdmin_ShowsOnBothUsers()
    {
        var admin = await AdminWithBobSeeded();

        var response = await admin.PutAsync(ManagesUrl(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var alice = await admin.GetFromJsonAsync<UserDetails>("/api/me");
        alice!.Manages.Should().Equal(ApiTestFactory.BobUserId);
        alice.ManagedBy.Should().BeEmpty();
        var bob = await _factory.CreateClientWithKey(ApiTestFactory.BobKey).GetFromJsonAsync<UserDetails>("/api/me");
        bob!.ManagedBy.Should().Equal(ApiTestFactory.AliceUserId);
        bob.Manages.Should().BeEmpty();
        var users = (await admin.GetFromJsonAsync<List<UserDetails>>("/api/users"))!.ToDictionary(u => u.UserId);
        users[ApiTestFactory.AliceUserId].Manages.Should().Equal(ApiTestFactory.BobUserId);
        users[ApiTestFactory.BobUserId].ManagedBy.Should().Equal(ApiTestFactory.AliceUserId);
    }

    [Fact]
    public async Task AddManages_Twice_IsHarmless()
    {
        var admin = await AdminWithBobSeeded();

        await admin.PutAsync(ManagesUrl(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId), null);
        var response = await admin.PutAsync(ManagesUrl(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var alice = await admin.GetFromJsonAsync<UserDetails>("/api/me");
        alice!.Manages.Should().Equal(ApiTestFactory.BobUserId);
    }

    [Fact]
    public async Task RemoveManages_ByAnAdmin_RemovesIt()
    {
        var admin = await AdminWithBobSeeded();
        await admin.PutAsync(ManagesUrl(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId), null);

        var response = await admin.DeleteAsync(ManagesUrl(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId));
        var again = await admin.DeleteAsync(ManagesUrl(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        var alice = await admin.GetFromJsonAsync<UserDetails>("/api/me");
        alice!.Manages.Should().BeEmpty();
    }

    [Fact]
    public async Task Manages_ForANonAdmin_IsForbidden()
    {
        var admin = await AdminWithBobSeeded();
        var bob = _factory.CreateClientWithKey(ApiTestFactory.BobKey);

        var put = await bob.PutAsync(ManagesUrl(ApiTestFactory.BobUserId, ApiTestFactory.AliceUserId), null);
        var delete = await bob.DeleteAsync(ManagesUrl(ApiTestFactory.BobUserId, ApiTestFactory.AliceUserId));

        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var me = await bob.GetFromJsonAsync<UserDetails>("/api/me");
        me!.Manages.Should().BeEmpty();
    }

    [Fact]
    public async Task AddManages_OfYourself_IsRefused()
    {
        var admin = await AdminWithBobSeeded();

        var response = await admin.PutAsync(ManagesUrl(ApiTestFactory.BobUserId, ApiTestFactory.BobUserId), null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("nobody", ApiTestFactory.BobUserId)]
    [InlineData(ApiTestFactory.AliceUserId, "nobody")]
    public async Task AddManages_WithAnUnknownUser_IsNotFound(string managerId, string managedId)
    {
        var admin = await AdminWithBobSeeded();

        var response = await admin.PutAsync(ManagesUrl(managerId, managedId), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
