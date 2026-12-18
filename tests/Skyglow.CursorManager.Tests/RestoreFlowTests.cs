using System.IO;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Tests;

public sealed class RestoreFlowTests : ApplyFixture
{
    private Scheme Custom()
    {
        var roles = Scheme.Empty().Roles.ToArray();
        roles[0] = fake.State.Registered[1].Roles[0] with { Kind = RegistryValueKind.ExpandString };
        roles[1] = new("Help",RegistryValueKind.String,"");
        var active = new Scheme(Source.Active,"",roles);
        fake.State = fake.State with { Active = active };
        return active;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IndependentRestartsRestoreExactRolesAndRotateOnlyPrevious(bool first)
    {
        var custom = Custom();
        var registered = fake.State.Registered;
        await Review().ConfirmAsync();
        await Review(true).ConfirmAsync();
        var state = Journal.Read();
        var vm = new RestoreViewModel(fake,store);
        Assert.Equal(2,vm.Options.Count);
        var dialog = vm.Review(vm.Options.Single(o => o.Id == (first ? state.FirstId : state.PreviousId)));
        await dialog.ConfirmAsync();
        Assert.True(dialog.Succeeded,dialog.Message);
        var expected = first ? custom : registered[0];
        Assert.Equal(expected.Name,fake.State.Active.Name);
        Assert.Equal(expected.Roles,fake.State.Active.Roles);
        Assert.Same(registered,fake.State.Registered);
        Assert.Equal(state.FirstId,Journal.Read().FirstId);
        var previous = new SnapshotStore(store).Read(Journal.Read().PreviousId!.Value);
        Assert.Equal(registered[1].Roles,previous.Roles);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FallbackUsesVerifiedCopyAndNeverOverwritesOriginal(bool remove)
    {
        var arrow = Custom().Roles[0];
        await Review().ConfirmAsync();
        if (remove) File.Delete(arrow.Raw!);
        else File.WriteAllText(arrow.Raw!,"external");
        var vm = new RestoreViewModel(fake,store);
        var choice = Assert.Single(vm.Options);
        Assert.Contains("사본",choice.Difference);
        Assert.Contains("Arrow",choice.Difference);
        var dialog = vm.Review(choice);
        await dialog.ConfirmAsync();
        Assert.True(dialog.Succeeded,dialog.Message);
        Assert.Equal(store.Copy(arrow.Sha256!,"ani"),fake.State.Active.Roles[0].Raw);
        if (remove) Assert.False(File.Exists(arrow.Raw!));
        else Assert.Equal("external",File.ReadAllText(arrow.Raw!));
    }

    private sealed class Stop : Exception;

    [Fact]
    public async Task InterruptedRestoreCanRecoverWithoutRotatingEitherCheckpoint()
    {
        Custom();
        await Review().ConfirmAsync();
        await Review(true).ConfirmAsync();
        var before = Journal.Read();
        var vm = new RestoreViewModel(fake,store);
        fake.AfterChange = key => { if (key == "Help") throw new Stop(); };
        await Assert.ThrowsAsync<Stop>(vm.Review(vm.Options.First()).ConfirmAsync);
        fake.AfterChange = null;
        Assert.Empty(new RestoreViewModel(fake,store).Options);
        var restart = Review();
        Assert.True(restart.CanRecover);
        await restart.RecoverAsync();
        Assert.True(restart.Succeeded,restart.Message);
        Assert.Equal(fake.State.Registered[1].Roles,fake.State.Active.Roles);
        Assert.Equal(before.FirstId,Journal.Read().FirstId);
        Assert.Equal(before.PreviousId,Journal.Read().PreviousId);
    }

    [Fact]
    public async Task ChangedSourceAfterReviewRequiresNewCopyApproval()
    {
        var arrow = Custom().Roles[0];
        await Review().ConfirmAsync();
        var vm = new RestoreViewModel(fake,store);
        var confirmation = vm.Review(vm.Options.Single());
        var writes = fake.Writes;
        File.Delete(arrow.Raw!);
        await confirmation.ConfirmAsync();
        Assert.False(confirmation.Succeeded);
        Assert.Equal(writes,fake.Writes);
        Assert.Contains("사본",new RestoreViewModel(fake,store).Options.Single().Difference);
    }

    [Fact]
    public async Task InterruptedFirstApplyCanRestoreAfterKeep()
    {
        var custom = Custom();
        fake.AfterChange = key => { if (key == "Help") throw new Stop(); };
        await Assert.ThrowsAsync<Stop>(Review().ConfirmAsync);
        fake.AfterChange = null;
        await Review().KeepAsync();
        var vm = new RestoreViewModel(fake,store);
        var only = Assert.Single(vm.Options);
        Assert.Contains("최초",only.Label);
        Assert.DoesNotContain("직전",only.Label);
        Assert.Contains("직전",vm.Message);
        await vm.Review(only).ConfirmAsync();
        Assert.Equal(custom.Roles,fake.State.Active.Roles);
    }

    [Fact]
    public async Task FailedRestoreRollsBackWithoutMovingCheckpoints()
    {
        Custom();
        await Review().ConfirmAsync();
        var active = fake.State.Active;
        var state = Journal.Read();
        fake.FailAt = "Help";
        var vm = new RestoreViewModel(fake,store);
        var confirm = vm.Review(vm.Options.Single());
        await confirm.ConfirmAsync();
        Assert.False(confirm.Succeeded);
        Assert.Equal(active.Name,fake.State.Active.Name);
        Assert.Equal(active.Roles,fake.State.Active.Roles);
        Assert.Equal(state.PreviousId,Journal.Read().PreviousId);
        Assert.Null(Journal.Read().Pending);
    }
}
