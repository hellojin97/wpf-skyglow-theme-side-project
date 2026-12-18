using System.IO;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Tests;

public sealed class SnapshotTests : ApplyFixture
{
    [Fact]
    public async Task VerifiedCopiesAndCheckpointsSurviveRestart()
    {
        var first = Review();
        await first.ConfirmAsync();
        var a = Journal.Read();
        Assert.NotNull(a.FirstId);
        Assert.Equal(a.FirstId,a.PreviousId);
        var second = Review(true);
        await second.ConfirmAsync();
        Assert.True(second.Succeeded,second.Message);
        var b = Journal.Read();
        Assert.Equal(a.FirstId,b.FirstId);
        Assert.NotEqual(b.FirstId,b.PreviousId);
        var snapshots = new SnapshotStore(store);
        var before = snapshots.Read(b.PreviousId!.Value);
        Assert.Equal(17,before.Roles.Length);
        var arrow = before.Roles[0];
        File.Delete(arrow.Raw!);
        Assert.True(File.Exists(snapshots.Resolve(arrow).Raw));
        File.AppendAllText(store.Copy(arrow.Sha256!,"cur"),"bad");
        Assert.Throws<InvalidDataException>(() => snapshots.Read(before.Id));
    }

    [Fact]
    public async Task MissingOrChangedPersonalFileBlocksWrites()
    {
        fake.State = fake.State with { Active = fake.State.Registered[1] };
        var vm = Review();
        string file = fake.State.Active.Roles[0].Raw!;
        File.AppendAllText(file,"changed");
        await vm.ConfirmAsync();
        Assert.Equal(0,fake.Writes);
        File.Delete(file);
        await Review().ConfirmAsync();
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public async Task PersonalFileChangedDuringBackupInvalidatesApproval()
    {
        var role = fake.State.Registered[0].Roles[0];
        var personal = Path.Combine(store.Root,"personal.cur");
        File.Copy(role.Raw!,personal);
        fake.State = fake.State with { Active = new Cursors.Scheme(Cursors.Source.Active,"custom",
            fake.State.Active.Roles.Select(r => r.Key == role.Key ? role with { Raw = personal } : r)) };
        var request = Review();
        fake.BeforeRead = _ =>
        {
            if (!File.Exists(store.Copy(role.Sha256!,"cur"))) return;
            fake.BeforeRead = null;
            File.AppendAllText(personal,"changed");
        };
        await request.ConfirmAsync();
        Assert.False(request.Succeeded);
        Assert.Contains("Arrow",request.Message);
        Assert.Equal(0,fake.Writes);
        Assert.Null(Journal.Read().FirstId);
    }

    [Fact]
    public async Task InterruptedJournalReplacementLocksChanges()
    {
        fake.AfterChange = key =>
        {
            if (key == "Arrow") File.WriteAllText(Path.Combine(store.Root,"pending.tmp"),"broken");
        };
        await Review().ConfirmAsync();
        Assert.True(Review().Locked);
        Assert.False(Review().CanConfirm);
        Assert.True(File.Exists(Path.Combine(store.Root,"state.json")));
    }
}
