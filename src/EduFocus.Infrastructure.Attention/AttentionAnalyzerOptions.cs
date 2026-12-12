namespace EduFocus.Infrastructure.Attention;

/// <summary>
/// Inference backend settings. Camera capture is owned by
/// <c>ICameraSessionUseCase</c> since issue #30; these values tune Stage-1 (YuNet)
/// and optional Stage-2 (FaceMesh + Iris 478-landmark) inference (ADR-23).
/// </summary>
public sealed record AttentionAnalyzerOptions(
    int OnnxThreads = 1,
    float ScoreThreshold = 0.6f,
    float NmsThreshold = 0.3f,
    bool EnableSecondStageGazeAndYawn = true,
    string? FaceMeshIrisModelPath = null,
    string? ExpectedFaceMeshModelSha256 = null,
    Func<bool>? IsAdvancedAttentionEntitled = null);
