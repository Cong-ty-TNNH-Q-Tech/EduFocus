using EduFocus.Domain.Attention;

namespace EduFocus.UseCases.Attention;

/// <summary>
/// Sampling cadence and temporal feature thresholds for UC08 / UC21.
/// </summary>
public sealed record AttentionPipelineOptions(
    TimeSpan SampleInterval,
    AttentionThresholds? Thresholds = null)
{
    public static AttentionPipelineOptions Default { get; } = new(TimeSpan.FromSeconds(1));
}
