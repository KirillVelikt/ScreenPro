using System.Diagnostics;
using System.IO;

namespace ScreenPro.Services;

public sealed class VideoEditorService
{
    private static string? FindFfmpeg()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(local)) return local;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), "ffmpeg.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public async Task JoinAsync(IReadOnlyList<string> files, string outputPath, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0) throw new InvalidOperationException("Добавьте хотя бы один видеофайл.");
        if (files.Any(f => !File.Exists(f))) throw new FileNotFoundException("Один из исходных видеофайлов не найден.");
        var ffmpeg = FindFfmpeg() ?? throw new FileNotFoundException("FFmpeg не найден. Поместите ffmpeg.exe рядом с ScreenPro.exe или добавьте его в PATH.");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var listPath = Path.Combine(Path.GetTempPath(), $"screenpro_concat_{Guid.NewGuid():N}.txt");
        try
        {
            await File.WriteAllLinesAsync(listPath, files.Select(f => "file '" + f.Replace("'", "'\\''") + "'"), cancellationToken);
            var psi = new ProcessStartInfo { FileName = ffmpeg, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var arg in new[] { "-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", listPath, "-c", "copy", "-movflags", "+faststart", outputPath }) psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить FFmpeg.");
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var error = await errorTask;
            if (process.ExitCode != 0) throw new InvalidOperationException("Не удалось объединить видео. Убедитесь, что исходные ролики имеют одинаковые параметры. " + error);
        }
        finally { try { File.Delete(listPath); } catch { } }
    }
}
