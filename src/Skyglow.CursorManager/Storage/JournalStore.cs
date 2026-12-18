using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Skyglow.CursorManager.Storage;

public sealed class JournalStore(UserStore store)
{
    private sealed record Envelope(string Payload, string Digest);
    private FileStream? lease;
    private string Current => store.JournalFile("state.json");
    private string Temporary => store.JournalFile("pending.tmp");
    private string Previous => store.JournalFile("previous.json");

    public FileStream Acquire()
    {
        if (store.IsLive) throw new UnauthorizedAccessException("실제 쓰기 잠금");
        return AcquireRegistration();
    }

    internal FileStream AcquireRegistration()
    {
        Directory.CreateDirectory(store.Root);
        return lease = new FileStream(store.JournalFile("operation.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private void Validate(OperationJournal state)
    {
        if (state.Version != 1 || state.Generation < 0 ||
            state.Pending is { } op && (op.Id == Guid.Empty || op.BeforeId == Guid.Empty ||
            op.Items is not { Length: > 0 } || op.Items.Any(i => i == null || !Enum.IsDefined(i.Status)) ||
            !(op.Kind == "Register" && op.BeforeId == op.Backup?.Id ||
              op.Kind is ("Apply" or "Restore") && op.Backup == null && op.Items.Select(i => i.Key)
                  .SequenceEqual(new[] { "Name" }.Concat(Cursors.RoleBinding.Keys).Where(key => op.Items.Any(i => i.Key == key))))))
            throw new InvalidDataException("지원하지 않는 작업 기록");
        if (state.Owner != store.Owner) throw new UnauthorizedAccessException("계정 불일치");
    }

    private OperationJournal ReadVerified(string file)
    {
        try
        {
            var data = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(file));
            if (data?.Payload == null || data.Digest == null) throw new InvalidDataException();
            byte[] bytes = Convert.FromBase64String(data.Payload);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != data.Digest) throw new InvalidDataException();
            var state = JsonSerializer.Deserialize<OperationJournal>(bytes) ?? throw new InvalidDataException();
            Validate(state);
            return state;
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            throw new InvalidDataException("작업 기록 손상",e);
        }
    }

    public OperationJournal Read()
    {
        if (Path.Exists(Temporary)) throw new InvalidDataException("기록 교체 중단");
        return Committed();
    }

    // An uncommitted completion must never clear the last durable pending operation.
    internal OperationJournal Inspect(bool confirmed = false)
    {
        var state = Committed();
        if (!Path.Exists(Temporary)) return state;
        var next = ReadVerified(Temporary);
        if (next.Generation != state.Generation + 1)
            throw new InvalidDataException("기록 세대 불일치");
        if (state.Pending == null && next.Pending != null &&
            next.Pending.Items.All(i => i.Status == Operations.Progress.Planned) &&
            state.FirstId == next.FirstId && state.PreviousId == next.PreviousId)
        {
            if (confirmed)
            {
                if (lease?.CanWrite != true) throw new InvalidOperationException();
                if (File.Exists(Current)) File.Replace(Temporary,Current,Previous);
                else File.Move(Temporary,Current);
            }
            return next;
        }
        if (state.Pending == null ||
            next.Pending != null && next.Pending.Id != state.Pending.Id)
            throw new InvalidDataException("기록 교체 중단");
        if (confirmed)
        {
            if (lease?.CanWrite != true) throw new InvalidOperationException();
            File.Move(Temporary,store.JournalFile($"interrupted-{Guid.NewGuid():N}.json"));
        }
        return state;
    }

    private OperationJournal Committed()
    {
        if (Path.Exists(Current))
        {
            var state = ReadVerified(Current);
            if (Path.Exists(Previous) && ReadVerified(Previous).Generation != state.Generation - 1)
                throw new InvalidDataException("이전 기록 세대 불일치");
            return state;
        }
        if (Path.Exists(Previous)) throw new InvalidDataException("현재 기록 없음");
        return new(store.Owner);
    }

    public OperationJournal Save(OperationJournal state)
    {
        if (lease == null || !lease.CanWrite) throw new InvalidOperationException("작업 잠금 필요");
        if (store.IsLive && state.Pending is { Kind: not "Register" })
            throw new UnauthorizedAccessException("등록만 허용됩니다.");
        Validate(state);
        if (Read().Generation != state.Generation) throw new IOException("기록 세대 변경");
        var next = state with { Generation = checked(state.Generation + 1) };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(next);
        var data = new Envelope(Convert.ToBase64String(bytes),Convert.ToHexString(SHA256.HashData(bytes)));
        using (var output = new FileStream(Temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(output,data);
            output.Flush(true);
        }
        var verified = ReadVerified(Temporary);
        if (!JsonSerializer.SerializeToUtf8Bytes(verified).SequenceEqual(bytes))
            throw new InvalidDataException("저장 결과 불일치");
        if (File.Exists(Current)) File.Replace(Temporary,Current,Previous);
        else File.Move(Temporary,Current);
        return verified;
    }
}
