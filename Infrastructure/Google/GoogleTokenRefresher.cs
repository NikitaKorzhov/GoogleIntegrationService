using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;

namespace GoogleIntegrationService.Infrastructure.Google
{
    public record GoogleTokenRefreshResult(string AccessToken, DateTime ExpiresAtUtc);

    /// <summary>Exchanges a stored Google refresh token for a new access token.</summary>
    public interface IGoogleTokenRefresher
    {
        Task<GoogleTokenRefreshResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
    }

    public class GoogleTokenRefresher : IGoogleTokenRefresher
    {
        private readonly IAuthorizationCodeFlow _flow;

        public GoogleTokenRefresher(IConfiguration config)
        {
            var googleSection = config.GetSection("Authentication:Google");

            _flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
            {
                ClientSecrets = new ClientSecrets
                {
                    ClientId = googleSection["ClientId"] ?? throw new InvalidOperationException("Google ClientId is missing"),
                    ClientSecret = googleSection["ClientSecret"] ?? throw new InvalidOperationException("Google ClientSecret is missing")
                }
            });
        }

        public async Task<GoogleTokenRefreshResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
        {
            // "userId" is only a local cache key for the flow's token store; it has no meaning to Google.
            var token = await _flow.RefreshTokenAsync("user", refreshToken, cancellationToken);
            var expiresAtUtc = DateTime.UtcNow.AddSeconds(token.ExpiresInSeconds ?? 3600);

            return new GoogleTokenRefreshResult(token.AccessToken, expiresAtUtc);
        }
    }
}
