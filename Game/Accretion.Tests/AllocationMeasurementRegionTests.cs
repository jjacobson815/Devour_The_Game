using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public sealed class AllocationMeasurementRegionTests
{
    [Fact]
    public void ExplicitSmallAllocationIsStillMeasured()
    {
        // Prime the control method before measuring.
        GC.KeepAlive(AllocateControl());

        long before, after;
        byte[] control;
        using (AllocationMeasurementRegion.Enter())
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            control = AllocateControl();
            after = GC.GetAllocatedBytesForCurrentThread();
        }

        GC.KeepAlive(control);
        if (IntPtr.Size == 8)
            Assert.Equal(64L, after - before);
        else
            Assert.True(after - before >= control.Length,
                "The protected interval must still report a deliberately allocated object.");
    }

    [Fact]
    public void CollectionInsideRegionFailsClosed()
    {
        // A setup failure must not accidentally satisfy this assertion.
        var region = AllocationMeasurementRegion.Enter();
        try
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: false);
        }
        finally
        {
            Assert.Throws<InvalidOperationException>(region.Dispose);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte[] AllocateControl() => new byte[37];
}
