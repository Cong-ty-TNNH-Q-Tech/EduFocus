using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Privacy;

namespace EduFocus.UseCases.Cloud;

/// <summary>Payload limits shared by the realtime activity and session report producers.</summary>
internal static class CloudActivityLimits
{
    public const int MaxNameLength = 128;
    public const int MaxItemsPerKind = 100;

    // The outbox enforces a character cap, not a byte cap, so producers must
    // measure the exact JSON string they hand to CloudOutboxEvent.Create.
    public const int MaxPayloadLength = CloudOutboxEvent.MaxPayloadLength;

    public static string? NormalizeName(string? name) =>
        TextSanitizer.Clean(name, MaxNameLength);

    public static string CategorySlug(ActivityCategory category) => category switch
    {
        ActivityCategory.Study => "study",
        ActivityCategory.Distraction => "distraction",
        ActivityCategory.Neutral => "neutral",
        _ => "unknown"
    };
}
