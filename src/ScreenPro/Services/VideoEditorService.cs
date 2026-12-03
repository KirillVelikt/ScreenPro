using System.Diagnostics;
using System.Globalization;
using System.IO;
using ScreenPro.Models;

namespace ScreenPro.Services;

public sealed class VideoEditorService
{
    private static string? FindTool(string name)
    {
        var local = Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(local)) return local;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), name);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public double GetDurationSeconds(string file)
    {
        var probe = FindTool("ffprobe.exe") ?? throw new FileNotFoundException("Не найден ffprobe.exe. Поместите ffmpeg.exe и ffprobe.exe рядом с ScreenPro.exe.");
        var psi = new ProcessStartInfo { FileName = probe, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-v", "error", "-show_entries", "format=duration", "-of", "default=noprint_wrappers=1:nokey=1", file }) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить ffprobe.");
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 || !double.TryParse(output.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var duration) || duration <= 0)
            throw new InvalidOperationException("Не удалось определить длительность файла " + Path.GetFileName(file) + ". " + error);
        return duration;
    }

    private bool HasAudio(string file)
    {
        var probe = FindTool("ffprobe.exe") ?? throw new FileNotFoundException("Не найден ffprobe.exe. Поместите ffmpeg.exe и ffprobe.exe рядом с ScreenPro.exe.");
        var psi = new ProcessStartInfo { FileName = probe, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=codec_type", "-of", "csv=p=0", file }) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить ffprobe.");
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 && !string.IsNullOrWhiteSpace(output);
    }

    public async Task ExportAsync(
        IReadOnlyList<EditorClip> clips, string? musicFile, double musicVolume,
        string? voiceFile, double voiceVolume, string titleText, double titleDuration, int width, int height, int fps,
        string quality, string outputPath, CancellationToken cancellationToken = default)
    {
        if (clips.Count == 0) throw new InvalidOperationException("Добавьте хотя бы один видеоклип на временную шкалу.");
        if (clips.Any(c => !File.Exists(c.FullPath))) throw new FileNotFoundException("Один из исходных видеофайлов не найден.");
        if (!string.IsNullOrWhiteSpace(musicFile) && !File.Exists(musicFile)) throw new FileNotFoundException("Файл музыкальной дорожки не найден.");
        if (!string.IsNullOrWhiteSpace(voiceFile) && !File.Exists(voiceFile)) throw new FileNotFoundException("Файл озвучки не найден.");
        var ffmpeg = FindTool("ffmpeg.exe") ?? throw new FileNotFoundException("Не найден ffmpeg.exe. Поместите ffmpeg.exe и ffprobe.exe рядом с ScreenPro.exe или добавьте их в PATH.");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? AppContext.BaseDirectory);

        var audioFlags = clips.Select(c => HasAudio(c.FullPath)).ToArray();
        var durations = new double[clips.Count];
        var silenceInputs = new int?[clips.Count];
        var psi = new ProcessStartInfo { FileName = ffmpeg, WorkingDirectory = Path.GetDirectoryName(ffmpeg) ?? AppContext.BaseDirectory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        psi.ArgumentList.Add("-hide_banner"); psi.ArgumentList.Add("-y");
        for (var i = 0; i < clips.Count; i++) { psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(clips[i].FullPath); }

        var nextInput = clips.Count;
        for (var i = 0; i < clips.Count; i++)
        {
            var clip = clips[i];
            var end = clip.TrimEnd > 0 ? Math.Min(clip.TrimEnd, clip.DurationSeconds) : clip.DurationSeconds;
            if (end <= clip.TrimStart) throw new InvalidOperationException($"Для клипа «{clip.Name}» конец должен быть больше начала.");
            durations[i] = end - clip.TrimStart;
            if (!audioFlags[i])
            {
                silenceInputs[i] = nextInput++;
                psi.ArgumentList.Add("-f"); psi.ArgumentList.Add("lavfi");
                psi.ArgumentList.Add("-t"); psi.ArgumentList.Add(F(durations[i]));
                psi.ArgumentList.Add("-i"); psi.ArgumentList.Add("anullsrc=channel_layout=stereo:sample_rate=48000");
            }
        }

        var musicInput = -1;
        if (!string.IsNullOrWhiteSpace(musicFile) && musicVolume > 0.001)
        {
            if (!HasAudio(musicFile)) throw new InvalidOperationException("В музыкальном файле не найдена аудиодорожка.");
            musicInput = nextInput++;
            psi.ArgumentList.Add("-stream_loop"); psi.ArgumentList.Add("-1");
            psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(musicFile);
        }
        var voiceInput = -1;
        if (!string.IsNullOrWhiteSpace(voiceFile) && voiceVolume > 0.001)
        {
            if (!HasAudio(voiceFile)) throw new InvalidOperationException("В файле озвучки не найдена аудиодорожка.");
            voiceInput = nextInput;
            psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(voiceFile);
        }

        var graph = new List<string>();
        for (var i = 0; i < clips.Count; i++)
        {
            var start = F(clips[i].TrimStart);
            var end = F(clips[i].TrimEnd > 0 ? Math.Min(clips[i].TrimEnd, clips[i].DurationSeconds) : clips[i].DurationSeconds);
            graph.Add($"[{i}:v:0]trim=start={start}:end={end},setpts=PTS-STARTPTS,scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps={fps},format=yuv420p[v{i}]");
            var audioInput = audioFlags[i] ? i : silenceInputs[i]!.Value;
            if (audioFlags[i])
                graph.Add($"[{audioInput}:a:0]atrim=start={start}:end={end},asetpts=PTS-STARTPTS,aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo[a{i}]");
            else
                graph.Add($"[{audioInput}:a:0]atrim=duration={F(durations[i])},asetpts=PTS-STARTPTS,aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo[a{i}]");
        }

        var concat = string.Concat(Enumerable.Range(0, clips.Count).Select(i => $"[v{i}][a{i}]"));
        graph.Add($"{concat}concat=n={clips.Count}:v=1:a=1[vcat][acat]");
        var videoLabel = "vcat";
        if (!string.IsNullOrWhiteSpace(titleText))
        {
            var safeTitle = EscapeDrawText(titleText.Trim());
            graph.Add($"[vcat]drawtext=fontfile='C\\:/Windows/Fonts/arial.ttf':text='{safeTitle}':fontsize=48:fontcolor=white:borderw=3:bordercolor=black:box=1:boxcolor=black@0.35:boxborderw=18:x=(w-text_w)/2:y=h*0.82:enable='between(t,0,{F(Math.Max(0.5, titleDuration))})'[vout]");
            videoLabel = "vout";
        }

        var audioLabel = "acat";
        var mixInputs = new List<string> { "[acat]" };
        if (musicInput >= 0)
        {
            graph.Add($"[{musicInput}:a:0]volume={F(Math.Clamp(musicVolume, 0, 1))},aresample=48000[music]");
            mixInputs.Add("[music]");
        }
        if (voiceInput >= 0)
        {
            graph.Add($"[{voiceInput}:a:0]volume={F(Math.Clamp(voiceVolume, 0, 1))},aresample=48000[voice]");
            mixInputs.Add("[voice]");
        }
        if (mixInputs.Count > 1)
        {
            graph.Add($"{string.Concat(mixInputs)}amix=inputs={mixInputs.Count}:duration=first:dropout_transition=2:normalize=0[aout]");
            audioLabel = "aout";
        }

        psi.ArgumentList.Add("-filter_complex"); psi.ArgumentList.Add(string.Join(";", graph));
        psi.ArgumentList.Add("-map"); psi.ArgumentList.Add($"[{videoLabel}]");
        psi.ArgumentList.Add("-map"); psi.ArgumentList.Add($"[{audioLabel}]");
        psi.ArgumentList.Add("-c:v"); psi.ArgumentList.Add("libx264");
        psi.ArgumentList.Add("-preset"); psi.ArgumentList.Add("veryfast");
        psi.ArgumentList.Add("-crf"); psi.ArgumentList.Add(quality switch { "Высокое" => "18", "Низкое" => "28", _ => "23" });
        psi.ArgumentList.Add("-pix_fmt"); psi.ArgumentList.Add("yuv420p");
        psi.ArgumentList.Add("-c:a"); psi.ArgumentList.Add("aac");
        psi.ArgumentList.Add("-b:a"); psi.ArgumentList.Add("192k");
        psi.ArgumentList.Add("-movflags"); psi.ArgumentList.Add("+faststart");
        psi.ArgumentList.Add(outputPath);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить FFmpeg.");
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        try { await process.WaitForExitAsync(cancellationToken); }
        catch (OperationCanceledException) { try { process.Kill(entireProcessTree: true); } catch { } throw; }
        var error = await errorTask;
        _ = await outputTask;
        if (process.ExitCode != 0) throw new InvalidOperationException("FFmpeg не смог выполнить монтаж. Проверьте кодеки и исходные файлы. " + error);
    }

    private static string F(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string EscapeDrawText(string value) => value
        .Replace("\\", "\\\\").Replace(":", "\\:").Replace("'", "\\'")
        .Replace("%", "\\%").Replace(",", "\\,").Replace("[", "\\[")
        .Replace("]", "\\]").Replace(";", "\\;");
}
