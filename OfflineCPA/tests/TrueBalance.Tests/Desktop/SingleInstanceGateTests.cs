using System.Diagnostics;
using TrueBalance.Desktop;
using Xunit;

namespace TrueBalance.Tests.Desktop;

public class SingleInstanceGateTests
{
    /// <summary>Every test gets its own kernel objects, so the real app's gate is
    /// never touched and tests cannot wait behind each other.</summary>
    private static SingleInstanceGate NewGate() =>
        new(
            @"Local\TrueBalance.Test." + Guid.NewGuid().ToString("N"),
            @"Local\TrueBalance.TestEvent." + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Only_one_instance_can_hold_the_gate()
    {
        var mutexName = @"Local\TrueBalance.Test." + Guid.NewGuid().ToString("N");
        var eventName = @"Local\TrueBalance.TestEvent." + Guid.NewGuid().ToString("N");
        using var first = new SingleInstanceGate(mutexName, eventName);
        Assert.True(first.TryAcquire());

        // A second start is another process, so another thread. A dedicated thread is
        // needed: the pool may inline Task.Run work onto the waiting thread, and a
        // mutex owned by that same thread can always be re-entered.
        var secondAcquired = true;
        var second = new Thread(() =>
        {
            using var gate = new SingleInstanceGate(mutexName, eventName);
            secondAcquired = gate.TryAcquire();
        });
        second.Start();
        second.Join();

        Assert.False(secondAcquired);
    }

    [Fact]
    public void The_gate_is_free_again_after_the_owner_leaves()
    {
        using (var first = NewGate())
        {
            Assert.True(first.TryAcquire());
        }

        using var second = NewGate();
        Assert.True(second.TryAcquire());
    }

    [WindowsFact]
    public void A_signal_reaches_the_listener()
    {
        using var gate = NewGate();
        Assert.True(gate.TryAcquire());

        using var listener = gate.ListenForBringToFront();
        gate.SignalExisting();

        Assert.True(listener.WaitOne(TimeSpan.Zero));
    }

    /// <summary>
    /// The case the bug was: the window is still starting, so the signal finds nothing.
    /// It has to keep asking and reach the listener that shows up later.
    /// </summary>
    [WindowsFact]
    public void A_signal_sent_before_the_listener_exists_is_delivered()
    {
        using var gate = NewGate();
        Assert.True(gate.TryAcquire());

        using var asking = new ManualResetEventSlim();
        var signalled = Task.Run(() =>
        {
            asking.Set();
            gate.SignalExisting();
        });
        Assert.True(asking.Wait(TimeSpan.FromSeconds(5)));

        // No listener exists for this whole stretch, so every attempt in it finds nothing.
        Thread.Sleep(300);

        using var listener = gate.ListenForBringToFront();

        Assert.True(
            listener.WaitOne(TimeSpan.FromSeconds(5)),
            "the signal sent while the window was still starting never reached the listener");
        Assert.True(signalled.Wait(TimeSpan.FromSeconds(5)), "the second start never finished");
    }

    /// <summary>
    /// A start that finds nothing listening must still give up on its own, well before
    /// anyone would think the app hung.
    /// </summary>
    [WindowsFact]
    public void A_signal_with_nothing_listening_gives_up_quickly()
    {
        using var gate = NewGate();

        var clock = Stopwatch.StartNew();
        gate.SignalExisting(); // must not throw, and must not wait for ever
        clock.Stop();

        Assert.True(
            clock.Elapsed < TimeSpan.FromSeconds(5),
            $"the second start waited {clock.Elapsed.TotalSeconds:0.0}s with nothing listening");
    }

    /// <summary>
    /// The second start keeps the right to hand the foreground over only while it is alive,
    /// so it must not leave until the window says it is up. Without the report, the raise can
    /// happen after this process has gone and Windows drops it.
    /// </summary>
    [WindowsFact]
    public void The_second_start_waits_until_the_window_says_it_is_up()
    {
        using var gate = NewGate();
        Assert.True(gate.TryAcquire());

        using var listener = gate.ListenForBringToFront();
        using var cameForward = gate.ReportCameForward();
        var raised = false;

        var window = new Thread(() =>
        {
            if (!listener.WaitOne(TimeSpan.FromSeconds(5)))
            {
                return; // the signal never arrived
            }

            // Stand in for ComeForward, which runs on the window's own thread.
            Thread.Sleep(200);
            raised = true;
            cameForward.Set();
        });
        window.Start();

        gate.SignalExisting();

        Assert.True(raised, "the second start left before the window reported that it was up");
        window.Join(TimeSpan.FromSeconds(5));
    }
}
