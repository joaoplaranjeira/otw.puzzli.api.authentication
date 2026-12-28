using Domain.Entities;
using Domain.Repositories;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly ApplicationDbContext _context;

    public UserRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        _context.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        return _context.Users.FirstOrDefaultAsync(
            user => user.Email != null && user.Email.ToLower() == normalizedEmail,
            cancellationToken);
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        var normalizedUsername = username.Trim().ToLowerInvariant();
        return _context.Users.FirstOrDefaultAsync(
            user => user.Username != null && user.Username.ToLower() == normalizedUsername,
            cancellationToken);
    }

    public async Task<IReadOnlyList<User>> GetAllAsync(Guid? companyId, CancellationToken cancellationToken = default) =>
        await _context.Users
            .Where(user => companyId == null || user.CompanyId == companyId)
            .AsNoTracking()
            .OrderBy(user => user.Name)
            .ThenBy(user => user.Id)
            .ToListAsync(cancellationToken);

    public async Task<User> CreateAsync(User user, CancellationToken cancellationToken = default)
    {
        await _context.Users.AddAsync(user, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return user;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _context.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> GetPermissionsAsync(
        long userId,
        CancellationToken cancellationToken = default) =>
        await _context.UserPermissions
            .AsNoTracking()
            .Where(permission => permission.UserId == userId)
            .Select(permission => permission.PermissionKey)
            .OrderBy(permission => permission)
            .ToListAsync(cancellationToken);

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        var isolation = _context.Database.ProviderName == "Pomelo.EntityFrameworkCore.MySql"
            ? System.Data.IsolationLevel.RepeatableRead : System.Data.IsolationLevel.Serializable;
        await using var tx = await _context.Database.BeginTransactionAsync(isolation, ct);
        var result = await action();
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task InvalidateCodesAsync(string email, CancellationToken ct)
    {
        var normalized = NormalizeEmail(email);
        await _context.OtpCodes.Where(x => x.Email == normalized && !x.IsUsed)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsUsed, true), ct);
    }

    public async Task<T?> WithLockedUserAsync<T>(long id, Func<User, Task<T>> action, CancellationToken ct, long? actorId = null) where T : class
    {
        await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        foreach (var key in new[] { id, actorId ?? id }.Distinct().Order())
        {
            var query = _context.Database.ProviderName == "Pomelo.EntityFrameworkCore.MySql"
                ? _context.Users.FromSqlInterpolated($"SELECT * FROM Users WHERE Id = {key} FOR UPDATE")
                : _context.Users.Where(u => u.Id == key);
            var fresh = (await query.AsNoTracking().ToListAsync(ct)).SingleOrDefault();
            if (fresh == null) return null;
            var tracked = _context.Users.Local.FirstOrDefault(u => u.Id == key);
            if (tracked != null) _context.Entry(tracked).State = EntityState.Detached;
            _context.Users.Attach(fresh);
        }
        var user = _context.Users.Local.Single(u => u.Id == id);
        var result = await action(user);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task ReplacePermissionsAsync(
        long userId,
        IEnumerable<string> permissionKeys,
        CancellationToken cancellationToken = default)
    {
        var normalizedPermissions = permissionKeys
            .Select(permission => permission.Trim())
            .Where(permission => permission.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var currentPermissions = await _context.UserPermissions
            .Where(permission => permission.UserId == userId)
            .ToListAsync(cancellationToken);

        _context.UserPermissions.RemoveRange(currentPermissions);
        await _context.UserPermissions.AddRangeAsync(
            normalizedPermissions.Select(permission => new UserPermission
            {
                UserId = userId,
                PermissionKey = permission
            }),
            cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
