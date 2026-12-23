using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

/// <summary>One run per control, four at a time overall, and a HID thread that never waits for anything.</summary>
public class ConcurrencyTests
{
    /// <summary>An action that takes one second of fake time and then presses a media key.</summary>
    private static string Slow(string command = "next") => J.Sequence(J.Delay(1000) + ", " + J.Media(command));

    private static async Task<EngineHarness> StartAsync(string keys, string? knobs = null)
    {
        // Without the periodic device scan, the only one-second timers are the ones of the slow actions.
        var h = new EngineHarness(options: new DeckEngineOptions { ScanInterval = TimeSpan.FromHours(1) });
        h.WriteProfile("dev", J.Simple("dev", keys, knobs));
        await h.StartAsync();
        return h;
    }

    [Fact]
    public async Task Pressing_a_busy_key_again_is_ignored_and_reported()
    {
        await using var h = await StartAsync(J.Key("1,1", J.OnPress(Slow())));

        h.Deck.Press(0);
        await h.TimerArmedAsync(1_000);
        h.Deck.Release(0);
        h.Deck.Press(0);
        await EngineHarness.EventuallyAsync(() => h.Runs.Any(), "la segunda pulsación debía informarse");

        var ignored = Assert.Single(h.Runs);
        Assert.Equal(ActionOutcome.Cancelled, ignored.Outcome);
        Assert.Contains("ignoró", ignored.Message);

        await h.AdvanceAsync(1_000);
        Assert.Equal(["media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task The_key_works_again_once_the_previous_run_finished()
    {
        await using var h = await StartAsync(J.Key("1,1", J.OnPress(Slow())));
        h.Deck.Press(0);
        await h.TimerArmedAsync(1_000);
        await h.AdvanceAsync(1_000);

        h.Deck.Release(0);
        h.Deck.Press(0);
        await h.TimerArmedAsync(1_000);
        await h.AdvanceAsync(1_000);

        Assert.Equal(["media:Next", "media:Next"], h.Calls.Lines);
        Assert.Equal(2, h.Runs.Count(r => r.Outcome == ActionOutcome.Succeeded));
    }

    [Fact]
    public async Task Different_keys_run_at_the_same_time()
    {
        await using var h = await StartAsync(
            J.Key("1,1", J.OnPress(Slow("next"))) + ", " + J.Key("1,2", J.OnPress(Slow("previous"))));

        h.Deck.Press(0);
        h.Deck.Press(1);
        await h.TimerArmedAsync(1_000, count: 2);
        Assert.Empty(h.Calls.Lines);

        await h.AdvanceAsync(1_000);

        Assert.Equal(["media:Next", "media:Previous"], h.Calls.Lines.Order());
    }

    [Fact]
    public async Task Only_four_actions_run_at_once_and_the_fifth_waits_for_a_slot()
    {
        await using var h = await StartAsync(string.Join(", ",
            Enumerable.Range(1, 5).Select(i => J.Key($"1,{i}", J.OnPress(Slow())))));

        for (var key = 0; key < 5; key++)
        {
            h.Deck.Press(key);
        }

        await h.TimerArmedAsync(1_000, count: 4);
        h.Time.Advance(TimeSpan.FromSeconds(1));
        await EngineHarness.EventuallyAsync(() => h.Calls.Count >= 4, "las cuatro primeras debían terminar");

        // The fifth only starts its own second now that a slot is free.
        await h.TimerArmedAsync(1_000);
        Assert.Equal(4, h.Calls.Count);

        await h.AdvanceAsync(1_000);
        Assert.Equal(5, h.Calls.Count);
        Assert.All(h.Runs, r => Assert.Equal(ActionOutcome.Succeeded, r.Outcome));
    }

    [Fact]
    public async Task A_hung_action_on_one_key_does_not_block_the_other_keys()
    {
        await using var h = await StartAsync(
            J.Key("1,1", J.OnPress(J.Process("/bin/sleep", "\"99\"")))
            + ", " + J.Key("1,2", J.OnPress(J.Media())));
        h.Approve("dev", "/pages/0/keys/1,1/onPress");
        h.Processes.Handler = (_, token) => FakeProcessRunner.Hang(token);

        h.Deck.Press(0);
        await h.TimerArmedAsync(30_000);
        h.Deck.Press(1);
        await EngineHarness.EventuallyAsync(() => h.Calls.Lines.Contains("media:Next"), "la otra tecla debía ejecutarse");

        await h.AdvanceAsync(30_000);
        Assert.Contains(h.Runs, r => r.Outcome == ActionOutcome.TimedOut);
    }

    [Fact]
    public async Task A_knob_turn_while_the_knob_is_busy_is_kept_for_after_not_dropped()
    {
        await using var h = await StartAsync(
            J.Key("1,1", ""),
            knobs: J.Knob(1, "\"onRotateRight\": " + Slow()));

        h.Deck.RotateRight(0);
        h.Time.Advance(TimeSpan.FromMilliseconds(60));
        await h.TimerArmedAsync(1_000);
        h.Deck.RotateRight(0);
        h.Time.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Empty(h.Calls.Lines);

        // 60 of its 1000 ms already went by. Stopping exactly at its end makes the second run's delay start there.
        h.Time.Advance(TimeSpan.FromMilliseconds(940));
        await h.TimerArmedAsync(1_000);
        await h.AdvanceAsync(1_000);

        Assert.Equal(2, h.Calls.Count);
        Assert.DoesNotContain(h.Runs, r => r.Outcome == ActionOutcome.Cancelled);
    }

    [Fact]
    public async Task The_hid_callback_returns_at_once_even_when_the_action_takes_long()
    {
        await using var h = await StartAsync(J.Key("1,1", J.OnPress(Slow())));

        var press = Task.Run(() => h.Deck.Press(0));

        await press.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(h.Calls.Lines);
        await h.TimerArmedAsync(1_000);
        await h.AdvanceAsync(1_000);
    }

    [Fact]
    public async Task A_slow_event_listener_does_not_block_the_hid_callback()
    {
        await using var h = await StartAsync(J.Key("1,1", J.OnPress(J.Media())));
        using var release = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        h.Engine.EventRaised += _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };

        try
        {
            h.Deck.Press(0);
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)), "el oyente debía recibir un evento");

            // The listener is stuck; the input path must still answer.
            var second = Task.Run(() =>
            {
                h.Deck.Release(0);
                h.Deck.Press(0);
            });
            await second.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            release.Set();
        }

        await h.IdleAsync();
    }

    [Fact]
    public async Task A_listener_that_throws_does_not_break_the_engine()
    {
        await using var h = await StartAsync(J.Key("1,1", J.OnPress(J.Media())));
        h.Engine.EventRaised += _ => throw new InvalidOperationException("oyente roto");

        h.Deck.Press(0);
        await h.IdleAsync();
        h.Deck.Release(0);
        h.Deck.Press(0);
        await h.IdleAsync();

        Assert.Equal(["media:Next", "media:Next"], h.Calls.Lines);
    }

    [Fact]
    public async Task Stopping_the_engine_cancels_running_actions_and_finishes_promptly()
    {
        var h = await StartAsync(J.Key("1,1", J.OnPress(Slow())));
        h.Deck.Press(0);
        await h.TimerArmedAsync(1_000);

        await h.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Empty(h.Calls.Lines);
    }

    [Fact]
    public async Task Input_after_stopping_is_ignored()
    {
        var h = await StartAsync(J.Key("1,1", J.OnPress(J.Media())));
        var deck = h.Deck;
        await h.DisposeAsync();

        deck.Press(0);
        await Task.Delay(50);

        Assert.Empty(h.Calls.Lines);
    }
}
