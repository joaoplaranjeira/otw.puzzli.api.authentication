using Application.Services;
using Application.Security;
using Application.DTOs;
using System.Security.Claims;
using Application.UseCases;
using Domain.Entities;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class OtpTests : IAsyncLifetime, IEmailService, ITokenService
{
    private readonly ApplicationDbContext db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlite("Data Source=:memory:").Options);
    private OtpService Service => new(new OtpRepository(db), this, this, new UserRepository(db));
    private string? sent;
    private bool delivery = true;
    private const string Email = "active@example.test";

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(new User { Email = Email, IsActive = true, InsertedUser = "test" },
            new User { Email = "inactive@example.test", InsertedUser = "test" });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => db.DisposeAsync().AsTask();

    public Task<bool> SendOtpEmailAsync(string email, string otpCode, CancellationToken cancellationToken)
    {
        sent = otpCode;
        return Task.FromResult(delivery);
    }

    public string GenerateToken(User user, IEnumerable<string> permissions) => "test";

    [Fact]
    public async Task CompanyManagersCannotManageOtherCompaniesOrGrantGlobalAccess()
    {
        var company = Guid.NewGuid();
        var actor = new User { Email = "manager@example.test", CompanyId = company, IsActive = true, InsertedUser = "test" };
        db.Users.Add(actor);
        await db.SaveChangesAsync();
        var permissions = new[] { "users.view", "users.create", "users.edit", "permissions.edit" };
        await new UserRepository(db).ReplacePermissionsAsync(actor.Id, permissions);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("companyId", company.ToString()), new Claim("sub", actor.Id.ToString()),
            new Claim("email", actor.Email!),
            ..permissions.Select(p => new Claim("permissions", p))
        ], "test"));
        var users = new UserService(new UserRepository(db), new UserScope(principal));
        var other = await db.Users.FirstAsync();
        Assert.Null(await users.GetByIdAsync(other.Id));
        Assert.Single(await users.GetAllAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => users.CreateAsync(
            new CreateUserRequest { CompanyId = company, Profile = "Administrador Sistema" }, "test"));
        Assert.Null(await users.ReplacePermissionsAsync(other.Id, []));
        other = await db.Users.SingleAsync(u => u.Id == other.Id);
        other.CompanyId = company;
        await db.SaveChangesAsync();
        Assert.NotNull(await users.GetByIdAsync(other.Id));
        var created = await users.CreateAsync(new CreateUserRequest
        {
            Email = "new@example.test", Username = "new", Name = "New"
        }, "test");
        Assert.Equal(company, created.CompanyId);
        var update = new UpdateUserRequest { Email = "changed@example.test", Username = "new", Name = "New" };
        Assert.Equal(company, (await users.UpdateAsync(created.Id, update, "test"))!.CompanyId);
        await new UserRepository(db).ReplacePermissionsAsync(created.Id, ["management.reports.manage"]);
        update.Email = "other@example.test";
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => users.UpdateAsync(created.Id, update, "test"));
        Assert.Equal("changed@example.test", (await users.GetByIdAsync(created.Id))!.Email);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => users.ReplacePermissionsAsync(other.Id, ["management.reports.manage"]));
        await new UserRepository(db).ReplacePermissionsAsync(actor.Id, ["users.view"]);
        Assert.Null(await users.GetCurrentAsync(actor.Id, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => users.GetAllAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => users.ReplacePermissionsAsync(actor.Id, permissions));
    }

    [Fact]
    public async Task ChangingEmailInvalidatesPreviousCodes()
    {
        await Service.SendOtpAsync(Email, null, new string('a', 501));
        var code = await db.OtpCodes.AsNoTracking().SingleAsync();
        Assert.Equal(500, code.UserAgent!.Length);
        var repository = new UserRepository(db);
        await repository.InvalidateCodesAsync(Email, default);
        Assert.False((await Service.ValidateOtpAsync(Email, sent!, null, null)).Success);
    }

    [Fact]
    public async Task SendResponsesAreIndistinguishable()
    {
        var expected = await Service.SendOtpAsync(Email, null, null);
        Assert.NotNull(sent);
        Assert.True(expected.Success);
        Assert.Null(expected.ExpiresAt);
        Assert.Null(expected.Token);
        delivery = false;
        foreach (var address in new[] { "inactive@example.test", "missing@example.test", Email, Email, Email })
        {
            var actual = await Service.SendOtpAsync(address, null, null);
            Assert.Equivalent(expected, actual);
        }
        Assert.Equal(3, await db.OtpCodes.CountAsync());
        Assert.False((await Service.ValidateOtpAsync(Email, sent!, null, null)).Success);
    }

    [Fact]
    public async Task CodeCanOnlyBeConsumedOnce()
    {
        await Service.SendOtpAsync(Email, null, null);
        var first = await Service.ValidateOtpAsync(Email, sent!, null, null);
        Assert.True(first.Success);
        var replay = await Service.ValidateOtpAsync(Email, sent!, null, null);
        Assert.False(replay.Success);
        Assert.Null(replay.Token);
        Assert.Equivalent(replay, await Service.ValidateOtpAsync("missing@example.test", sent!, null, null));
    }

    [Fact]
    public async Task FailedAttemptsBlockConsumption()
    {
        await Service.SendOtpAsync(Email, null, null);
        var wrong = sent == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
            Assert.False((await Service.ValidateOtpAsync(Email, wrong, null, null)).Success);
        var otp = await db.OtpCodes.AsNoTracking().SingleAsync();
        Assert.Equal(5, otp.FailedAttempts);
        Assert.False(await new OtpRepository(db).ConsumeAsync(otp.Id, DateTime.UtcNow, default));
    }
}
