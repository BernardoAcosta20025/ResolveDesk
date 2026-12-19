using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Application.Interfaces;

public interface IJwtTokenGenerator
{
    (string Token, DateTime ExpiresAtUtc) GenerateAccessToken(User user);
    (string Token, DateTime ExpiresAtUtc) GenerateRefreshToken();
    string ComputeSha256Hash(string token);
}
