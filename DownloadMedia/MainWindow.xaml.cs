using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using YoutubeDLSharp;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Globalization;

namespace DownloadMedia;

public class FormatItem
{
    public string DisplayName { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public class ResolutionItem
{
    public string DisplayName { get; set; } = string.Empty;
    public ResolutionFormat Value { get; set; } = new ResolutionFormat();
}

public partial class MainWindow : Window
{
    private readonly YouTubeDownloader _downloader;
    private float _lastProgress = 0;
    private List<ResolutionFormat> _allResolutionFormats = new List<ResolutionFormat>();
    private readonly List<string> _presetResolutions = new List<string> { "max", "1080p", "720p", "480p", "360p", "240p", "144p" };
    private readonly List<string> _availableFormats = new List<string> { "mp4", "webm" };
    private CancellationTokenSource _cts = new CancellationTokenSource();

    public ObservableCollection<UrlItem> UrlItems { get; set; } = new ObservableCollection<UrlItem>();
    private List<ResolutionItem> ResolutionItems { get; set; } = new List<ResolutionItem>();
    private List<FormatItem> FormatItems { get; } = new List<FormatItem>();

    public MainWindow()
    {
        InitializeComponent();
        _downloader = new YouTubeDownloader();
        UrlListView.ItemsSource = UrlItems;
        ResolutionComboBox.ItemsSource = ResolutionItems;
        FormatComboBox.ItemsSource = FormatItems;

        ProgressBar.Minimum = 0;
        ProgressBar.Maximum = 100;
        ProgressBar.Value = 0;

        _downloader.DownloadProgressChanged += Downloader_DownloadProgressChanged;
        _downloader.OnGetVideoDownloadData += UpdateUrlData;
        UrlTextBox.TextChanged += UrlTextBox_TextChanged;

        InitializePresetFormatsAndResolutions();
        DownloadButton.IsEnabled = false;
    }

    private void InitializePresetFormatsAndResolutions()
    {
        FormatItems.Clear();
        FormatItems.AddRange(_availableFormats.Select(f => new FormatItem { DisplayName = f, Value = f }));
        FormatComboBox.ItemsSource = FormatItems;
        FormatComboBox.DisplayMemberPath = "DisplayName";
        FormatComboBox.SelectedValuePath = "Value";
        FormatComboBox.SelectedIndex = 0;
        FormatComboBox.IsEnabled = true;

        UpdateResolutionComboBox(_availableFormats[0]);
    }

    public void UpdateUrlData(object? sender, (BitmapImage? image, UrlItem urlItem) e)
    {
        UrlListView.SelectedItem = e.urlItem;
        UrlPreview.Source = e.image;
        e.urlItem.ItemBackgroundColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#616161"));
    }

    private async void UrlTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string url = UrlTextBox.Text.Trim();
        if (url == "Вставьте URL YouTube..." || !Uri.IsWellFormedUriString(url, UriKind.Absolute))
        {
            StatusText.Text = "Ожидание URL...";
            return;
        }

        StatusText.Text = "Проверка URL...";
        try
        {
            var videoData = await _downloader.CheckVideoAvailabilityAsync(url, _cts.Token);
            if (videoData.Success)
            {
                StatusText.Text = "URL действителен";
            }
            else
            {
                StatusText.Text = "Видео недоступно";
            }
        }
        catch (Exception)
        {
            StatusText.Text = "Ошибка проверки URL";
        }
    }

    private void AddUrlToList_Click(object sender, RoutedEventArgs e)
    {
        if (DownloadButton.IsEnabled == false) DownloadButton.IsEnabled = true;

        if (!string.IsNullOrWhiteSpace(UrlTextBox.Text) && UrlTextBox.Text != "Вставьте URL YouTube...")
        {
            string url = UrlTextBox.Text;
            UrlItems.Add(new UrlItem
            {
                Url = url,
                ItemBackgroundColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2E2E2E")),
                DisplayName = $"{UrlItems.Count + 1}. {UrlTextBox.Text}",
                ItemFontColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0"))
            });
            UrlTextBox.Text = "Вставьте URL YouTube...";
        }
    }

    private void UrlListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (UrlListView.SelectedItem is UrlItem selectedItem)
        {
            FormatComboBox.IsEnabled = true;
            ResolutionComboBox.IsEnabled = true;
            if (selectedItem.ResultDownload == true)
            {
                selectedItem.ItemBackgroundColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#575e57"));
                UrlPreview.Source = selectedItem.Preview;
                ProgressBar.Value = 100;
                ProgressBarText.Text = "100%";
                DownloadSpeedText.Text = "0 Кб/С";
                StatusText.Text = "Готово!";
            }
            else if (selectedItem.ResultDownload == false)
            {
                selectedItem.ItemBackgroundColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#575e57"));
                UrlPreview.Source = selectedItem.Preview;
                ProgressBar.Value = selectedItem.DownloadProgress;
                ProgressBarText.Text = $"{selectedItem.DownloadProgress.ToString("F1")}%";
                StatusText.Text = "Ошибка!";
            }
            else
            {
                ProgressBar.Value = selectedItem.DownloadProgress;
                ProgressBarText.Text = "0%";
                DownloadSpeedText.Text = "0 КБ/С";
                StatusText.Text = "Ожидание...";
            }
        }
        else
        {
            FormatComboBox.IsEnabled = false;
            ResolutionComboBox.IsEnabled = false;
            StatusText.Text = "Ожидание URL...";
        }
    }

    private void UpdateResolutionComboBox(string selectedFormat)
    {
        ResolutionComboBox.ItemsSource = null;
        ResolutionItems.Clear();
        ResolutionItems.AddRange(_presetResolutions
            .Select(r => new ResolutionItem
            {
                DisplayName = r == "max" ? "Максимальное качество" : r,
                Value = new ResolutionFormat { Resolution = r, Extension = selectedFormat }
            }));

        ResolutionComboBox.ItemsSource = ResolutionItems;
        ResolutionComboBox.DisplayMemberPath = "DisplayName";
        ResolutionComboBox.SelectedValuePath = "Value";
        ResolutionComboBox.SelectedIndex = 0;
        ResolutionComboBox.IsEnabled = true;
    }

    private void Downloader_DownloadProgressChanged(object? sender, (float Progress, DownloadState State,
        UrlItem urlItem, string DownloadSpeed, string? TotalDownloadSize) e)
    {
        if (e.urlItem == UrlListView.SelectedItem)
        {
            Dispatcher.Invoke(() =>
            {
                if (!string.IsNullOrEmpty(e.DownloadSpeed))
                {
                    var speed = ExtractNumberAndUnitFromString(e.DownloadSpeed);
                    DownloadSpeedText.Text = MathF.Round(speed.Number, 2).ToString() + " " + speed.Unit;
                }

                if (e.Progress >= e.urlItem.DownloadProgress && e.State == DownloadState.Downloading)
                {
                    e.urlItem.DownloadProgress = e.Progress;
                    ProgressBar.Value = e.Progress;
                    ProgressBarText.Text = $"{e.Progress.ToString("F1")}%";
                }
                StatusText.Text = e.State switch
                {
                    DownloadState.PreProcessing => "Подготовка...",
                    DownloadState.Downloading => "Загрузка...",
                    DownloadState.PostProcessing => "Объединение файлов...",
                    DownloadState.None => "Инициализация...",
                    DownloadState.Error => "Ошибка!",
                    _ => $"Неизвестный этап ({e.State})"
                };
            });
        }
    }


    public (float Number, string Unit) ExtractNumberAndUnitFromString(string input)
    {
        if (string.IsNullOrEmpty(input))
            return (0, "");

        var match = Regex.Match(input, @"^(\d+(\.\d+)?)\s*(MiB|KiB|GiB|MB|KB|GB|bytes)", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            float number = float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            string unit = match.Groups[3].Value;
            return (number, unit);
        }
        return (0, "");
    }

    private async void DownloadButton_Click(object sender, RoutedEventArgs e)
    {
        var InitialDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DownloadMedia");
        if (!Directory.Exists(InitialDirectory))
        {
            Directory.CreateDirectory(InitialDirectory);
        }

        try
        {
            //_lastProgress = 0;
            //ProgressBar.Value = 0;
            //ProgressBar.Visibility = Visibility.Visible;
            StatusText.Text = "Подготовка...";
            DownloadButton.IsEnabled = false;
            FormatComboBox.IsEnabled = false;
            ResolutionComboBox.IsEnabled = false;

            var selectedResolutionFormat = ((ResolutionItem)ResolutionComboBox.SelectedItem).Value;
            string resolution = selectedResolutionFormat.Resolution;
            string extension = selectedResolutionFormat.Extension;

            await foreach (var (success, filePath, error, urlDownloaded) in _downloader.DownloadVideoAsync(UrlItems.ToList(), InitialDirectory, resolution, extension))
            {
                if (success && !string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    DownloadSpeedText.Text = string.Empty;
                    StatusText.Text = "Готово!";
                    UrlItems.First(a => a.Url == urlDownloaded).ItemFontColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#29c227"));
                }
                else
                {
                    StatusText.Text = "Ошибка!";
                    MessageBox.Show($"Не удалось сохранить видео:\n{error ?? "Неизвестная ошибка"}");
                    UrlItems.First(a => a.Url == urlDownloaded).ItemFontColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c20000"));
                }
                UrlItems.First(a => a.Url == urlDownloaded).ItemBackgroundColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#575e57"));
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "Ошибка!";
            MessageBox.Show(ex.Message);
        }
        finally
        {
            ProgressBar.Visibility = Visibility.Collapsed;
            DownloadButton.IsEnabled = true;
            FormatComboBox.IsEnabled = FormatComboBox.Items.Count > 0;
            ResolutionComboBox.IsEnabled = ResolutionComboBox.Items.Count > 0;
            Process.Start("explorer.exe", $"/select,\"{InitialDirectory}\"");
        }
    }

    private void UrlTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (UrlTextBox.Text == "Вставьте URL YouTube...")
        {
            UrlTextBox.Text = "";
            UrlTextBox.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0"));
        }
    }

    private void UrlTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UrlTextBox.Text))
        {
            UrlTextBox.Text = "Вставьте URL YouTube...";
            UrlTextBox.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#616161"));
        }
    }
}

public class UrlItem : INotifyPropertyChanged
{
    public string Url { get; set; }
    private string _displayName;
    private Brush _itemColor;
    private Brush _FontItemColor;
    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (_displayName != value)
            {
                _displayName = value;
                OnPropertyChanged();
            }
        }
    }

    public Brush ItemBackgroundColor
    {
        get => _itemColor;
        set
        {
            if (_itemColor != value)
            {
                _itemColor = value;
                OnPropertyChanged();
            }
        }
    }

    public Brush ItemFontColor
    {
        get => _FontItemColor;
        set
        {
            if (_FontItemColor != value)
            {
                _FontItemColor = value;
                OnPropertyChanged();
            }
        }
    }

    public bool? ResultDownload = null;
    public BitmapImage Preview { get; set; }
    public float DownloadProgress = 0f;
    public string TotalDownloadSize { get; set; }

    public event PropertyChangedEventHandler PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}