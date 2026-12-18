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
        Directory.CreateDirectory(store.Root);
        return lease = new FileStream(store.JournalFile("operation.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private void Validate(OperationJournal state)
    {
        if (state.Version != 1 || state.Generation < 0 ||
            state.Pending is { } op && (op.Id == Guid.Empty || op.Backup == null ||
            op.Items is not { Length: > 0 } || op.BeforeId != op.Backup.Id))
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
        if (Path.Exists(Current)) return ReadVerified(Current);
        if (Path.Exists(Previous)) throw new InvalidDataException("현재 기록 없음");
        return new(store.Owner);
    }

    public OperationJournal Save(OperationJournal state)
    {
        if (lease == null || !lease.CanWrite) throw new InvalidOperationException("작업 잠금 필요");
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
