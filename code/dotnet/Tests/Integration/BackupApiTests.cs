using Api.Controllers;
using System.Net;
using System.Net.Http.Json;
using Api.Controllers.Models;
using AwesomeAssertions;

namespace Tests.Integration;

public class BackupApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Backup_ForANonAdmin_IsForbidden()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.BobKey);

        var response = await client.GetAsync("/api/backup");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Restore_ForANonAdmin_IsForbiddenAndChangesNothing()
    {
        var alice = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await alice.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180) },
            new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 1), 80m, false),
            }));

        var bob = _factory.CreateClientWithKey(ApiTestFactory.BobKey);
        var response = await bob.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.BobUserId, 170) },
            Array.Empty<WeightRecord>()));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var backup = await alice.GetFromJsonAsync<Backup>("/api/backup");
        backup!.WeightRecords!.Should().ContainSingle();
    }

    [Fact]
    public async Task Restore_WithNullBody_ReturnsBadRequest()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PostAsJsonAsync<Backup?>("/api/backup/restore", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Restore_WithMissingSection_ReturnsBadRequest()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        // Weights present but users omitted: a restore must carry both sections.
        var response = await client.PostAsJsonAsync("/api/backup/restore",
            new Backup(null, new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 1), 80m, false),
            }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Restore_ReplacesAllUsersAndWeights()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var original = new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180) },
            new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 1), 80m, false),
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 2), 81m, false),
            });
        await client.PostAsJsonAsync("/api/backup/restore", original);

        var replacement = new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 175) },
            new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 2, 1), 79m, false),
            });
        await client.PostAsJsonAsync("/api/backup/restore", replacement);

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        var users = backup!.Users!.ToList();
        users.Should().ContainSingle();
        users[0].heightInCm.Should().Be(175);

        var records = backup.WeightRecords!.ToList();
        records.Should().ContainSingle();
        records[0].Weight.Should().Be(79m);
    }

    [Fact]
    public async Task Restore_RoundTripsComments()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180) },
            new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 1), 80m, false, "new year", Important: true),
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 2), 81m, false),
            }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        var records = backup!.WeightRecords!.OrderBy(r => r.Date).ToList();
        records.Should().HaveCount(2);
        records[0].Comment.Should().Be("new year");
        records[0].Important.Should().BeTrue();
        records[1].Comment.Should().BeNull();
        records[1].Important.Should().BeFalse();
    }

    [Fact]
    public async Task Restore_RoundTripsFatAndBone()
    {
        // Bone is set only via backup/restore for now, so this is its only way in.
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180) },
            new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 1), 80m, false, FatKg: 20m, BoneKg: 3.2m),
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 2), 81m, false),
            }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        var records = backup!.WeightRecords!.OrderBy(r => r.Date).ToList();
        using var _ = new AwesomeAssertions.Execution.AssertionScope();
        records[0].FatKg.Should().Be(20m);
        records[0].BoneKg.Should().Be(3.2m);
        records[1].FatKg.Should().BeNull();
        records[1].BoneKg.Should().BeNull();
    }

    [Fact]
    public async Task Restore_OfAnOlderBackupWithoutFatOrBone_RestoresThemAsNull()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        // Raw JSON in the pre-body-composition shape: no fatKg / boneKg properties at all.
        var json = $$"""
            {
              "users": [ { "userId": "{{ApiTestFactory.AliceUserId}}", "heightInCm": 180 } ],
              "weightRecords": [
                { "weightId": "{{Guid.NewGuid()}}", "userId": "{{ApiTestFactory.AliceUserId}}",
                  "date": "2025-01-01T00:00:00Z", "weight": 80, "deleted": false }
              ]
            }
            """;
        var response = await client.PostAsync("/api/backup/restore",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var record = (await client.GetFromJsonAsync<Backup>("/api/backup"))!.WeightRecords!.Single();
        record.FatKg.Should().BeNull();
        record.BoneKg.Should().BeNull();
    }

    [Fact]
    public async Task Backup_IncludesSoftDeletedWeights()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180) },
            new[]
            {
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 1), 80m, false),
                new WeightRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2025, 1, 2), 81m, true),
            }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        backup!.WeightRecords!.Should().HaveCount(2);
        backup.WeightRecords!.Should().Contain(r => r.Deleted);
    }
    [Fact]
    public async Task Restore_RoundTripsAdminFlags()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[]
            {
                new User(ApiTestFactory.AliceUserId, 180, true, true),
                new User(ApiTestFactory.BobUserId, 170, true, true),
            },
            Array.Empty<WeightRecord>()));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        backup!.Users!.Should().OnlyContain(u => u.isAdmin == true && u.withingsEnabled == true);
    }

    [Fact]
    public async Task Restore_OfABackupWithoutAdminFlags_KeepsCurrentFlags()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        // alice is admin (Admin:InitialUser). A backup from before admins has no isAdmin.
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[]
            {
                new User(ApiTestFactory.AliceUserId, 180),
                new User(ApiTestFactory.BobUserId, 170),
            },
            Array.Empty<WeightRecord>()));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        var users = backup!.Users!.ToDictionary(u => u.UserId);
        users[ApiTestFactory.AliceUserId].isAdmin.Should().BeTrue();
        users[ApiTestFactory.BobUserId].isAdmin.Should().BeFalse();
    }
    [Fact]
    public async Task Restore_OfABackupWithoutWithingsFlags_KeepsCurrentFlags()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await client.PutAsJsonAsync($"/api/users/{ApiTestFactory.AliceUserId}",
            new UpdateUserRequest(180, true, true));

        // A backup from before the Withings flag has no withingsEnabled.
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180, true) },
            Array.Empty<WeightRecord>()));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        backup!.Users!.Single().withingsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Restore_RoundTripsManages()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180), new User(ApiTestFactory.BobUserId, 170) },
            Array.Empty<WeightRecord>(),
            new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        backup!.Manages.Should().Equal(new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId));
    }

    [Fact]
    public async Task Restore_ReplacesManages()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        var users = new[] { new User(ApiTestFactory.AliceUserId, 180), new User(ApiTestFactory.BobUserId, 170) };
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(users, Array.Empty<WeightRecord>(),
            new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(users, Array.Empty<WeightRecord>(),
            Array.Empty<ManagesRecord>()));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Manages.Should().BeEmpty();
    }

    [Fact]
    public async Task Restore_OfABackupWithoutManages_KeepsCurrentRelationships()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180), new User(ApiTestFactory.BobUserId, 170) },
            Array.Empty<WeightRecord>(),
            new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        // Raw JSON in the pre-"manages" shape: no manages property at all.
        var json = $$"""
            {
              "users": [
                { "userId": "{{ApiTestFactory.AliceUserId}}", "heightInCm": 180 },
                { "userId": "{{ApiTestFactory.BobUserId}}", "heightInCm": 170 }
              ],
              "weightRecords": []
            }
            """;
        var response = await client.PostAsync("/api/backup/restore",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Manages.Should().Equal(new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId));
    }

    [Fact]
    public async Task Restore_DropsManagesForUsersNotInTheBackup()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId, 180) },
            Array.Empty<WeightRecord>(),
            new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Manages.Should().BeEmpty();
    }
}
