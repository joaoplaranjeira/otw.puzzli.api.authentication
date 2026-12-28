using System.Security.Cryptography;
using System.Text;
using Application.DTOs;
using Application.Services;
using Domain.Entities;
using Domain.Repositories;

namespace Application.UseCases;

public class OtpService : IOtpService
{
    private const int OtpExpirationMinutes = 10;
    private const int OtpLength = 6;
    private const int MaxFailedAttempts = 5;
    private const int BlockDurationMinutes = 15;
    private const int RateLimitRequests = 3;
    private const int RateLimitWindowMinutes = 15;

    private readonly IOtpRepository _otpRepository;
    private readonly IEmailService _emailService;
    private readonly ITokenService _tokenService;
    private readonly IUserRepository _userRepository;

    public OtpService(
        IOtpRepository otpRepository,
        IEmailService emailService,
        ITokenService tokenService,
        IUserRepository userRepository)
    {
        _otpRepository = otpRepository;
        _emailService = emailService;
        _tokenService = tokenService;
        _userRepository = userRepository;
    }

    public async Task<OtpResponse> SendOtpAsync(
        string email,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user is null || !user.IsActive) return Accepted();

        var otp = new OtpCode
        {
            Id = Guid.NewGuid(),
            Email = normalizedEmail,
            Code = GenerateOtpCode(),
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(OtpExpirationMinutes),
            IsUsed = false,
            IpAddress = ipAddress,
            UserAgent = userAgent is { Length: > 500 } ? userAgent[..500] : userAgent
        };
        if (!await _otpRepository.TryCreateAsync(user.Id, otp, RateLimitRequests,
            TimeSpan.FromMinutes(RateLimitWindowMinutes), cancellationToken)) return Accepted();

        if (!await _emailService.SendOtpEmailAsync(normalizedEmail, otp.Code, cancellationToken))
            await _otpRepository.ConsumeAsync(otp.Id, DateTime.UtcNow, CancellationToken.None);
        return Accepted();
    }

    private static OtpResponse Accepted() => new()
    {
        Success = true,
        Message = "Se o email estiver registado e ativo, receberá um código OTP."
    };

    public async Task<OtpResponse> ValidateOtpAsync(
        string email,
        string code,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return InvalidOtpResponse();
        }

        return await _userRepository.WithLockedUserAsync<OtpResponse>(user.Id, async current =>
        {
        if (!current.IsActive || !string.Equals(current.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
            return InvalidOtpResponse();
        var otp = await _otpRepository.GetLatestByEmailAsync(normalizedEmail, cancellationToken);
        if (otp is null)
        {
            return InvalidOtpResponse();
        }

        if (otp.BlockedUntil > DateTime.UtcNow || otp.IsUsed || DateTime.UtcNow >= otp.ExpiresAt)
            return InvalidOtpResponse();

        var expectedCode = Encoding.UTF8.GetBytes(otp.Code);
        var suppliedCode = Encoding.UTF8.GetBytes(code);
        if (expectedCode.Length != suppliedCode.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedCode, suppliedCode))
        {
            var now = DateTime.UtcNow;
            await _otpRepository.RecordFailureAsync(otp.Id, now, MaxFailedAttempts,
                now.AddMinutes(BlockDurationMinutes), cancellationToken);
            return InvalidOtpResponse();
        }

        if (!await _otpRepository.ConsumeAsync(otp.Id, DateTime.UtcNow, cancellationToken))
            return InvalidOtpResponse();

        var permissions = await _userRepository.GetPermissionsAsync(user.Id, cancellationToken);
        return new OtpResponse
        {
            Success = true,
            Message = "Autenticação concluída com sucesso.",
            Token = _tokenService.GenerateToken(current, permissions)
        };
        }, cancellationToken) ?? InvalidOtpResponse();
    }

    private static string GenerateOtpCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString($"D{OtpLength}");

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static OtpResponse InvalidOtpResponse() => new()
    {
        Success = false,
        Message = "Email ou código OTP inválido."
    };
}
