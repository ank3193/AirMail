using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AirMail.Core.Model;

namespace AirMail.Core.Services;

/// <summary>Keys used to spot duplicates and to group messages into conversations.</summary>
public static partial class MessageKeys
{
    /// <summary>Normalise a Message-ID header: drop angle brackets and whitespace, lower-case.</summary>
    public static string? NormalizeMessageId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var trimmed = id.Trim().Trim('<', '>').Trim();
        return trimmed.Length == 0 ? null : trimmed.ToLowerInvariant();
    }

    /// <summary>
    /// Same email, same key, whichever account it arrived in. Uses the Message-ID header,
    /// and falls back to a hash of sender, minute and subject when the header is missing.
    /// </summary>
    public static string DedupeKey(MailMessage message)
    {
        var id = NormalizeMessageId(message.InternetMessageId);
        if (id is not null)
        {
            return "mid:" + id;
        }

        var minute = message.Date.ToUniversalTime().ToString("yyyyMMddHHmm");
        var basis = $"{message.From.Address.ToLowerInvariant()}|{minute}|{NormalizeSubject(message.Subject)}";
        return "h:" + Hash(basis);
    }

    /// <summary>Strip reply and forward prefixes (Re, Fwd, FW, AW, WG, SV, VS) and collapse spaces.</summary>
    public static string NormalizeSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return "";
        }

        var s = subject.Trim();
        while (true)
        {
            var stripped = PrefixRegex().Replace(s, "", 1).TrimStart();
            if (stripped == s)
            {
                break;
            }

            s = stripped;
        }

        return SpaceRegex().Replace(s, " ").Trim().ToLowerInvariant();
    }

    public static string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..24];

    [GeneratedRegex(@"^(re|fwd?|fw|aw|wg|sv|vs)(\[\d+\])?\s*:\s*", RegexOptions.IgnoreCase)]
    private static partial Regex PrefixRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
