using EduFocus.Domain.Entities;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.SqliteDataAccess.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.SqliteDataAccess.Tests;

public sealed class AppSettingsRepositoryTests
{
    private static readonly DateTime Now = new(2026, 10, 29, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Get_returns_null_before_settings_are_created()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        var repository = new SqliteAppSettingsRepository(db.ContextFactory);

        (await repository.GetAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Consent_preferences_and_completion_round_trip()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        var repository = new SqliteAppSettingsRepository(db.ContextFactory);
        var settings = AppSettings.CreateDefault(Now);
        await repository.AddAsync(settings);

        settings.RecordPrivacyConsent(Now.AddMinutes(1));
        settings.UpdateMonitoring(false, true, Now.AddMinutes(2));
        settings.UpdateStartWithWindows(false, Now.AddMinutes(3));
        settings.UpdateUpdateCheck(true, Now.AddMinutes(3));
        settings.CompleteOnboarding(Now.AddMinutes(4));
        await repository.UpdateAsync(settings);

        var stored = await repository.GetAsync();

        stored.Should().NotBeNull();
        stored!.HasPrivacyConsent.Should().BeTrue();
        stored.PrivacyAcceptedAtUtc.Should().Be(Now.AddMinutes(1));
        stored.GuardianAcknowledgedAtUtc.Should().Be(Now.AddMinutes(1));
        stored.MonitoringEnabled.Should().BeFalse();
        stored.MonitorOnlyDuringClasses.Should().BeTrue();
        stored.StartWithWindows.Should().BeFalse();
        stored.UpdateCheckEnabled.Should().BeTrue();
        stored.OnboardingCompleted.Should().BeTrue();
        stored.UpdatedAtUtc.Should().Be(Now.AddMinutes(4));
    }

    [Fact]
    public async Task Onboarding_writes_keep_a_single_settings_row()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        var repository = new SqliteAppSettingsRepository(db.ContextFactory);
        var settings = AppSettings.CreateDefault(Now);
        await repository.AddAsync(settings);

        settings.RecordPrivacyConsent(Now.AddMinutes(1));
        await repository.UpdateAsync(settings);
        settings.UpdateStartWithWindows(false, Now.AddMinutes(2));
        await repository.UpdateAsync(settings);

        using var connection = db.OpenConnection();
        Convert.ToInt64(TempDatabase.Scalar(connection, "SELECT COUNT(*) FROM AppSettings;"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Gaze_yawn_settings_session_counters_and_attention_event_metrics_round_trip_in_sqlcipher()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        var settingsRepo = new SqliteAppSettingsRepository(db.ContextFactory);
        var settings = AppSettings.CreateDefault(Now);
        await settingsRepo.AddAsync(settings);

        settings.UpdateGazeAndYawnOptions(
            enableEyeGazeTracking: true,
            enableYawnDetection: true,
            allowNoteTakingDownGaze: true,
            Now.AddMinutes(1));
        settings.SetGazeCalibrationOffset(0.14, -0.06, Now.AddMinutes(2));
        await settingsRepo.UpdateAsync(settings);

        var loadedSettings = await settingsRepo.GetAsync();
        loadedSettings.Should().NotBeNull();
        loadedSettings!.AllowNoteTakingDownGaze.Should().BeTrue();
        loadedSettings.GazeCalibrationOffsetX.Should().BeApproximately(0.14, 1e-5);
        loadedSettings.GazeCalibrationOffsetY.Should().BeApproximately(-0.06, 1e-5);

        var sessionRepo = new SqliteStudySessionRepository(db.ContextFactory);
        var session = StudySession.Start(Now, new DateOnly(2026, 10, 29), Domain.Enums.SessionTrigger.Manual, monitoringEnabled: true);
        await sessionRepo.AddAsync(session);

        (await sessionRepo.IncrementYawnCountAsync(session.Id, Now.AddMinutes(3), count: 3)).Should().BeTrue();
        (await sessionRepo.AddGazeDistractedSecondsAsync(session.Id, seconds: 45, Now.AddMinutes(4))).Should().BeTrue();
        (await sessionRepo.AddAttentionSecondsAsync(session.Id, Domain.Attention.AttentionState.Drowsy, 25, 0.9, Now.AddMinutes(5))).Should().BeTrue();

        var daily = await sessionRepo.GetDailySummaryAsync(new DateOnly(2026, 10, 29));
        daily.Should().NotBeNull();
        daily!.YawnCount.Should().Be(3);
        daily.GazeDistractedSeconds.Should().Be(45);
        daily.DrowsySeconds.Should().Be(25);

        var eventRepo = new SqliteAttentionEventRepository(db.ContextFactory);
        var evt = AttentionEvent.Open(
            session.Id,
            Domain.Attention.AttentionState.Drowsy,
            Now.AddMinutes(5),
            confidence: 0.91,
            reasonCode: Domain.Attention.AttentionReasons.FrequentYawning,
            meanEar: 0.16,
            peakMar: 0.74,
            gazeOffsetRatio: 0.12);
        await eventRepo.AddAsync(evt);

        var events = await eventRepo.ListForReportAsync([session.Id], 10);
        events.Should().ContainSingle();
        events[0].ReasonCode.Should().Be(Domain.Attention.AttentionReasons.FrequentYawning);
        events[0].MeanEar.Should().BeApproximately(0.16, 1e-5);
        events[0].PeakMar.Should().BeApproximately(0.74, 1e-5);
        events[0].GazeOffsetRatio.Should().BeApproximately(0.12, 1e-5);
    }
}
