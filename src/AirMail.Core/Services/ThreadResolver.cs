using AirMail.Core.Abstractions;
using AirMail.Core.Model;

namespace AirMail.Core.Services;

/// <summary>
/// Places a message in a conversation that can span accounts. Order of evidence:
/// 1. reply headers (In-Reply-To, References) or its own Message-ID already seen,
/// 2. the provider's thread in the same account,
/// 3. same normalised subject with a shared participant within <see cref="SubjectWindow"/>.
/// If nothing matches, the message starts a new conversation.
/// </summary>
public sealed class ThreadResolver(IThreadIndex index)
{
    public static readonly TimeSpan SubjectWindow = TimeSpan.FromDays(30);

    public string Resolve(MailMessage message)
    {
        foreach (var id in HeaderIds(message))
        {
            var found = index.FindConversationByMessageId(id);
            if (found is not null)
            {
                return found;
            }
        }

        if (!string.IsNullOrEmpty(message.ProviderThreadId))
        {
            var found = index.FindConversationByProviderThread(message.AccountId, message.ProviderThreadId);
            if (found is not null)
            {
                return found;
            }
        }

        var subject = MessageKeys.NormalizeSubject(message.Subject);
        if (subject.Length > 0 && LooksLikeReply(message))
        {
            var found = index.FindConversationBySubject(subject, Participants(message), message.Date, SubjectWindow);
            if (found is not null)
            {
                return found;
            }
        }

        // New conversation: key it by the root of the reply chain when known, so copies
        // of the same thread synced from other accounts land on the same key.
        var root = message.References.Select(MessageKeys.NormalizeMessageId).FirstOrDefault(r => r is not null)
            ?? MessageKeys.NormalizeMessageId(message.InReplyTo);
        return root is not null ? "c:" + MessageKeys.Hash("mid:" + root) : "c:" + MessageKeys.Hash(MessageKeys.DedupeKey(message));
    }

    private static IEnumerable<string> HeaderIds(MailMessage m)
    {
        var own = MessageKeys.NormalizeMessageId(m.InternetMessageId);
        if (own is not null)
        {
            yield return own;
        }

        var parent = MessageKeys.NormalizeMessageId(m.InReplyTo);
        if (parent is not null)
        {
            yield return parent;
        }

        // Newest reference first: it is the closest ancestor.
        for (var i = m.References.Count - 1; i >= 0; i--)
        {
            var r = MessageKeys.NormalizeMessageId(m.References[i]);
            if (r is not null)
            {
                yield return r;
            }
        }
    }

    private static bool LooksLikeReply(MailMessage m) =>
        !string.Equals(MessageKeys.NormalizeSubject(m.Subject), m.Subject.Trim(), StringComparison.OrdinalIgnoreCase)
        || m.InReplyTo is not null
        || m.References.Count > 0;

    public static IReadOnlyCollection<string> Participants(MailMessage m) =>
        new[] { m.From }.Concat(m.To).Concat(m.Cc)
            .Select(a => a.Address.Trim().ToLowerInvariant())
            .Where(a => a.Length > 0)
            .ToHashSet();
}
