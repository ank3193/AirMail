using AirMail.Core.Model;
using AirMail.Core.Services;

namespace AirMail.Core.Tests;

public class ReplyAccountPickerTests
{
    private static readonly Account Gmail = new("gmail:me@gmail.com", ProviderKind.Gmail, "me@gmail.com", "Gmail", "#D93025", 1);
    private static readonly Account Outlook = new("ms:me@outlook.com", ProviderKind.Microsoft, "me@outlook.com", "Outlook", "#0F6CBD", 0);

    [Fact]
    public void RepliesFromTheAccountThatReceivedIt()
    {
        var copy = TestMail.Message(Gmail.Id, "g1", to: ["me@gmail.com"]);
        Assert.Equal(Gmail, ReplyAccountPicker.Pick([copy], [Outlook, Gmail]));
    }

    [Fact]
    public void WhenBothAccountsHoldACopyPrefersTheAddressTheSenderUsed()
    {
        // Forwarded from Outlook into Gmail: both hold it, but the sender wrote to the Outlook address.
        var inGmail = TestMail.Message(Gmail.Id, "g1", messageId: "<a@b>", to: ["me@outlook.com"]);
        var inOutlook = TestMail.Message(Outlook.Id, "m1", messageId: "<a@b>", to: ["me@outlook.com"]);
        Assert.Equal(Outlook, ReplyAccountPicker.Pick([inGmail, inOutlook], [Gmail, Outlook]));
    }

    [Fact]
    public void FallsBackToCcThenToAccountOrder()
    {
        var cc = TestMail.Message(Gmail.Id, "g1", to: ["list@example.com"], cc: ["me@gmail.com"]);
        Assert.Equal(Gmail, ReplyAccountPicker.Pick([cc], [Gmail, Outlook]));

        var bcc = TestMail.Message(Gmail.Id, "g2", to: ["list@example.com"]);
        var bccOutlook = TestMail.Message(Outlook.Id, "m2", to: ["list@example.com"]);
        Assert.Equal(Outlook, ReplyAccountPicker.Pick([bcc, bccOutlook], [Gmail, Outlook]));
    }
}
