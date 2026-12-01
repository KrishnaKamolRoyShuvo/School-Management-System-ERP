using Sms.Contracts.Comms;

namespace Sms.Application.Comms;

public interface ICommsAndPortalService
{
    Task<NoticeDto> PublishNoticeAsync(CreateNoticeRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<NoticeDto>> ListMyVisibleNoticesAsync(CancellationToken ct = default);
    Task<NotificationDeliveryDto> SendNotificationAsync(SendNotificationRequest request, CancellationToken ct = default);
    Task<PortalDashboardDto> GetMyPortalDashboardAsync(CancellationToken ct = default);
    Task<ChatbotReplyDto> AskChatbotAsync(AskChatbotRequest request, CancellationToken ct = default);
    Task<PurgeInactiveChatsResultDto> PurgeInactiveChatThreadsAsync(int retentionDays = 120, CancellationToken ct = default);
}
