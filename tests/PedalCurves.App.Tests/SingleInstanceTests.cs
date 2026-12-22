namespace PedalCurves.App.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void SecondInstanceIsRefused_AndSignalReachesTheFirst()
    {
        string mutex = "Local\\pc-test-" + Guid.NewGuid().ToString("N");
        string evt = mutex + "-activate";
        Assert.True(SingleInstanceGuard.TryAcquire(mutex, evt, out SingleInstanceGuard? first));
        using var signaled = new ManualResetEventSlim();
        first!.Listen(() => signaled.Set());

        // A mutex is re-entrant on its owner thread, so the second launch runs on another thread (as another process would).
        bool secondAcquired = true;
        var thread = new Thread(() =>
        {
            secondAcquired = SingleInstanceGuard.TryAcquire(mutex, evt, out SingleInstanceGuard? second);
            second?.Dispose();
        });
        thread.Start();
        thread.Join();
        Assert.False(secondAcquired);

        SingleInstanceGuard.SignalExisting(evt);
        Assert.True(signaled.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        first.Dispose();
    }
}
