using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.ViewModels;
using Skyglow.CursorManager.Windows;
using Skyglow.CursorManager.Tests.Fakes;

namespace Skyglow.CursorManager.Tests;

public class BrowseContractTests
{
    [Fact]
    public async Task SelectionDoesNotChangeCurrentOrRegistration()
    {
        var fake = new FakeCursorSettings();
        var classic = CursorCatalog.Load().Candidate(false);
        fake.State = new(classic, [classic]);
        using var vm = new BrowseViewModel(fake);
        await vm.RefreshAsync();
        Assert.Equal(classic.Name, vm.ActiveName);
        Assert.Equal("등록됨",vm.Registration);
        await vm.SelectAsync(true);
        Assert.Equal("미등록",vm.Registration);
        Assert.Equal(classic.Name, vm.ActiveName);
        Assert.Equal("ArrowPulse.ani",vm.Tiles[0].Asset.File);
        fake.ExternalChange("Arrow","another.cur");
        await vm.RefreshAsync();
        Assert.Equal("사용자 지정",vm.ActiveName);
    }

    [Fact]
    public async Task SameNameButChangedFileIsNotRegisteredAsMatching()
    {
        var classic = CursorCatalog.Load().Candidate(false);
        var changed = new Scheme(Source.User,classic.Name,classic.Roles.Select(r =>
            r.Key == "Wait" ? r with { Sha256 = "different" } : r));
        var fake = new FakeCursorSettings { State = new(classic,[changed]) };
        using var vm = new BrowseViewModel(fake);
        await vm.RefreshAsync();
        Assert.Equal("이름 충돌",vm.Registration);
        Assert.Equal("사용자 지정",vm.ActiveName);
    }

    [Fact]
    public async Task EmptyPartialFailedAndRetryAreDistinct()
    {
        var fake = new FakeCursorSettings();
        using var vm = new BrowseViewModel(fake);
        await vm.RefreshAsync();
        Assert.Empty(vm.List);
        Assert.Null(vm.Warning);
        fake.State = fake.State with { Warning = "일부 실패" };
        await vm.RefreshAsync();
        Assert.Contains("일부 실패",vm.Warning);
        fake.FailAt = "Read";
        await vm.RefreshAsync();
        Assert.Contains("조회 실패", vm.Warning);
        fake.FailAt = null;
        fake.State = fake.State with { Warning = null };
        await vm.RefreshAsync();
        Assert.Null(vm.Warning);
    }

    [Fact]
    public async Task LastRequestWinsAndReducedMotionAllowsManualPlay()
    {
        using var vm = new BrowseViewModel(new FakeCursorSettings(), true);
        await Task.WhenAll(vm.SelectAsync(false),vm.SelectAsync(true));
        Assert.Equal("ArrowPulse.ani",vm.Tiles[0].Asset.File);
        Assert.False(vm.Playing);
        vm.TogglePlayback();
        Assert.True(vm.Playing);
        vm.TogglePlayback();
        Assert.False(vm.Playing);
    }
}
