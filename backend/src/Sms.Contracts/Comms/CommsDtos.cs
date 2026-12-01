namespace Sms.Contracts.Comms;

public sealed record CreateNoticeRequest(
    Guid? BranchId,
    string TitleEn,
    string TitleBn,
    string BodyEn,
    string BodyBn,
    string AudienceScope,
    Guid? TargetClassId = null,
    Guid? TargetSectionId = null,
    string? TargetDepartment = null,
    bool IsPinned = false);

public sealed record NoticeDto(
    Guid Id,
    Guid? BranchId,
    string TitleEn,
    string TitleBn,
    string BodyEn,
    string BodyBn,
    string AudienceScope,
    bool IsPinned,
    DateTimeOffset PublishedAt);

public sealed record SendNotificationRequest(
    Guid? BranchId,
    string Channel,
    Guid? RecipientUserId,
    string RecipientAddress,
    string Subject,
    string Body,
    int HourlyRateCeiling = 100,
    bool IsUrgent = false);

public sealed record NotificationDeliveryDto(
    Guid Id,
    string Channel,
    string RecipientAddress,
    string Status,
    string ProviderReference,
    bool IsSimulated,
    DateTimeOffset CreatedAt);

public sealed record PortalDashboardDto(
    Guid UserId,
    string Username,
    string PrimaryRole,
    IReadOnlyList<NoticeDto> VisibleNotices,
    IReadOnlyList<NotificationDeliveryDto> RecentNotifications);

public sealed record AskChatbotRequest(
    Guid? ThreadId,
    string Question,
    string Language = "en");

public sealed record ChatbotReplyDto(
    Guid ThreadId,
    string IntentCode,
    bool BlockedByGuard,
    string Answer,
    DateTimeOffset TimestampUtc);

public sealed record PurgeInactiveChatsResultDto(
    int RetentionDays,
    int PurgedThreadCount);
