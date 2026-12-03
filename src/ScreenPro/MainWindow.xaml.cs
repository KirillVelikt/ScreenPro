using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenPro.Models;
using ScreenPro.Services;

namespace ScreenPro;

public partial class MainWindow : Window
{
    private readonly RecorderService _recorder = new();
    private readonly VideoEditorService _editor = new();
    private readonly ObservableCollection<EditorClip> _timeline = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private AppSettings _settings = SettingsService.Load();
    private string? _currentOutput;
    private string? _musicPath;
    private string? _voicePath;
    private double _previewStartSeconds;

    public MainWindow()
    {
        InitializeComponent();
        Directory.CreateDirectory(_settings.OutputFolder);
        FolderText.Text = _settings.OutputFolder;
        SettingsFolderText.Text = _settings.OutputFolder;
        MicrophoneText.Text = _settings.Microphone;
        SettingsMicText.Text = _settings.Microphone;
        FpsCombo.SelectedIndex = _settings.Fps switch { 24 => 0, 60 => 2, _ => 1 };
        QualityCombo.SelectedIndex = _settings.Quality switch { "Низкое" => 0, "Высокое" => 2, _ => 1 };
        TimelineGrid.ItemsSource = _timeline;
        _timer.Tick += (_, _) => TimerText.Text = (DateTime.Now - _recorder.StartedAt).ToString(@"hh\:mm\:ss");
        RefreshLibrary();
    }

    private void Navigate(Grid page, string title, string subtitle)
    {
        RecordPage.Visibility = Visibility.Collapsed;
        LibraryPage.Visibility = Visibility.Collapsed;
        EditorPage.Visibility = Visibility.Collapsed;
        SettingsPage.Visibility = Visibility.Collapsed;
        page.Visibility = Visibility.Visible;
        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;

        SetNavState(NavRecord, page == RecordPage);
        SetNavState(NavLibrary, page == LibraryPage);
        SetNavState(NavEditor, page == EditorPage);
        SetNavState(NavSettings, page == SettingsPage);
        if (page == LibraryPage) RefreshLibrary();
        if (page == SettingsPage) SyncSettingsFields();
        if (page == EditorPage) RefreshEditorStatus();
    }

    private void SetNavState(System.Windows.Controls.Button button, bool active)
    {
        button.Background = active ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 242, 255)) : System.Windows.Media.Brushes.Transparent;
        button.BorderBrush = active ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 242, 255)) : System.Windows.Media.Brushes.Transparent;
        button.Foreground = active ? (System.Windows.Media.Brush)FindResource("AccentBrush") : (System.Windows.Media.Brush)FindResource("TextBrush");
    }

    private void NavRecord_Click(object sender, RoutedEventArgs e) => Navigate(RecordPage, "Запись экрана", "Записывайте рабочий стол, приложения и обучающие материалы");
    private void NavLibrary_Click(object sender, RoutedEventArgs e) => Navigate(LibraryPage, "Мои записи", "Все сохранённые видео в одном месте");
    private void NavEditor_Click(object sender, RoutedEventArgs e) => Navigate(EditorPage, "Видеомонтаж", "Монтаж клипов, обрезка, музыка и экспорт в MP4");
    private void NavSettings_Click(object sender, RoutedEventArgs e) => Navigate(SettingsPage, "Настройки", "Управление папками и аудиоустройствами");

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SaveSettingsFromFields();
            Directory.CreateDirectory(_settings.OutputFolder);
            _currentOutput = Path.Combine(_settings.OutputFolder, $"ScreenPro_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
            StartButton.IsEnabled = false;
            await _recorder.StartAsync(_currentOutput, _settings.Fps, _settings.Quality, _settings.Microphone);
            _timer.Start();
            StopButton.IsEnabled = true;
            RecordingDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(230, 64, 75));
            CaptureStatus.Text = "ИДЁТ ЗАПИСЬ";
            CaptureStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 55, 70));
            StartButton.Content = "●  Запись идёт";
        }
        catch (Exception ex)
        {
            StartButton.IsEnabled = true;
            System.Windows.MessageBox.Show(ex.Message, "Не удалось начать запись", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            StopButton.IsEnabled = false;
            await _recorder.StopAsync();
            _timer.Stop();
            StartButton.IsEnabled = true;
            StartButton.Content = "●  Начать запись";
            RecordingDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(184, 192, 206));
            CaptureStatus.Text = "СОХРАНЕНО";
            CaptureStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(33, 133, 86));
            TimerText.Text = "00:00:00";
            RefreshLibrary();
            if (_currentOutput is not null && File.Exists(_currentOutput))
                System.Windows.MessageBox.Show($"Видео сохранено:\n{_currentOutput}", "ScreenPro", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StopButton.IsEnabled = true;
            System.Windows.MessageBox.Show(ex.Message, "Ошибка остановки записи", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            SelectedPath = _settings.OutputFolder,
            Description = "Выберите папку для записей ScreenPro"
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _settings.OutputFolder = dialog.SelectedPath;
            FolderText.Text = dialog.SelectedPath;
            SettingsFolderText.Text = dialog.SelectedPath;
        }
    }

    private void DetectMicrophone_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var devices = _recorder.GetAudioDevices();
            if (devices.Count == 0)
            {
                System.Windows.MessageBox.Show("FFmpeg не обнаружил аудиоустройств DirectShow. Проверьте подключение микрофона и настройки звука Windows.",
                    "Аудиоустройства", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var picker = new Window
            {
                Title = "Выбор устройства записи",
                Owner = this,
                Width = 520,
                Height = 220,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                Background = System.Windows.Media.Brushes.White
            };
            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock
            {
                Text = "Выберите микрофон или Stereo Mix для записи звука системы:",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 49, 74)),
                Margin = new Thickness(0, 0, 0, 12)
            });
            var combo = new System.Windows.Controls.ComboBox { ItemsSource = devices, SelectedIndex = 0, MinHeight = 34 };
            panel.Children.Add(combo);
            panel.Children.Add(new TextBlock
            {
                Text = "Stereo Mix доступен не на каждом компьютере. Если его нет, можно использовать микрофон.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(123, 135, 156)),
                FontSize = 11,
                Margin = new Thickness(0, 8, 0, 14)
            });
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
            var choose = new System.Windows.Controls.Button { Content = "Использовать устройство", Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(49, 94, 251)), Foreground = System.Windows.Media.Brushes.White, BorderBrush = System.Windows.Media.Brushes.Transparent };
            var cancel = new System.Windows.Controls.Button { Content = "Отмена", Margin = new Thickness(8, 0, 0, 0) };
            choose.Click += (_, _) =>
            {
                if (combo.SelectedItem is string selected)
                {
                    MicrophoneText.Text = selected;
                    SettingsMicText.Text = selected;
                    _settings.Microphone = selected;
                    SettingsService.Save(_settings);
                }
                picker.DialogResult = true;
                picker.Close();
            };
            cancel.Click += (_, _) => { picker.DialogResult = false; picker.Close(); };
            actions.Children.Add(choose);
            actions.Children.Add(cancel);
            panel.Children.Add(actions);
            picker.Content = panel;
            picker.ShowDialog();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "Не удалось получить список устройств", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsFromFields();
        SettingsService.Save(_settings);
        SettingsStatus.Text = "Настройки сохранены.";
    }

    private void SaveSettingsFromFields()
    {
        var fpsText = (FpsCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "30 FPS";
        _settings.Fps = int.TryParse(fpsText.Split(' ')[0], out var fps) ? fps : 30;
        _settings.Quality = (QualityCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Стандартное";
        _settings.Microphone = SettingsPage.Visibility == Visibility.Visible
            ? SettingsMicText.Text.Trim()
            : MicrophoneText.Text.Trim();
        var folder = SettingsPage.Visibility == Visibility.Visible ? SettingsFolderText.Text : FolderText.Text;
        if (!string.IsNullOrWhiteSpace(folder)) _settings.OutputFolder = folder;
        SettingsService.Save(_settings);
    }

    private void SyncSettingsFields()
    {
        SettingsFolderText.Text = _settings.OutputFolder;
        SettingsMicText.Text = _settings.Microphone;
    }

    private void RefreshLibrary()
    {
        if (!Directory.Exists(_settings.OutputFolder)) return;
        var items = Directory.EnumerateFiles(_settings.OutputFolder, "*.mp4")
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.CreationTime)
            .Select(f => new RecordingItem
            {
                Name = f.Name, FullPath = f.FullName,
                Created = f.CreationTime, SizeText = FormatSize(f.Length)
            }).ToList();
        RecordingsList.ItemsSource = items;
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.00} GB" : $"{bytes / (1024d * 1024):0.0} MB";

    private void RefreshLibrary_Click(object sender, RoutedEventArgs e) => RefreshLibrary();

    private void AddClips_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Видеофайлы (*.mp4;*.mov;*.mkv;*.avi;*.webm)|*.mp4;*.mov;*.mkv;*.avi;*.webm|Все файлы (*.*)|*.*",
            Multiselect = true,
            Title = "Добавить видео на временную шкалу"
        };
        if (dialog.ShowDialog() != true) return;

        foreach (var file in dialog.FileNames)
        {
            if (_timeline.Any(c => string.Equals(c.FullPath, file, StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                var info = new FileInfo(file);
                var duration = _editor.GetDurationSeconds(file);
                _timeline.Add(new EditorClip
                {
                    Index = _timeline.Count + 1,
                    Name = info.Name,
                    FullPath = info.FullName,
                    DurationSeconds = duration,
                    TrimStart = 0,
                    TrimEnd = duration,
                    SizeText = FormatSize(info.Length)
                });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Не удалось добавить файл «{Path.GetFileName(file)}».\n{ex.Message}",
                    "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        RefreshEditorStatus();
        if (_timeline.Count > 0) TimelineGrid.SelectedIndex = 0;
    }

    private void AddMusic_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Аудиофайлы (*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg)|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg|Все файлы (*.*)|*.*",
            Title = "Выберите музыку или фоновый звук"
        };
        if (dialog.ShowDialog() == true)
        {
            _musicPath = dialog.FileName;
            MusicPathText.Text = _musicPath;
            RefreshEditorStatus();
        }
    }

    private void AddVoice_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Аудиофайлы (*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg)|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg|Все файлы (*.*)|*.*",
            Title = "Выберите файл озвучки или дикторский голос"
        };
        if (dialog.ShowDialog() == true)
        {
            _voicePath = dialog.FileName;
            VoicePathText.Text = _voicePath;
            RefreshEditorStatus();
        }
    }

    private void ClearVoice_Click(object sender, RoutedEventArgs e)
    {
        _voicePath = null;
        VoicePathText.Text = "Озвучка не добавлена";
        RefreshEditorStatus();
    }

    private void ClearMusic_Click(object sender, RoutedEventArgs e)
    {
        _musicPath = null;
        MusicPathText.Text = "Музыка не добавлена";
        RefreshEditorStatus();
    }

    private void RemoveClip_Click(object sender, RoutedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not EditorClip clip) return;
        var index = _timeline.IndexOf(clip);
        _timeline.Remove(clip);
        ReindexClips();
        if (_timeline.Count > 0) TimelineGrid.SelectedIndex = Math.Min(index, _timeline.Count - 1);
        else ClearSelectedClip();
        RefreshEditorStatus();
    }

    private void MoveClipUp_Click(object sender, RoutedEventArgs e) => MoveSelectedClip(-1);
    private void MoveClipDown_Click(object sender, RoutedEventArgs e) => MoveSelectedClip(1);

    private void MoveSelectedClip(int offset)
    {
        if (TimelineGrid.SelectedItem is not EditorClip clip) return;
        var index = _timeline.IndexOf(clip);
        var target = index + offset;
        if (target < 0 || target >= _timeline.Count) return;
        _timeline.Move(index, target);
        ReindexClips();
        TimelineGrid.SelectedIndex = target;
        RefreshEditorStatus();
    }

    private void ReindexClips()
    {
        for (var i = 0; i < _timeline.Count; i++) _timeline[i].Index = i + 1;
        TimelineGrid.Items.Refresh();
    }

    private void TimelineGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not EditorClip clip)
        {
            ClearSelectedClip();
            return;
        }
        SelectedClipName.Text = clip.Name;
        TrimStartText.Text = clip.TrimStart.ToString("0.###", CultureInfo.InvariantCulture);
        TrimEndText.Text = clip.TrimEnd.ToString("0.###", CultureInfo.InvariantCulture);
        TrimInfo.Text = $"Исходная длительность: {clip.DurationText}. Выбранный фрагмент: {clip.TimelineDurationText}.";
        PreviewInfo.Text = clip.Name;
    }

    private void ClearSelectedClip()
    {
        SelectedClipName.Text = "Клип не выбран";
        TrimStartText.Text = "0";
        TrimEndText.Text = "0";
        TrimInfo.Text = "Добавьте ролики на временную шкалу.";
        PreviewInfo.Text = "Предпросмотр клипа";
        try { PreviewPlayer.Stop(); PreviewPlayer.Source = null; } catch { }
    }

    private void ApplyTrim_Click(object sender, RoutedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not EditorClip clip) return;
        if (!double.TryParse(TrimStartText.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var start) ||
            !double.TryParse(TrimEndText.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var end))
        {
            System.Windows.MessageBox.Show("Укажите начало и конец в секундах, например 2.5 и 18.", "Неверная обрезка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (start < 0 || start >= clip.DurationSeconds || end <= start || end > clip.DurationSeconds)
        {
            System.Windows.MessageBox.Show($"Проверьте границы. Допустимый диапазон: 0–{clip.DurationSeconds:0.###} сек., конец должен быть позже начала.",
                "Неверная обрезка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        clip.TrimStart = start;
        clip.TrimEnd = end;
        TimelineGrid.Items.Refresh();
        TrimInfo.Text = $"Применено. Длительность выбранного фрагмента: {clip.TimelineDurationText}.";
        RefreshEditorStatus();
    }

    private void PreviewSelected_Click(object sender, RoutedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not EditorClip clip) return;
        try
        {
            PreviewPlayer.Stop();
            _previewStartSeconds = clip.TrimStart;
            PreviewPlayer.Source = new Uri(clip.FullPath);
            PreviewInfo.Text = clip.Name;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Не удалось открыть предпросмотр. Возможно, Windows не поддерживает кодек этого файла.\n" + ex.Message,
                "Предпросмотр", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PlayPreview_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (PreviewPlayer.Source is null) PreviewSelected_Click(sender, e);
            else PreviewPlayer.Play();
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Предпросмотр"); }
    }

    private void PreviewPlayer_MediaOpened(object sender, RoutedEventArgs e)
    {
        try
        {
            PreviewPlayer.Position = TimeSpan.FromSeconds(_previewStartSeconds);
            PreviewPlayer.Play();
        }
        catch { }
    }

    private void PausePreview_Click(object sender, RoutedEventArgs e) { try { PreviewPlayer.Pause(); } catch { } }
    private void StopPreview_Click(object sender, RoutedEventArgs e) { try { PreviewPlayer.Stop(); } catch { } }

    private async void ExportJoined_Click(object sender, RoutedEventArgs e)
    {
        if (_timeline.Count == 0)
        {
            System.Windows.MessageBox.Show("Сначала добавьте видеофайлы на временную шкалу.", "ScreenPro", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Видео MP4 (*.mp4)|*.mp4",
            FileName = $"ScreenPro_Montage_{DateTime.Now:yyyyMMdd_HHmmss}.mp4",
            InitialDirectory = _settings.OutputFolder
        };
        if (dialog.ShowDialog() != true) return;

        if (!double.TryParse(TitleDurationText.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var titleDuration))
            titleDuration = 5;

        ExportButton.IsEnabled = false;
        EditorStatus.Text = "Выполняется монтаж и кодирование…";
        try
        {
            await _editor.ExportAsync(
                _timeline.ToList(),
                _musicPath,
                MusicVolumeSlider.Value,
                _voicePath,
                VoiceVolumeSlider.Value,
                TitleTextBox.Text,
                Math.Max(0.5, titleDuration),
                1920, 1080, 30,
                "Стандартное",
                dialog.FileName);
            EditorStatus.Text = "Экспорт завершён успешно";
            System.Windows.MessageBox.Show($"Готовое видео создано:\n{dialog.FileName}", "ScreenPro", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            EditorStatus.Text = "Не удалось завершить экспорт";
            System.Windows.MessageBox.Show(ex.Message, "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { ExportButton.IsEnabled = true; }
    }

    private void RefreshEditorStatus()
    {
        EditorCount.Text = $"Клипов: {_timeline.Count} · Общая длительность: {TimeSpan.FromSeconds(_timeline.Sum(c => c.EffectiveDuration)):hh\\:mm\\:ss}";
    }


    private void SaveProject_Click(object sender, RoutedEventArgs e)
    {
        if (_timeline.Count == 0)
        {
            System.Windows.MessageBox.Show("Добавьте хотя бы один клип перед сохранением проекта.", "ScreenPro");
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Проект ScreenPro (*.screenpro)|*.screenpro",
            DefaultExt = ".screenpro",
            FileName = "Мой проект.screenpro"
        };
        if (dialog.ShowDialog() != true) return;

        var project = new EditorProjectState
        {
            Clips = _timeline.Select(c => new EditorProjectClip
            {
                FullPath = c.FullPath, TrimStart = c.TrimStart, TrimEnd = c.TrimEnd
            }).ToList(),
            MusicPath = _musicPath,
            MusicVolume = MusicVolumeSlider.Value,
            VoicePath = _voicePath,
            VoiceVolume = VoiceVolumeSlider.Value,
            TitleText = TitleTextBox.Text,
            TitleDuration = TitleDurationText.Text
        };
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(project, new JsonSerializerOptions { WriteIndented = true }));
        EditorStatus.Text = "Проект сохранён";
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Проект ScreenPro (*.screenpro)|*.screenpro|Файлы JSON (*.json)|*.json",
            Title = "Открыть проект монтажа"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var project = JsonSerializer.Deserialize<EditorProjectState>(File.ReadAllText(dialog.FileName))
                ?? throw new InvalidDataException("Файл проекта пуст или повреждён.");
            _timeline.Clear();
            foreach (var item in project.Clips)
            {
                if (!File.Exists(item.FullPath)) continue;
                var info = new FileInfo(item.FullPath);
                var duration = _editor.GetDurationSeconds(item.FullPath);
                var start = Math.Clamp(item.TrimStart, 0, Math.Max(0, duration - 0.05));
                var end = item.TrimEnd <= 0 ? duration : Math.Clamp(item.TrimEnd, start + 0.05, duration);
                _timeline.Add(new EditorClip
                {
                    Index = _timeline.Count + 1,
                    Name = info.Name,
                    FullPath = info.FullName,
                    DurationSeconds = duration,
                    TrimStart = start,
                    TrimEnd = end,
                    SizeText = FormatSize(info.Length)
                });
            }
            _musicPath = !string.IsNullOrWhiteSpace(project.MusicPath) && File.Exists(project.MusicPath) ? project.MusicPath : null;
            MusicPathText.Text = _musicPath ?? "Музыка не добавлена";
            MusicVolumeSlider.Value = Math.Clamp(project.MusicVolume, 0, 1);
            _voicePath = !string.IsNullOrWhiteSpace(project.VoicePath) && File.Exists(project.VoicePath) ? project.VoicePath : null;
            VoicePathText.Text = _voicePath ?? "Озвучка не добавлена";
            VoiceVolumeSlider.Value = Math.Clamp(project.VoiceVolume, 0, 2);
            TitleTextBox.Text = project.TitleText ?? "";
            TitleDurationText.Text = string.IsNullOrWhiteSpace(project.TitleDuration) ? "5" : project.TitleDuration;
            TimelineGrid.SelectedIndex = _timeline.Count > 0 ? 0 : -1;
            RefreshEditorStatus();
            EditorStatus.Text = "Проект загружен";
            if (_timeline.Count == 0) System.Windows.MessageBox.Show("В проекте не найдено доступных исходных видеофайлов.", "ScreenPro");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Не удалось открыть проект.\n" + ex.Message, "ScreenPro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private sealed class EditorProjectState
    {
        public List<EditorProjectClip> Clips { get; set; } = new();
        public string? MusicPath { get; set; }
        public double MusicVolume { get; set; } = 0.18;
        public string? VoicePath { get; set; }
        public double VoiceVolume { get; set; } = 1;
        public string TitleText { get; set; } = "";
        public string TitleDuration { get; set; } = "5";
    }

    private sealed class EditorProjectClip
    {
        public string FullPath { get; set; } = "";
        public double TrimStart { get; set; }
        public double TrimEnd { get; set; }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_settings.OutputFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", _settings.OutputFolder) { UseShellExecute = true });
    }

    protected override async void OnClosed(EventArgs e)
    {
        _timer.Stop();
        try { PreviewPlayer.Stop(); } catch { }
        if (_recorder.IsRecording) await _recorder.StopAsync();
        _recorder.Dispose();
        base.OnClosed(e);
    }
}
