using ReN4.Core.Runtime;

namespace ReN4.Engine.Tests;

/// <summary>Finding the deck, losing it, getting it back, and handing it back to its firmware.</summary>
public class ConnectionTests
{
    private static string TwoPages() => J.Profile("dev",
        J.Page("a", keys: J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }, " + J.OnPress(J.Act("page.next"))))
        + ", " + J.Page("b", keys: J.Key("1,1", "\"style\": { \"background\": \"#0000FF\" }")));

    private static async Task<EngineHarness> StartAsync(bool deckAvailable = true, string? profile = null)
    {
        var h = new EngineHarness(deckAvailable);
        h.WriteProfile("dev", profile ?? J.Simple("dev", J.Key("1,1", "\"style\": { \"background\": \"#FF0000\" }")));
        await h.StartAsync();
        return h;
    }

    private static IEnumerable<DeviceConnection> Connections(EngineHarness h) =>
        h.Events.OfType<StatusChangedEvent>().Select(e => e.Status.Device.Connection);

    [Fact]
    public async Task Without_a_deck_the_engine_waits_and_reports_it()
    {
        await using var h = await StartAsync(deckAvailable: false);

        var status = h.Engine.GetStatus();
        Assert.Equal(DeviceConnection.Disconnected, status.Device.Connection);
        Assert.Null(status.Device.Serial);
        Assert.Equal("dev", status.ActiveProfileId);
        Assert.Null(h.Connector.Current);
    }

    [Fact]
    public async Task It_looks_for_the_deck_every_two_seconds()
    {
        await using var h = await StartAsync(deckAvailable: false);
        var first = h.Connector.Attempts;
        Assert.True(first >= 1);

        await h.AdvanceAsync(1_999);
        Assert.Equal(first, h.Connector.Attempts);

        await h.AdvanceAsync(1);
        Assert.Equal(first + 1, h.Connector.Attempts);

        await h.AdvanceAsync(2_000);
        Assert.Equal(first + 2, h.Connector.Attempts);
    }

    [Fact]
    public async Task Plugging_the_deck_in_connects_and_draws_everything()
    {
        await using var h = await StartAsync(deckAvailable: false);

        h.Connector.Available = true;
        await h.AdvanceAsync(2_000);

        var status = h.Engine.GetStatus();
        Assert.Equal(DeviceConnection.Connected, status.Device.Connection);
        Assert.Equal("SIM-0001", status.Device.Serial);
        Assert.Equal(14, h.Deck.DrawCount);
        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 255, 0, 0));
    }

    private static Task ConnectingAsync(EngineHarness h) => EngineHarness.EventuallyAsync(
        () => h.Engine.GetStatus().Device.Connection == DeviceConnection.Connecting, "debía empezar el saludo");

    [Fact]
    public async Task Status_shows_connecting_during_the_handshake_and_then_connected()
    {
        await using var h = await StartAsync(deckAvailable: false);
        var handshake = new TaskCompletionSource();
        h.Connector.Handshake = _ => handshake.Task;
        h.Connector.Available = true;

        await h.StepAsync(2_000);
        await ConnectingAsync(h);

        handshake.SetResult();
        await h.IdleAsync();

        Assert.Equal(DeviceConnection.Connected, h.Engine.GetStatus().Device.Connection);
        var connections = Connections(h).ToList();
        Assert.True(connections.IndexOf(DeviceConnection.Connecting) < connections.LastIndexOf(DeviceConnection.Connected));
    }

    [Fact]
    public async Task A_handshake_that_ends_without_a_deck_goes_back_to_disconnected()
    {
        await using var h = await StartAsync(deckAvailable: false);
        var handshake = new TaskCompletionSource();
        h.Connector.Handshake = async token =>
        {
            await handshake.Task.WaitAsync(token);
            h.Connector.Available = false;
            throw new IOException("El equipo se desconectó durante el saludo.");
        };
        h.Connector.Available = true;
        await h.StepAsync(2_000);
        await ConnectingAsync(h);

        handshake.SetResult();
        await h.IdleAsync();

        Assert.Equal(DeviceConnection.Disconnected, h.Engine.GetStatus().Device.Connection);
    }

    [Fact]
    public async Task A_deck_that_is_already_there_connects_during_start()
    {
        await using var h = await StartAsync();

        Assert.Equal(DeviceConnection.Connected, h.Engine.GetStatus().Device.Connection);
        Assert.Equal("MiraBox N4E (simulado)", h.Engine.GetStatus().Device.ModelName);
        Assert.Equal(1, h.Connector.Attempts);
    }

    [Fact]
    public async Task Once_connected_it_stops_scanning()
    {
        await using var h = await StartAsync();
        var attempts = h.Connector.Attempts;

        await h.AdvanceAsync(10_000);

        Assert.Equal(attempts, h.Connector.Attempts);
    }

    [Fact]
    public async Task Unplugging_is_reported_and_the_engine_keeps_the_profile()
    {
        await using var h = await StartAsync();

        h.Deck.Disconnect();
        await h.IdleAsync();

        var status = h.Engine.GetStatus();
        Assert.Equal(DeviceConnection.Disconnected, status.Device.Connection);
        Assert.Equal("dev", status.ActiveProfileId);
    }

    [Fact]
    public async Task Unplugging_and_plugging_back_redraws_everything_on_the_new_deck()
    {
        await using var h = await StartAsync();
        var first = h.Deck;

        first.Disconnect();
        await h.IdleAsync();
        await h.AdvanceAsync(2_000);

        var second = h.Deck;
        Assert.NotSame(first, second);
        Assert.Equal(DeviceConnection.Connected, h.Engine.GetStatus().Device.Connection);
        Assert.Equal(14, second.DrawCount);
    }

    [Fact]
    public async Task While_unplugged_the_old_deck_is_not_drawn_on()
    {
        await using var h = await StartAsync(profile: TwoPages());
        var first = h.Deck;
        first.Disconnect();
        await h.IdleAsync();
        var draws = first.DrawCount;

        await h.Engine.ActivateProfileAsync("dev", "b");

        Assert.Equal(draws, first.DrawCount);
    }

    [Fact]
    public async Task A_page_chosen_while_unplugged_is_the_one_drawn_when_it_returns()
    {
        await using var h = await StartAsync(profile: TwoPages());
        h.Deck.Disconnect();
        await h.IdleAsync();

        await h.Engine.ActivateProfileAsync("dev", "b");
        await h.AdvanceAsync(2_000);

        Assert.True(TestImages.IsNear(TestImages.Pixel(h.Deck.KeyImage(0)!, 56, 56), 0, 0, 255));
    }

    [Fact]
    public async Task The_saved_profile_and_page_are_restored_for_the_serial_that_comes_back()
    {
        await using var h = await StartAsync(profile: TwoPages());
        h.Deck.Press(0);
        await h.IdleAsync();
        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);

        h.Deck.Disconnect();
        await h.IdleAsync();
        await h.AdvanceAsync(2_000);

        Assert.Equal("b", h.Engine.GetStatus().ActivePageId);
        Assert.Equal("b", h.Db.Devices.Get("owner", "SIM-0001")!.PageId);
    }

    [Fact]
    public async Task The_serial_of_the_last_deck_is_remembered()
    {
        await using var h = await StartAsync();

        Assert.Equal("SIM-0001", h.Db.AppState.Get("last_device_serial"));
    }

    [Fact]
    public async Task A_second_deck_with_another_serial_starts_from_the_first_profile()
    {
        await using var h = await StartAsync(profile: TwoPages());
        h.Deck.Press(0);
        await h.IdleAsync();
        h.Deck.Disconnect();
        await h.IdleAsync();

        h.Connector.Factory = () => new ReN4.Engine.Simulation.SimulatedDeck(serial: "SIM-0002");
        await h.AdvanceAsync(2_000);

        Assert.Equal("SIM-0002", h.Engine.GetStatus().Device.Serial);
        Assert.NotNull(h.Db.Devices.Get("owner", "SIM-0001"));
        Assert.Equal("b", h.Db.Devices.Get("owner", "SIM-0001")!.PageId);
    }

    [Fact]
    public async Task Stopping_the_engine_hands_the_deck_back_to_its_firmware()
    {
        var h = await StartAsync();
        var deck = h.Deck;

        await h.DisposeAsync();

        Assert.True(deck.IsClosed);
        Assert.True(deck.HandedBack);
    }

    [Fact]
    public async Task Stopping_the_engine_stops_the_scans()
    {
        var h = await StartAsync(deckAvailable: false);
        var attempts = h.Connector.Attempts;
        var time = h.Time;

        await h.DisposeAsync();
        time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(attempts, h.Connector.Attempts);
    }

    [Fact]
    public async Task Starting_twice_is_refused()
    {
        await using var h = await StartAsync();

        var second = await h.Engine.StartAsync();

        Assert.False(second.Ok);
    }

    [Fact]
    public async Task Brightness_is_applied_on_connect_and_can_be_changed_and_saved()
    {
        await using var h = await StartAsync();
        Assert.Equal([60], h.Deck.BrightnessLog);

        var result = await h.Engine.SetBrightnessAsync(85);

        Assert.True(result.Ok);
        Assert.Equal([60, 85], h.Deck.BrightnessLog);
        Assert.Equal(85, h.Engine.GetStatus().Device.Brightness);
        Assert.Equal(85, h.Db.Preferences.GetInt32("owner", "brightness"));
    }

    [Fact]
    public async Task The_brightness_chosen_before_a_reconnect_is_used_again()
    {
        await using var h = await StartAsync();
        await h.Engine.SetBrightnessAsync(30);
        h.Deck.Disconnect();
        await h.IdleAsync();

        await h.AdvanceAsync(2_000);

        Assert.Equal([30], h.Deck.BrightnessLog);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task Brightness_outside_zero_to_one_hundred_is_refused(int value)
    {
        await using var h = await StartAsync();

        var result = await h.Engine.SetBrightnessAsync(value);

        Assert.False(result.Ok);
        Assert.Contains("entre 0 y 100", result.Message);
        Assert.Equal([60], h.Deck.BrightnessLog);
    }

    [Fact]
    public async Task Brightness_can_be_set_while_the_deck_is_unplugged_and_applies_later()
    {
        await using var h = await StartAsync(deckAvailable: false);

        Assert.True((await h.Engine.SetBrightnessAsync(20)).Ok);
        h.Connector.Available = true;
        await h.AdvanceAsync(2_000);

        Assert.Equal([20], h.Deck.BrightnessLog);
    }
}
