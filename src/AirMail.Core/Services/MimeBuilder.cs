using AirMail.Core.Model;
using MimeKit;

namespace AirMail.Core.Services;

/// <summary>Builds RFC 5322 messages for providers that send raw MIME (Gmail API, SMTP).</summary>
public static class MimeBuilder
{
    public static MimeMessage Build(OutgoingMessage message)
    {
        var mime = new MimeMessage();
        mime.From.Add(ToMailbox(message.From));
        mime.To.AddRange(message.To.Select(ToMailbox));
        mime.Cc.AddRange(message.Cc.Select(ToMailbox));
        mime.Bcc.AddRange(message.Bcc.Select(ToMailbox));
        mime.Subject = message.Subject;

        if (message.ReplyTo is { } parent)
        {
            var parentId = MessageKeys.NormalizeMessageId(parent.InternetMessageId);
            if (parentId is not null)
            {
                mime.InReplyTo = parentId;
                foreach (var r in parent.References.Select(MessageKeys.NormalizeMessageId).OfType<string>())
                {
                    mime.References.Add(r);
                }

                mime.References.Add(parentId);
            }
        }

        mime.Body = new TextPart("plain") { Text = message.TextBody };
        return mime;
    }

    /// <summary>The message as base64url, the form the Gmail API expects in "raw".</summary>
    public static string ToBase64Url(MimeMessage mime)
    {
        using var stream = new MemoryStream();
        mime.WriteTo(stream);
        return Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static MailboxAddress ToMailbox(EmailAddress a) => new(a.Name ?? "", a.Address);
}
