using System.Runtime.CompilerServices;
using ReN4.Core.Model;

namespace ReN4.Engine;

/// <summary>
/// The profile page the deck shows right now. It is immutable and replaced as a whole, so the HID thread can read it
/// without a lock and a press keeps working with the page that was showing when it happened.
/// </summary>
internal sealed record ActiveView(string UserId, string ProfileId, Profile Profile, int PageIndex, PressCycles Cycles)
{
    public Page Page => Profile.Pages[PageIndex];

    public IReadOnlyDictionary<string, string>? Variables => Profile.Variables;
}

/// <summary>Each deserialized state list belongs to one control. Common knobs reuse it across pages.
/// Replacing a profile on reload drops its positions without keeping old profiles alive.</summary>
internal sealed class PressCycles
{
    private sealed class Cursor { public int Index; }
    private readonly ConditionalWeakTable<IReadOnlyList<ControlState>, Cursor> _positions = new();

    public int Index(IReadOnlyList<ControlState> states, StateSource? source) =>
        _positions.TryGetValue(states, out var cursor) ? Volatile.Read(ref cursor.Index) : source is null ? 0 : -1;

    public ControlState Current(IReadOnlyList<ControlState>? states, StateSource? source)
    {
        if (states is not { Count: > 0 }) return default;
        var index = Index(states, source);
        return index < 0 ? default : states[index];
    }

    // Only the state gate writes system readings. A missing reading leaves the previous value intact.
    public bool Observe(IReadOnlyList<ControlState> states, bool active)
    {
        var index = active ? 1 : 0;
        var cursor = _positions.GetValue(states, _ => new Cursor { Index = -1 });
        return Interlocked.Exchange(ref cursor.Index, index) != index;
    }

    public bool Press(IReadOnlyList<ControlState> states, Func<int, bool> submit)
    {
        var cursor = _positions.GetOrCreateValue(states);
        lock (cursor)
        {
            if (!submit(cursor.Index)) return false;
            Volatile.Write(ref cursor.Index, (cursor.Index + 1) % states.Count);
            return true;
        }
    }
}
