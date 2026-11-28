using AirMail.Core.Model;

namespace AirMail.Core.Services;

/// <summary>
/// Picks which account a reply goes out from. A reply should leave from the address the
/// sender wrote to, so it lands in that account's Sent folder and the thread stays consistent.
/// </summary>
public static class ReplyAccountPicker
{
    /// <param name="copies">Every copy of the message being answered, one per account that has it.</param>
    /// <param name="accounts">All accounts the user has added.</param>
    public static Account Pick(IReadOnlyList<MailMessage> copies, IReadOnlyList<Account> accounts)
    {
        if (copies.Count == 0)
        {
            throw new ArgumentException("At least one copy of the message is needed.", nameof(copies));
        }

        var byId = accounts.ToDictionary(a => a.Id);
        var holders = copies.Select(c => byId.GetValueOrDefault(c.AccountId)).OfType<Account>().ToList();
        if (holders.Count == 0)
        {
            throw new InvalidOperationException("None of the accounts holding this message are configured.");
        }

        var first = copies[0];
        return Match(holders, first.To)
            ?? Match(holders, first.Cc)
            ?? holders.OrderBy(a => a.SortOrder).First();
    }

    private static Account? Match(IEnumerable<Account> holders, IEnumerable<EmailAddress> recipients)
    {
        var set = recipients.Select(r => r.Address.ToLowerInvariant()).ToHashSet();
        return holders.FirstOrDefault(a => set.Contains(a.Email.ToLowerInvariant()));
    }
}
