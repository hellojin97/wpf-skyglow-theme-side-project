using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Tests.Fakes;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Tests;

public abstract class ApplyFixture : IDisposable
{
    protected readonly UserStore store = UserStore.ForTest(Guid.NewGuid().ToString("N"));
    protected readonly FakeCursorSettings fake = new();
    protected JournalStore Journal => new(store);
    protected ApplyViewModel Review(bool pulse = false) => new(fake,store,CursorCatalog.Load().Candidate(pulse));

    protected ApplyFixture()
    {
        Directory.CreateDirectory(store.Root);
        Scheme Install(bool pulse)
        {
            var scheme = CursorCatalog.Load().Candidate(pulse);
            return new Scheme(Source.User,scheme.Name,scheme.Roles.Select(r =>
            {
                string path = Path.Combine(store.Root,r.Raw!);
                File.Copy(Path.Combine(CursorCatalog.Directory,r.Raw!),path,true);
                return r with { Raw = path, Kind = Microsoft.Win32.RegistryValueKind.ExpandString };
            }));
        }
        fake.State = new(Scheme.Empty(),[Install(false),Install(true)]);
    }

    public void Dispose() => Directory.Delete(store.Root,true);
}

public sealed class ApplyContractTests : ApplyFixture
{
    [Fact]
    public async Task RequiresRegistrationApprovalAndFreshFiles()
    {
        var original = fake.State;
        fake.State = original with { Registered = [] };
        Assert.False(Review().CanConfirm);
        fake.State = original;
        var cancelled = Review();
        cancelled.Cancel();
        await cancelled.ConfirmAsync();
        var stale = Review();
        fake.ExternalChange("Hand","");
        await stale.ConfirmAsync();
        Assert.False(stale.Succeeded);
        var changed = Review();
        File.AppendAllText(fake.State.Registered[0].Roles[3].Raw!,"changed");
        await changed.ConfirmAsync();
        Assert.Contains("Wait",changed.Message);
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public async Task OnlyOneSubmissionAndOnlyActiveValuesChange()
    {
        var list = fake.State.Registered;
        var vm = Review();
        await Task.WhenAll(vm.ConfirmAsync(),vm.ConfirmAsync());
        Assert.True(vm.Succeeded,vm.Message);
        Assert.Same(list,fake.State.Registered);
        Assert.Equal(list[0].Name,fake.State.Active.Name);
        Assert.Equal(list[0].Roles,fake.State.Active.Roles);
        Assert.Equal(1,fake.Reloads);
        Assert.False(Review().CanConfirm);
    }

    [Fact]
    public async Task WindowDefaultsToCancelAndClosingRevokesApproval()
    {
        using var vm = new BrowseViewModel(fake,true,store);
        await vm.RefreshAsync();
        var model = await vm.ReviewApplyAsync(store);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var view = new Views.RecoveryView(model);
                var cancel = Assert.IsType<System.Windows.Controls.Button>(view.FindName("CancelAction"));
                Assert.True(cancel.IsCancel);
                Assert.Same(cancel,System.Windows.Input.FocusManager.GetFocusedElement(view));
                view.Close();
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
        await model.ConfirmAsync();
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public async Task DeniedAccessStopsWithoutElevation()
    {
        var vm = Review();
        fake.BeforeRead = _ => throw new UnauthorizedAccessException();
        await vm.ConfirmAsync();
        Assert.Contains("권한",vm.Message);
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public async Task FailedReloadOffersRetryAndKeepsBackup()
    {
        fake.FailAt = "Reload";
        var vm = Review();
        await vm.ConfirmAsync();
        Assert.False(vm.Succeeded);
        Assert.Contains("미복구",vm.Message);
        Assert.True(vm.CanRecover);
        Assert.NotNull(Journal.Read().Pending);
        fake.FailAt = null;
        await vm.RecoverAsync();
        Assert.True(vm.Succeeded,vm.Message);
        Assert.Null(Journal.Read().Pending);
    }
}
