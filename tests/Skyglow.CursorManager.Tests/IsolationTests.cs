using System.IO;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;
using Skyglow.CursorManager.Tests.Fakes;

namespace Skyglow.CursorManager.Tests;

public class IsolationTests
{
    [Fact]
    public void StoresAreSeparatedAndRejectEscapes()
    {
        var a = UserStore.ForTest("one");
        var b = UserStore.ForTest("two");
        Assert.NotEqual(a.Asset("1"), b.Asset("1"));
        Assert.StartsWith(System.IO.Path.GetTempPath(),a.Asset("1"));
        Assert.Throws<ArgumentException>(() => a.Asset("../two"));
        Assert.Throws<ArgumentException>(() => a.Copy("BAD","cur"));
        Assert.Throws<ArgumentException>(() => a.Copy(new string('A',64),"exe"));
        Assert.False(a.IsLive);
    }

    [Fact]
    public void FakeCannotAccessLiveSettings()
    {
        var fake = new FakeCursorSettings();
        Assert.False((ICursorSettings)new CursorReader() is ICursorChanges);
        Assert.Throws<InvalidOperationException>(() => App.Connect(fake, UserStore.Current));
        Assert.Throws<InvalidOperationException>(() => App.Connect(new CursorReader(), UserStore.ForTest("test")));
        fake.FailAt = "Arrow";
        Assert.Throws<IOException>(() => fake.Change("Arrow","x"));
        fake.ExternalChange("Wait","updated");
        Assert.Equal("updated",fake.Read().Active.Roles[3].Raw);
    }

    [Fact]
    public void WindowsAdapterRegistersAndChangesOnlyWithLiveStorage()
    {
        var settings = App.WindowsSettings();
        Assert.IsAssignableFrom<ICursorRegistration>(settings);
        Assert.True(App.CanChangeActive);
        Assert.IsAssignableFrom<ICursorChanges>(settings);
        Assert.Same(settings,App.Connect(settings,UserStore.Current));
        Assert.Throws<InvalidOperationException>(() => App.Connect(settings,UserStore.ForTest("isolated")));
        Assert.Throws<UnauthorizedAccessException>(() => new JournalStore(UserStore.Current).Acquire());
    }
}
