namespace ScreenPro.Models;

public sealed class EditorClip
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public string FullPath { get; set; } = "";
    public double DurationSeconds { get; set; }
    public double TrimStart { get; set; }
    public double TrimEnd { get; set; }
    public string DurationText => TimeSpan.FromSeconds(Math.Max(0, DurationSeconds)).ToString(@"hh\:mm\:ss");
    public string TimelineDurationText => TimeSpan.FromSeconds(Math.Max(0, EffectiveDuration)).ToString(@"hh\:mm\:ss");
    public double EffectiveDuration => Math.Max(0, (TrimEnd > 0 ? Math.Min(TrimEnd, DurationSeconds) : DurationSeconds) - TrimStart);
    public string SizeText { get; set; } = "";
}
