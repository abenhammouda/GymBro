using CoachingApp.Core.Enums;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace CoachingApp.Infrastructure.Hubs;


[Authorize]
public class MessageHub : Hub
{
    private readonly IMessageService _messageService;
    private readonly AccessControlService _access;
    private readonly ILogger<MessageHub> _logger;

    /// <summary>Tous les écrans ouverts d'une personne.</summary>
    public static string UserGroup(SenderType type, int id) => $"{type}_{id}";

    public MessageHub(IMessageService messageService, AccessControlService access, ILogger<MessageHub> logger)
    {
        _messageService = messageService;
        _access = access;
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        // Jeton sans type lisible : la connexion ne reçoit rien.
        if (AccessControlService.CoachId(Context.User) is int coachId)
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(SenderType.Coach, coachId));
        else if (AccessControlService.AdherentId(Context.User) is int adherentId)
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(SenderType.Adherent, adherentId));

        await base.OnConnectedAsync();
    }

    public async Task SendMessage(int conversationId, string messageText)
    {
        try
        {
            var userId = GetUserId();
            var userType = GetUserType();

            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("Error", "User not authenticated");
                return;
            }

            // Send message through service
            var message = await _messageService.SendMessageAsync(
                userId.Value,
                userType,
                conversationId,
                messageText);

            _logger.LogInformation($"Message {message.MessageId} sent in conversation {conversationId}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending message");
            await Clients.Caller.SendAsync("Error", ex.Message);
        }
    }

    public async Task MarkAsRead(int messageId)
    {
        try
        {
            var userId = GetUserId();
            var userType = GetUserType();

            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("Error", "User not authenticated");
                return;
            }

            await _messageService.MarkAsReadAsync(messageId, userId.Value, userType);

            _logger.LogInformation($"Message {messageId} marked as read by {userType} {userId}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error marking message as read");
            await Clients.Caller.SendAsync("Error", ex.Message);
        }
    }

    public async Task JoinConversation(int conversationId)
    {
        if (!await _access.CanAccessConversationAsync(Context.User, conversationId))
        {
            _logger.LogWarning($"Connection {Context.ConnectionId} denied access to conversation {conversationId}");
            await Clients.Caller.SendAsync("Error", "You don't have access to this conversation");
            return;
        }

        Context.Items[$"conversation_{conversationId}"] = true;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"conversation_{conversationId}");
        _logger.LogInformation($"Connection {Context.ConnectionId} joined conversation {conversationId}");
    }

    public async Task LeaveConversation(int conversationId)
    {
        Context.Items.Remove($"conversation_{conversationId}");
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conversation_{conversationId}");
        _logger.LogInformation($"Connection {Context.ConnectionId} left conversation {conversationId}");
    }

    public async Task UserTyping(int conversationId)
    {
        var userId = GetUserId();
        var userType = GetUserType();

        // Droit déjà vérifié à l'ouverture de la conversation : pas de requête à chaque frappe.
        var allowed = Context.Items.ContainsKey($"conversation_{conversationId}")
            || await _access.CanAccessConversationAsync(Context.User, conversationId);

        if (userId.HasValue && allowed)
        {
            Context.Items[$"conversation_{conversationId}"] = true;
            await Clients.OthersInGroup($"conversation_{conversationId}")
                .SendAsync("UserTyping", new { userId, userType = userType.ToString() });
        }
    }

    private int? GetUserId()
    {
        var userIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(userIdClaim, out var userId) ? userId : null;
    }

    private SenderType GetUserType()
    {
        var userTypeClaim = Context.User?.FindFirst("UserType")?.Value;
        return Enum.TryParse<SenderType>(userTypeClaim, out var userType) ? userType : SenderType.Coach;
    }
}
