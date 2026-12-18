using Skyglow.CursorManager.Cursors;
using Microsoft.Win32;

namespace Skyglow.CursorManager.Tests;

public class ModelTests
{
    [Fact]
    public void SeparatesEmptyAbsentAndUnreadable()
    {
        var absent = new RoleBinding("Arrow", null, null);
        var empty = new RoleBinding("Arrow", RegistryValueKind.String, "");
        var failed = new RoleBinding("Arrow", null, null, Error: "읽기 실패");
        Assert.False(absent.Exists);
        Assert.True(empty.Exists);
        Assert.Null(failed.Exists);
        Assert.Equal("", empty.Raw);
    }

    [Fact]
    public void RolesMustBeCompleteUniqueAndOrdered()
    {
        var roles = RoleBinding.Keys.Select(k => new RoleBinding(k, null, null)).ToArray();
        Assert.Equal(17, roles.Length);
        Assert.Throws<ArgumentException>(() => new Scheme(Source.User,"A",roles[..16]));
        Assert.Throws<ArgumentException>(() => new Scheme(Source.User,"A",roles.Append(roles[0]).Skip(1)));
        Assert.NotEqual(new Scheme(Source.User,"A",roles).Origin, new Scheme(Source.System,"A",roles).Origin);
    }
}
