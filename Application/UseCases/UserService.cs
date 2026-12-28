using Application.DTOs;
using Application.Security;
using Domain.Entities;
using Domain.Repositories;

namespace Application.UseCases;

public sealed class UserService : IUserService
{
    private readonly IUserRepository _userRepository;

    private readonly Application.Security.UserScope _scope;

    public UserService(IUserRepository userRepository, Application.Security.UserScope scope)
    {
        _userRepository = userRepository;
        _scope = scope;
    }

    public async Task<IReadOnlyList<UserResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _userRepository.ReadSnapshotAsync<IReadOnlyList<UserResponse>>(async () =>
        {
        await CheckActorAsync(PermissionKeys.UsersView, cancellationToken);
        var users = await _userRepository.GetAllAsync(_scope.Global ? null : _scope.CompanyId, cancellationToken);
        var responses = new List<UserResponse>(users.Count);
        foreach (var user in users.Where(u => _scope.Allows(u.CompanyId, u.Profile)))
        {
            responses.Add(await MapAsync(user, cancellationToken));
        }

        return responses;
        }, cancellationToken) ?? throw new UnauthorizedAccessException();
    }

    public async Task<UserResponse?> GetByIdAsync(long id, CancellationToken cancellationToken = default,
        string permission = PermissionKeys.UsersView)
    {
        return await _userRepository.ReadSnapshotAsync<UserResponse?>(async () =>
        {
            await CheckActorAsync(permission, cancellationToken);
            var user = await _userRepository.GetByIdAsync(id, cancellationToken);
            if (user == null) return null;
            return !_scope.Allows(user.CompanyId, user.Profile) ? null! : await MapAsync(user, cancellationToken);
        }, cancellationToken);
    }

    public async Task<UserResponse> CreateAsync(
        CreateUserRequest request,
        string actor,
        CancellationToken cancellationToken = default)
    {
        if (request.CompanyId == Guid.Empty) request.CompanyId = _scope.CompanyId;
        if (request.CompanyId == Guid.Empty || !_scope.Allows(request.CompanyId, request.Profile))
            throw new UnauthorizedAccessException();
        return await _userRepository.WithLockedUserAsync<UserResponse>(_scope.ActorId, async current =>
        {
        await CheckActorAsync(PermissionKeys.UsersCreate, cancellationToken);
        await EnsureIdentityIsAvailableAsync(request.Email, request.Username, null, cancellationToken);
        var now = DateTime.UtcNow;
        var user = new User
        {
            CompanyId = request.CompanyId,
            Name = request.Name.Trim(),
            Username = request.Username.Trim(),
            Email = NormalizeEmail(request.Email),
            Role = request.Role?.Trim(),
            PhotoUrl = request.PhotoUrl?.Trim(),
            Profile = request.Profile?.Trim(),
            IsActive = request.IsActive,
            InsertedUser = actor,
            InsertedDate = now,
            UpdatedDate = now,
            IsDefaultPassword = false
        };

        await _userRepository.CreateAsync(user, cancellationToken);
        return await MapAsync(user, cancellationToken);
        }, cancellationToken) ?? throw new UnauthorizedAccessException();
    }

    public async Task<UserResponse?> UpdateAsync(
        long id,
        UpdateUserRequest request,
        string actor,
        CancellationToken cancellationToken = default)
    {
        return await _userRepository.WithLockedUserAsync<UserResponse>(id, async user =>
        {
            await CheckActorAsync(PermissionKeys.UsersEdit, cancellationToken);
            if (!_scope.Allows(user.CompanyId, user.Profile)) return null!;
            if (request.CompanyId == Guid.Empty) request.CompanyId = user.CompanyId;
            if (!_scope.Allows(user.CompanyId, user.Profile) || !_scope.Allows(request.CompanyId, request.Profile) ||
                !_scope.CanGrant(await _userRepository.GetPermissionsAsync(id, cancellationToken)))
                throw new UnauthorizedAccessException();
            await EnsureIdentityIsAvailableAsync(request.Email, request.Username, id, cancellationToken);
            if (user.Email != null && !string.Equals(user.Email, NormalizeEmail(request.Email), StringComparison.OrdinalIgnoreCase))
                await _userRepository.InvalidateCodesAsync(user.Email, cancellationToken);
            user.CompanyId = request.CompanyId;
            user.Name = request.Name.Trim();
            user.Username = request.Username.Trim();
            user.Email = NormalizeEmail(request.Email);
            user.Role = request.Role?.Trim();
            user.PhotoUrl = request.PhotoUrl?.Trim();
            user.Profile = request.Profile?.Trim();
            user.IsActive = request.IsActive;
            user.UpdatedUser = actor;
            user.UpdatedDate = DateTime.UtcNow;
            await _userRepository.SaveChangesAsync(cancellationToken);

            return await MapAsync(user, cancellationToken);
        }, cancellationToken, _scope.ActorId);
    }

    public async Task<UserResponse?> ReplacePermissionsAsync(
        long id,
        IReadOnlyList<string> permissionKeys,
        CancellationToken cancellationToken = default)
    {
        return await _userRepository.WithLockedUserAsync<UserResponse>(id, async user =>
        {
            await CheckActorAsync(PermissionKeys.PermissionsEdit, cancellationToken);
            if (!_scope.Allows(user.CompanyId, user.Profile)) return null!;
            if (!_scope.Allows(user.CompanyId, user.Profile) || !_scope.CanGrant(permissionKeys) ||
                !_scope.CanGrant(await _userRepository.GetPermissionsAsync(id, cancellationToken)))
                throw new UnauthorizedAccessException();
            await _userRepository.ReplacePermissionsAsync(id, permissionKeys, cancellationToken);
            return await MapAsync(user, cancellationToken);
        }, cancellationToken, _scope.ActorId);
    }

    private async Task CheckActorAsync(string required, CancellationToken ct)
    {
        var actor = await _userRepository.GetByIdAsync(_scope.ActorId, ct);
        if (actor == null || !_scope.Matches(actor, await _userRepository.GetPermissionsAsync(actor.Id, ct), required))
            throw new UnauthorizedAccessException();
    }

    private async Task EnsureIdentityIsAvailableAsync(
        string email,
        string username,
        long? currentUserId,
        CancellationToken cancellationToken)
    {
        var emailOwner = await _userRepository.GetByEmailAsync(email, cancellationToken);
        if (emailOwner is not null && emailOwner.Id != currentUserId)
        {
            throw new InvalidOperationException("Identificação indisponível.");
        }

        var usernameOwner = await _userRepository.GetByUsernameAsync(username, cancellationToken);
        if (usernameOwner is not null && usernameOwner.Id != currentUserId)
        {
            throw new InvalidOperationException("Identificação indisponível.");
        }
    }

    public async Task<UserResponse?> GetCurrentAsync(long id, CancellationToken cancellationToken)
    {
        if (id != _scope.ActorId) return null;
        return await _userRepository.ReadSnapshotAsync<UserResponse?>(async () =>
        {
            var user = await _userRepository.GetByIdAsync(id, cancellationToken);
            if (user == null) return null;
            var response = await MapAsync(user, cancellationToken);
            return _scope.IsCurrent(user, response.Permissions) ? response : null;
        }, cancellationToken);
    }

    private async Task<UserResponse> MapAsync(User user, CancellationToken cancellationToken) => new()
    {
        Id = user.Id,
        CompanyId = user.CompanyId,
        Name = user.Name,
        Username = user.Username,
        Email = user.Email,
        Role = user.Role,
        PhotoUrl = user.PhotoUrl,
        Profile = user.Profile,
        IsActive = user.IsActive,
        InsertedDate = user.InsertedDate,
        UpdatedDate = user.UpdatedDate,
        IsDefaultPassword = user.IsDefaultPassword,
        IsGlobalAdministrator = user.Profile == "Administrador Sistema",
        Permissions = await _userRepository.GetPermissionsAsync(user.Id, cancellationToken)
    };

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
