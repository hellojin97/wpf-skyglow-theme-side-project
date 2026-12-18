using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Tests;

public sealed class CopyRetentionTests : ApplyFixture
{
    private string Orphan()
    {
        var roles = Scheme.Empty().Roles.ToArray();
        roles[0] = fake.State.Registered[1].Roles[0];
        new SnapshotStore(store).Capture(new Scheme(Source.Active,"old",roles));
        return store.Copy(roles[0].Sha256!,"ani");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CleanupFailureDoesNotFailApplyAndRetryRechecksReferences(bool referenced)
    {
        var path = Orphan();
        using (File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            var apply = Review();
            await apply.ConfirmAsync();
            Assert.True(apply.Succeeded,apply.Message);
            Assert.Contains("정리",apply.Message);
        }
        Assert.True(File.Exists(path));
        if (referenced)
        {
            var roles = Scheme.Empty().Roles.ToArray();
            roles[0] = fake.State.Registered[1].Roles[0] with { Raw = path };
            fake.State = fake.State with { Registered = [..fake.State.Registered,new Scheme(Source.User,"shared",roles)] };
        }
        var next = Review(true);
        await next.ConfirmAsync();
        Assert.True(next.Succeeded,next.Message);
        Assert.Equal(referenced,File.Exists(path));
    }

    [Fact]
    public async Task ActiveSharedAndUnownedFilesSurviveCleanup()
    {
        var path = Orphan();
        var unmanaged = store.Copy(new string('D',64),"cur");
        File.WriteAllText(unmanaged,"external");
        var list = fake.State.Registered;
        var pulse = new Scheme(Source.User,list[1].Name,list[1].Roles.Select(r =>
            r.Key == "Arrow" ? r with { Raw = path } : r));
        fake.State = fake.State with { Registered = [list[0],pulse] };
        var apply = Review(true);
        await apply.ConfirmAsync();
        Assert.True(apply.Succeeded,apply.Message);
        Assert.True(File.Exists(path));
        fake.State = fake.State with { Registered = list };
        await Review().ConfirmAsync();
        Assert.True(File.Exists(path));
        Assert.Equal("external",File.ReadAllText(unmanaged));
        Assert.NotNull(new SnapshotStore(store).Read(Journal.Read().PreviousId!.Value));
    }

    [Fact]
    public async Task UnknownReferencesAndFailedChangesPreserveCopies()
    {
        var path = Orphan();
        fake.FailAt = "Arrow";
        await Review().ConfirmAsync();
        Assert.True(File.Exists(path));
        fake.FailAt = null;
        fake.State = fake.State with { Warning = "unreadable" };
        var apply = Review();
        await apply.ConfirmAsync();
        Assert.True(apply.Succeeded);
        Assert.True(File.Exists(path));
        Assert.Contains("정리",apply.Message);
    }
}
