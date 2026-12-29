namespace CityCrm.Api.Services
{
    public record VerificationRequest(int PetitionId, string Identifier, string? VerificationCode = null);

    public record VerificationResult(bool IsVerified, string? VoterHash, string? ErrorMessage = null);

    public interface IIdentityVerifier
    {
        string ProviderName { get; }
        Task<VerificationResult> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default);
    }
}