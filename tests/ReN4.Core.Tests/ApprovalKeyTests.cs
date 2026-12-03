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
