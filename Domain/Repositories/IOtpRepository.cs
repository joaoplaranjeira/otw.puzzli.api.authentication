using Domain.Entities;

namespace Domain.Repositories;

public interface IOtpRepository
{
    Task<bool> TryCreateAsync(long userId, OtpCode otpCode, int limit, TimeSpan window, CancellationToken cancellationToken);
    Task<bool> ConsumeAsync(Guid id, DateTime now, CancellationToken cancellationToken);
    Task RecordFailureAsync(Guid id, DateTime now, int limit, DateTime blockedUntil, CancellationToken cancellationToken);
    Task<OtpCode?> GetLatestByEmailAsync(string email, CancellationToken cancellationToken = default);
}
