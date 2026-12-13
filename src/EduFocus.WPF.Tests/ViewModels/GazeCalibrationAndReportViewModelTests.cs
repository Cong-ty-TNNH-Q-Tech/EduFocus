using EduFocus.Domain.Attention;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Reports;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.WPF.Tests.TestSupport;
using EduFocus.WPF.ViewModels;
using FluentAssertions;
using Xunit;

namespace EduFocus.WPF.Tests.ViewModels;

public sealed class GazeCalibrationAndReportViewModelTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CalibrateGaze_and_ResetGazeCalibration_persist_offsets_to_AppSettings_and_update_status()
    {
        var settingsRepo = new InMemoryAppSettingsRepository(AppSettings.CreateDefault(FixedNow.UtcDateTime));
        var check = new StubCameraCheckUseCase
        {
            CalibrationResult = new GazeCalibrationCheckResult(
                Succeeded: true,
                OffsetX: 0.18,
                OffsetY: -0.07,
                ValidSampleCount: 5,
                Message: "Đã hiệu chuẩn hướng nhìn thành công (5 mẫu hợp lệ)."),
        };

        var monitor = new RecordingAttentionMonitorUseCase();
        using var vm = new CameraStatusViewModel(
            new StubCameraSessionUseCase(),
            () => check,
            new StubCameraPlatformInfo(),
            settingsRepo,
            new RecordingLogger(),
            new ManualTimeProvider(FixedNow),
            attentionMonitor: monitor);

        await vm.CalibrateGazeAsync();

        settingsRepo.Current!.GazeCalibrationOffsetX.Should().BeApproximately(0.18, 1e-5);
        settingsRepo.Current.GazeCalibrationOffsetY.Should().BeApproximately(-0.07, 1e-5);
        monitor.RefreshSettingsCount.Should().Be(1);
        vm.FeedbackIsWarning.Should().BeFalse();
        vm.CalibrationStatusText.Should().Contain("Đã căn tâm");

        await vm.ResetGazeCalibrationAsync();

        settingsRepo.Current.GazeCalibrationOffsetX.Should().Be(0.0);
        settingsRepo.Current.GazeCalibrationOffsetY.Should().Be(0.0);
        monitor.RefreshSettingsCount.Should().Be(2);
        vm.CalibrationStatusText.Should().Contain("Mặc định");
    }

    [Fact]
    public void FatiguePrompt_displays_friendly_break_reminder_with_cooldown_and_dismisses_cleanly()
    {
        var settingsRepo = new InMemoryAppSettingsRepository(AppSettings.CreateDefault(FixedNow.UtcDateTime));
        using var vm = new CameraStatusViewModel(
            new StubCameraSessionUseCase(),
            () => new StubCameraCheckUseCase(),
            new StubCameraPlatformInfo(),
            settingsRepo,
            new RecordingLogger(),
            new ManualTimeProvider(FixedNow));

        vm.HasFatiguePrompt.Should().BeFalse();

        vm.NotifyFatigueDetected(FatigueIndicator.MildYawning, FixedNow);
        vm.HasFatiguePrompt.Should().BeTrue();
        vm.FatiguePromptText.Should().Be(CameraStatusViewModel.DefaultFatiguePromptMessage);

        vm.DismissFatiguePromptCommand.Execute(null);
        vm.HasFatiguePrompt.Should().BeFalse();

        // Within 10-minute cooldown -> suppressed so student is not spammed
        vm.NotifyFatigueDetected(FatigueIndicator.MildYawning, FixedNow.AddMinutes(3));
        vm.HasFatiguePrompt.Should().BeFalse();

        // After 10-minute cooldown -> shown again
        vm.NotifyFatigueDetected(FatigueIndicator.HighFatigue, FixedNow.AddMinutes(11));
        vm.HasFatiguePrompt.Should().BeTrue();
    }

    [Fact]
    public void FatiguePrompt_is_suppressed_when_yawn_detection_is_disabled_in_Parent_Mode()
    {
        var settingsRepo = new InMemoryAppSettingsRepository(AppSettings.CreateDefault(FixedNow.UtcDateTime));
        var monitor = new RecordingAttentionMonitorUseCase { IsYawnDetectionEnabled = false };
        using var vm = new CameraStatusViewModel(
            new StubCameraSessionUseCase(),
            () => new StubCameraCheckUseCase(),
            new StubCameraPlatformInfo(),
            settingsRepo,
            new RecordingLogger(),
            new ManualTimeProvider(FixedNow),
            attentionMonitor: monitor);

        vm.NotifyFatigueDetected(FatigueIndicator.HighFatigue, FixedNow);
        vm.HasFatiguePrompt.Should().BeFalse();
    }

    [Fact]
    public async Task ReportViewModel_projects_yawn_count_gaze_distracted_time_and_drowsy_duration()
    {
        var day = new DateOnly(2026, 12, 12);
        var session = StudySession.Start(FixedNow.UtcDateTime, day, SessionTrigger.Manual, monitoringEnabled: true);
        session.AddStudyAndAttentionForTest();

        var report = new StudyReport
        {
            Period = ReportPeriod.Day(day),
            Days =
            [
                new DailyStudySummary
                {
                    LocalDate = day,
                    SessionCount = 1,
                    ActiveSeconds = 1800,
                    StudySeconds = 1500,
                    FocusedSeconds = 1200,
                    DistractedSeconds = 300,
                    DrowsySeconds = 120,
                    MonitoringEligibleSeconds = 1800,
                    YawnCount = 4,
                    GazeDistractedSeconds = 180,
                },
            ],
            Sessions = [session],
            SessionCount = 1,
            ActiveSeconds = 1800,
            StudySeconds = 1500,
            FocusedSeconds = 1200,
            DistractedSeconds = 300,
            DrowsySeconds = 120,
            MonitoringEligibleSeconds = 1800,
            YawnCount = 4,
            GazeDistractedSeconds = 180,
            ConfidenceAvg = 0.88,
        };

        var vm = new ReportViewModel(
            new StubReportUseCase(report),
            new StubReportExportUseCase(),
            new RecordingLogger(),
            new ManualTimeProvider(FixedNow));

        await vm.RefreshAsync();

        vm.YawnCountText.Should().Be("4 lần");
        vm.GazeDistractedTimeText.Should().Be("3 phút");
        vm.DrowsyTimeText.Should().Be("2 phút");
        vm.CoverageText.Should().Be("90%");
    }

    private sealed class InMemoryAppSettingsRepository(AppSettings? initial) : IAppSettingsRepository
    {
        public AppSettings? Current { get; private set; } = initial;
        public Task<AppSettings?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);
        public Task AddAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
        public Task UpdateAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class StubCameraSessionUseCase : ICameraSessionUseCase
    {
        public CameraSessionState State => CameraSessionState.Off;
        public CameraFailureKind LastFailure => CameraFailureKind.None;
        public string? ActiveDeviceId => null;
        public bool StoredDeviceSubstituted => false;
        public IReadOnlyList<CameraDeviceInfo> Devices => [];
#pragma warning disable CS0067
        public event EventHandler? StateChanged;
#pragma warning restore CS0067
        public Task<IReadOnlyList<CameraDeviceInfo>> RefreshDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CameraDeviceInfo>>([]);
        public Task<CameraOpenResult> StartAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CameraOpenResult.Opened("cam-0"));
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<CameraCaptureResult> CaptureAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CameraCaptureResult.Unavailable(CameraFailureKind.NotStarted, null));
    }

    private sealed class StubCameraCheckUseCase : ICameraCheckUseCase
    {
        public GazeCalibrationCheckResult CalibrationResult { get; init; } =
            new(true, 0, 0, 4, "OK");

        public Task<CameraHealthResult> RunAsync(
            CancellationToken cancellationToken = default,
            IProgress<CameraPreviewFrame>? preview = null) =>
            Task.FromResult(new CameraHealthResult(CameraHealth.Ready, CameraHealthProblem.None, 4, 4, 4, 120));

        public Task<GazeCalibrationCheckResult> CalibrateGazeCenterAsync(
            IProgress<CameraPreviewFrame>? preview = null,
            IProgress<int>? countdownSeconds = null,
            CancellationToken cancellationToken = default)
        {
            countdownSeconds?.Report(3);
            countdownSeconds?.Report(2);
            countdownSeconds?.Report(1);
            return Task.FromResult(CalibrationResult);
        }
    }

    private sealed class StubCameraPlatformInfo : ICameraPlatformInfo
    {
        public bool SupportsMultiAppCamera => true;
    }

    private sealed class StubReportUseCase(StudyReport report) : IReportUseCase
    {
        public Task<StudyReport> GetAsync(ReportPeriod period, CancellationToken cancellationToken = default) =>
            Task.FromResult(report);
    }

    private sealed class StubReportExportUseCase : IReportExportUseCase
    {
        public Task<ReportExportResult> ExportCsvAsync(StudyReport report, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingAttentionMonitorUseCase : IAttentionMonitorUseCase
    {
        public int RefreshSettingsCount { get; private set; }
        public bool IsRunning => false;
        public bool IsYawnDetectionEnabled { get; set; } = true;
        public AttentionState? CurrentState => null;
        public Task StartAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RefreshSettingsAsync(CancellationToken cancellationToken = default)
        {
            RefreshSettingsCount++;
            return Task.CompletedTask;
        }
        public Task<bool> ProcessAsync(AttentionSample sample, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}

internal static class StudySessionTestExtensions
{
    public static void AddStudyAndAttentionForTest(this StudySession session)
    {
        var t = session.StartedAtUtc;
        session.AddActiveSeconds(1800, t.AddSeconds(1));
        session.AddCategorySeconds(ActivityCategory.Study, 1500, t.AddSeconds(2));
        session.AddMonitoringEligibleSeconds(1800, t.AddSeconds(3));
        session.AddAttentionSeconds(AttentionState.Focused, 1200, t.AddSeconds(4));
        session.AddAttentionSeconds(AttentionState.Distracted, 300, t.AddSeconds(5));
        session.AddAttentionSeconds(AttentionState.Drowsy, 120, t.AddSeconds(6));
        session.IncrementYawnCount(t.AddSeconds(7), 4);
        session.AddGazeDistractedSeconds(180, t.AddSeconds(8));
        session.Complete(t.AddMinutes(30));
    }
}
