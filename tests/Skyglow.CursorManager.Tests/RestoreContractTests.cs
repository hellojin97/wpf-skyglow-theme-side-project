using System.IO;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Tests;

public sealed class RestoreContractTests : ApplyFixture
{
    [Fact]
    public async Task DialogOffersOnlyRecordedChoicesAndDefaultsToCancel()
    {
        await Review().ConfirmAsync();
        await Review(true).ConfirmAsync();
        var vm = new RestoreViewModel(fake,store);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var view = new Views.RestoreView(vm);
                var list = (System.Windows.Controls.ListBox)view.FindName("Choices");
                var button = (System.Windows.Controls.Button)view.FindName("Review");
                view.Dispatcher.Invoke(() => { },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.Equal(2,list.Items.Count);
                list.SelectedIndex = 1;
                Assert.True(button.IsEnabled);
                var model = vm.Review(vm.Options[1]);
                var confirm = new Views.ConfirmChange(model);
                Assert.Same(confirm.FindName("CancelAction"),System.Windows.Input.FocusManager.GetFocusedElement(confirm));
                confirm.Close();
                Assert.False(model.CanConfirm);
                view.Close();
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [Fact]
    public async Task MissingSharedAndCancelledChoices()
    {
        var empty = new RestoreViewModel(fake,store);
        Assert.Empty(empty.Options);
        Assert.Contains("기록 없음",empty.Message);
        await Review().ConfirmAsync();
        var state = Journal.Read();
        var vm = new RestoreViewModel(fake,store);
        var option = Assert.Single(vm.Options);
        Assert.Contains("최초",option.Label);
        Assert.Contains("직전",option.Label);
        var snap = new SnapshotStore(store).Read(state.FirstId!.Value);
        Assert.Contains(snap.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),option.Label);
        Assert.Contains("사용자 지정",option.Label);
        Assert.Contains("Arrow",option.Difference);
        var confirm = vm.Review(option);
        confirm.Cancel();
        await confirm.ConfirmAsync();
        Assert.Equal(state.Generation,Journal.Read().Generation);
    }

    [Fact]
    public async Task OneCorruptCandidateDoesNotHideAnother()
    {
        await Review().ConfirmAsync();
        await Review(true).ConfirmAsync();
        var state = Journal.Read();
        File.WriteAllText(Path.Combine(store.Root,"snapshots",state.FirstId!.Value.ToString("N")+".json"),"bad");
        var vm = new RestoreViewModel(fake,store);
        Assert.Contains("손상",vm.Message);
        Assert.Contains("직전",Assert.Single(vm.Options).Label);
    }

    [Fact]
    public async Task StaleApprovalCannotAdvanceCheckpoints()
    {
        await Review().ConfirmAsync();
        var vm = new RestoreViewModel(fake,store);
        var dialog = vm.Review(vm.Options.Single());
        fake.ExternalChange("Arrow","");
        var writes = fake.Writes;
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Equal(writes,fake.Writes);
    }
}
