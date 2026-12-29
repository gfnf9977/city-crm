using System.Security.Cryptography;
using System.Text;

namespace CityCrm.Api.Services
{
    public class MockIdentityVerifier : IIdentityVerifier
    {
        private readonly IConfiguration _configuration;

        public MockIdentityVerifier(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public string ProviderName => "MockVerifier";

        public Task<VerificationResult> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default)
        {
            if (request.PetitionId <= 0)
            {
                return Task.FromResult(new VerificationResult(false, null, "Некоректний ідентифікатор петиції."));
            }

            var salt = _configuration["IdentityVerification:Salt"];
            if (string.IsNullOrWhiteSpace(salt))
            {
                throw new InvalidOperationException("IdentityVerification:Salt is not configured.");
            }

            var expectedCode = _configuration["IdentityVerification:MockCode"] ?? "123456";
            var identifier = (request.Identifier ?? string.Empty).Trim().ToLowerInvariant();

            if (identifier.Length < 4 || identifier.Length > 128)
            {
                return Task.FromResult(new VerificationResult(false, null, "Вкажіть коректний ідентифікатор (email, телефон або тестовий ID від 4 символів)."));
            }

            if (string.IsNullOrWhiteSpace(request.VerificationCode) || request.VerificationCode.Trim() != expectedCode)
            {
                return Task.FromResult(new VerificationResult(false, null, "Невірний код підтвердження."));
            }

            var keyBytes = Encoding.UTF8.GetBytes(salt);
            var payloadBytes = Encoding.UTF8.GetBytes($"{request.PetitionId}:{identifier}");
            var hashBytes = HMACSHA256.HashData(keyBytes, payloadBytes);
            var voterHash = Convert.ToHexString(hashBytes).ToLowerInvariant();

            return Task.FromResult(new VerificationResult(true, voterHash));
        }
    }
}