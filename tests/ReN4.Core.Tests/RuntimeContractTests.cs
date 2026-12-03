using System.Text.Json;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

public class RuntimeContractTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Events_RoundTripWithKindDiscriminator()
    {
        RuntimeEvent[] events =
        [
            new ControlInputEvent { At = At, Control = "knobs/1", Input = ControlInput.RotateRight, Count = 3 },
            new ActionRunEvent
            {
                At = At, ProfileId = "desarrollo", ActionPointer = "/pages/0/keys/1,2/onPress",
                ActionType = "process.run", Outcome = ActionOutcome.Blocked, Message = "Falta aprobar la acción.",
            },
            new ProfileReloadedEvent
            {
                At = At, ProfileId = "desarrollo", KeptPrevious = true,
                Issues = [new ValidationIssue(IssueSeverity.Error, "/pages", "x", "mensaje")],
            },
            new StatusChangedEvent
            {
                At = At,
                Status = new RuntimeStatus
                {
                    UserId = "owner",
                    Device = new DeviceStatus { Connection = DeviceConnection.Connected, Brightness = 60 },
                    Profiles = [new ProfileSummary { Id = "a", Name = "A", PendingApprovals = 2 }],
                },
            },
        ];

        foreach (var original in events)
        {
            var json = JsonSerializer.Serialize(original, RuntimeJsonContext.Default.RuntimeEvent);
            var back = JsonSerializer.Deserialize(json, RuntimeJsonContext.Default.RuntimeEvent);

            Assert.NotNull(back);
            Assert.Equal(original.GetType(), back.GetType());
            Assert.Equal(json, JsonSerializer.Serialize(back, RuntimeJsonContext.Default.RuntimeEvent));
        }
    }

    [Fact]
    public void Events_UseCamelCaseAndStringEnums()
    {
        RuntimeEvent e = new ControlInputEvent { At = At, Control = "strip", Input = ControlInput.SwipeLeft };

        var json = JsonSerializer.Serialize(e, RuntimeJsonContext.Default.RuntimeEvent);

        Assert.StartsWith("""{"kind":"input",""", json);
        Assert.Contains("\"input\":\"SwipeLeft\"", json);
    }
}
