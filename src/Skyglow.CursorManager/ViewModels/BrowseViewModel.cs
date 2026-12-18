using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Windows;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Operations;

namespace Skyglow.CursorManager.ViewModels;

public sealed class CursorTile(CursorAsset asset, string title, IReadOnlyList<BitmapSource> frames)
    : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private int index;
    public CursorAsset Asset => asset;
    public string Title => title;
    public string Caption => frames.Count == 0 ? "원본 확인 필요" : asset.Role;
    public BitmapSource? Image => frames.Count == 0 ? null : frames[index];
    public bool Animated => frames.Count > 1;

    internal void ReplaceFrames(IReadOnlyList<BitmapSource> next)
    {
        frames = next;
        if (index >= frames.Count) index = 0;
        PropertyChanged?.Invoke(this,new(null));
    }

    public void Advance(long ms)
    {
        if (!Animated) return;
        int next = asset.FrameAt(ms);
        if (index == next) return;
        index = next;
        PropertyChanged?.Invoke(this,new(nameof(Image)));
    }
}

public sealed class BrowseViewModel(ICursorSettings reader, bool reducedMotion = false, UserStore? storage = null)
    : INotifyPropertyChanged, IDisposable
{
    private static readonly string[] Titles = [
        "일반 선택","도움말 선택","작업 중","사용 중","정밀도 선택","텍스트 선택","필기","사용할 수 없음",
        "수직 크기 조절","수평 크기 조절","대각선 크기 조절 1","대각선 크기 조절 2",
        "이동","대체 선택","연결 선택","위치 선택","사람 선택"
    ];

    private readonly Stopwatch clock = new();
    private CursorState? state;
    private Scheme? candidate;
    private CancellationTokenSource? pending;
    private bool disposed;
    private bool paused = reducedMotion;
    private bool reduceMotion = reducedMotion;

    internal void SetReducedMotion(bool enabled)
    {
        reduceMotion = enabled;
        if (!enabled) return;
        paused = true;
        clock.Stop();
        Notify();
    }
    private int pixels = 32;
    private string? previewWarning;
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Pulse { get; private set; }
    public string PreviewName => Pulse ? "Skyglow Blue Pulse" : "Skyglow Classic";
    public string Description => Pulse ? "일반 선택에 파란빛이 은은하게 움직입니다." : "일반 선택은 정지된 포인터로 표시됩니다.";
    public bool Busy { get; private set; }
    public bool Playing => clock.IsRunning;
    public string PlaybackLabel => Playing ? "일시 정지" : "재생";
    public bool CanPlay => Tiles.Any(t => t.Animated);
    public IReadOnlyList<CursorTile> Tiles { get; private set; } = [];
    public CursorTile? Pointer => Tiles.FirstOrDefault();
    public IReadOnlyList<CursorTile> OtherRoles { get; private set; } = [];
    public IReadOnlyList<Scheme> List => state?.Registered ?? [];
    public string? Warning => previewWarning == null ? state?.Warning :
        state?.Warning == null ? previewWarning : $"{previewWarning} / {state.Warning}";
    public string ListStatus => Busy ? "불러오는 중…" : state == null ? "조회 실패" :
        List.Count == 0 ? "등록된 구성표 없음" : $"등록된 구성표   {List.Count}";

    public string ActiveName
    {
        get
        {
            if (state == null || state.Active.Error != null) return Busy ? "확인 중" : "확인 불가";
            var active = state.Active;
            if (active.Roles.All(r => !r.Exists.GetValueOrDefault())) return "사용자 지정";
            var matches = List.Where(s => active.SameRoles(s)).ToList();
            return matches.FirstOrDefault(s => string.Equals(s.Name,active.Name,StringComparison.OrdinalIgnoreCase))?.Name
                ?? (matches.Count == 1 ? matches[0].Name : "사용자 지정");
        }
    }

    public IReadOnlyList<string> ActiveRoles => state == null ? [] :
        state.Active.Roles.Select((r,i) => $"{Titles[i]}   ·   " +
            (r.Error != null ? "확인 불가" : !r.Exists.GetValueOrDefault() ? "미지정" :
            r.Raw == "" ? "기본값" : Path.GetFileName(r.Raw))).ToArray();

    public string Registration
    {
        get
        {
            if (Busy) return "불러오는 중…";
            if (candidate == null || state == null || previewWarning != null) return "확인 불가";
            return RegisterScheme.Describe(state,candidate).Split(" · ")[0];
        }
    }

    public bool Locked { get; private set; }
    public string ApplyLabel => Locked ? "미완료 작업 확인" : "적용 내용 확인";
    public bool CanRestore => !disposed && !Busy && !Locked && state != null;
    public Task<RestoreViewModel> RestoreAsync(UserStore store) =>
        Task.Run(() => new RestoreViewModel(reader,store));
    public bool CanInspect => !disposed && !Busy && (Locked || CanReview);
    public bool CanReview => !Locked && !disposed && !Busy && state != null && candidate != null && previewWarning == null;

    public Task<ApplyViewModel> ReviewApplyAsync(UserStore store)
    {
        if (!CanInspect) throw new InvalidOperationException("먼저 구성표를 확인해 주세요.");
        var selected = candidate ?? Scheme.Empty();
        return Task.Run(() => new ApplyViewModel(reader,store,selected));
    }

    private void CheckLock()
    {
        if (storage == null) return;
        try { Locked = new JournalStore(storage).Inspect().Pending != null; }
        catch (Exception e) when (ChangeCoordinator.Expected(e)) { Locked = true; }
    }

    public RegisterViewModel Review(UserStore store)
    {
        if (!CanReview) throw new InvalidOperationException("먼저 구성표를 확인해 주세요.");
        return new RegisterViewModel(new RegisterScheme(reader,store,state!,candidate!,
            Tiles.Select(t => t.Asset).ToArray()),RefreshRegistrationAsync);
    }

    internal async Task RefreshRegistrationAsync()
    {
        if (disposed) return;
        try
        {
            var current = await Task.Run(reader.Read);
            if (!disposed) state = current;
        }
        catch (Exception e) when (ChangeCoordinator.Expected(e))
        {
            state = null;
            previewWarning = "목록 조회 실패 · 다시 읽기를 눌러 주세요.";
        }
        if (!disposed) { CheckLock(); Notify(); }
    }

    public Task RefreshAsync() => LoadAsync(Pulse,true);
    public Task SelectAsync(bool pulse) => LoadAsync(pulse,false);
    public Task SetScaleAsync(double scale)
    {
        int next = scale <= 1 ? 32 : scale <= 1.5 ? 48 : 64;
        if (next == pixels) return Task.CompletedTask;
        pixels = next;
        return Busy || Tiles.Count == 0 ? LoadAsync(Pulse,false) : ResizeAsync(Tiles,next);
    }

    private async Task ResizeAsync(IReadOnlyList<CursorTile> original,int size)
    {
        // Preserve item containers, keyboard focus and playback while replacing only pixels.
        try
        {
            var frames = await Task.Run(() => original.Select(t => PreviewRenderer.Render(t.Asset,size)).ToArray());
            if (disposed || original != Tiles || pixels != size) return;
            for (int i=0;i<original.Count;i++) original[i].ReplaceFrames(frames[i]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception)
        {
            if (!disposed && original == Tiles && pixels == size) await LoadAsync(Pulse,false);
        }
    }

    private async Task LoadAsync(bool pulse, bool read)
    {
        if (disposed) return;
        pending?.Cancel();
        using var scope = new CancellationTokenSource();
        pending = scope;
        var token = scope.Token;
        int size = pixels;
        Busy = true;
        Pulse = pulse;
        candidate = null;
        previewWarning = null;
        Tiles = [];
        OtherRoles = [];
        if (reduceMotion) paused = true;
        clock.Reset();
        Notify();
        try
        {
            if (read || state == null)
            {
                try
                {
                    var current = await Task.Run(reader.Read,token);
                    token.ThrowIfCancellationRequested();
                    state = current;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    token.ThrowIfCancellationRequested();
                    state = null;
                }
            }
            var result = await Task.Run(() =>
            {
                var catalog = CursorCatalog.Load();
                var tiles = catalog.For(pulse).Select((asset,i) =>
                {
                    token.ThrowIfCancellationRequested();
                    try { return new CursorTile(asset,Titles[i],PreviewRenderer.Render(asset,size)); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception)
                    {
                        return new CursorTile(asset,Titles[i],[]);
                    }
                }).ToArray();
                return (Tiles:tiles, Candidate:catalog.Candidate(pulse));
            },token);
            token.ThrowIfCancellationRequested();
            candidate = result.Candidate;
            Tiles = result.Tiles;
            OtherRoles = result.Tiles[1..];
            var broken = Tiles.Where(t => t.Image == null).Select(t => t.Title).ToArray();
            if (broken.Length > 0) previewWarning = "원본 확인 필요 · " + string.Join(", ",broken);
            if (!paused && CanPlay) clock.Start();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (!token.IsCancellationRequested) previewWarning = "커서 원본 목록을 확인해 주세요.";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                if (state == null) previewWarning = "조회 실패 · 다시 읽기를 눌러 주세요. " + previewWarning;
                CheckLock();
                Busy = false;
                pending = null;
                Notify();
            }
        }
    }

    public void TogglePlayback()
    {
        if (!CanPlay) return;
        paused = Playing;
        if (paused) clock.Stop(); else clock.Start();
        Notify();
    }

    public void Tick()
    {
        if (Playing) foreach (var tile in Tiles) tile.Advance(clock.ElapsedMilliseconds);
    }

    private void Notify() => PropertyChanged?.Invoke(this,new(null));

    public void Dispose()
    {
        disposed = true;
        pending?.Cancel();
        clock.Stop();
        Tiles = [];
        OtherRoles = [];
    }
}
