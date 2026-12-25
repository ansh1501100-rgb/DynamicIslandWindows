using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;
using ActivityEvent = DynamicIsland.Core.Models.ActivityEvent;

namespace DynamicIsland.Integrations;

/// <summary>
/// Samples CPU, memory, and network throughput with low background overhead.
/// </summary>
public sealed class SystemTelemetryIntegration : ISystemMonitorProvider
{
    private const string ActivityId = "system-telemetry";

    private readonly IActivityEventBus _eventBus;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<SystemTelemetryIntegration> _logger;
    private Timer? _timer;
    private ulong _lastIdle;
    private ulong _lastKernel;
    private ulong _lastUser;
    private long _lastNetRx;
    private long _lastNetTx;
    private long _lastSampleTimestamp;
    private bool _disposed;

    public string Name => "Windows System Telemetry";

    public SystemActivityData LatestSnapshot { get; private set; } = new(0, 0, 0, 0, 0, 0, true, 0);

    public SystemTelemetryIntegration(
        IActivityEventBus eventBus,
        ISettingsStore settingsStore,
        ILogger<SystemTelemetryIntegration> logger)
    {
        _eventBus = eventBus;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        RefreshNow();
        int interval = _settingsStore.Current.Activities.SystemPollIntervalMs;
        _timer = new Timer(_ => RefreshNow(), null, interval, interval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _timer?.Dispose();
        _timer = null;
        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, ActivityId, Name));
        return Task.CompletedTask;
    }

    public void RefreshNow()
    {
        if (_disposed || !_settingsStore.Current.Activities.EnableSystemMonitoring) return;

        try
        {
            double cpu = SampleCpuPercent();
            var (memPercent, usedMb, totalMb) = SampleMemory();
            var (downKbps, upKbps, isConnected) = SampleNetwork();

            LatestSnapshot = new SystemActivityData(
                CpuPercent: cpu,
                MemoryPercent: memPercent,
                UsedMemoryMb: usedMb,
                TotalMemoryMb: totalMb,
                NetworkDownKbps: downKbps,
                NetworkUpKbps: upKbps,
                IsNetworkConnected: isConnected,
                DiskActivePercent: 0);

            var model = new ActivityModel
            {
                Id = ActivityId,
                Type = ActivityType.System,
                Title = $"CPU {cpu:0}% · RAM {memPercent:0}%",
                Subtitle = $"{usedMb:N0}/{totalMb:N0} MB · ↓{downKbps:0} KB/s",
                IconKey = "system",
                Glyph = "\uE9D9",
                Progress = cpu / 100.0,
                Priority = 20,
                Status = ActivityStatus.Active,
                IsPersistent = true,
                IsExpandable = true,
                ActivityData = LatestSnapshot
            };

            _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, ActivityId, Name));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "System telemetry sample failed.");
        }
    }

    private double SampleCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return LatestSnapshot.CpuPercent;
        }

        ulong i = ToUInt64(idle);
        ulong k = ToUInt64(kernel);
        ulong u = ToUInt64(user);

        ulong total = (k - _lastKernel) + (u - _lastUser);
        ulong idleDelta = i - _lastIdle;

        double cpu = LatestSnapshot.CpuPercent;
        if (_lastKernel != 0 && total > 0)
        {
            cpu = Math.Clamp(100.0 * (total - idleDelta) / total, 0.0, 100.0);
        }

        _lastIdle = i;
        _lastKernel = k;
        _lastUser = u;
        return cpu;
    }

    private static (double Percent, ulong UsedMb, ulong TotalMb) SampleMemory()
    {
        var mem = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref mem))
        {
            return (0, 0, 0);
        }

        ulong totalMb = mem.TotalPhys / (1024 * 1024);
        ulong usedMb = (mem.TotalPhys - mem.AvailPhys) / (1024 * 1024);
        return (mem.MemoryLoad, usedMb, totalMb);
    }

    private (double DownKbps, double UpKbps, bool IsConnected) SampleNetwork()
    {
        long rx = 0;
        long tx = 0;
        bool anyUp = false;

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                anyUp = true;
                var stats = ni.GetIPv4Statistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }
        }
        catch
        {
            return (0, 0, NetworkInterface.GetIsNetworkAvailable());
        }

        long now = Stopwatch.GetTimestamp();
        double downKbps = 0;
        double upKbps = 0;
        if (_lastSampleTimestamp > 0)
        {
            double elapsedSec = (now - _lastSampleTimestamp) / (double)Stopwatch.Frequency;
            if (elapsedSec > 0.1)
            {
                downKbps = Math.Max(0, (rx - _lastNetRx) / 1024.0 / elapsedSec);
                upKbps = Math.Max(0, (tx - _lastNetTx) / 1024.0 / elapsedSec);
            }
        }

        _lastSampleTimestamp = now;
        _lastNetRx = rx;
        _lastNetTx = tx;
        return (downKbps, upKbps, anyUp);
    }

    private static ulong ToUInt64(FileTime ft) => ((ulong)ft.High << 32) | ft.Low;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer?.Dispose();
    }
}
