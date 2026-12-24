namespace ECDMS.Desktop.Configuration;

/// <summary>خيارات العرض المقروءة من appsettings.json (+ appsettings.Local.json) — قرار D-05.</summary>
public sealed class AppOptions
{
    public const string SectionName = "Application";

public string Name { get; set; } = "ECDMS";

    public string ShortName { get; set; } = "ECDMS";

    public string Organization { get; set; } = string.Empty;

    public string Environment { get; set; } = "طھط·ظˆظٹط±";

    public bool DemoMode { get; set; } = true;

    /// <summary>مسار شعار المنظومة (相対 أو مطلق). فارغ = استخدام الحرف "E" كشعار.</summary>
    public string? LogoPath { get; set; }
}
