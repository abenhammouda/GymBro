using CoachingApp.Core.Entities;

namespace CoachingApp.Core.Interfaces;

public interface IMessageRepository
{
    Task<IEnumerable<Message>> GetMessagesByConversationIdAsync(int conversationId);
    /// <summary>Messages reçus et non lus, par conversation (une conversation sans message non lu est absente).</summary>
    Task<Dictionary<int, int>> GetUnreadByConversationAsync(int userId, Enums.SenderType userType);
    Task<Message> AddAsync(Message message);
    Task<Message?> GetMessageByIdAsync(int messageId);
    Task MarkAsReadAsync(int messageId);
    /// <summary>Marque lus tous les messages reçus dans cette conversation.</summary>
    /// <returns>Le nombre de messages changés.</returns>
    Task<int> MarkConversationAsReadAsync(int conversationId, Enums.SenderType reader);
}
