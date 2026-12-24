using System;
using System.Reflection;
using System.Threading;
using Accretion.Core.Physics;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public sealed class PooledLatchAllocationTests
{
    [Fact]
    public void FirstBlockingPooledLatchWaitAfterSequentialWarmup_AllocatesZeroBytes()
    {
        // Warm the runtime's wait path on an unrelated latch. The world itself
        // then warms in Sequential mode, so its pooled latch cannot accidentally
        // initialize due to a slow worker during the usual warm-up.
        using var primer = new CountdownEvent(1);
        Assert.False(primer.Wait(1));

        using var world = PhysicsTests.Make(77, IntegratorMode.Sequential);
        for (int i = 0; i < 120; i++) world.Step();

        var field = typeof(GravityWorld).GetField("_latch", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        var latch = Assert.IsType<CountdownEvent>(field!.GetValue(world));
        Assert.Equal(1, latch.CurrentCount);

        // This is the latch used by IntegratePooled. No worker will signal it,
        // so a positive timeout exercises the first blocking/locking path
        // deterministically, independent of ThreadPool scheduling.
        _ = GC.GetAllocatedBytesForCurrentThread();
        long before, allocated;
        bool signaled;
        using (AllocationMeasurementRegion.Enter())
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            signaled = latch.Wait(1);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.False(signaled);
        Assert.Equal(0, allocated);
        Assert.Equal(1, latch.CurrentCount);
    }
}
