using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Accretion.Core.Sim;

namespace Accretion.WebWasm;

/// <summary>
/// Browser-WASM [JSExport] facade wrapping a single live WebSimSession (Accretion.Core SimHost).
/// Exposes zero-allocation flat typed-array snapshots directly from pinned WASM linear memory.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class WebSimBridge
{
    private static readonly WebSimSession _session = new();
    private static readonly GCHandle _snapshotPin = GCHandle.Alloc(_session.SnapshotWords, GCHandleType.Pinned);
    private static readonly int _snapshotPtr = _snapshotPin.AddrOfPinnedObject().ToInt32();

    /// <summary>
    /// Initializes a new deterministic match.
    /// ruleset: 0=ClassicArena, 1=CampaignStadium.
    /// archetype: 0=SchwarzschildMaw, 1=KerrVortex, 2=QuasarEngine.
    /// rivalCount: clamped 0..3 (or pass -1 for ruleset default: 3 in Classic, 0 in CampaignStadium).
    /// </summary>
    [JSExport]
    public static void InitMatch(double worldSeed, int ruleset, int archetype, int rivalCount, bool autopilot)
    {
        _session.InitMatch(worldSeed, ruleset, archetype, rivalCount, autopilot);
    }

    /// <summary>Toggles deterministic RivalBrain autopilot driving player id=0.</summary>
    [JSExport]
    public static void SetAutopilot(bool enabled)
    {
        _session.SetAutopilot(enabled);
    }

    /// <summary>
    /// Submits player movement, aim, and button bitmask (BtnMobility=1 .. BtnLash=128).
    /// One-shot button presses are edge-latched across 60 Hz ticks so fast clicks are never dropped.
    /// </summary>
    [JSExport]
    public static void SetInput(float moveX, float moveY, float aimX, float aimY, int buttons)
    {
        _session.SetInput(moveX, moveY, aimX, aimY, buttons);
    }

    /// <summary>
    /// Advances the authoritative 60 Hz simulation by 1..4 ticks and returns elapsed sim step time in milliseconds.
    /// </summary>
    [JSExport]
    public static double Step(int ticks)
    {
        return _session.Step(ticks);
    }

    /// <summary>
    /// Packs the current frame into the pre-allocated pinned snapshot buffer with zero heap allocations.
    /// Returns the total 32-bit word capacity of the snapshot buffer.
    /// </summary>
    [JSExport]
    public static int WriteFrameSnapshot()
    {
        return _session.WriteFrameSnapshot();
    }

    /// <summary>
    /// Returns the pinned byte offset of the frame snapshot buffer inside WASM linear memory.
    /// Slice runtime.localHeapViewI32() and runtime.localHeapViewF32() at (ptr >>> 2).
    /// </summary>
    [JSExport]
    public static int GetSnapshotBufferPtr()
    {
        return _snapshotPtr;
    }

    /// <summary>Returns the snapshot buffer length in 32-bit words (Int32Array / Float32Array length).</summary>
    [JSExport]
    public static int GetSnapshotBufferWordLength()
    {
        return FrameSnapshotLayout.TotalWords;
    }

    /// <summary>Returns the snapshot buffer length in bytes.</summary>
    [JSExport]
    public static int GetSnapshotBufferByteLength()
    {
        return FrameSnapshotLayout.TotalBytes;
    }

    /// <summary>
    /// Optional MemoryView copy path: copies the current snapshot into a caller-supplied JS Int32Array/MemoryView.
    /// Prefer GetSnapshotBufferPtr() + localHeapViewI32()/localHeapViewF32() for zero-copy reads.
    /// </summary>
    [JSExport]
    public static int CopyFrameSnapshotTo([JSMarshalAs<JSType.MemoryView>] Span<int> destination)
    {
        var src = _session.SnapshotWords;
        int count = Math.Min(src.Length, destination.Length);
        src.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Returns one-time static metadata JSON (tiers, archetypes, skills, mutations, stadium layout, elevation grid).
    /// </summary>
    [JSExport]
    public static string GetStaticMetadataJson()
    {
        return _session.GetStaticMetadataJson();
    }
}
