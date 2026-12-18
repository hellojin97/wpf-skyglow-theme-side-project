using System.IO;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Tests;

public sealed class JournalTests : IDisposable
{
    private readonly UserStore store = UserStore.ForTest(Guid.NewGuid().ToString("N"));

    [Fact]
    public void GenerationsAreVerifiedAndConcurrentChangesRejected()
    {
        var journal = new JournalStore(store);
        using var lease = journal.Acquire();
        Assert.ThrowsAny<IOException>(() => new JournalStore(store).Acquire());
        var initial = journal.Read();
        var saved = journal.Save(initial);
        var updated = journal.Save(saved);
        Assert.Equal(2,updated.Generation);
        Assert.ThrowsAny<IOException>(() => journal.Save(saved));
        Assert.True(File.Exists(Path.Combine(store.Root,"previous.json")));
        File.WriteAllText(Path.Combine(store.Root,"pending.tmp"),"interrupted");
        Assert.Throws<InvalidDataException>(() => journal.Read());
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{}")]
    public void InvalidJournalIsNotOverwritten(string bad)
    {
        var journal = new JournalStore(store);
        using var lease = journal.Acquire();
        string path = Path.Combine(store.Root,"state.json");
        File.WriteAllText(path,bad);
        Assert.Throws<InvalidDataException>(() => journal.Read());
        Assert.Equal(bad,File.ReadAllText(path));
    }

    [Fact]
    public void RejectsOtherAccountUnknownVersionAndUnlockedWrites()
    {
        var journal = new JournalStore(store);
        var start = journal.Read();
        Assert.Throws<InvalidOperationException>(() => journal.Save(start));
        using var lease = journal.Acquire();
        Assert.Throws<UnauthorizedAccessException>(() => journal.Save(start with { Owner = "other" }));
        Assert.Throws<InvalidDataException>(() => journal.Save(start with { Version = 99 }));
        Assert.False(File.Exists(Path.Combine(store.Root,"state.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(store.Root)) Directory.Delete(store.Root,true);
    }
}
