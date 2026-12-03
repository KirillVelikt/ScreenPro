using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
namespace ScreenPro.Services;

public sealed class RecorderService : IDisposable
{
    private Process? _process;
    public bool IsRecording => _process is { HasExited: false };
    public DateTime StartedAt { get; private set; }

    public IReadOnlyList<string> GetAudioDevices()
    {
        var ffmpeg = FindFfmpeg() ?? throw new FileNotFoundException("Не найден ffmpeg.exe. Сначала выполните Setup-FFmpeg.ps1.");
        var start = new ProcessStartInfo
        {
            FileName = ffmpeg,
            WorkingDirectory = Path.GetDirectoryName(ffmpeg) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var arg in new[] { "-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy" })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Не удалось запустить FFmpeg.");
        var output = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return Regex.Matches(output, "\"([^\"]+)\"\\s+\\(audio\\)")
            .Select(m => m.Groups[1].Value.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task StartAsync(string outputPath, int fps, string quality, string? microphone, CancellationToken cancellationToken = default)
    {
        if (IsRecording) throw new InvalidOperationException("Запись уже выполняется.");
        var ffmpeg = FindFfmpeg() ?? throw new FileNotFoundException("FFmpeg не найден. Поместите ffmpeg.exe рядом с ScreenPro.exe или добавьте его в PATH.");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var args = new List<string> { "-hide_banner", "-y", "-f", "gdigrab", "-framerate", Math.Clamp(fps, 10, 60).ToString(CultureInfo.InvariantCulture), "-draw_mouse", "1", "-i", "desktop" };
        if (!string.IsNullOrWhiteSpace(microphone)) args.AddRange(["-f", "dshow", "-i", $"audio={microphone}"]);
        args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p", "-crf", quality switch { "Высокое" => "18", "Низкое" => "28", _ => "23" }]);
        if (!string.IsNullOrWhiteSpace(microphone)) args.AddRange(["-c:a", "aac", "-b:a", "160k"]);
        args.AddRange(["-movflags", "+faststart", outputPath]);
        var start = new ProcessStartInfo { FileName = ffmpeg, WorkingDirectory = Path.GetDirectoryName(ffmpeg) ?? AppContext.BaseDirectory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        _process = new Process { StartInfo = start, EnableRaisingEvents = true };
        if (!_process.Start()) throw new InvalidOperationException("Не удалось запустить FFmpeg.");
        StartedAt = DateTime.Now;
        _ = _process.StandardError.ReadToEndAsync();
        _ = _process.StandardOutput.ReadToEndAsync();
        await Task.Delay(350, cancellationToken);
        if (_process.HasExited)
        {
            var code = _process.ExitCode; _process.Dispose(); _process = null;
            throw new InvalidOperationException($"FFmpeg завершился сразу с кодом {code}. Проверьте FFmpeg и имя микрофона.");
        }
    }

    public async Task StopAsync()
    {
        if (_process is null) return;
        var process = _process; _process = null;
        if (!process.HasExited)
        {
            try { await process.StandardInput.WriteLineAsync("q"); } catch { }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
        process.Dispose();
    }

    private static string? FindFfmpeg()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(local)) return local;
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim(), "ffmpeg.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
    public void Dispose()
    {
        if (_process is { HasExited: false }) { try { _process.Kill(entireProcessTree: true); } catch { } }
        _process?.Dispose(); _process = null;
    }
}
