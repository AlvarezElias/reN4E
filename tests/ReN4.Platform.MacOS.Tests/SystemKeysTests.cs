using ReN4.Platform.MacOS;

namespace ReN4.Platform.MacOS.Tests;

public class SystemKeysTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(6, 1)]
    [InlineData(7, 1)]
    [InlineData(12, 2)]
    [InlineData(25, 4)]
    [InlineData(100, 16)]
    [InlineData(-1, 1)]
    [InlineData(-6, 1)]
    [InlineData(-50, 8)]
    [InlineData(-100, 16)]
    public void Step_becomes_a_number_of_presses(int step, int presses) =>
        Assert.Equal(presses, SystemKeySteps.PressesFor(step));

    [Theory]
    [InlineData(MediaKey.SoundUp, 0)]
    [InlineData(MediaKey.SoundDown, 1)]
    [InlineData(MediaKey.BrightnessUp, 2)]
    [InlineData(MediaKey.BrightnessDown, 3)]
    [InlineData(MediaKey.Mute, 7)]
    public void System_keys_use_the_values_of_ev_keymap(MediaKey key, int value) =>
        Assert.Equal(value, (int)key);

    [Fact]
    public void System_key_events_carry_the_key_and_state()
    {
        var (down, _) = MediaKeys.Encode(MediaKey.BrightnessUp, down: true);
        var (up, _) = MediaKeys.Encode(MediaKey.BrightnessUp, down: false);

        Assert.Equal((2 << 16) | (0xA << 8), (int)down);
        Assert.Equal((2 << 16) | (0xB << 8), (int)up);
    }

    [Fact]
    public void Press_sends_the_key_the_requested_number_of_times_and_stops_on_failure()
    {
        var keys = new CountingKeys(failAt: 3);

        var result = SystemKeySteps.Press(keys, MediaKey.SoundUp, 5);

        Assert.False(result.Success);
        Assert.Equal(3, keys.Sent);
    }

    private sealed class CountingKeys(int failAt) : IMediaKeys
    {
        public int Sent { get; private set; }

        public PlatformResult Send(MediaKey key) =>
            ++Sent == failAt ? PlatformResult.Fail("sin permiso") : PlatformResult.Ok();
    }

    [Fact(Skip = "Necesita el Mac real: sube y baja el brillo de la pantalla.")]
    [Trait("Category", "Manual")]
    public void Manual_brightness_keys_change_the_screen()
    {
        var media = new MediaKeys();
        Assert.True(media.Send(MediaKey.BrightnessUp).Success);
        Assert.True(media.Send(MediaKey.BrightnessDown).Success);
    }

    [Fact(Skip = "Necesita el Mac real: carga DisplayServices y lee el brillo.")]
    [Trait("Category", "Manual")]
    public void Manual_display_services_reads_the_brightness()
    {
        var level = new ScreenBrightness().Get();
        Assert.NotNull(level);
    }
}
