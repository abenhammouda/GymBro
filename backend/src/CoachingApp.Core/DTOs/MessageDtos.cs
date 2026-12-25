using CoachingApp.Core.Entities;

namespace CoachingApp.Core.DTOs;

public class SendMessageRequest
{
    public int ConversationId { get; set; }
    public string MessageText { get; set; } = string.Empty;
}

public class CreateConversationRequest
{
    public int CoachId { get; set; }
    public int AdherentId { get; set; }
}

public class MessageResponse
{
    public int MessageId { get; set; }
    public int ConversationId { get; set; }
    public int SenderId { get; set; }
    public string SenderType { get; set; } = string.Empty;
    public string MessageText { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTime SentAt { get; set; }
    public DateTime? ReadAt { get; set; }

    public static MessageResponse From(Message m) => new()
    {
        MessageId = m.MessageId,
        ConversationId = m.ConversationId,
        SenderId = m.SenderId,
        SenderType = m.SenderType.ToString(),
        MessageText = m.MessageText,
        IsRead = m.IsRead,
        SentAt = Utc(m.SentAt),
        ReadAt = m.ReadAt is { } read ? Utc(read) : null
    };

    /// <summary>La base ne garde pas le fuseau : sans cette précision, le navigateur afficherait l'heure UTC.</summary>
    public static DateTime Utc(DateTime date) => DateTime.SpecifyKind(date, DateTimeKind.Utc);
}

