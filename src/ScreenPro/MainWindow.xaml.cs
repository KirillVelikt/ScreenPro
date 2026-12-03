using System.Diagnostics;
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
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private AppSettings _settings = SettingsService.Load();
    private string? _currentOutput;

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
        _timer.Tick += (_, _) => TimerText.Text = (DateTime.Now - _recorder.StartedAt).ToString(@"hh\:mm\:ss");
        RefreshLibrary();
    }

    private void Navigate(Grid page, string title, string subtitle)
    {
        RecordPage.Visibility = Visibility.Collapsed; LibraryPage.Visibility = Visibility.Collapsed; SettingsPage.Visibility = Visibility.Collapsed;
        page.Visibility = Visibility.Visible; PageTitle.Text = title; PageSubtitle.Text = subtitle;
        NavRecord.Background = page == RecordPage ? new SolidColorBrush(Color.FromRgb(238,242,255)) : Brushes.Transparent;
        NavLibrary.Background = page == LibraryPage ? new SolidColorBrush(Color.FromRgb(238,242,255)) : Brushes.Transparent;
        NavSettings.Background = page == SettingsPage ? new SolidColorBrush(Color.FromRgb(238,242,255)) : Brushes.Transparent;
        NavRecord.Foreground = page == RecordPage ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("TextBrush");
        NavLibrary.Foreground = page == LibraryPage ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("TextBrush");
        NavSettings.Foreground = page == SettingsPage ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("TextBrush");
        if (page == LibraryPage) RefreshLibrary();
        if (page == SettingsPage) SyncSettingsFields();
    }
    private void NavRecord_Click(object sender, RoutedEventArgs e) => Navigate(RecordPage, "Запись экрана", "Настройте параметры и начните запись рабочего стола");
    private void NavLibrary_Click(object sender, RoutedEventArgs e) => Navigate(LibraryPage, "Мои записи", "Все сохранённые видео в одном месте");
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
            _timer.Start(); StopButton.IsEnabled = true;
            RecordingDot.Fill = new SolidColorBrush(Color.FromRgb(230,64,75));
            CaptureStatus.Text = "ИДЁТ ЗАПИСЬ";
            CaptureStatus.Foreground = new SolidColorBrush(Color.FromRgb(220,55,70));
            StartButton.Content = "●  Запись идёт";
        }
        catch (Exception ex)
        {
            StartButton.IsEnabled = true;
            MessageBox.Show(ex.Message, "Не удалось начать запись", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        StopButton.IsEnabled = false;
        await _recorder.StopAsync();
        _timer.Stop(); StartButton.IsEnabled = true; StartButton.Content = "●  Начать запись";
        RecordingDot.Fill = new SolidColorBrush(Color.FromRgb(184,192,206));
        CaptureStatus.Text = "СОХРАНЕНО"; CaptureStatus.Foreground = new SolidColorBrush(Color.FromRgb(33,133,86));
        TimerText.Text = "00:00:00"; RefreshLibrary();
        if (_currentOutput is not null && File.Exists(_currentOutput))
            MessageBox.Show($"Видео сохранено:\n{_currentOutput}", "ScreenPro", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = _settings.OutputFolder, Description = "Выберите папку для записей ScreenPro" };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _settings.OutputFolder = dialog.SelectedPath; FolderText.Text = dialog.SelectedPath; SettingsFolderText.Text = dialog.SelectedPath;
        }
    }
    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsFromFields(); SettingsService.Save(_settings); SettingsStatus.Text = "Настройки сохранены.";
    }
    private void SaveSettingsFromFields()
    {
        var fpsText = (FpsCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "30 FPS";
        _settings.Fps = int.TryParse(fpsText.Split(' ')[0], out var fps) ? fps : 30;
        _settings.Quality = (QualityCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Стандартное";
        _settings.Microphone = MicrophoneText.Text.Trim();
        if (!string.IsNullOrWhiteSpace(FolderText.Text)) _settings.OutputFolder = FolderText.Text;
        if (SettingsPage.Visibility == Visibility.Visible)
        {
            _settings.Microphone = SettingsMicText.Text.Trim();
            _settings.OutputFolder = SettingsFolderText.Text;
        }
        SettingsService.Save(_settings);
    }
    private void SyncSettingsFields() { SettingsFolderText.Text = _settings.OutputFolder; SettingsMicText.Text = _settings.Microphone; }

    private void RefreshLibrary()
    {
        if (!Directory.Exists(_settings.OutputFolder)) return;
        var items = Directory.EnumerateFiles(_settings.OutputFolder, "*.mp4").Select(p => new FileInfo(p))
            .OrderByDescending(f => f.CreationTime)
            .Select(f => new RecordingItem { Name=f.Name, FullPath=f.FullName, Created=f.CreationTime, SizeText=FormatSize(f.Length) }).ToList();
        RecordingsList.ItemsSource = items;
    }
    private static string FormatSize(long bytes) => bytes >= 1024L*1024*1024 ? $"{bytes/(1024d*1024*1024):0.00} GB" : $"{bytes/(1024d*1024):0.0} MB";
    private void RefreshLibrary_Click(object sender, RoutedEventArgs e) => RefreshLibrary();
    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_settings.OutputFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", _settings.OutputFolder) { UseShellExecute = true });
    }
    protected override async void OnClosed(EventArgs e)
    {
        _timer.Stop(); if (_recorder.IsRecording) await _recorder.StopAsync(); _recorder.Dispose(); base.OnClosed(e);
    }
}
