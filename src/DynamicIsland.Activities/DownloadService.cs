using System.Collections.Concurrent;
using System.Diagnostics;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;
using ActivityEvent = DynamicIsland.Core.Models.ActivityEvent;

namespace DynamicIsland.Activities;

/// <summary>
/// Manages in-app HTTP downloads with throughput/ETA tracking and provides an adapter API
/// for consenting external integrations. Does not scrape private third-party app state.
/// </summary>
public sealed class DownloadService : IDownloadService
{
    private readonly IActivityEventBus _eventBus;
    private readonly ILogger<DownloadService> _logger;
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeDownloads = new();
    private bool _disposed;

    public DownloadService(IActivityEventBus eventBus, ILogger<DownloadService> logger, HttpClient? httpClient = null)
    {
        _eventBus = eventBus;
        _logger = logger;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
    }

    public async Task<string> StartHttpDownloadAsync(
        Uri url,
        string destinationDirectory,
        string? displayName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        Directory.CreateDirectory(destinationDirectory);

        var fileName = !string.IsNullOrWhiteSpace(displayName)
            ? displayName
            : Path.GetFileName(url.LocalPath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = $"download-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.bin";
        }

        var id = "dl-" + Guid.NewGuid().ToString("N")[..10];
        var targetPath = Path.Combine(destinationDirectory, fileName);
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _activeDownloads[id] = linkedCts;

        _ = Task.Run(() => ExecuteDownloadAsync(id, url, targetPath, fileName, linkedCts.Token), CancellationToken.None);
        await Task.CompletedTask;
        return id;
    }

    private async Task ExecuteDownloadAsync(
        string id,
        Uri url,
        string targetPath,
        string fileName,
        CancellationToken ct)
    {
        try
        {
            ReportExternalProgress(id, fileName, 0, -1, 0, "DynamicIsland Downloader");

            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            long totalBytes = response.Content.Headers.ContentLength ?? -1;
            await using var sourceStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var fileStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);

            var buffer = new byte[65536];
            long received = 0;
            var sw = Stopwatch.StartNew();
            long lastReportMs = 0;

            int read;
            while ((read = await sourceStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                received += read;

                if (sw.ElapsedMilliseconds - lastReportMs >= 200)
                {
                    lastReportMs = sw.ElapsedMilliseconds;
                    double bps = sw.Elapsed.TotalSeconds > 0.05 ? received / sw.Elapsed.TotalSeconds : 0;
                    ReportExternalProgress(id, fileName, received, totalBytes, bps, "DynamicIsland Downloader");
                }
            }

            double finalBps = sw.Elapsed.TotalSeconds > 0.05 ? received / sw.Elapsed.TotalSeconds : received;
            ReportExternalProgress(id, fileName, received, totalBytes > 0 ? totalBytes : received, finalBps, "DynamicIsland Downloader");
        }
        catch (OperationCanceledException)
        {
            ReportFailure(id, fileName, "Download cancelled", "DynamicIsland Downloader");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Download {DownloadId} ({Url}) failed.", id, url);
            ReportFailure(id, fileName, ex.Message, "DynamicIsland Downloader");
        }
        finally
        {
            if (_activeDownloads.TryRemove(id, out var cts))
            {
                cts.Dispose();
            }
        }
    }

    public void ReportExternalProgress(
        string id,
        string fileName,
        long receivedBytes,
        long totalBytes,
        double bytesPerSecond = 0,
        string sourceName = "Integration")
    {
        var activityId = NormalizeId(id);
        double? progress = totalBytes > 0 ? Math.Clamp((double)receivedBytes / totalBytes, 0.0, 1.0) : null;
        bool completed = totalBytes > 0 && receivedBytes >= totalBytes;

        TimeSpan? eta = (!completed && totalBytes > 0 && bytesPerSecond > 100)
            ? TimeSpan.FromSeconds((totalBytes - receivedBytes) / bytesPerSecond)
            : null;

        string speedText = bytesPerSecond > 0 ? FormatSpeed(bytesPerSecond) : string.Empty;
        string subtitle = completed
            ? $"Completed · {FormatBytes(receivedBytes)}"
            : totalBytes > 0
                ? $"{progress:P0} · {FormatBytes(receivedBytes)}/{FormatBytes(totalBytes)}{(string.IsNullOrEmpty(speedText) ? "" : $" · {speedText}")}"
                : $"{FormatBytes(receivedBytes)}{(string.IsNullOrEmpty(speedText) ? "" : $" · {speedText}")}";

        var model = new ActivityModel
        {
            Id = activityId,
            Type = ActivityType.Download,
            Title = completed ? $"{fileName} ready" : fileName,
            Subtitle = subtitle,
            IconKey = "download",
            Glyph = completed ? "\uE73E" : "\uE896",
            Progress = progress,
            Priority = completed ? 64 : 62,
            Status = completed ? ActivityStatus.Completed : ActivityStatus.Active,
            IsPersistent = !completed,
            IsExpandable = true,
            ExpiresAt = completed ? DateTimeOffset.UtcNow.AddSeconds(10) : null,
            ActivityData = new DownloadActivityData(
                id,
                fileName,
                receivedBytes,
                totalBytes,
                bytesPerSecond,
                eta,
                completed,
                false,
                null,
                sourceName)
        };

        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, activityId, sourceName));
    }

    public void ReportFailure(string id, string fileName, string errorMessage, string sourceName = "Integration")
    {
        var activityId = NormalizeId(id);
        var model = new ActivityModel
        {
            Id = activityId,
            Type = ActivityType.Download,
            Title = $"{fileName} failed",
            Subtitle = errorMessage,
            IconKey = "download-error",
            Glyph = "\uEA39",
            Priority = 66,
            Status = ActivityStatus.Completed,
            IsPersistent = false,
            IsExpandable = true,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(8),
            ActivityData = new DownloadActivityData(id, fileName, 0, 0, 0, null, false, true, errorMessage, sourceName)
        };

        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, activityId, sourceName));
    }

    public void Cancel(string id)
    {
        if (_activeDownloads.TryGetValue(id, out var cts))
        {
            cts.Cancel();
        }
        Remove(id);
    }

    public void Remove(string id)
    {
        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, NormalizeId(id), nameof(DownloadService)));
    }

    private static string NormalizeId(string id) => id.StartsWith("download-", StringComparison.Ordinal) ? id : $"download-{id}";

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.#} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.##} GB";
    }

    public static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond < 1024) return $"{bytesPerSecond:0} B/s";
        if (bytesPerSecond < 1024 * 1024) return $"{bytesPerSecond / 1024.0:0.#} KB/s";
        return $"{bytesPerSecond / (1024.0 * 1024):0.#} MB/s";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var cts in _activeDownloads.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _activeDownloads.Clear();
    }
}
