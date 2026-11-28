using AirMail.Core.Services;

namespace AirMail.Core.Tests;

public class MessageKeysTests
{
    [Theory]
    [InlineData("<ABC@mail.example.com>", "abc@mail.example.com")]
    [InlineData("  abc@x  ", "abc@x")]
    [InlineData("<>", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeMessageId(string? input, string? expected) =>
        Assert.Equal(expected, MessageKeys.NormalizeMessageId(input));

    [Theory]
    [InlineData("Re: Lunch", "lunch")]
    [InlineData("RE: Fwd: re:  Lunch   plans", "lunch plans")]
    [InlineData("AW: WG: Angebot", "angebot")]
    [InlineData("Re[2]: Budget", "budget")]
    [InlineData("Reply needed", "reply needed")]
    [InlineData("", "")]
    public void NormalizeSubject(string input, string expected) =>
        Assert.Equal(expected, MessageKeys.NormalizeSubject(input));

    [Fact]
    public void SameMessageIdGivesSameDedupeKeyAcrossAccounts()
    {
        var a = TestMail.Message("gmail:me", "g1", messageId: "<x@y>");
        var b = TestMail.Message("ms:me", "m1", messageId: "x@Y", minutes: 2);
        Assert.Equal(MessageKeys.DedupeKey(a), MessageKeys.DedupeKey(b));
    }

    [Fact]
    public void MissingMessageIdFallsBackToSenderMinuteAndSubject()
    {
        var a = TestMail.Message("gmail:me", "g1", subject: "Invoice");
        var b = TestMail.Message("ms:me", "m1", subject: "invoice");
        var c = TestMail.Message("ms:me", "m2", subject: "Invoice", minutes: 5);
        Assert.Equal(MessageKeys.DedupeKey(a), MessageKeys.DedupeKey(b));
        Assert.NotEqual(MessageKeys.DedupeKey(a), MessageKeys.DedupeKey(c));
    }
}
