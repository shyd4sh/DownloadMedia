using System.Diagnostics;
using System.IO;
using YoutubeDLSharp;
using YoutubeDLSharp.Options;
using YoutubeDLSharp.Metadata;
using System.Windows.Media.Imaging;
using System.Net.Http;

namespace DownloadMedia;

public class ResolutionFormat
{
    public string Resolution { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public string FormatId { get; set; } = string.Empty;
    public string DisplayName => $"{Resolution} ({Extension})";
}

public class YouTubeDownloader
{
    private readonly YoutubeDL _ytdl;
    private readonly List<string> _presetResolutions = new List<string> { "max", "1080p", "720p", "480p", "360p", "240p", "144p" };
    private readonly List<string> _availableFormats = new List<string> { "mp4", "webm" };

    public event EventHandler<(float Progress, DownloadState State, UrlItem urlItem, string DownloadSpeed, string TotalDownloadSize)>? DownloadProgressChanged;
    public event EventHandler<(BitmapImage, UrlItem urlItem)>? OnGetVideoDownloadData;

    public YouTubeDownloader()
    {
        _ytdl = new YoutubeDL
        {
            YoutubeDLPath = Path.Combine(Environment.CurrentDirectory, "yt-dlp.exe"),
            FFmpegPath = Path.Combine(Environment.CurrentDirectory, "ffmpeg.exe")
        };

        _ytdl.OutputFileTemplate = "%(title)s.%(ext)s";
    }

    public async Task<RunResult<VideoData>> CheckVideoAvailabilityAsync(string url, CancellationToken cancellationToken = default)
    {
        return await _ytdl.RunVideoDataFetch(url, cancellationToken);
    }

    private string GetBestAvailableResolution(string desiredResolution, List<ResolutionFormat> availableFormats)
    {
        if (desiredResolution == "max")
        {
            var best = availableFormats.OrderByDescending(rf =>
            {
                if (int.TryParse(rf.Resolution.Replace("p", ""), out int height))
                    return height;
                return 0;
            }).FirstOrDefault();
            return best?.Resolution ?? _presetResolutions.Last();
        }

        int desiredHeight = int.Parse(desiredResolution.Replace("p", ""));
        var availableHeights = availableFormats
            .Select(rf => int.TryParse(rf.Resolution.Replace("p", ""), out int h) ? h : 0)
            .Where(h => h > 0)
            .OrderByDescending(h => h)
            .ToList();

        var bestHeight = availableHeights.First(h => h <= desiredHeight) != 0 ? availableHeights.First(h => h <= desiredHeight) : availableHeights.Last();

        return $"{bestHeight}p";
    }

    private string GetBestAvailableFormat(string desiredFormat, List<ResolutionFormat> availableFormats)
    {
        if (availableFormats.Any(rf => rf.Extension == desiredFormat))
            return desiredFormat;

        return _availableFormats.First(f => f != desiredFormat);
    }

    public async IAsyncEnumerable<(bool Success, string? FilePath, string? Error, string UrlDownloaded)> DownloadVideoAsync(List<UrlItem> urlItems, string outputDirectory, string desiredResolution, string desiredExtension)
    {
        foreach (var urlItem in urlItems)
        {
            var result = await DownloadSingleVideoAsync(urlItem, outputDirectory, desiredResolution, desiredExtension);
            yield return result;
        }
    }

    private async Task<(bool Success, string? FilePath, string? Error, string UrlDownloaded)> DownloadSingleVideoAsync(UrlItem urlItem, string outputDirectory, string desiredResolution, string desiredExtension)
    {
        try
        {
            DownloadProgressChanged?.Invoke(this, (0f, DownloadState.PreProcessing, urlItem, "0 КБ/С", "? МБ"));
            var videoData = await _ytdl.RunVideoDataFetch(urlItem.Url);
            if (!videoData.Success)
            {
                return (false, null, string.Join("\n", videoData.ErrorOutput), urlItem.Url);
            }

            urlItem.DisplayName = videoData.Data.Title;

            if (videoData.Data.Thumbnail != null)
            {
                using (var client = new HttpClient())
                {
                    var response = await client.GetAsync(videoData.Data.Thumbnail);
                    if (response.IsSuccessStatusCode)
                    {
                        using (var stream = await response.Content.ReadAsStreamAsync())
                        {
                            var bitmap = new BitmapImage();
                            bitmap.BeginInit();
                            bitmap.StreamSource = stream;
                            bitmap.CacheOption = BitmapCacheOption.OnLoad;
                            bitmap.EndInit();
                            urlItem.Preview = bitmap;
                            OnGetVideoDownloadData?.Invoke(this, (bitmap, urlItem));
                        }
                    }
                }
            }

            var availableFormats = videoData.Data.Formats
                .Where(f => !string.IsNullOrEmpty(f.Resolution) &&
                           f.Resolution != "audio only" &&
                           f.Extension is "mp4" or "webm" &&
                           f.Height.HasValue && f.Height > 0)
                .Select(f => new ResolutionFormat
                {
                    Resolution = NormalizeResolution(f.Resolution),
                    Extension = f.Extension,
                    FormatId = f.FormatId
                })
                .DistinctBy(rf => $"{rf.Resolution}_{rf.Extension}")
                .ToList();

            string selectedResolution = GetBestAvailableResolution(desiredResolution, availableFormats);
            string selectedExtension = GetBestAvailableFormat(desiredExtension, availableFormats);

            var selectedFormat = availableFormats
                .FirstOrDefault(rf => rf.Resolution == selectedResolution && rf.Extension == selectedExtension)
                ?? availableFormats.FirstOrDefault(rf => rf.Resolution == selectedResolution)
                ?? availableFormats.First();

            string safeTitle = Path.GetInvalidFileNameChars()
                .Aggregate(videoData.Data.Title, (current, c) => current.Replace(c, '_'));

            string outputFile = Path.Combine(outputDirectory, $"{safeTitle}.{selectedExtension}");

            if (File.Exists(outputFile))
            {
                File.Delete(outputFile);
            }

            var options = new OptionSet
            {
                Output = outputFile,
                Format = $"{selectedFormat.FormatId}+bestaudio[ext={selectedExtension}]/best[ext={selectedExtension}]",
                NoPlaylist = true,
                Progress = true
            };

            var result = await _ytdl.RunVideoDownload(
                urlItem.Url,
                overrideOptions: options,
                progress: new Progress<DownloadProgress>(p =>
                {
                    //Debug.WriteLine($"Progress: {p.Progress}, State: {p.State}");
                    float progressPercentage = p.Progress >= 1.0f ? p.Progress : p.Progress * 100;
                    DownloadProgressChanged?.Invoke(this, (progressPercentage, p.State, urlItem, p.DownloadSpeed, p.TotalDownloadSize));
                })
            );
            urlItem.ResultDownload = result.Success;
            urlItem.DownloadProgress = 1f;

            return (result.Success, outputFile, string.Join("\n", result.ErrorOutput), urlItem.Url);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message, urlItem.Url);
        }
    }

    private string NormalizeResolution(string resolution)
    {
        if (resolution.Contains("x"))
        {
            var parts = resolution.Split('x');
            if (parts.Length == 2 && int.TryParse(parts[1], out int height))
            {
                return $"{height}p";
            }
        }
        return resolution;
    }
}