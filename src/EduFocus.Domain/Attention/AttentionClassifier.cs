namespace EduFocus.Domain.Attention;

public sealed record AttentionClassification(RawAttentionState State, float Confidence, string Reason);

public static class AttentionClassifier
{
    public static AttentionClassification Classify(
        FaceObservation observation,
        double luminance,
        AttentionThresholds thresholds) =>
        Classify(observation, luminance, thresholds, temporal: null);

    public static AttentionClassification Classify(
        FaceObservation observation,
        double luminance,
        AttentionThresholds thresholds,
        TemporalAttentionSnapshot? temporal)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(thresholds);

        if (!observation.CameraAvailable)
            return new AttentionClassification(RawAttentionState.CameraUnavailable, 0, AttentionReasons.CameraUnavailable);

        if (!observation.FacePresent)
        {
            if (luminance < thresholds.LowLightLuminance)
                return new AttentionClassification(RawAttentionState.LowLight, 0.1f, AttentionReasons.NoFaceLowLight);

            return new AttentionClassification(RawAttentionState.Absent, 0.5f, AttentionReasons.NoFace);
        }

        if (TryClassifyDrowsiness(observation, thresholds, temporal) is { } drowsyClassification)
            return drowsyClassification;

        if (thresholds.EnableEyeGazeTracking
            && observation.GazeReliable
            && observation.GazeHorizontalRatio.HasValue
            && observation.GazeVerticalRatio.HasValue)
        {
            return ClassifyWithGazeFusion(observation, thresholds);
        }

        return ClassifyHeadPoseOnly(observation, thresholds);
    }

    private static AttentionClassification? TryClassifyDrowsiness(
        FaceObservation observation,
        AttentionThresholds thresholds,
        TemporalAttentionSnapshot? temporal)
    {
        if (temporal is not null)
        {
            if (temporal.IsSustainedEyeClosure)
            {
                return new AttentionClassification(
                    RawAttentionState.Drowsy,
                    observation.Confidence,
                    AttentionReasons.EyesClosedSustained);
            }

            if (temporal.Perclos60 is { } perclos60 && perclos60 >= thresholds.PerclosDrowsyRatio)
            {
                return new AttentionClassification(
                    RawAttentionState.Drowsy,
                    observation.Confidence,
                    AttentionReasons.PerclosHigh);
            }

            if (thresholds.EnableYawnDetection && (
                temporal.YawnCount10m >= thresholds.FrequentYawnCountPer10Min
                || (temporal.YawnCount5m >= 1 && temporal.Perclos60 is { } combinedP60 && combinedP60 >= thresholds.CombinedYawnPerclosRatio)))
            {
                return new AttentionClassification(
                    RawAttentionState.Drowsy,
                    observation.Confidence,
                    AttentionReasons.FrequentYawning);
            }

            // When EAR is absent on the observation, honour legacy explicit EyesClosed flag.
            if (observation.EyeAspectRatio is null && observation.EyesClosed == true)
            {
                return new AttentionClassification(
                    RawAttentionState.Drowsy,
                    observation.Confidence,
                    AttentionReasons.EyesClosed);
            }

            return null;
        }

        // Legacy/single-frame path: Eye closure is only available when the model supplies
        // an EAR-derived signal; a null value means "unknown, do not guess".
        if (observation.EyesClosed == true)
        {
            return new AttentionClassification(
                RawAttentionState.Drowsy,
                observation.Confidence,
                AttentionReasons.EyesClosed);
        }

        return null;
    }

    private static AttentionClassification ClassifyWithGazeFusion(
        FaceObservation observation,
        AttentionThresholds thresholds)
    {
        var signedYaw = observation.SignedHeadYawRatio ?? observation.HeadYawRatio;
        var signedPitch = observation.SignedHeadPitchRatio ?? observation.HeadPitchRatio;
        var gazeX = observation.GazeHorizontalRatio!.Value - thresholds.GazeCalibrationOffsetX;
        var gazeY = observation.GazeVerticalRatio!.Value - thresholds.GazeCalibrationOffsetY;

        var combinedHorizontal = Math.Abs(signedYaw + thresholds.GazeHorizontalWeight * gazeX);
        var combinedVertical = signedPitch + thresholds.GazeVerticalWeight * gazeY;

        if (combinedHorizontal > thresholds.GazeHorizontalThreshold)
        {
            return new AttentionClassification(
                RawAttentionState.Distracted,
                observation.Confidence,
                AttentionReasons.GazeOffScreenHorizontal);
        }

        if (!thresholds.AllowNoteTakingDownGaze && combinedVertical > thresholds.GazeDownPhoneThreshold)
        {
            return new AttentionClassification(
                RawAttentionState.Distracted,
                observation.Confidence,
                AttentionReasons.GazeDownOffScreen);
        }

        var calibratedAbsYaw = Math.Abs(signedYaw - (thresholds.GazeHorizontalWeight * thresholds.GazeCalibrationOffsetX));
        var calibratedAbsVertical = Math.Abs(combinedVertical);
        var pitchWithinBounds = calibratedAbsVertical <= thresholds.PitchRatio
            || (thresholds.AllowNoteTakingDownGaze
                && combinedVertical >= 0
                && combinedVertical <= thresholds.GazeDownPhoneThreshold + 0.25);

        if (calibratedAbsYaw > thresholds.YawRatio
            && combinedHorizontal <= thresholds.GazeCompensatedFrontalThreshold
            && pitchWithinBounds)
        {
            return new AttentionClassification(
                RawAttentionState.Focused,
                observation.Confidence,
                AttentionReasons.GazeCompensatedFrontal);
        }

        if (calibratedAbsYaw <= thresholds.YawRatio && pitchWithinBounds)
        {
            return new AttentionClassification(
                RawAttentionState.Focused,
                observation.Confidence,
                AttentionReasons.Frontal);
        }

        return new AttentionClassification(
            RawAttentionState.Distracted,
            observation.Confidence,
            AttentionReasons.OffScreen);
    }

    private static AttentionClassification ClassifyHeadPoseOnly(
        FaceObservation observation,
        AttentionThresholds thresholds)
    {
        var effectiveSignedPitch = observation.SignedHeadPitchRatio.HasValue
            ? observation.SignedHeadPitchRatio.Value - (thresholds.GazeVerticalWeight * thresholds.GazeCalibrationOffsetY)
            : (double?)null;

        var effectiveYaw = observation.SignedHeadYawRatio.HasValue
            ? Math.Abs(observation.SignedHeadYawRatio.Value - (thresholds.GazeHorizontalWeight * thresholds.GazeCalibrationOffsetX))
            : observation.HeadYawRatio;

        var effectivePitch = effectiveSignedPitch.HasValue
            ? Math.Abs(effectiveSignedPitch.Value)
            : observation.HeadPitchRatio;

        var pitchAllowed = effectivePitch <= thresholds.PitchRatio
            || (thresholds.AllowNoteTakingDownGaze
                && (effectiveSignedPitch is null or >= 0)
                && effectivePitch <= thresholds.GazeDownPhoneThreshold + 0.15);

        var frontal = observation.LandmarksAvailable
            ? effectiveYaw <= thresholds.YawRatio && pitchAllowed
            : effectiveYaw <= thresholds.NoLandmarkYawRatio &&
              effectivePitch <= thresholds.NoLandmarkPitchRatio;

        return frontal
            ? new AttentionClassification(RawAttentionState.Focused, observation.Confidence, AttentionReasons.Frontal)
            : new AttentionClassification(RawAttentionState.Distracted, observation.Confidence, AttentionReasons.OffScreen);
    }
}
