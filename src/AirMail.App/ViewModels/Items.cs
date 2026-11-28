using AirMail.Core.Model;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;

namespace AirMail.App.ViewModels;

/// <summary>An entry in the left rail: the linked inbox (AccountId null) or one account.</summary>
public sealed class AccountItem(string? accountId, string title, string subtitle, SolidColorBrush dot)
{
    public string? AccountId { get; } = accountId;

    public string Title { get; } = title;

    public string Subtitle { get; } = subtitle;

    public SolidColorBrush Dot { get; } = dot;
}

/// <summary>One row of the message list.</summary>
public sealed class InboxRowItem(InboxRow row, IReadOnlyList<SolidColorBrush> accountDots)
{
    public InboxRow Row { get; } = row;

    public string Sender { get; } = string.IsNullOrWhiteSpace(row.LatestFrom.Name) ? row.LatestFrom.Address : row.LatestFrom.Name!;

    public string Subject { get; } = string.IsNullOrWhiteSpace(row.Subject) ? "(no subject)" : row.Subject;

    public string Snippet { get; } = row.Snippet.ReplaceLineEndings(" ");

    public string DateText { get; } = Format.ShortDate(row.LatestDate);

    public string CountText { get; } = row.MessageCount > 1 ? row.MessageCount.ToString() : "";

    public FontWeight SenderWeight { get; } = row.HasUnread ? FontWeights.SemiBold : FontWeights.Normal;

    public IReadOnlyList<SolidColorBrush> AccountDots { get; } = accountDots;
}

/// <summary>One message in the reading pane's conversation.</summary>
public sealed class MessageItem(MailMessage message, string accountLabel, SolidColorBrush dot)
{
    public string Sender { get; } = message.From.ToString();

    public string Recipients { get; } = "To " + string.Join(", ", message.To.Select(t => t.Name ?? t.Address));

    public string DateText { get; } = message.Date.LocalDateTime.ToString("ddd d MMM yyyy, HH:mm");

    public string Snippet { get; } = message.Snippet;

    public string AccountLabel { get; } = accountLabel;

    public SolidColorBrush Dot { get; } = dot;
}

internal static class Format
{
    public static string ShortDate(DateTimeOffset date)
    {
        var local = date.LocalDateTime;
        var today = DateTime.Today;
        return local.Date == today ? local.ToString("HH:mm")
            : local.Date > today.AddDays(-7) ? local.ToString("ddd")
            : local.Year == today.Year ? local.ToString("d MMM")
            : local.ToString("d MMM yyyy");
    }

    public static SolidColorBrush Brush(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length != 6)
        {
            return new SolidColorBrush(Colors.Gray);
        }

        return new SolidColorBrush(ColorHelper.FromArgb(
            255,
            Convert.ToByte(h[..2], 16),
            Convert.ToByte(h[2..4], 16),
            Convert.ToByte(h[4..6], 16)));
    }
}
