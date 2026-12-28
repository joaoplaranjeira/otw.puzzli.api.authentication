using Domain.Entities;

namespace Domain.Repositories;

public interface IUserRepository
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> action, CancellationToken ct);
    Task InvalidateCodesAsync(string email, CancellationToken ct);
    Task<T?> WithLockedUserAsync<T>(long id, Func<User, Task<T>> action, CancellationToken ct, long? actorId = null) where T : class;
    Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<User>> GetAllAsync(Guid? companyId, CancellationToken cancellationToken = default);
    Task<User> CreateAsync(User user, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetPermissionsAsync(long userId, CancellationToken cancellationToken = default);
    Task ReplacePermissionsAsync(long userId, IEnumerable<string> permissionKeys, CancellationToken cancellationToken = default);
}
