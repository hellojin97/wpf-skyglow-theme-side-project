using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Tests.Fakes;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Tests;

public sealed class RegistrationFailureTests : IDisposable
{
    private readonly UserStore store = UserStore.ForTest(Guid.NewGuid().ToString("N"));
    private readonly FakeCursorSettings fake = new();

    private readonly List<BrowseViewModel> browsers = [];

    private async Task<RegisterViewModel> Review()
    {
        var vm = new BrowseViewModel(fake);
        browsers.Add(vm);
        await vm.RefreshAsync();
        return vm.Review(store);
    }

    [Fact]
    public async Task FileCopyBlockedDoesNotRegister()
    {
        var dialog = await Review();
        Directory.CreateDirectory(store.Root);
        string blocker = Path.Combine(store.Root,"assets");
        File.WriteAllText(blocker,"keep");
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Contains("Arrow.cur",dialog.Message);
        Assert.Equal("keep",File.ReadAllText(blocker));
        Assert.Equal(0,fake.Writes);
        Assert.Null(new JournalStore(store).Read().Pending);
    }

    [Fact]
    public async Task ExternalChangeJustBeforeRegistrationPreservesOtherScheme()
    {
        var dialog = await Review();
        var inserted = Scheme.Empty(dialog.Name);
        fake.BeforeRead = count =>
        {
            if (count == 3) fake.State = fake.State with { Registered = [inserted] };
        };
        await dialog.ConfirmAsync();
        Assert.Equal(0,fake.Writes);
        Assert.Same(inserted,Assert.Single(fake.State.Registered));
        Assert.False(dialog.Succeeded);
        Assert.Null(new JournalStore(store).Read().Pending);
        Assert.Empty(Directory.GetFiles(store.Root,"*.ani",SearchOption.AllDirectories));
    }

    [Fact]
    public async Task RollbackKeepsNewFileReferencedByAnExpandedPath()
    {
        var dialog = await Review();
        string? referenced = null;
        fake.AfterRegister = () =>
        {
            referenced = fake.State.Registered.Single().Roles[0].Raw!;
            var raw = Path.Combine("%TEMP%",Path.GetRelativePath(Path.GetTempPath(),referenced));
            fake.ExternalChange("Arrow",raw);
        };
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Empty(fake.State.Registered);
        Assert.True(File.Exists(referenced));
        Assert.NotNull(new JournalStore(store).Read().Pending);
    }

    [Fact]
    public async Task ExternalReplacementDuringRollbackIsNeverRemoved()
    {
        var dialog = await Review();
        var replacement = Scheme.Empty(dialog.Name);
        fake.AfterRegister = () => fake.State = fake.State with { Registered = [replacement] };
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Contains("미복구",dialog.Message);
        Assert.Same(replacement,Assert.Single(fake.State.Registered));
        Assert.Equal(1,fake.Writes);
        Assert.NotNull(new JournalStore(store).Read().Pending);
    }

    [Fact]
    public async Task ExternalChangeInvalidatesApproval()
    {
        var dialog = await Review();
        fake.ExternalChange("Arrow","changed");
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Contains("다시",dialog.Message);
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public async Task BackupBlockedBeforeAnyWrite()
    {
        var dialog = await Review();
        Directory.CreateDirectory(Path.Combine(store.Root,"state.json"));
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Equal(0,fake.Writes);
        Assert.Empty(Directory.GetFiles(store.Root,"*.cur",SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("Register")]
    [InlineData("AfterRegister")]
    public async Task FailureRollsBackOnlyOwnedEntries(string point)
    {
        var existing = Scheme.Empty("keep");
        fake.State = fake.State with { Registered = [existing] };
        var dialog = await Review();
        fake.FailAt = point;
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Same(existing,Assert.Single(fake.State.Registered));
        Assert.Empty(Directory.GetFiles(store.Root,"*.cur",SearchOption.AllDirectories));
        Assert.Null(new JournalStore(store).Read().Pending);
    }

    [Fact]
    public async Task FailedRollbackKeepsBackupAndFilesAndLocksNextChange()
    {
        var dialog = await Review();
        fake.FailAt = "AfterRegister";
        fake.BlockRemoval = true;
        await dialog.ConfirmAsync();
        Assert.Contains("미복구",dialog.Message);
        var saved = new JournalStore(store).Read();
        Assert.NotNull(saved.Pending);
        Assert.All(Assert.Single(fake.State.Registered).Roles,r => Assert.True(File.Exists(r.Raw)));
        await (await Review()).ConfirmAsync();
        Assert.Equal(saved.Generation,new JournalStore(store).Read().Generation);
        fake.BlockRemoval = false;
        fake.FailAt = null;
        var retry = new ViewModels.ApplyViewModel(fake,store,CursorCatalog.Load().Candidate(false));
        await retry.RecoverAsync();
        Assert.True(retry.Succeeded,retry.Message);
        Assert.Empty(fake.State.Registered);
        Assert.Null(new JournalStore(store).Read().Pending);
        Assert.Empty(Directory.GetFiles(store.Root,"*.cur",SearchOption.AllDirectories));
    }

    public void Dispose()
    {
        foreach (var browser in browsers) browser.Dispose();
        if (Directory.Exists(store.Root)) Directory.Delete(store.Root,true);
    }
}
