namespace ReN4.Platform.MacOS.Tests;

public class KeyShortcutTests
{
    [Theory]
    [InlineData("cmd+shift+4", 21, KeyModifiers.Command | KeyModifiers.Shift)]
    [InlineData("cmd+c", 8, KeyModifiers.Command)]
    [InlineData("ctrl+alt+delete", 51, KeyModifiers.Control | KeyModifiers.Option)]
    [InlineData("option+left", 123, KeyModifiers.Option)]
    [InlineData("opt+right", 124, KeyModifiers.Option)]
    [InlineData("command+control+option+shift+space", 49, KeyModifiers.Command | KeyModifiers.Control | KeyModifiers.Option | KeyModifiers.Shift)]
    [InlineData("f5", 96, KeyModifiers.None)]
    [InlineData("f20", 90, KeyModifiers.None)]
    [InlineData("return", 36, KeyModifiers.None)]
    [InlineData("enter", 36, KeyModifiers.None)]
    [InlineData("tab", 48, KeyModifiers.None)]
    [InlineData("esc", 53, KeyModifiers.None)]
    [InlineData("escape", 53, KeyModifiers.None)]
    [InlineData("a", 0, KeyModifiers.None)]
    [InlineData("0", 29, KeyModifiers.None)]
    [InlineData("cmd+,", 43, KeyModifiers.Command)]
    [InlineData("cmd+shift+plus", 24, KeyModifiers.Command | KeyModifiers.Shift)]
    [InlineData("up", 126, KeyModifiers.None)]
    [InlineData("down", 125, KeyModifiers.None)]
    public void Parse_ReadsKeyAndModifiers(string text, int keyCode, KeyModifiers modifiers)
    {
        Assert.True(KeyShortcut.TryParse(text, out var shortcut, out var error), error);
        Assert.Equal((ushort)keyCode, shortcut.KeyCode);
        Assert.Equal(modifiers, shortcut.Modifiers);
    }

    [Theory]
    [InlineData("CMD+SHIFT+A")]
    [InlineData("Cmd + Shift + A")]
    [InlineData("  cmd+shift+a  ")]
    [InlineData("shift+CMD+a")]
    public void Parse_IgnoresCaseSpacesAndModifierOrder(string text)
    {
        Assert.True(KeyShortcut.TryParse(text, out var shortcut, out _));
        Assert.Equal(new KeyShortcut(0, KeyModifiers.Command | KeyModifiers.Shift), shortcut);
    }

    [Theory]
    [InlineData("", "Falta el atajo")]
    [InlineData("   ", "Falta el atajo")]
    [InlineData(null, "Falta el atajo")]
    [InlineData("cmd+", "parte vacía")]
    [InlineData("+a", "parte vacía")]
    [InlineData("+", "parte vacía")]
    [InlineData("cmd++a", "parte vacía")]
    [InlineData("cmd+shift", "falta la tecla")]
    [InlineData("cmd", "falta la tecla")]
    [InlineData("a+b", "más de una tecla")]
    [InlineData("cmd+cmd+a", "repetido")]
    [InlineData("cmd+super+a", "No se reconoce 'super'")]
    [InlineData("cmd+f21", "No se reconoce 'f21'")]
    [InlineData("cmd+f0", "No se reconoce 'f0'")]
    [InlineData("hyper+a", "No se reconoce")]
    public void Parse_ExplainsWhatIsWrong(string? text, string expectedMessage)
    {
        Assert.False(KeyShortcut.TryParse(text, out var shortcut, out var error));
        Assert.Null(shortcut);
        Assert.Contains(expectedMessage, error);
    }

    [Fact]
    public void KeyCodeTable_HasEveryKeyTheTaskAsksFor()
    {
        foreach (var name in "abcdefghijklmnopqrstuvwxyz0123456789".Select(c => c.ToString()))
            Assert.True(KeyCodes.TryGetKey(name, out _), name);
        foreach (var name in Enumerable.Range(1, 20).Select(i => $"f{i}"))
            Assert.True(KeyCodes.TryGetKey(name, out _), name);
        foreach (var name in new[] { "left", "right", "up", "down", "space", "return", "tab", "esc", "delete" })
            Assert.True(KeyCodes.TryGetKey(name, out _), name);
    }

    [Fact]
    public void KeyCodeTable_HasNoTwoPhysicalKeysWithTheSameCode()
    {
        var canonical = "abcdefghijklmnopqrstuvwxyz0123456789".Select(c => c.ToString())
            .Concat(Enumerable.Range(1, 20).Select(i => $"f{i}"))
            .Concat(["left", "right", "up", "down", "space", "return", "tab", "esc", "delete", "forwarddelete", "home", "end", "pageup", "pagedown", "-", "=", "[", "]", "\\", ";", "'", ",", ".", "/", "`"])
            .ToList();

        var codes = canonical.Select(n => { KeyCodes.TryGetKey(n, out var code); return code; }).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Theory]
    [InlineData("a", 0x00)]
    [InlineData("s", 0x01)]
    [InlineData("z", 0x06)]
    [InlineData("v", 0x09)]
    [InlineData("b", 0x0B)]
    [InlineData("q", 0x0C)]
    [InlineData("1", 0x12)]
    [InlineData("2", 0x13)]
    [InlineData("3", 0x14)]
    [InlineData("4", 0x15)]
    [InlineData("5", 0x17)]
    [InlineData("6", 0x16)]
    [InlineData("9", 0x19)]
    [InlineData("0", 0x1D)]
    [InlineData("l", 0x25)]
    [InlineData("n", 0x2D)]
    [InlineData("m", 0x2E)]
    [InlineData("return", 0x24)]
    [InlineData("tab", 0x30)]
    [InlineData("space", 0x31)]
    [InlineData("delete", 0x33)]
    [InlineData("esc", 0x35)]
    [InlineData("f1", 0x7A)]
    [InlineData("f2", 0x78)]
    [InlineData("f3", 0x63)]
    [InlineData("f4", 0x76)]
    [InlineData("f10", 0x6D)]
    [InlineData("f12", 0x6F)]
    [InlineData("f13", 0x69)]
    [InlineData("f17", 0x40)]
    [InlineData("f18", 0x4F)]
    [InlineData("f19", 0x50)]
    [InlineData("left", 0x7B)]
    [InlineData("right", 0x7C)]
    [InlineData("down", 0x7D)]
    [InlineData("up", 0x7E)]
    public void KeyCodeTable_MatchesCarbonEventsHeader(string name, int expected)
    {
        // Values copied from kVK_* in Carbon/HIToolbox/Events.h.
        Assert.True(KeyCodes.TryGetKey(name, out var code));
        Assert.Equal((ushort)expected, code);
    }

    [Fact]
    public void ModifierKeysAndMasks_MatchTheSystemValues()
    {
        Assert.Equal((ushort)0x37, KeyCodes.ModifierKey(KeyModifiers.Command));
        Assert.Equal((ushort)0x38, KeyCodes.ModifierKey(KeyModifiers.Shift));
        Assert.Equal((ushort)0x3A, KeyCodes.ModifierKey(KeyModifiers.Option));
        Assert.Equal((ushort)0x3B, KeyCodes.ModifierKey(KeyModifiers.Control));
        Assert.Equal(0x100000UL, KeyCodes.FlagMask(KeyModifiers.Command));
        Assert.Equal(0x20000UL, KeyCodes.FlagMask(KeyModifiers.Shift));
        Assert.Equal(0x80000UL, KeyCodes.FlagMask(KeyModifiers.Option));
        Assert.Equal(0x40000UL, KeyCodes.FlagMask(KeyModifiers.Control));
    }
}

public class TextChunkerTests
{
    [Fact]
    public void EmptyText_HasNoSegments()
    {
        Assert.Empty(TextChunker.Split(""));
    }

    [Fact]
    public void LongText_IsSplitInto20UnitBlocks()
    {
        var segments = TextChunker.Split(new string('a', 45));

        Assert.Equal([20, 20, 5], segments.Select(s => s.Text.Length));
        Assert.All(segments, s => Assert.Equal(TextSegmentKind.Text, s.Kind));
    }

    [Fact]
    public void SurrogatePair_IsNeverSplit()
    {
        var text = new string('a', 19) + "😀" + "b";

        var segments = TextChunker.Split(text);

        Assert.Equal([new string('a', 19), "😀b"], segments.Select(s => s.Text));
        Assert.All(segments, s => Assert.True(s.Text.Length <= 20));
    }

    [Fact]
    public void EmojiOnly_FitsInBlocksOfWholeCharacters()
    {
        var segments = TextChunker.Split(string.Concat(Enumerable.Repeat("😀", 11)));

        Assert.Equal([10 * 2, 2], segments.Select(s => s.Text.Length));
    }

    [Fact]
    public void Newlines_AndTabs_BecomeKeys()
    {
        var segments = TextChunker.Split("uno\ndos\r\ntres\tfin\rx");

        Assert.Equal(
            [
                new TextSegment(TextSegmentKind.Text, "uno"), new TextSegment(TextSegmentKind.Return),
                new TextSegment(TextSegmentKind.Text, "dos"), new TextSegment(TextSegmentKind.Return),
                new TextSegment(TextSegmentKind.Text, "tres"), new TextSegment(TextSegmentKind.Tab),
                new TextSegment(TextSegmentKind.Text, "fin"), new TextSegment(TextSegmentKind.Return),
                new TextSegment(TextSegmentKind.Text, "x"),
            ],
            segments);
    }

    [Fact]
    public void Accents_AreKeptAsWritten()
    {
        Assert.Equal("ñandú café", Assert.Single(TextChunker.Split("ñandú café")).Text);
    }

    [Fact]
    public void TextAlwaysComesBackInTheSameOrder()
    {
        var text = string.Concat(Enumerable.Range(0, 50).Select(i => i % 7 == 0 ? "😀" : "é"));

        Assert.Equal(text, string.Concat(TextChunker.Split(text).Select(s => s.Text)));
    }
}

public class KeyboardTests
{
    [Theory]
    [InlineData("left")]
    [InlineData("right")]
    [InlineData("up")]
    [InlineData("down")]
    public void Arrows_keep_the_function_and_keypad_flags(string key)
    {
        Assert.True(KeyCodes.TryGetKey(key, out var code));
        var control = KeyCodes.FlagMask(KeyModifiers.Control);
        Assert.Equal(control | 0x00A00000, KeyCodes.EventFlags(code, control));
        Assert.Equal(0x00A00000ul, KeyCodes.EventFlags(code, 0));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("0")]
    [InlineData("tab")]
    [InlineData("pageup")]
    public void Other_keys_carry_only_the_modifiers(string key)
    {
        Assert.True(KeyCodes.TryGetKey(key, out var code));
        var command = KeyCodes.FlagMask(KeyModifiers.Command);
        Assert.Equal(command, KeyCodes.EventFlags(code, command));
    }

    private static Keyboard Create(IKeyEventPoster poster, bool trusted = true) => new(poster, new FakeAccessibility(trusted));

    [Fact]
    public void Shortcut_PressesModifiersThenKeyThenReleasesInReverse()
    {
        var poster = new RecordingPoster();

        var result = Create(poster).SendShortcut("cmd+shift+4");

        Assert.True(result.Success);
        Assert.Equal(
            [
                "down 56 0x20000",    // shift
                "down 55 0x120000",   // command, with shift already held
                "down 21 0x120000",   // 4
                "up 21 0x120000",
                "up 55 0x20000",      // command released, shift still held
                "up 56 0x0",
            ],
            poster.Events);
    }

    [Fact]
    public void Shortcut_WithoutModifiers_IsAPlainKeyPress()
    {
        var poster = new RecordingPoster();

        Create(poster).SendShortcut("f19");

        Assert.Equal(["down 80 0x0", "up 80 0x0"], poster.Events);
    }

    [Fact]
    public void Shortcut_WithoutAccessibility_SendsNothingAndExplains()
    {
        var poster = new RecordingPoster();

        var result = Create(poster, trusted: false).SendShortcut("cmd+c");

        Assert.False(result.Success);
        Assert.Contains("Accesibilidad", result.Message);
        Assert.Empty(poster.Events);
    }

    [Fact]
    public void InvalidShortcut_SendsNothingAndExplains()
    {
        var poster = new RecordingPoster();

        var result = Create(poster).SendShortcut("cmd+shift");

        Assert.False(result.Success);
        Assert.Contains("falta la tecla", result.Message);
        Assert.Empty(poster.Events);
    }

    [Fact]
    public void FailureInTheMiddle_StillReleasesTheModifiers()
    {
        // Allow the two modifier presses, then fail on the key itself.
        var poster = new RecordingPoster { FailAfter = 2 };
        var keyboard = Create(poster);

        var result = keyboard.SendShortcut("cmd+shift+a");

        Assert.False(result.Success);
        Assert.Equal(["down 56 0x20000", "down 55 0x120000"], poster.Events);
    }

    [Fact]
    public void FailureInTheMiddle_ReleaseIsAttemptedForEveryModifier()
    {
        var attempts = new List<string>();
        var poster = new FailingAfterPoster(attempts, failOnKeyCode: 0);

        var result = Create(poster).SendShortcut("ctrl+opt+shift+cmd+a");

        Assert.False(result.Success);
        // All four modifiers were pressed and an attempt was made to release each one, last pressed first.
        Assert.Equal(
            ["down 59", "down 58", "down 56", "down 55", "down 0", "up 55", "up 56", "up 58", "up 59"],
            attempts);
    }

    [Fact]
    public void TypeText_SendsBlocksAndKeys()
    {
        var poster = new RecordingPoster();

        var result = Create(poster).TypeText("hola\n" + new string('x', 25) + "\tfin");

        Assert.True(result.Success);
        Assert.Equal(
            [
                "type hola", "typeup hola",
                "down 36 0x0", "up 36 0x0",
                $"type {new string('x', 20)}", $"typeup {new string('x', 20)}",
                "type xxxxx", "typeup xxxxx",
                "down 48 0x0", "up 48 0x0",
                "type fin", "typeup fin",
            ],
            poster.Events);
    }

    [Fact]
    public void TypeText_WithoutAccessibility_SendsNothing()
    {
        var poster = new RecordingPoster();

        var result = Create(poster, trusted: false).TypeText("hola");

        Assert.False(result.Success);
        Assert.Empty(poster.Events);
    }

    [Fact]
    public void TypeText_Empty_IsANoOp()
    {
        var poster = new RecordingPoster();

        Assert.True(Create(poster, trusted: false).TypeText("").Success);
        Assert.Empty(poster.Events);
    }

    [Fact]
    public void TypeText_TooLong_IsRejected()
    {
        var poster = new RecordingPoster();

        var result = Create(poster).TypeText(new string('a', Keyboard.MaxTextLength + 1));

        Assert.False(result.Success);
        Assert.Contains("demasiado largo", result.Message);
        Assert.Empty(poster.Events);
    }

    [Fact]
    public void TypeText_Failure_IsAResultNotAnException()
    {
        var poster = new RecordingPoster { FailAfter = 1 };

        var result = Create(poster).TypeText("hola");

        Assert.False(result.Success);
        Assert.Contains("No se pudo escribir", result.Message);
    }

    [Fact]
    public void RealPermissionCheck_ReturnsWithoutShowingADialog()
    {
        // Only reads the state; the prompting variant is never called by tests.
        _ = new AccessibilityPermission().IsTrusted();
    }

    private sealed class FailingAfterPoster(List<string> attempts, ushort failOnKeyCode) : IKeyEventPoster
    {
        public void PostKey(ushort keyCode, bool down, ulong flags)
        {
            attempts.Add($"{(down ? "down" : "up")} {keyCode}");
            if (down && keyCode == failOnKeyCode)
                throw new InvalidOperationException("simulated failure");
        }

        public void PostUnicode(string text, bool down) => throw new NotSupportedException();
    }
}

public class MediaKeysTests
{
    [Theory]
    [InlineData(MediaKey.PlayPause, true, 0x100A00, 0xA00)]
    [InlineData(MediaKey.PlayPause, false, 0x100B00, 0xB00)]
    [InlineData(MediaKey.Next, true, 0x110A00, 0xA00)]
    [InlineData(MediaKey.Next, false, 0x110B00, 0xB00)]
    [InlineData(MediaKey.Previous, true, 0x120A00, 0xA00)]
    [InlineData(MediaKey.Previous, false, 0x120B00, 0xB00)]
    public void Encode_PutsKeyAndStateInData1(MediaKey key, bool down, int data1, int flags)
    {
        var (actualData1, actualFlags) = MediaKeys.Encode(key, down);

        Assert.Equal(data1, (int)actualData1);
        Assert.Equal((nuint)flags, actualFlags);
    }

    [Fact]
    public void WithoutAccessibility_NothingIsPosted_AndTheUserIsTold()
    {
        var result = new MediaKeys(new FakeAccessibility(false)).Send(MediaKey.PlayPause);

        Assert.False(result.Success);
        Assert.Contains("Accesibilidad", result.Message);
    }

    [Fact]
    public void UnknownKey_IsRejected()
    {
        Assert.False(new MediaKeys(new FakeAccessibility(true)).Send((MediaKey)99).Success);
    }

    [Theory]
    [InlineData(MediaKey.PlayPause)]
    [InlineData(MediaKey.Next)]
    [InlineData(MediaKey.Previous)]
    public void ObjectiveCCall_BuildsASystemDefinedEvent_WithoutPostingIt(MediaKey key)
    {
        // Goes through objc_msgSend (class lookup, the typed NSEvent factory and -CGEvent) but never calls CGEventPost.
        const uint cgEventTypeSystemDefined = 14;

        Assert.Equal(cgEventTypeSystemDefined, MediaKeys.ProbeEventType(key));
    }
}
