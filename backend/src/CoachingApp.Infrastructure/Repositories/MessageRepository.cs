using CoachingApp.Core.Entities;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Infrastructure.Repositories;

public class MessageRepository : IMessageRepository
{
    private readonly CoachingDbContext _context;

    public MessageRepository(CoachingDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Message>> GetMessagesByConversationIdAsync(int conversationId)
    {
        return await _context.Messages
            .AsNoTracking() // Prevent loading navigation properties
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.SentAt)
            .ToListAsync();
    }

    public Task<Dictionary<int, int>> GetUnreadByConversationAsync(int userId, Core.Enums.SenderType userType)
        // Le type de l'expéditeur suffit : un coach et un adhérent peuvent porter le même numéro.
        => _context.Messages
            .Where(m => !m.IsRead && m.SenderType != userType && (userType == Core.Enums.SenderType.Coach
                ? m.Conversation.CoachClient.CoachId == userId
                : m.Conversation.CoachClient.AdherentId == userId))
            .GroupBy(m => m.ConversationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

    public Task<int> MarkConversationAsReadAsync(int conversationId, Core.Enums.SenderType reader)
    {
        var now = DateTime.UtcNow;
        return _context.Messages.Where(m => m.ConversationId == conversationId && !m.IsRead && m.SenderType != reader)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsRead, true).SetProperty(m => m.ReadAt, now));
    }

    public async Task<Message> AddAsync(Message message)
    {
        _context.Messages.Add(message);
        await _context.SaveChangesAsync();
        return message;
    }

    public async Task<Message?> GetMessageByIdAsync(int messageId)
    {
        return await _context.Messages
            .Include(m => m.Conversation)
                .ThenInclude(c => c.CoachClient)
                    .ThenInclude(cc => cc.Coach)
            .Include(m => m.Conversation)
                .ThenInclude(c => c.CoachClient)
                    .ThenInclude(cc => cc.Adherent)
            .FirstOrDefaultAsync(m => m.MessageId == messageId);
    }

    public async Task MarkAsReadAsync(int messageId)
    {
        var message = await _context.Messages.FindAsync(messageId);
        if (message != null && !message.IsRead)
        {
            message.IsRead = true;
            message.ReadAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }
    }
}
