using System.Security.Cryptography;
using System.Text;

namespace ReN4.Host.Security;

public sealed record Session(string Id, string CsrfToken, DateTimeOffset ExpiresAt);

/// <summary>
/// The host secret, one-time login codes and browser sessions. Everything lives in memory: restarting
/// the host ends every session, and a new secret is generated each time.
/// </summary>
public sealed class AuthService(TimeProvider clock)
{
    public const int CodeLifetimeSeconds = 60;
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);
    private const int MaxPendingCodes = 32;
    private const int MaxSessions = 64;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _codes = [];
    private readonly Dictionary<string, Session> _sessions = [];

    /// <summary>Written to <c>run/host.json</c> (mode 0600); whoever can read it can ask for login codes.</summary>
    public string Secret { get; } = RandomToken(32);

    public bool VerifySecret(string? candidate) =>
        candidate is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(Secret));

    /// <summary>A code valid once, for <see cref="CodeLifetimeSeconds"/> seconds. Null when too many are pending.</summary>
    public string? IssueCode()
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            foreach (var expired in _codes.Where(c => c.Value <= now).Select(c => c.Key).ToList())
            {
                _codes.Remove(expired);
            }

            if (_codes.Count >= MaxPendingCodes)
            {
                return null;
            }

            var code = RandomToken(18);
            _codes[code] = now.AddSeconds(CodeLifetimeSeconds);
            return code;
        }
    }

    /// <summary>Consumes the code (it never works twice) and opens a session.</summary>
    public Session? Redeem(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        lock (_gate)
        {
            if (!_codes.Remove(code, out var expiresAt) || expiresAt <= clock.GetUtcNow())
            {
                return null;
            }

            var now = clock.GetUtcNow();
            foreach (var expired in _sessions.Where(s => s.Value.ExpiresAt <= now).Select(s => s.Key).ToList())
            {
                _sessions.Remove(expired);
            }

            if (_sessions.Count >= MaxSessions)
            {
                _sessions.Remove(_sessions.OrderBy(s => s.Value.ExpiresAt).First().Key);
            }

            var session = new Session(RandomToken(32), RandomToken(32), now.Add(SessionLifetime));
            _sessions[session.Id] = session;
            return session;
        }
    }

    public Session? FindSession(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        lock (_gate)
        {
            if (!_sessions.TryGetValue(id, out var session))
            {
                return null;
            }

            if (session.ExpiresAt > clock.GetUtcNow())
            {
                return session;
            }

            _sessions.Remove(id);
            return null;
        }
    }

    /// <summary>Ends a session (logout). Returns false when it was not there.</summary>
    public bool EndSession(string id)
    {
        lock (_gate)
        {
            return _sessions.Remove(id);
        }
    }

    public static bool CsrfMatches(Session session, string? candidate) =>
        candidate is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(session.CsrfToken));

    private static string RandomToken(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
