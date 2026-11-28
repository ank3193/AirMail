using System.Text.Json.Serialization;

namespace AirMail.Providers.Microsoft;

// Just the Graph fields AirMail asks for with $select.

internal sealed class GraphPage<T>
{
    [JsonPropertyName("value")] public List<T> Value { get; set; } = [];
    [JsonPropertyName("@odata.nextLink")] public string? NextLink { get; set; }
    [JsonPropertyName("@odata.deltaLink")] public string? DeltaLink { get; set; }
}

internal sealed class GraphMessage
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("@removed")] public object? Removed { get; set; }
    [JsonPropertyName("subject")] public string? Subject { get; set; }
    [JsonPropertyName("bodyPreview")] public string? BodyPreview { get; set; }
    [JsonPropertyName("from")] public GraphRecipient? From { get; set; }
    [JsonPropertyName("toRecipients")] public List<GraphRecipient>? ToRecipients { get; set; }
    [JsonPropertyName("ccRecipients")] public List<GraphRecipient>? CcRecipients { get; set; }
    [JsonPropertyName("receivedDateTime")] public DateTimeOffset? ReceivedDateTime { get; set; }
    [JsonPropertyName("isRead")] public bool? IsRead { get; set; }
    [JsonPropertyName("flag")] public GraphFlag? Flag { get; set; }
    [JsonPropertyName("hasAttachments")] public bool? HasAttachments { get; set; }
    [JsonPropertyName("conversationId")] public string? ConversationId { get; set; }
    [JsonPropertyName("internetMessageId")] public string? InternetMessageId { get; set; }
}

internal sealed class GraphRecipient
{
    [JsonPropertyName("emailAddress")] public GraphEmail? EmailAddress { get; set; }
}

internal sealed class GraphEmail
{
    [JsonPropertyName("address")] public string? Address { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
}

internal sealed class GraphFlag
{
    [JsonPropertyName("flagStatus")] public string? FlagStatus { get; set; }
}
