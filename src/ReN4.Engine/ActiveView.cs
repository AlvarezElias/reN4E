using ReN4.Core.Model;

namespace ReN4.Engine;

/// <summary>
/// The profile page the deck shows right now. It is immutable and replaced as a whole, so the HID thread can read it
/// without a lock and a press keeps working with the page that was showing when it happened.
/// </summary>
internal sealed record ActiveView(string UserId, string ProfileId, Profile Profile, int PageIndex)
{
    public Page Page => Profile.Pages[PageIndex];

    public IReadOnlyDictionary<string, string>? Variables => Profile.Variables;
}
