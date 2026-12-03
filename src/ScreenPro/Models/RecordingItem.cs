namespace ScreenPro.Models;
public sealed class RecordingItem
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public DateTime Created { get; init; }
    public string SizeText { get; init; } = "";
}
