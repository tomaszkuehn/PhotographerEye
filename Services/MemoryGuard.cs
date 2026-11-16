using System;
using System.Buffers;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;

namespace ImgViewer.Services;

/// <summary>
/// Keeps the memory of the live preview in check. Every render allocates large pixel buffers that die right after it;
/// they live on the large object heap, which the GC collects only on full collections, and those it starts from the
/// physical memory load. On a machine with free RAM but a nearly exhausted commit limit (page file) the dead buffers
/// stayed committed for gigabytes, and the next native allocation (a WPF bitmap, the render channel) failed with
/// <see cref="OutOfMemoryException"/>, which on the UI thread ended the app.
/// </summary>
public static class MemoryGuard
{
    /// <summary>
    /// Scratch pools for pixel-sized buffers. <see cref="ArrayPool{T}.Shared"/> keeps one array per size in every thread
    /// that returned one (plus up to eight per core), which held over 1 GB of 32 MB scratch arrays; these keep two per size.
    /// </summary>
    public static readonly ArrayPool<int> Ints = ArrayPool<int>.Create(1024 * 1024 * 1024, 2);
    public static readonly ArrayPool<byte> Bytes = ArrayPool<byte>.Create(1024 * 1024 * 1024, 2);

    private const long ChurnThreshold = 1L << 30; // bytes allocated between idle collections
    private static long _allocMark;
    private static int _collecting;
    private static int _oomCount;
    private static long _oomWindowStart;

    /// <summary>
    /// Called when rendering goes idle: after more than 1 GB of allocations since the last check, starts a background
    /// full collection, which frees the dead buffers without pausing the UI.
    /// </summary>
    public static void CollectIfChurned()
    {
        long now = GC.GetTotalAllocatedBytes();
        if (now - Interlocked.Read(ref _allocMark) < ChurnThreshold) return;
        if (Interlocked.Exchange(ref _collecting, 1) == 1) return;
        Interlocked.Exchange(ref _allocMark, now);
        Task.Run(() =>
        {
            try { GC.Collect(2, GCCollectionMode.Forced, blocking: false); }
            finally { Volatile.Write(ref _collecting, 0); }
        });
    }

    /// <summary>Blocking full collection that also compacts the large object heap (after running out of memory).</summary>
    public static void CollectNow()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        Interlocked.Exchange(ref _allocMark, GC.GetTotalAllocatedBytes());
    }

    /// <summary>
    /// True when an <see cref="OutOfMemoryException"/> may be survived: at most three within a minute, so a state that
    /// keeps failing still ends instead of looping.
    /// </summary>
    public static bool MaySurviveOom()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _oomWindowStart) > 60_000)
        {
            Interlocked.Exchange(ref _oomWindowStart, now);
            Interlocked.Exchange(ref _oomCount, 0);
        }
        return Interlocked.Increment(ref _oomCount) <= 3;
    }

    public static bool IsOom(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is OutOfMemoryException || (e is AggregateException a && a.InnerExceptions.Count > 0 && IsOom(a.InnerExceptions[0])))
                return true;
        return false;
    }
}
