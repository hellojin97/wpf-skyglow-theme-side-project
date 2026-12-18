using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Tests.Fakes;
using Skyglow.CursorManager.ViewModels;
using Skyglow.CursorManager.Views;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Tests;

public sealed class RegisterContractTests : IDisposable
{
    private readonly UserStore store = UserStore.ForTest(Guid.NewGuid().ToString("N"));
    private readonly FakeCursorSettings fake = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyApprovedCandidateIsAdded(bool pulse)
    {
        var active = fake.State.Active;
        using var vm = new BrowseViewModel(fake);
        await vm.SelectAsync(pulse);
        var preview = vm.Tiles;
        vm.TogglePlayback();
        var dialog = vm.Review(store);
        Assert.Contains(pulse ? "Blue Pulse" : "Classic", dialog.Name);
        Assert.Contains("유지", dialog.Impact);
        Assert.Contains("17", dialog.Impact);
        Assert.True(dialog.CanConfirm);
        Assert.Empty(fake.State.Registered);
        await Task.WhenAll(dialog.ConfirmAsync(),dialog.ConfirmAsync());
        Assert.True(dialog.Succeeded, dialog.Message);
        var added = Assert.Single(vm.List);
        Assert.Equal(dialog.Name,added.Name);
        Assert.All(added.Roles, role => Assert.True(File.Exists(role.Raw)));
        Assert.All(added.Roles, role => Assert.Equal(RegistryValueKind.ExpandString,role.Kind));
        var paths = added.Roles.Select(r => r.Raw!).ToArray();
        Assert.All(paths, path => Assert.True(Path.IsPathFullyQualified(path)));
        var raw = string.Join(",",paths);
        var reread = CursorReader.ParseScheme(Source.User,added.Name,added.Roles[0].Kind!.Value,raw);
        Assert.Equal(added.Roles,reread.Roles);
        Assert.True(CursorCatalog.Load().Candidate(pulse).SameRoles(reread));
        Assert.Same(active,fake.State.Active);
        Assert.Equal(1,fake.Writes);
        Assert.Equal("등록됨",vm.Registration);
        Assert.Same(preview,vm.Tiles);
        Assert.False(vm.Playing);
        Assert.Equal(pulse,vm.Pulse);
        Assert.False(vm.Review(store).CanConfirm);
        Assert.Null(new JournalStore(store).Read().Pending);
    }

    [Fact]
    public void BothStoredStringKindsPreservePathsAndFileIdentity()
    {
        var candidate = CursorCatalog.Load().Candidate(false);
        Directory.CreateDirectory(store.Root);
        var paths = candidate.Roles.Select(r =>
        {
            var path = Path.Combine(store.Root,r.Raw!);
            File.Copy(Path.Combine(CursorCatalog.Directory,r.Raw!),path);
            return path;
        }).ToArray();
        var plain = CursorReader.ParseScheme(Source.User,candidate.Name,RegistryValueKind.String,string.Join(",",paths));
        var variable = paths.Select(p => Path.Combine("%TEMP%",Path.GetRelativePath(Path.GetTempPath(),p))).ToArray();
        var expanded = CursorReader.ParseScheme(Source.User,candidate.Name,RegistryValueKind.ExpandString,string.Join(",",variable));
        Assert.Equal(paths,plain.Roles.Select(r => r.Raw));
        Assert.Equal(variable,expanded.Roles.Select(r => r.Raw));
        Assert.True(candidate.SameRoles(plain));
        Assert.True(candidate.SameRoles(expanded));
        Assert.Throws<InvalidDataException>(() => CursorReader.ParseScheme(Source.User,candidate.Name,
            RegistryValueKind.String,string.Join(",",paths) + ",extra"));
    }

    [Fact]
    public async Task RegistrationCanOnlyWriteToAnIsolatedStore()
    {
        using var vm = new BrowseViewModel(fake);
        await vm.RefreshAsync();
        Assert.Throws<InvalidOperationException>(() => vm.Review(UserStore.Current));
        Assert.Equal(0,fake.Writes);
        Assert.False(App.CanChangeActive);
    }

    [Fact]
    public async Task SameContentAtOtherPathsAndNameConflictsAreBlocked()
    {
        var original = CursorCatalog.Load().Candidate(false);
        var existing = new Scheme(Source.User,original.Name.ToUpperInvariant(),
            original.Roles.Select(r => r with { Kind = RegistryValueKind.String, Raw = "elsewhere/" + r.Raw }));
        fake.State = fake.State with { Registered = [existing] };
        using var vm = new BrowseViewModel(fake);
        await vm.RefreshAsync();
        Assert.Contains("등록됨",vm.Review(store).Message);
        fake.State = fake.State with { Registered = [new Scheme(Source.User,existing.Name,
            existing.Roles.Select(r => r.Key=="Help" ? r with { Sha256 = null } : r))] };
        await vm.RefreshAsync();
        var review = vm.Review(store);
        Assert.False(review.CanConfirm);
        Assert.Contains("Help",review.Message);
        await review.ConfirmAsync();
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public async Task CancelIsDefaultAndDoesNotWrite()
    {
        using var vm = new BrowseViewModel(fake);
        await vm.RefreshAsync();
        var model = vm.Review(store);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new ConfirmChange(model);
                var cancel = Assert.IsType<Button>(window.FindName("CancelAction"));
                Assert.True(cancel.IsCancel);
                Assert.Same(cancel,FocusManager.GetFocusedElement(window));
                window.Close();
            }
            catch(Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
        Assert.Equal(0,fake.Writes);
        Assert.False(Directory.Exists(store.Root));
    }

    public void Dispose()
    {
        if (Directory.Exists(store.Root)) Directory.Delete(store.Root,true);
    }
}
