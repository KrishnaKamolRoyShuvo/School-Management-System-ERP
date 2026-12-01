using Microsoft.AspNetCore.Mvc;
using Sms.Application.Comms;
using Sms.Contracts.Comms;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/comms")]
public sealed class CommsController(ICommsAndPortalService commsService) : ControllerBase
{
    [HttpPost("notices")]
    public async Task<ActionResult<NoticeDto>> PublishNotice(
        [FromBody] CreateNoticeRequest request,
        CancellationToken ct)
        => Ok(await commsService.PublishNoticeAsync(request, ct));

    [HttpGet("notices")]
    public async Task<ActionResult<IReadOnlyList<NoticeDto>>> ListMyNotices(CancellationToken ct)
        => Ok(await commsService.ListMyVisibleNoticesAsync(ct));

    [HttpPost("notifications/send")]
    public async Task<ActionResult<NotificationDeliveryDto>> SendNotification(
        [FromBody] SendNotificationRequest request,
        CancellationToken ct)
        => Ok(await commsService.SendNotificationAsync(request, ct));

    [HttpGet("portal/me")]
    public async Task<ActionResult<PortalDashboardDto>> GetMyPortal(CancellationToken ct)
        => Ok(await commsService.GetMyPortalDashboardAsync(ct));

    [HttpPost("chatbot/ask")]
    public async Task<ActionResult<ChatbotReplyDto>> AskChatbot(
        [FromBody] AskChatbotRequest request,
        CancellationToken ct)
        => Ok(await commsService.AskChatbotAsync(request, ct));

    [HttpPost("chatbot/purge-inactive")]
    public async Task<ActionResult<PurgeInactiveChatsResultDto>> PurgeInactiveChats(
        [FromQuery] int retentionDays = 120,
        CancellationToken ct = default)
        => Ok(await commsService.PurgeInactiveChatThreadsAsync(retentionDays, ct));
}
