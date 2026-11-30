namespace NyangoPress.Shared.Notifications;

public sealed record OutboxMessageDto(
    Guid Id,
    string TemplateKey,
    string Channel,
    string RecipientName,
    string RecipientAddress,
    string Status,
    int AttemptCount,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? NextAttemptAt);

public sealed record InAppAlertDto(
    Guid Id,
    string Title,
    string Body,
    string? Link,
    bool IsRead,
    DateTimeOffset CreatedAt);

public sealed record SendTestDispatchRequest(
    string? Name,
    string? Email,
    string? Phone,
    string? Language,
    string? Channel);

public sealed record CampaignPromoOptionDto(
    string Code,
    string Name,
    string DiscountLabel,
    DateTime? EndsAt);

public sealed record CampaignAudienceDto(
    string Code,
    string LabelFr,
    string LabelEn,
    int CustomerCount);

public sealed class ReminderRuleItemDto
{
    public ReminderRuleItemDto() { }

    public ReminderRuleItemDto(string key, string labelFr, string labelEn, bool enabled)
    {
        Key = key;
        LabelFr = labelFr;
        LabelEn = labelEn;
        Enabled = enabled;
    }

    public string Key { get; set; } = string.Empty;
    public string LabelFr { get; set; } = string.Empty;
    public string LabelEn { get; set; } = string.Empty;
    public bool Enabled { get; set; }
}

public sealed record ReminderConfigDto(
    List<ReminderRuleItemDto> Rules,
    string SendTime,
    string TemplateText,
    bool IsEngineActive);

public sealed record SaveReminderConfigRequest(
    List<ReminderRuleItemDto> Rules,
    string SendTime,
    string TemplateText);

public sealed record CampaignBatchDto(
    Guid Id,
    string PromoCode,
    string PromoLabel,
    string AudienceLabel,
    string Channels,
    int TargetCount,
    int QueuedCount,
    string Status,
    DateTimeOffset ScheduledOrSentAt);

public sealed record CampaignSummaryDto(
    IReadOnlyList<CampaignPromoOptionDto> Promotions,
    IReadOnlyList<CampaignAudienceDto> Audiences,
    ReminderConfigDto Reminders,
    IReadOnlyList<CampaignBatchDto> History,
    int PendingOutboxCount,
    int SentOutboxCount,
    int FailedOutboxCount);

public sealed record SendCampaignRequest(
    string PromoCode,
    string AudienceCode,
    bool SendWhatsApp,
    bool SendSms,
    bool SendEmail,
    string MessageTemplate,
    DateTimeOffset? ScheduledFor);

public sealed record SendCampaignResultDto(
    CampaignBatchDto Batch,
    int RecipientsMatched,
    int MessagesQueued,
    int ProcessedImmediately);

public sealed record OutboxRunResultDto(
    int ReadyNoticesQueued,
    int PickupRemindersQueued,
    int AbandonedQueued,
    int PendingBefore,
    int PendingAfter);
