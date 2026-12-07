// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.NetworkManagement.Ndis;
using Windows.Win32.System.Performance;
using Windows.Win32.System.SystemInformation;

namespace OpenNotch.Windows;

/// <summary>
/// 100% <c>asInvoker</c> system telemetry sampler (ZERO kernel drivers):
/// CPU via <c>GetSystemTimes</c>, RAM via <c>GlobalMemoryStatusEx</c>,
/// Network RX/TX via <c>GetIfTable2</c>/<c>FreeMibTable</c>, process count,
/// and best-effort DXGI VRAM + PDH GPU engine utilization.
/// </summary>
public sealed unsafe class SystemMetricsProvider : ISystemMetricsProvider
{
    private const double BytesPerGiB = 1024.0 * 1024.0 * 1024.0;
    private const uint IfTypeSoftwareLoopback = 24;
    private const uint PdhMoreData = 0x800007D2;

    private readonly ILogger<SystemMetricsProvider>? _logger;
    private readonly Lock _gate = new();

    private bool _hasCpuBaseline;
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;

    private bool _hasNetBaseline;
    private ulong _prevRxBytes;
    private ulong _prevTxBytes;
    private long _prevNetTimestamp;

    // Best-effort PDH query for GPU Engine utilization
    private PdhCloseQuerySafeHandle? _pdhQuery;
    private nint _pdhGpuCounter;
    private bool _pdhInitialized;
    private bool _pdhHasFirstSample;
    private volatile bool _disposed;

    public SystemMetricsProvider(ILogger<SystemMetricsProvider>? logger = null)
    {
        _logger = logger;
    }

    public Task<SystemMetricsSnapshot> SampleAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.Run(SampleCore, cancellationToken);
    }

    private SystemMetricsSnapshot SampleCore()
    {
        lock (_gate)
        {
            double cpuPercent = SampleCpuUsagePercentLocked();
            (double ramUsedGb, double ramTotalGb) = SampleMemoryGb();
            (double rxPerSec, double txPerSec) = SampleNetworkThroughputLocked();
            int processCount = SampleProcessCount();
            (double? vramUsedGb, double? vramTotalGb) = SampleDxgiVramBestEffort();
            double? gpuUsagePercent = SamplePdhGpuUtilizationBestEffortLocked();

            return new SystemMetricsSnapshot(
                CpuUsagePercent: cpuPercent,
                RamUsedGb: ramUsedGb,
                RamTotalGb: ramTotalGb,
                GpuUsagePercent: gpuUsagePercent,
                GpuVramUsedGb: vramUsedGb,
                GpuVramTotalGb: vramTotalGb,
                NetworkRxBytesPerSec: rxPerSec,
                NetworkTxBytesPerSec: txPerSec,
                ProcessCount: processCount,
                SampledUtc: DateTimeOffset.UtcNow);
        }
    }

    private double SampleCpuUsagePercentLocked()
    {
        if (!PInvoke.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
        {
            return 0.0;
        }

        ulong idle = FileTimeToUInt64(idleFt);
        ulong kernel = FileTimeToUInt64(kernelFt);
        ulong user = FileTimeToUInt64(userFt);

        if (!_hasCpuBaseline)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasCpuBaseline = true;
            return 0.0;
        }

        ulong idleDelta = idle >= _prevIdle ? idle - _prevIdle : 0;
        ulong kernelDelta = kernel >= _prevKernel ? kernel - _prevKernel : 0;
        ulong userDelta = user >= _prevUser ? user - _prevUser : 0;

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        // In Win32 GetSystemTimes, kernel time includes idle time.
        ulong totalDelta = kernelDelta + userDelta;
        if (totalDelta == 0)
        {
            return 0.0;
        }

        ulong busyDelta = totalDelta > idleDelta ? totalDelta - idleDelta : 0;
        return Math.Clamp(busyDelta * 100.0 / totalDelta, 0.0, 100.0);
    }

    private static (double UsedGb, double TotalGb) SampleMemoryGb()
    {
        var mem = new MEMORYSTATUSEX
        {
            dwLength = (uint)sizeof(MEMORYSTATUSEX)
        };

        if (!PInvoke.GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
        {
            return (0.0, 0.0);
        }

        double totalGb = mem.ullTotalPhys / BytesPerGiB;
        ulong usedBytes = mem.ullTotalPhys >= mem.ullAvailPhys ? mem.ullTotalPhys - mem.ullAvailPhys : 0;
        double usedGb = usedBytes / BytesPerGiB;
        return (usedGb, totalGb);
    }

    private (double RxBytesPerSec, double TxBytesPerSec) SampleNetworkThroughputLocked()
    {
        MIB_IF_TABLE2* table = null;
        WIN32_ERROR err = PInvoke.GetIfTable2(out table);
        if (err != WIN32_ERROR.ERROR_SUCCESS || table is null)
        {
            return (0.0, 0.0);
        }

        ulong totalRx = 0;
        ulong totalTx = 0;

        try
        {
            uint count = table->NumEntries;
            MIB_IF_ROW2* rows = &table->Table.e0;

            for (uint i = 0; i < count; i++)
            {
                ref readonly MIB_IF_ROW2 row = ref rows[i];
                if (row.OperStatus != IF_OPER_STATUS.IfOperStatusUp)
                {
                    continue;
                }

                if (row.Type == IfTypeSoftwareLoopback)
                {
                    continue;
                }

                // Exclude filter/virtual wrapper pseudo-interfaces to prevent double counting.
                if (row.InterfaceAndOperStatusFlags.FilterInterface)
                {
                    continue;
                }

                totalRx += row.InOctets;
                totalTx += row.OutOctets;
            }
        }
        finally
        {
            PInvoke.FreeMibTable(table);
        }

        long nowTicks = Stopwatch.GetTimestamp();
        if (!_hasNetBaseline)
        {
            _prevRxBytes = totalRx;
            _prevTxBytes = totalTx;
            _prevNetTimestamp = nowTicks;
            _hasNetBaseline = true;
            return (0.0, 0.0);
        }

        double elapsedSec = (nowTicks - _prevNetTimestamp) / (double)Stopwatch.Frequency;
        ulong rxDelta = totalRx >= _prevRxBytes ? totalRx - _prevRxBytes : 0;
        ulong txDelta = totalTx >= _prevTxBytes ? totalTx - _prevTxBytes : 0;

        _prevRxBytes = totalRx;
        _prevTxBytes = totalTx;
        _prevNetTimestamp = nowTicks;

        if (elapsedSec <= 0.001)
        {
            return (0.0, 0.0);
        }

        return (rxDelta / elapsedSec, txDelta / elapsedSec);
    }

    private static int SampleProcessCount()
    {
        Span<uint> pids = stackalloc uint[2048];
        fixed (uint* pPids = pids)
        {
            uint bytesNeeded = 0;
            if (PInvoke.K32EnumProcesses(pPids, (uint)(pids.Length * sizeof(uint)), &bytesNeeded))
            {
                return (int)(bytesNeeded / sizeof(uint));
            }
        }

        return 0;
    }

    private static (double? VramUsedGb, double? VramTotalGb) SampleDxgiVramBestEffort()
    {
        try
        {
            Guid iidFactory = typeof(IDXGIFactory1).GUID;
            HRESULT hr = PInvoke.CreateDXGIFactory1(iidFactory, out object factoryObj);
            if (hr.Failed || factoryObj is not IDXGIFactory1 factory)
            {
                return (null, null);
            }

            try
            {
                double? bestUsedGb = null;
                double? bestTotalGb = null;
                nuint bestDedicatedBytes = 0;

                for (uint i = 0; ; i++)
                {
                    HRESULT enumHr = factory.EnumAdapters1(i, out IDXGIAdapter1 adapter);
                    if (enumHr.Failed || adapter is null)
                    {
                        break;
                    }

                    try
                    {
                        DXGI_ADAPTER_DESC1 desc = adapter.GetDesc1();
                        bool isSoftware = ((uint)desc.Flags & (uint)DXGI_ADAPTER_FLAG.DXGI_ADAPTER_FLAG_SOFTWARE) != 0;
                        if (isSoftware)
                        {
                            continue;
                        }

                        if (adapter is IDXGIAdapter3 adapter3)
                        {
                            adapter3.QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP.DXGI_MEMORY_SEGMENT_GROUP_LOCAL, out DXGI_QUERY_VIDEO_MEMORY_INFO memInfo);
                            nuint totalBytes = desc.DedicatedVideoMemory > 0 ? desc.DedicatedVideoMemory : (nuint)memInfo.Budget;

                            if (totalBytes >= bestDedicatedBytes)
                            {
                                bestDedicatedBytes = totalBytes;
                                // Note: DXGI QueryVideoMemoryInfo.CurrentUsage reports ONLY this process's VRAM,
                                // NOT system-wide VRAM usage. Return null for used so UI shows honest dedicated total
                                // instead of misleading "0.0 / 8.0 GB".
                                bestUsedGb = null;
                                bestTotalGb = totalBytes / BytesPerGiB;
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(adapter);
                    }
                }

                return (bestUsedGb, bestTotalGb);
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch
        {
            return (null, null);
        }
    }

    private double? SamplePdhGpuUtilizationBestEffortLocked()
    {
        try
        {
            if (!_pdhInitialized)
            {
                _pdhInitialized = true;
                uint openStatus = PInvoke.PdhOpenQuery(default, 0, out PdhCloseQuerySafeHandle query);
                if (openStatus == 0 && !query.IsInvalid)
                {
                    uint addStatus = PInvoke.PdhAddEnglishCounter(
                        query,
                        @"\GPU Engine(*)\Utilization Percentage",
                        0,
                        out PDH_HCOUNTER counter);

                    if (addStatus == 0 && !counter.IsNull)
                    {
                        _pdhQuery = query;
                        _pdhGpuCounter = (nint)counter.Value;
                        _ = PInvoke.PdhCollectQueryData(new PDH_HQUERY((void*)query.DangerousGetHandle()));
                        _pdhHasFirstSample = true;
                        return null;
                    }

                    query.Dispose();
                }

                return null;
            }

            if (_pdhQuery is null || _pdhQuery.IsInvalid || _pdhGpuCounter == 0)
            {
                return null;
            }

            var hCounter = new PDH_HCOUNTER((void*)_pdhGpuCounter);

            if (PInvoke.PdhCollectQueryData(new PDH_HQUERY((void*)_pdhQuery.DangerousGetHandle())) != 0)
            {
                return null;
            }

            if (!_pdhHasFirstSample)
            {
                _pdhHasFirstSample = true;
                return null;
            }

            uint bufferSize = 0;
            uint itemCount = 0;
            uint status = PInvoke.PdhGetFormattedCounterArray(hCounter, PDH_FMT.PDH_FMT_DOUBLE, &bufferSize, &itemCount, null);
            if (status != PdhMoreData || bufferSize == 0 || itemCount == 0)
            {
                return null;
            }

            byte[] buffer = new byte[bufferSize];
            fixed (byte* pBuf = buffer)
            {
                PDH_FMT_COUNTERVALUE_ITEM_W* items = (PDH_FMT_COUNTERVALUE_ITEM_W*)pBuf;
                status = PInvoke.PdhGetFormattedCounterArray(hCounter, PDH_FMT.PDH_FMT_DOUBLE, &bufferSize, &itemCount, items);
                if (status != 0)
                {
                    return null;
                }

                // Match Windows 11 Task Manager: aggregate per engine type (3D, Copy, VideoDecode, etc.) and take the max engine
                var engineTotals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                for (uint i = 0; i < itemCount; i++)
                {
                    if (items[i].FmtValue.CStatus == 0)
                    {
                        double val = items[i].FmtValue.Anonymous.doubleValue;
                        if (double.IsFinite(val) && val > 0)
                        {
                            string name = items[i].szName.ToString() ?? string.Empty;
                            int engIdx = name.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
                            string engineKey = engIdx >= 0 ? name[engIdx..] : "3D";
                            engineTotals[engineKey] = engineTotals.TryGetValue(engineKey, out double cur) ? cur + val : val;
                        }
                    }
                }

                double maxEngine = 0.0;
                foreach (double total in engineTotals.Values)
                {
                    if (total > maxEngine) maxEngine = total;
                }

                return Math.Clamp(maxEngine, 0.0, 100.0);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Best-effort PDH GPU utilization query unavailable.");
            return null;
        }
    }

    private static ulong FileTimeToUInt64(System.Runtime.InteropServices.ComTypes.FILETIME ft)
    {
        return ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;

        lock (_gate)
        {
            if (_pdhQuery is not null)
            {
                try
                {
                    _pdhQuery.Dispose();
                }
                catch
                {
                    // Ignore cleanup errors.
                }

                _pdhQuery = null;
                _pdhGpuCounter = 0;
            }
        }

        return ValueTask.CompletedTask;
    }
}
