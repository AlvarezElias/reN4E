using System.Text.RegularExpressions;

namespace ReN4.Host.Logging;

/// <summary>
/// Last line of defence for the log file: the program never logs secrets on purpose, but a library's message
/// might carry a URL with a login code or a header. Known secrets are replaced literally; patterns catch the rest.
/// </summary>
public sealed partial class LogRedactor
{
    public const string Mask = "[oculto]";
    private readonly List<string> _secrets = [];

    /// <summary>Registers a value that must never reach the file (such as the host secret).</summary>
    public void AddSecret(string? secret)
    {
        if (secret is { Length: >= 4 })
        {
            lock (_secrets)
            {
                _secrets.Add(secret);
            }
        }
    }

    public string Redact(string text)
    {
        string[] secrets;
        lock (_secrets)
        {
            secrets = [.. _secrets];
        }

        foreach (var secret in secrets)
        {
            text = text.Replace(secret, Mask, StringComparison.Ordinal);
        }

        return Sensitive().Replace(text, m => m.Groups[1].Value + Mask);
    }

    [GeneratedRegex("""((?:[?&]code=|ren4_session=|x-ren4-csrf[:=]\s*|csrf(?:Token)?[:=]\s*|"secret"\s*:\s*")+)[^&\s;,"]+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sensitive();
}
