using CoachingApp.Core.DTOs;
using CoachingApp.Core.Enums;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CoachingApp.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MessagesController : ControllerBase
{
    private readonly IMessageService _messageService;
    private readonly ILogger<MessagesController> _logger;

    public MessagesController(IMessageService messageService, ILogger<MessagesController> logger)
    {
        _messageService = messageService;
        _logger = logger;
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> GetConversations()
    {
        try
        {
            var (userId, userType) = GetUserInfo();
            var conversations = await _messageService.GetConversationsAsync(userId, userType);

            var result = conversations.Select(c => new
            {
                c.ConversationId,
                c.CoachClientId,
                ParticipantName = userType == SenderType.Coach 
                    ? c.CoachClient.Adherent.Name 
                    : c.CoachClient.Coach.Name,
                LastMessage = c.Messages
                    .OrderByDescending(m => m.SentAt)
                    .Select(m => new
                    {
                        m.MessageId,
                        m.ConversationId,
                        m.SenderId,
                        SenderType = m.SenderType.ToString(),
                        m.MessageText,
                        m.IsRead,
                        m.SentAt,
                        m.ReadAt
                    })
                    .FirstOrDefault(),
                UnreadCount = c.Messages.Count(m => !m.IsRead && m.SenderId != userId),
                c.LastMessageAt,
                c.CreatedAt
            });

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting conversations");
            return StatusCode(500, new { message = "An error occurred while getting conversations" });
        }
    }

    [HttpGet("conversation/{conversationId}")]
    public async Task<IActionResult> GetMessages(int conversationId)
    {
        try
        {
            _logger.LogInformation($"GetMessages called for conversation {conversationId}");
            var (userId, userType) = GetUserInfo();
            _logger.LogInformation($"User: {userId}, Type: {userType}");
            
            var messages = await _messageService.GetMessagesAsync(conversationId, userId, userType);
            _logger.LogInformation($"Retrieved {messages.Count()} messages");

            // Map to DTOs to avoid circular references
            var response = messages.Select(m => new MessageResponse
            {
                MessageId = m.MessageId,
                ConversationId = m.ConversationId,
                SenderId = m.SenderId,
                SenderType = m.SenderType.ToString(),
                MessageText = m.MessageText,
                IsRead = m.IsRead,
                SentAt = m.SentAt,
                ReadAt = m.ReadAt
            });

            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, $"Unauthorized access to conversation {conversationId}");
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, $"Conversation {conversationId} not found");
            return NotFound(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error getting messages for conversation {conversationId}");
            return StatusCode(500, new { message = "An error occurred while getting messages", error = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> SendMessage([FromBody] SendMessageRequest request)
    {
        try
        {
            var (userId, userType) = GetUserInfo();
            var message = await _messageService.SendMessageAsync(
                userId,
                userType,
                request.ConversationId,
                request.MessageText);

            // Map to DTO to avoid circular references
            var response = new MessageResponse
            {
                MessageId = message.MessageId,
                ConversationId = message.ConversationId,
                SenderId = message.SenderId,
                SenderType = message.SenderType.ToString(),
                MessageText = message.MessageText,
                IsRead = message.IsRead,
                SentAt = message.SentAt,
                ReadAt = message.ReadAt
            };

            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending message");
            return StatusCode(500, new { message = "An error occurred while sending message" });
        }
    }

    [HttpPut("{messageId}/read")]
    public async Task<IActionResult> MarkAsRead(int messageId)
    {
        try
        {
            var (userId, userType) = GetUserInfo();
            await _messageService.MarkAsReadAsync(messageId, userId, userType);

            return Ok(new { message = "Message marked as read" });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error marking message as read");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount()
    {
        try
        {
            var (userId, userType) = GetUserInfo();
            var count = await _messageService.GetUnreadCountAsync(userId, userType);

            return Ok(new { unreadCount = count });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting unread count");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    [HttpPost("conversation")]
    public async Task<IActionResult> GetOrCreateConversation([FromBody] CreateConversationRequest request)
    {
        if (AccessControlService.CoachId(User) != request.CoachId && AccessControlService.AdherentId(User) != request.AdherentId)
            return Forbid();

        try
        {
            var conversation = await _messageService.GetOrCreateConversationAsync(request.CoachId, request.AdherentId);
            return Ok(new
            {
                conversation.ConversationId,
                conversation.CoachClientId,
                conversation.LastMessageAt,
                conversation.CreatedAt
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating conversation");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    private (int userId, SenderType userType) GetUserInfo()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var userTypeClaim = User.FindFirst("UserType")?.Value;

        if (!int.TryParse(userIdClaim, out var userId))
            throw new UnauthorizedAccessException("Invalid user ID");

        if (!Enum.TryParse<SenderType>(userTypeClaim, out var userType))
            throw new UnauthorizedAccessException("Invalid user type");

        return (userId, userType);
    }
}
