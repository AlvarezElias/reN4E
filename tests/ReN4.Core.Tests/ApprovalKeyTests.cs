using ReN4.Core.Actions;
using ReN4.Core.Runtime;

namespace ReN4.Core.Tests;

public class ApprovalKeyTests
{
    private static ProcessRunAction Run(string arg) =>
        new() { Executable = "/usr/bin/env", Args = ["echo", arg], WorkingDirectory = "${repo}" };

    private static readonly Dictionary<string, string> Vars = new() { ["repo"] = "~/Source/demo", ["otra"] = "x" };

    [Fact]
    public void SameContent_SameKey()
    {
        Assert.Equal(ApprovalKey.Compute(Run("hola"), Vars), ApprovalKey.Compute(Run("hola"), new Dictionary<string, string>(Vars)));
        Assert.Matches("^[0-9a-f]{64}$", ApprovalKey.Compute(Run("hola"), Vars));
    }

    // Pinned on purpose: changing how actions are serialized (for example a more readable JSON encoder)
    // would silently invalidate every approval users already gave. If this fails, that is what happened.
    [Fact]
    public void Key_of_an_action_with_accents_and_emoji_is_pinned()
    {
        var action = new TextTypeAction { Text = "Año ñandú 🎛️" };
        Assert.Equal("9ec28369d5912249d9eaed07676f12ee309073309e7d6ab9cb3120a348fa5d17", ApprovalKey.Compute(action, null));

        var process = new ProcessRunAction { Executable = "/usr/bin/env", Args = ["echo", "ñ 🎛️"] };
        Assert.Equal("f5777d815908cf6231033b8a1c6c6c235369f44b7be994d6ec6a6ece871abadd", ApprovalKey.Compute(process, null));
    }

    [Fact]
    public void ChangedArgument_ChangesKey() =>
        Assert.NotEqual(ApprovalKey.Compute(Run("hola"), Vars), ApprovalKey.Compute(Run("chau"), Vars));

    [Fact]
    public void ChangedReferencedVariable_ChangesKey()
    {
        var other = new Dictionary<string, string>(Vars) { ["repo"] = "/tmp/otro" };
        Assert.NotEqual(ApprovalKey.Compute(Run("hola"), Vars), ApprovalKey.Compute(Run("hola"), other));
    }

    [Fact]
    public void ChangedUnrelatedVariable_KeepsKey()
    {
        var other = new Dictionary<string, string>(Vars) { ["otra"] = "y" };
        Assert.Equal(ApprovalKey.Compute(Run("hola"), Vars), ApprovalKey.Compute(Run("hola"), other));
    }
}
