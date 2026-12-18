using Skyglow.CursorManager.Tests.Fakes;
using Skyglow.CursorManager.ViewModels;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Tests;

public class ReadOnlyFlowTests
{
    [Fact]
    public async Task LaunchBrowseCompareRetryAndCloseNeverWrite()
    {
        var fake = new FakeCursorSettings();
        var original = fake.State;
        using (var vm = new BrowseViewModel(App.Connect(fake,UserStore.ForTest("flow"))))
        {
            await vm.RefreshAsync();
            foreach (var pulse in new[] { true,false })
            {
                await vm.SelectAsync(pulse);
                Assert.Equal(17,vm.Tiles.Count);
                Assert.All(vm.Tiles, tile => Assert.NotNull(tile.Image));
                await vm.SetScaleAsync(pulse ? 1.5 : 2);
                vm.Tick();
                vm.TogglePlayback();
            }
            await vm.RefreshAsync();
        }
        Assert.Same(original,fake.State);
        Assert.Equal(0,fake.Writes);
    }
}
