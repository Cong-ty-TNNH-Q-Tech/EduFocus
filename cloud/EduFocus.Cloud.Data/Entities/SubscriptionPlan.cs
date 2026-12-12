namespace EduFocus.Cloud.Data.Entities;

public sealed class SubscriptionPlan
{
    public string Code { get; set; } = string.Empty;
    public string DisplayNameVi { get; set; } = string.Empty;
    public string DisplayNameEn { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = string.Empty;
    public long PriceVnd { get; set; }
    public string Currency { get; set; } = "VND";
    public int MaxDesktopDevices { get; set; } = 3;
    public int MaxMobileDevices { get; set; } = 3;
    public string EntitlementsJson { get; set; } = "[]";
    public bool IsInstitutional { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}
