using AirMail.Core.Model;
using AirMail.Core.Services;

namespace AirMail.Core.Tests;

public class MimeBuilderTests
{
    [Fact]
    public void ReplyCarriesThreadingHeaders()
    {
        var parent = TestMail.Message("gmail:me", "g1", messageId: "<p@x>", references: ["<root@x>"]);
        var mime = MimeBuilder.Build(new OutgoingMessage
        {
            From = new EmailAddress("me@gmail.com", "Me"),
            To = [new EmailAddress("alice@example.com")],
            Subject = "Re: Hello",
            TextBody = "Thanks!",
            ReplyTo = parent,
        });

        Assert.Equal("p@x", mime.InReplyTo);
        Assert.Equal(["root@x", "p@x"], mime.References.ToArray());
        Assert.Equal("me@gmail.com", mime.From.Mailboxes.Single().Address);
    }

    [Fact]
    public void Base64UrlHasNoPaddingOrUnsafeCharacters()
    {
        var mime = MimeBuilder.Build(new OutgoingMessage
        {
            From = new EmailAddress("me@gmail.com"),
            To = [new EmailAddress("a@b.c")],
            Subject = "?>?>?>",
            TextBody = new string('~', 101),
        });
        var raw = MimeBuilder.ToBase64Url(mime);
        Assert.DoesNotContain('=', raw);
        Assert.DoesNotContain('+', raw);
        Assert.DoesNotContain('/', raw);
    }
}
