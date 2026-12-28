using Domain.Entities;
using Domain.Repositories;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

public class OtpRepository : IOtpRepository
{
    private readonly ApplicationDbContext _context;

    public OtpRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<bool> TryCreateAsync(long userId, OtpCode otpCode, int limit, TimeSpan window, CancellationToken cancellationToken)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(cancellationToken);
        // Serialize requests for the same account before counting the recent codes.
        if (_context.Database.ProviderName == "Pomelo.EntityFrameworkCore.MySql")
        {
            var users = await _context.Users.FromSqlInterpolated(
                $"SELECT * FROM Users WHERE Id = {userId} AND IsActive = 1 FOR UPDATE")
                .AsNoTracking().ToListAsync(cancellationToken);
            if (users.Count != 1 || !string.Equals(users[0].Email, otpCode.Email, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        var latest = await GetLatestByEmailAsync(otpCode.Email, cancellationToken);
        if (latest?.BlockedUntil > otpCode.CreatedAt) return false;
        var since = otpCode.CreatedAt - window;
        if (await _context.OtpCodes.CountAsync(x => x.Email == otpCode.Email && x.CreatedAt >= since,
            cancellationToken) >= limit) return false;
        await _context.OtpCodes.AddAsync(otpCode, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task<OtpCode?> GetLatestByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        _context.OtpCodes
            .AsNoTracking()
            .Where(otp => otp.Email == email)
            .OrderByDescending(otp => otp.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private IQueryable<OtpCode> Valid(Guid id, DateTime now) =>
        _context.OtpCodes.Where(x => x.Id == id && !x.IsUsed && x.ExpiresAt > now &&
            (x.BlockedUntil == null || x.BlockedUntil <= now));

    public async Task<bool> ConsumeAsync(Guid id, DateTime now, CancellationToken cancellationToken) =>
        await Valid(id, now).ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.IsUsed, true)
            .SetProperty(x => x.UsedAt, now), cancellationToken) == 1;

    public async Task RecordFailureAsync(Guid id, DateTime now, int limit, DateTime blockedUntil, CancellationToken cancellationToken)
    {
        await Valid(id, now).ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.BlockedUntil, x => x.FailedAttempts + 1 >= limit ? blockedUntil : x.BlockedUntil)
            .SetProperty(x => x.FailedAttempts, x => x.FailedAttempts + 1), cancellationToken);
    }
}
