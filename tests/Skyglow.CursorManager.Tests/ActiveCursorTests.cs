using System.IO;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.ViewModels;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Tests;

public sealed class ActiveCursorTests : ApplyFixture
{
    [Fact]
    public async Task LegacyRegistrationRemainsUnchangedWhileActiveRolesUseWindowsFormat()
    {
        var candidate = fake.State.Registered[0];
        var legacy = new Scheme(Source.User,candidate.Name,
            candidate.Roles.Select(r => r with { Kind = RegistryValueKind.String }));
        fake.State = fake.State with { Registered = [legacy] };
        var vm = Review();
        await vm.ConfirmAsync();
        Assert.True(vm.Succeeded,vm.Message);
        Assert.Same(legacy,Assert.Single(fake.State.Registered));
        Assert.All(fake.State.Active.Roles,r => Assert.Equal(RegistryValueKind.ExpandString,r.Kind));
        Assert.False(Review().CanConfirm);
    }

    [Fact]
    public async Task ClosingWhileRecoveryIsDeferredReleasesPreviewAndKeepsBackup()
    {
        fake.FailAt = "Reload";
        await Review().ConfirmAsync();
        var pending = Assert.IsType<Operations.PendingOperation>(Journal.Read().Pending);
        using var vm = new BrowseViewModel(fake,false,store);
        await vm.RefreshAsync();
        Assert.True(vm.Locked);
        Assert.False(vm.CanRestore);
        Assert.False(vm.CanReview);
        Assert.True(vm.Playing);
        var writes = fake.Writes;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new Views.MainWindow(vm,store);
                window.Close();
                Assert.Null(window.DataContext);
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
        Assert.False(vm.Playing);
        Assert.Empty(vm.Tiles);
        Assert.Equal(writes,fake.Writes);
        Assert.Equal(pending.Id,Journal.Read().Pending?.Id);
        using var lease = Journal.Acquire();
    }

    [Theory]
    [InlineData(null,null)]
    [InlineData(RegistryValueKind.String,2)]
    [InlineData(RegistryValueKind.ExpandString,0)]
    public async Task RestorePreservesNamePresenceTypeAndSource(RegistryValueKind? kind,int? source)
    {
        var initial = new Scheme(Source.Active,"",Scheme.Empty().Roles,nameKind:kind,schemeSource:source);
        fake.State = fake.State with { Active = initial };
        var apply = Review();
        await apply.ConfirmAsync();
        Assert.True(apply.Succeeded,apply.Message);
        Assert.Equal(1,fake.State.Active.SchemeSource);
        var before = new SnapshotStore(store).Read(Journal.Read().FirstId!.Value);
        Assert.Equal(kind,before.NameKind);
        Assert.Equal(source,before.SchemeSource);
        var restore = new RestoreViewModel(fake,store);
        var dialog = restore.Review(Assert.Single(restore.Options));
        await dialog.ConfirmAsync();
        Assert.True(dialog.Succeeded,dialog.Message);
        Assert.Equal(kind,fake.State.Active.NameKind);
        Assert.Equal(source,fake.State.Active.SchemeSource);
        Assert.Equal(2,fake.Reloads);
    }

    [Fact]
    public async Task ExternalSourceEditSurvivesRollback()
    {
        fake.AfterChange = key =>
        {
            if (key != "Arrow") return;
            fake.AfterChange = null;
            var active = fake.State.Active;
            fake.State = fake.State with { Active = new Scheme(Source.Active,active.Name,active.Roles,schemeSource:2) };
            throw new IOException();
        };
        var dialog = Review();
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Equal(2,fake.State.Active.SchemeSource);
        Assert.Contains("Scheme Source",dialog.Message);
        Assert.True(dialog.CanRecover);
        Assert.Equal(1,fake.Reloads);
    }

    [Fact]
    public async Task ReloadMismatchRequiresRollbackAndSecondReload()
    {
        fake.AfterReload = () =>
        {
            fake.AfterReload = null;
            fake.ExternalChange("Person","");
        };
        var dialog = Review();
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.True(dialog.Locked);
        Assert.Equal(2,fake.Reloads);
        Assert.Equal("",fake.State.Active.Roles.Last().Raw);
        Assert.Null(fake.State.Active.Roles.First().Raw);
        Assert.Null(Journal.Read().FirstId);
    }

    [Fact]
    public void MatchingPersonNeedsNoReplacement()
    {
        PersonCursor.Correct(() => true,() => throw new IOException(),() => throw new IOException());
    }

    [Fact]
    public void ChangedPersonIsNeverOverwritten()
    {
        bool replaced = false;
        Assert.Throws<IOException>(() => PersonCursor.Correct(() => false,() => false,() => replaced = true));
        Assert.False(replaced);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PersonCorrectionIsVerifiedOnce(bool effective)
    {
        int writes = 0, reads = 0;
        void Run() => PersonCursor.Correct(() => ++reads == 2 && effective,() => true,() => writes++);
        if (effective) Run();
        else Assert.Throws<IOException>(Run);
        Assert.Equal(1,writes);
        Assert.Equal(2,reads);
    }

    [Fact]
    public async Task FailedPersonVerificationReloadsTheOriginalRole()
    {
        var original = fake.State.Active.Roles.Last();
        fake.AfterReload = () => { fake.AfterReload = null; throw new IOException(); };
        var dialog = Review();
        await dialog.ConfirmAsync();
        Assert.False(dialog.Succeeded);
        Assert.Equal(new[] { fake.State.Registered[0].Roles.Last(),original },fake.PersonTargets);
        Assert.Equal(original,fake.State.Active.Roles.Last());
        Assert.Null(Journal.Read().Pending);
    }

    [Fact]
    public void NativeConversionPreservesAbsenceAndRejectsUnrelatedValues()
    {
        Assert.Null(ActiveCursorSettings.Encode(new("Arrow",null,null)));
        Assert.Equal("",ActiveCursorSettings.Encode(new("Help",RegistryValueKind.String,"")));
        Assert.Equal(1,ActiveCursorSettings.Encode(new("Scheme Source",RegistryValueKind.DWord,"1")));
        Assert.Throws<InvalidDataException>(() => ActiveCursorSettings.Encode(new("CursorBaseSize",RegistryValueKind.DWord,"32")));
        Assert.Throws<InvalidDataException>(() => ActiveCursorSettings.Encode(new("Arrow",RegistryValueKind.DWord,"1")));
    }
}
