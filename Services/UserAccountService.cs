using GoogleIntegrationService.Domain;
using GoogleIntegrationService.Infrastructure.Data;
using GoogleIntegrationService.Infrastructure.Google;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GoogleIntegrationService.Services;

public interface IUserAccountService
{
    /// <summary>
    /// Looks up an AppUser by Google id (stored as UserName) and either updates it
    /// with the latest Google login data or creates a new one.
    /// </summary>
    Task<AppUser> UpsertGoogleUserAsync(
        string googleId,
        string? email,
        string? googleToken,
        string? googleRefreshToken,
        DateTime? googleTokenExpiresAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up the stored Google access token for a user by their Google id, transparently
    /// refreshing it first via their stored Google refresh token if it has expired.
    /// </summary>
    Task<string?> GetGoogleTokenAsync(string googleId, CancellationToken cancellationToken = default);
}

public class UserAccountService : IUserAccountService
{
    // Refresh a little ahead of the real expiry to absorb the time the request itself takes.
    private static readonly TimeSpan ExpiryBuffer = TimeSpan.FromMinutes(1);

    private readonly AppDbContext _db;
    private readonly IGoogleTokenRefresher _tokenRefresher;

    public UserAccountService(AppDbContext db, IGoogleTokenRefresher tokenRefresher)
    {
        _db = db;
        _tokenRefresher = tokenRefresher;
    }

    public async Task<AppUser> UpsertGoogleUserAsync(
        string googleId,
        string? email,
        string? googleToken,
        string? googleRefreshToken,
        DateTime? googleTokenExpiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(googleId))
            throw new ArgumentException("Google id is required.", nameof(googleId));

        var user = await _db.AppUsers
            .FirstOrDefaultAsync(u => u.UserName == googleId, cancellationToken);
        var isNew = user is null;

        if (user is null)
        {
            user = new AppUser
            {
                Id = Guid.NewGuid(),
                UserName = googleId
            };
            _db.AppUsers.Add(user);
        }

        user.Email = email;
        user.GoogleToken = googleToken ?? string.Empty;
        user.GoogleRefreshToken = googleRefreshToken;
        user.GoogleTokenExpiresAtUtc = googleTokenExpiresAtUtc;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (isNew && IsUniqueConstraintViolation(ex, nameof(AppUser.UserName)))
        {
            // Another concurrent login for the same Google account inserted its row first.
            // Detach our failed insert and update the row that now exists instead.
            _db.Entry(user).State = EntityState.Detached;

            var existing = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserName == googleId, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Expected a concurrently-inserted AppUser for Google id '{googleId}' but found none.");

            existing.Email = email;
            existing.GoogleToken = googleToken ?? string.Empty;
            existing.GoogleRefreshToken = googleRefreshToken;
            existing.GoogleTokenExpiresAtUtc = googleTokenExpiresAtUtc;
            await _db.SaveChangesAsync(cancellationToken);
            return existing;
        }

        return user;
    }

    public async Task<string?> GetGoogleTokenAsync(string googleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(googleId))
            throw new ArgumentException("Google id is required.", nameof(googleId));

        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserName == googleId, cancellationToken);
        if (user is null || string.IsNullOrWhiteSpace(user.GoogleToken))
            return null;

        var isExpired = user.GoogleTokenExpiresAtUtc is null
            || user.GoogleTokenExpiresAtUtc <= DateTime.UtcNow + ExpiryBuffer;

        if (!isExpired || string.IsNullOrWhiteSpace(user.GoogleRefreshToken))
            return user.GoogleToken;

        var refreshed = await _tokenRefresher.RefreshAsync(user.GoogleRefreshToken, cancellationToken);
        user.GoogleToken = refreshed.AccessToken;
        user.GoogleTokenExpiresAtUtc = refreshed.ExpiresAtUtc;
        await _db.SaveChangesAsync(cancellationToken);

        return user.GoogleToken;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex, string columnName) =>
        ex.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteEx
        && sqliteEx.Message.Contains(columnName, StringComparison.OrdinalIgnoreCase);
}
