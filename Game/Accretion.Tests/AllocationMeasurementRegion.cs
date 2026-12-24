using System;
using Xunit;

namespace Accretion.Tests;

/// <summary>Allocation tests use a process-wide GC region; no other test collection
/// may execute while these classes are running.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AllocationTestCollection
{
    public const string Name = "Allocation-sensitive tests";
}

/// <summary>
/// .NET 8 background GC can retire unused allocation-context bytes without
/// retiring their accounting (dotnet/runtime#134724, fix #134855). That may
/// overcount an otherwise allocation-free interval. Protect only the measured
/// region; do not change simulation behavior, warm-up or the allocation limit.
/// A region that cannot start or cannot survive to the end is a test failure.
/// </summary>
internal sealed class AllocationMeasurementRegion : IDisposable
{
    private const long BudgetBytes = 16L * 1024 * 1024;

    private AllocationMeasurementRegion()
    {
        if (!GC.TryStartNoGCRegion(BudgetBytes))
            throw new InvalidOperationException("Could not start the allocation measurement's no-GC region.");
    }

    public static AllocationMeasurementRegion Enter() => new();

    public void Dispose() => GC.EndNoGCRegion();
}
