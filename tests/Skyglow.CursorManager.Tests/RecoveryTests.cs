using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Operations;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Tests;

public sealed class RecoveryTests : ApplyFixture
{
    private sealed class Interrupted : Exception;

    private async Task<PendingOperation> Interrupt(string key)
    {
        fake.AfterChange = role => { if (role == key) throw new Interrupted(); };
        await Assert.ThrowsAsync<Interrupted>(Review().ConfirmAsync);
        fake.AfterChange = null;
        return Assert.IsType<PendingOperation>(Journal.Read().Pending);
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Arrow")]
    [InlineData("Person")]
    public async Task DeferThenKeepFirstBackupAcrossRestart(string key)
    {
        var pending = await Interrupt(key);
        var writes = fake.Writes;
        Review().Cancel();
        var restarted = Review(true);
        Assert.True(restarted.Locked);
        Assert.False(restarted.CanConfirm);
        await restarted.KeepAsync();
        Assert.True(restarted.Succeeded,restarted.Message);
        Assert.Equal(writes,fake.Writes);
        var saved = Journal.Read();
        Assert.Null(saved.Pending);
        Assert.Equal(pending.BeforeId,saved.FirstId);
        Assert.Null(saved.PreviousId);
        Assert.False(Review().Locked);
    }

    [Fact]
    public async Task UncommittedCompletionCannotDiscardFirstBackup()
    {
        var pending = await Interrupt("Arrow");
        var journal = Journal;
        using (journal.Acquire())
        {
            var committed = journal.Read();
            journal.Save(committed with { Pending = null });
            File.Move(Path.Combine(store.Root,"state.json"),Path.Combine(store.Root,"pending.tmp"));
            File.Move(Path.Combine(store.Root,"previous.json"),Path.Combine(store.Root,"state.json"));
        }
        var vm = Review();
        Assert.True(vm.Locked);
        Assert.True(vm.CanRecover);
        await vm.KeepAsync();
        Assert.Equal(pending.BeforeId,Journal.Read().FirstId);
        Assert.Null(Journal.Read().PreviousId);
    }

    [Fact]
    public async Task SecondInterruptedApplyKeepsExistingCheckpoints()
    {
        await Review(true).ConfirmAsync();
        var before = Journal.Read();
        await Interrupt("Arrow");
        await Review().KeepAsync();
        Assert.Equal(before.FirstId,Journal.Read().FirstId);
        Assert.Equal(before.PreviousId,Journal.Read().PreviousId);
    }

    [Fact]
    public async Task RestartAllowsPreviewAndRetryAfterRecoveryFailure()
    {
        await Interrupt("Help");
        using var vm = new ViewModels.BrowseViewModel(fake,true,store);
        await vm.RefreshAsync();
        Assert.False(vm.CanReview);
        Assert.True(vm.CanInspect);
        Assert.Equal(17,vm.Tiles.Count);
        var review = await vm.ReviewApplyAsync(store);
        fake.FailAt = "Arrow";
        await review.RecoverAsync();
        Assert.False(review.Succeeded);
        Assert.True(review.CanRecover);
        Assert.NotNull(Journal.Read().Pending?.RecoveryId);
        Assert.Equal(fake.State.Registered[0].Roles[1],fake.State.Active.Roles[1]);
        fake.FailAt = null;
        await review.RecoverAsync();
        Assert.True(review.Succeeded,review.Message);
        await vm.RefreshAsync();
        Assert.True(vm.CanReview);
    }

    [Fact]
    public async Task RecoverOnlyAttemptedTargetsAndRecheckConsent()
    {
        await Interrupt("Help");
        var old = Review();
        fake.ExternalChange("Person","");
        await old.RecoverAsync();
        Assert.False(old.Succeeded);
        var vm = Review();
        await vm.RecoverAsync();
        Assert.True(vm.Succeeded,vm.Message);
        Assert.Equal("",fake.State.Active.Roles.Last().Raw);
        Assert.Null(fake.State.Active.Roles.First().Raw);
        Assert.Empty(fake.State.Active.Name);
        Assert.Null(Journal.Read().FirstId);
        Assert.Null(Journal.Read().PreviousId);
        Assert.True(Directory.GetFiles(Path.Combine(store.Root,"snapshots")).Length >= 2);
    }

    [Fact]
    public async Task RollbackPreservesExternalEditAndRevertsOtherRoles()
    {
        fake.AfterChange = key =>
        {
            if (key != "Help") return;
            fake.AfterChange = null;
            fake.ExternalChange("Arrow","");
            throw new IOException();
        };
        var vm = Review();
        await vm.ConfirmAsync();
        Assert.Contains("Arrow",vm.Message);
        Assert.Equal("",fake.State.Active.Roles[0].Raw);
        Assert.Null(fake.State.Active.Roles[1].Raw);
        Assert.True(vm.Locked);
    }

    [Fact]
    public async Task FailureBeforeAndAfterEachRoleRestoresOriginalValues()
    {
        foreach (string role in RoleBinding.Keys)
        foreach (bool after in new[]{false,true})
        {
            fake.FailAt = after ? null : role;
            fake.AfterChange = key =>
            {
                if (after && key == role) { fake.AfterChange = null; throw new IOException(); }
            };
            var vm = Review();
            await vm.ConfirmAsync();
            Assert.False(vm.Succeeded);
            Assert.Null(Journal.Read().Pending);
            Assert.All(fake.State.Active.Roles,r => Assert.Null(r.Raw));
            Assert.Empty(fake.State.Active.Name);
        }
    }
}
