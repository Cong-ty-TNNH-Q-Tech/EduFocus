namespace EduFocus.Cloud.Contracts.Billing;

public static class EntitlementCodes
{
    public const string MobileAppAccess = "mobile_app_access";
    public const string RemoteControl = "remote_control";
    public const string AdvancedAttentionAi = "advanced_attention_ai";
    public const string LiveSnapshot = "live_snapshot";
    public const string ExtendedReports = "extended_reports";

    public static readonly IReadOnlyList<string> AllPro =
    [
        MobileAppAccess,
        RemoteControl,
        AdvancedAttentionAi,
        LiveSnapshot,
        ExtendedReports,
    ];

    public static readonly IReadOnlyList<string> SchoolWithoutLiveSnapshot =
    [
        MobileAppAccess,
        RemoteControl,
        AdvancedAttentionAi,
        ExtendedReports,
    ];

    public static bool IsKnown(string? code) =>
        code is MobileAppAccess
            or RemoteControl
            or AdvancedAttentionAi
            or LiveSnapshot
            or ExtendedReports;
}

public static class SubscriptionPlanCodes
{
    public const string TrialFamily = "trial_family";
    public const string ExpiredUnlicensed = "expired_unlicensed";
    public const string B2CFamilyMonthly = "b2c_family_monthly";
    public const string B2CFamilyYearly = "b2c_family_yearly";
    public const string B2BSchoolStandard = "b2b_school_standard";
}
