using System.Globalization;
using System.Text;

namespace ReN4.Core.Json;

/// <summary>
/// Finishes what <c>JavaScriptEncoder.UnsafeRelaxedJsonEscaping</c> starts. That encoder leaves accents alone, but
/// it can only allow characters of the Basic Multilingual Plane, so emoji still come out as surrogate-pair escapes
/// (<c>🎛</c>). A custom encoder would need unsafe code; rewriting the pairs afterwards does not.
/// </summary>
public static class ReadableJson
{
    public static string RestoreEmoji(string json)
    {
        if (!json.Contains("\\u", StringComparison.Ordinal))
        {
            return json;
        }

        var result = new StringBuilder(json.Length);
        var i = 0;
        while (i < json.Length)
        {
            if (json[i] != '\\' || i + 1 >= json.Length)
            {
                result.Append(json[i++]);
                continue;
            }

            // Any escape is consumed whole, so the "\\" of an escaped backslash never starts a "\u" by accident.
            if (json[i + 1] == 'u' && TryReadPair(json, i, out var high, out var low))
            {
                result.Append(high).Append(low);
                i += 12;
            }
            else
            {
                result.Append(json[i]).Append(json[i + 1]);
                i += 2;
            }
        }

        return result.ToString();
    }

    public static byte[] RestoreEmoji(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IndexOf("\\u"u8) < 0)
        {
            return utf8.ToArray();
        }

        return Encoding.UTF8.GetBytes(RestoreEmoji(Encoding.UTF8.GetString(utf8)));
    }

    private static bool TryReadPair(string json, int start, out char high, out char low)
    {
        high = low = '\0';
        return start + 12 <= json.Length
            && json[start + 6] == '\\' && json[start + 7] == 'u'
            && TryHex(json.AsSpan(start + 2, 4), out high) && char.IsHighSurrogate(high)
            && TryHex(json.AsSpan(start + 8, 4), out low) && char.IsLowSurrogate(low);
    }

    private static bool TryHex(ReadOnlySpan<char> digits, out char value)
    {
        var ok = int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var parsed);
        value = (char)parsed;
        return ok;
    }
}
