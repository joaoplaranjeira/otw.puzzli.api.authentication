using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Application.Services;

namespace Infrastructure.Services;

public class LoopsEmailService : IEmailService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<LoopsEmailService> _logger;

    public LoopsEmailService(HttpClient httpClient, IConfiguration configuration, ILogger<LoopsEmailService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<bool> SendOtpEmailAsync(string email, string otpCode, CancellationToken cancellationToken = default)
    {
        try
        {
            var loopsApiKey = _configuration["Loops:ApiKey"];
            var transactionalId = _configuration["Loops:TransactionalId"];

            if (string.IsNullOrEmpty(loopsApiKey))
            {
                _logger.LogError("Loops API key is not configured");
                throw new InvalidOperationException("Loops API key is not configured");
            }

            if (string.IsNullOrEmpty(transactionalId))
            {
                _logger.LogError("Loops TransactionalId is not configured");
                throw new InvalidOperationException("Loops TransactionalId is not configured");
            }

            _httpClient.DefaultRequestHeaders.Clear();
            _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {loopsApiKey}");

            var payload = new
            {
                transactionalId,
                email,
                dataVariables = new
                {
                    otpCode
                }
            };

            _logger.LogInformation("OTP delivery processed");

            using var response = await _httpClient.PostAsJsonAsync(
                "https://app.loops.so/api/v1/transactional",
                payload,
                cancellationToken
            );

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Loops rejected OTP delivery. Status: {StatusCode}", response.StatusCode);
            }
            else
            {
                _logger.LogInformation("OTP delivery processed");
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError("OTP operation failed: {ErrorType}", ex.GetType().Name);
            return false;
        }
    }
}
