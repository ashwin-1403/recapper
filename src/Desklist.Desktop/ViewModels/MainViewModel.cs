using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desklist.Core;
using Desklist.Core.Export;
using Desklist.Core.Import;
using Desklist.Core.Models;
using Desklist.Core.Notes;
using Desklist.Core.Processing;
using Desklist.Core.Recording;
using Desklist.Core.Storage;
using Desklist.Core.Transcription;
using Desklist.Desktop.Services;

namespace Desklist.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const string WhisperModelKey = "whisper.model_path";
    public const string NotesProviderKey = "notes.provider";
    public const string NotesBaseUrlKey = "notes.base_url";
    public const string NotesModelKey = "notes.model";

    public const int NotesTab = 0;
    public const int TranscriptTab = 1;

    private readonly DesklistStore _store;
    private readonly IDialogService _dialogs;
    private readonly RecordingStateMachine _stateMachine = new();
    private readonly AudioRecorder _recorder;
    private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
    private readonly HttpMessageHandler _httpHandler = new SocketsHttpHandler();
    private Session? _recordingSession;
    private CancellationTokenSource? _processingCts;
    private bool _refreshing;
    private bool _loadingNotes;

    public MainViewModel(DesklistStore store, IDialogService dialogs)
    {
        _store = store;
        _dialogs = dialogs;
        _recorder = new AudioRecorder(_stateMachine);
        _stateMachine.Changed += (_, next) => App.Current.Dispatcher.Invoke(() =>
        {
            RecordingState = next;
            StartRecordingCommand.NotifyCanExecuteChanged();
            PauseResumeCommand.NotifyCanExecuteChanged();
            StopRecordingCommand.NotifyCanExecuteChanged();
        });
        _ticker.Tick += (_, _) =>
        {
            Elapsed = SessionExporter.Clock((long)_recorder.Elapsed.TotalMilliseconds);
            // Ease the meters down instead of dropping instantly: easier to read.
            MicLevel = Smooth(MicLevel, Math.Clamp(_recorder.MicLevelDb + 60, 0, 60));
            SystemLevel = Smooth(SystemLevel, Math.Clamp(_recorder.SystemLevelDb + 60, 0, 60));
        };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); IsToastVisible = false; };

        TranscriptView = CollectionViewSource.GetDefaultView(Segments);
        TranscriptView.Filter = o => o is SegmentItem s && s.Matches(TranscriptFilter);

        WhisperModelPath = store.GetSetting(WhisperModelKey) ?? "";
        NotesProvider = store.GetSetting(NotesProviderKey) ?? "extractive";
        NotesBaseUrl = store.GetSetting(NotesBaseUrlKey) ?? "http://localhost:11434/v1/";
        NotesModel = store.GetSetting(NotesModelKey) ?? "llama3.2";
        RefreshSessions();
    }

    private static double Smooth(double current, double target) => target >= current ? target : current + (target - current) * 0.35;

    // ---------- state ----------

    public ObservableCollection<Session> Sessions { get; } = [];
    public ObservableCollection<SegmentItem> Segments { get; } = [];
    public ICollectionView TranscriptView { get; }
    public ObservableCollection<SpeakerItem> Speakers { get; } = [];
    public ObservableCollection<SearchHit> SearchResults { get; } = [];
    public IReadOnlyList<string> NotesProviders { get; } = ["extractive", "llm"];

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(GenerateNotesCommand), nameof(TranscribeCommand), nameof(ExportCommand),
        nameof(DeleteCommand), nameof(SaveNotesCommand), nameof(RenameSessionCommand), nameof(CopyNotesCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowSession), nameof(ShowEmptyState))]
    private Session? _selectedSession;

    [ObservableProperty] private string _sessionTitle = "";
    [ObservableProperty] private string _notesMarkdown = "";
    [ObservableProperty] private bool _isNotesDirty;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private SearchHit? _selectedSearchHit;
    [ObservableProperty] private string _transcriptFilter = "";
    [ObservableProperty] private SegmentItem? _selectedSegment;
    [ObservableProperty] private int _selectedTab = NotesTab;
    [ObservableProperty] private int _speakerCount;
    [ObservableProperty] private int _wordCount;
    [ObservableProperty] private string _transcriptSummary = "";
    [ObservableProperty] private string _status = "Ready.";
    [ObservableProperty] private string _elapsed = "00:00";
    [ObservableProperty] private double _micLevel;
    [ObservableProperty] private double _systemLevel;
    [ObservableProperty] private RecordingState _recordingState = RecordingState.Idle;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowSession), nameof(ShowEmptyState))] private bool _isSettingsOpen;

    [ObservableProperty] private string _toastText = "";
    [ObservableProperty] private bool _toastIsError;
    [ObservableProperty] private bool _isToastVisible;

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(GenerateNotesCommand), nameof(TranscribeCommand), nameof(CancelProcessingCommand))]
    private bool _isProcessing;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(WhisperModelFound))] private string _whisperModelPath = "";
    [ObservableProperty] private string _notesProvider = "extractive";
    [ObservableProperty] private string _notesBaseUrl = "";
    [ObservableProperty] private string _notesModel = "";

    public bool HasSelection => SelectedSession is not null;
    public bool ShowSession => HasSelection && !IsSettingsOpen;
    public bool ShowEmptyState => !HasSelection && !IsSettingsOpen;
    public bool HasSessions => Sessions.Count > 0;
    public bool HasSegments => Segments.Count > 0;
    public bool WhisperModelFound => HasWhisperModel;
    public bool IsRecordingOrPaused => RecordingState is RecordingState.Recording or RecordingState.Paused;
    public bool IsRecording => RecordingState == RecordingState.Recording;
    public bool IsPaused => RecordingState == RecordingState.Paused;
    public string PauseResumeLabel => IsPaused ? "Resume" : "Pause";
    public string RecordingLabel => IsPaused ? "Paused" : "Recording";
    public string SessionCountText => Sessions.Count == 1 ? "1 session" : $"{Sessions.Count} sessions";

    partial void OnRecordingStateChanged(RecordingState value)
    {
        OnPropertyChanged(nameof(IsRecordingOrPaused));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(PauseResumeLabel));
        OnPropertyChanged(nameof(RecordingLabel));
    }

    partial void OnSelectedSessionChanged(Session? oldValue, Session? newValue)
    {
        if (_refreshing) return;
        if (IsNotesDirty && oldValue is not null && oldValue.Id != newValue?.Id
            && _dialogs.Confirm($"Save your changes to the notes of “{oldValue.Title}”?", "Unsaved notes"))
            _store.SaveEditedNotes(oldValue.Id, NotesMarkdown);
        if (newValue is not null) IsSettingsOpen = false;
        LoadSelected();
    }

    partial void OnNotesMarkdownChanged(string value)
    {
        if (!_loadingNotes) IsNotesDirty = true;
    }

    public bool HasSearchResults => SearchResults.Count > 0;
    public string SearchSummary => SearchResults.Count == 1 ? "1 match" : $"{SearchResults.Count} matches";
    public bool NoSearchMatches => !string.IsNullOrWhiteSpace(SearchText) && SearchResults.Count == 0;

    partial void OnSearchTextChanged(string value)
    {
        SearchResults.Clear();
        if (!string.IsNullOrWhiteSpace(value))
            foreach (var hit in _store.Search(value)) SearchResults.Add(hit);
        OnPropertyChanged(nameof(HasSearchResults));
        OnPropertyChanged(nameof(SearchSummary));
        OnPropertyChanged(nameof(NoSearchMatches));
    }

    partial void OnSelectedSearchHitChanged(SearchHit? value)
    {
        if (value is not null) OpenSearchHit(value);
    }

    partial void OnTranscriptFilterChanged(string value)
    {
        TranscriptView.Refresh();
        UpdateTranscriptSummary();
    }

    partial void OnStatusChanged(string value)
    {
        // While processing, the banner already shows progress; toasts are for outcomes.
        if (IsProcessing || string.IsNullOrWhiteSpace(value)) return;
        ToastText = value;
        ToastIsError = value.StartsWith("Failed", StringComparison.Ordinal) || value.StartsWith("Could not", StringComparison.Ordinal);
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    [RelayCommand]
    private void DismissToast()
    {
        _toastTimer.Stop();
        IsToastVisible = false;
    }

    // ---------- recording ----------

    private bool CanStart() => RecordingState == RecordingState.Idle;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void StartRecording()
    {
        var dir = AppPaths.SessionDir(Guid.NewGuid().ToString("N"));
        try
        {
            _recordingSession = _store.CreateSession("", dir);
            _recorder.Start(dir);
            MicLevel = SystemLevel = 0;
            _ticker.Start();
            Status = "Recording. Make sure everyone has agreed to be recorded.";
        }
        catch (Exception ex)
        {
            if (_recordingSession is not null) _store.DeleteSession(_recordingSession.Id);
            _recordingSession = null;
            _dialogs.Error("Could not start recording: " + ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(IsRecordingOrPaused))]
    private void PauseResume()
    {
        if (RecordingState == RecordingState.Paused) _recorder.Resume(); else _recorder.Pause();
    }

    [RelayCommand(CanExecute = nameof(IsRecordingOrPaused))]
    private async Task StopRecording()
    {
        _ticker.Stop();
        MicLevel = SystemLevel = 0;
        var session = _recordingSession!;
        _recordingSession = null;
        try
        {
            var length = await Task.Run(_recorder.Stop);
            _store.CompleteSession(session.Id, (long)length.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            _store.CompleteSession(session.Id, 0, SessionStatus.Failed);
            _dialogs.Error("Recording stopped with an error: " + ex.Message);
        }
        RefreshSessions(session.Id);
        if (HasWhisperModel) await Transcribe();
        else Status = "Saved. Choose a Whisper model in Settings to transcribe it.";
    }

    /// <summary>One shortcut (Ctrl+R) that starts a recording, or stops the one in progress.</summary>
    [RelayCommand]
    private async Task ToggleRecording()
    {
        if (CanStart()) StartRecording();
        else if (IsRecordingOrPaused) await StopRecording();
    }

    // ---------- processing ----------

    private bool HasWhisperModel => File.Exists(WhisperModelPath);
    private bool CanProcess() => SelectedSession is not null && !IsProcessing;

    private SessionProcessor CreateProcessor() => new(_store, CreateNotesGenerator(),
        () => HasWhisperModel ? new WhisperTranscriber(WhisperModelPath) : null);

    private INotesGenerator CreateNotesGenerator()
    {
        if (NotesProvider != "llm") return new ExtractiveNotesGenerator();
        // New client per run so a changed URL in Settings takes effect; the handler (connection pool) is shared.
        var http = new HttpClient(_httpHandler, disposeHandler: false)
        {
            BaseAddress = new Uri(NotesBaseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromMinutes(5),
        };
        return new LocalLlmNotesGenerator(http, NotesModel);
    }

    [RelayCommand(CanExecute = nameof(CanProcess))]
    private async Task Transcribe()
    {
        var id = SelectedSession!.Id;
        await RunProcessing("Transcribing…", async (p, ct) =>
        {
            await p.TranscribeAsync(id, new Progress<string>(m => Status = m), ct);
            Status = "Writing notes…";
            await p.GenerateNotesAsync(id, ct);
        }, id);
    }

    [RelayCommand(CanExecute = nameof(CanProcess))]
    private async Task GenerateNotes()
    {
        var id = SelectedSession!.Id;
        if (IsNotesDirty && !_dialogs.Confirm("Generating new notes replaces your unsaved edits. Continue?", "Generate notes")) return;
        IsNotesDirty = false;
        await RunProcessing("Writing notes…", (p, ct) => p.GenerateNotesAsync(id, ct), id);
        SelectedTab = NotesTab;
    }

    [RelayCommand(CanExecute = nameof(IsProcessing))]
    private void CancelProcessing() => _processingCts?.Cancel();

    private async Task RunProcessing(string message, Func<SessionProcessor, CancellationToken, Task> work, string sessionId)
    {
        IsProcessing = true;
        Status = message;
        _processingCts = new CancellationTokenSource();
        string outcome;
        try
        {
            var processor = CreateProcessor();
            // Whisper and the LLM are CPU-heavy: keep them off the UI thread.
            await Task.Run(() => work(processor, _processingCts.Token));
            outcome = "Done.";
        }
        catch (OperationCanceledException) { outcome = "Cancelled."; }
        catch (Exception ex) { outcome = "Failed: " + ex.Message; }
        finally
        {
            _processingCts.Dispose();
            _processingCts = null;
        }
        IsProcessing = false;
        Status = outcome;
        RefreshSessions(sessionId);
    }

    // ---------- sessions ----------

    [RelayCommand]
    private void ImportTranscript()
    {
        var path = _dialogs.OpenFile("Import transcript", "Transcripts (*.txt;*.srt;*.vtt)|*.txt;*.srt;*.vtt|All files (*.*)|*.*");
        if (path is null) return;
        var segments = TranscriptParser.Parse(File.ReadAllText(path));
        if (segments.Count == 0) { _dialogs.Error("No lines could be read from that file."); return; }
        var s = _store.CreateSession(Path.GetFileNameWithoutExtension(path), AppPaths.SessionDir(Guid.NewGuid().ToString("N")), SessionStatus.Imported);
        _store.ReplaceSegments(s.Id, segments);
        _store.CompleteSession(s.Id, segments.Max(x => x.EndMs), SessionStatus.Imported);
        RefreshSessions(s.Id);
        Status = $"Imported {segments.Count} lines.";
    }

    [RelayCommand]
    private void Refresh()
    {
        RefreshSessions();
        Status = "Refreshed.";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RenameSession()
    {
        var s = SelectedSession!;
        var title = SessionTitle.Trim();
        if (title.Length == 0 || title == s.Title) { SessionTitle = s.Title; return; }
        _store.RenameSession(s.Id, title);
        RefreshSessions(s.Id);
        Status = "Session renamed.";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SaveNotes()
    {
        _store.SaveEditedNotes(SelectedSession!.Id, NotesMarkdown);
        IsNotesDirty = false;
        Status = "Notes saved.";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void CopyNotes()
    {
        _dialogs.CopyText(NotesMarkdown);
        Status = "Notes copied to the clipboard.";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Export(string? format)
    {
        var s = SelectedSession!;
        var f = Enum.TryParse<ExportFormat>(format, out var parsed) ? parsed : ExportFormat.Markdown;
        var ext = SessionExporter.FileExtension(f);
        var path = _dialogs.SaveFile("Export", $"{f} (*{ext})|*{ext}", SessionExporter.SafeFileName(s.Title) + ext);
        if (path is null) return;
        File.WriteAllText(path, SessionExporter.Export(f, s, _store.GetSegments(s.Id), _store.GetNotes(s.Id)?.Markdown));
        Status = "Exported to " + path;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        var s = SelectedSession!;
        if (!_dialogs.Confirm($"Delete “{s.Title}” and its audio? This cannot be undone.", "Delete session")) return;
        IsNotesDirty = false;
        _store.DeleteSession(s.Id);
        RefreshSessions();
        Status = "Session deleted.";
    }

    private void RenameSpeaker(SpeakerItem speaker)
    {
        if (string.IsNullOrWhiteSpace(speaker.Name)) return;
        _store.RenameSpeaker(speaker.Id, speaker.Name);
        var draft = IsNotesDirty ? NotesMarkdown : null;
        LoadSelected();
        if (draft is not null) NotesMarkdown = draft;
        Status = $"Speaker renamed to {speaker.Name.Trim()}.";
    }

    // ---------- transcript ----------

    private void BeginEditSegment(SegmentItem segment)
    {
        foreach (var other in Segments.Where(x => x.IsEditing && x != segment)) other.IsEditing = false;
        segment.Draft = segment.Text;
        segment.IsEditing = true;
    }

    private void SaveSegment(SegmentItem segment)
    {
        if (!segment.IsEditing) return;
        segment.IsEditing = false;
        var text = segment.Draft.Trim();
        if (text.Length == 0 || text == segment.Text) return;
        _store.EditSegment(segment.Id, text);
        segment.Text = text;
        segment.Edited = true;
        UpdateTranscriptSummary();
        Status = "Transcript line updated.";
    }

    [RelayCommand]
    private void ClearTranscriptFilter() => TranscriptFilter = "";

    // ---------- search ----------

    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    [RelayCommand]
    private void OpenSearchHit(SearchHit? hit)
    {
        if (hit is null) return;
        SelectedSession = Sessions.FirstOrDefault(s => s.Id == hit.SessionId);
        TranscriptFilter = "";
        SelectedTab = TranscriptTab;
        SelectedSegment = Segments.FirstOrDefault(s => s.Id == hit.SegmentId);
    }

    // ---------- settings ----------

    [RelayCommand]
    private void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;

    [RelayCommand]
    private void CloseOverlays()
    {
        IsSettingsOpen = false;
        foreach (var s in Segments.Where(s => s.IsEditing)) s.IsEditing = false;
    }

    [RelayCommand]
    private void BrowseWhisperModel()
    {
        var path = _dialogs.OpenFile("Choose a Whisper model", "Whisper ggml model (*.bin)|*.bin");
        if (path is not null) WhisperModelPath = path;
    }

    [RelayCommand]
    private void SaveSettings()
    {
        _store.SetSetting(WhisperModelKey, WhisperModelPath);
        _store.SetSetting(NotesProviderKey, NotesProvider);
        _store.SetSetting(NotesBaseUrlKey, NotesBaseUrl);
        _store.SetSetting(NotesModelKey, NotesModel);
        Status = "Settings saved.";
    }

    // ---------- helpers ----------

    private void RefreshSessions(string? selectId = null)
    {
        selectId ??= SelectedSession?.Id;
        // Keep the user's unsaved notes if the same session stays selected (e.g. after a rename).
        var draft = IsNotesDirty && selectId == SelectedSession?.Id ? NotesMarkdown : null;
        _refreshing = true;
        try
        {
            Sessions.Clear();
            foreach (var s in _store.ListSessions()) Sessions.Add(s);
            SelectedSession = Sessions.FirstOrDefault(s => s.Id == selectId);
        }
        finally { _refreshing = false; }
        OnPropertyChanged(nameof(SessionCountText));
        OnPropertyChanged(nameof(HasSessions));
        LoadSelected();
        if (draft is not null && SelectedSession is not null) NotesMarkdown = draft;
    }

    private void LoadSelected()
    {
        Segments.Clear();
        Speakers.Clear();
        _loadingNotes = true;
        NotesMarkdown = "";
        _loadingNotes = false;
        IsNotesDirty = false;
        SessionTitle = SelectedSession?.Title ?? "";
        if (SelectedSession is not null)
        {
            foreach (var seg in _store.GetSegments(SelectedSession.Id)) Segments.Add(new SegmentItem(seg, BeginEditSegment, SaveSegment));
            foreach (var sp in _store.GetSpeakers(SelectedSession.Id)) Speakers.Add(new SpeakerItem(sp.Id, sp.DisplayName, sp.Source, RenameSpeaker));
            _loadingNotes = true;
            NotesMarkdown = _store.GetNotes(SelectedSession.Id)?.Markdown ?? "";
            _loadingNotes = false;
        }
        SpeakerCount = Speakers.Count;
        UpdateTranscriptSummary();
    }

    private void UpdateTranscriptSummary()
    {
        WordCount = Segments.Sum(s => s.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);
        int shown = Segments.Count(s => s.Matches(TranscriptFilter));
        TranscriptSummary = string.IsNullOrWhiteSpace(TranscriptFilter)
            ? $"{Segments.Count} lines · {WordCount} words"
            : $"{shown} of {Segments.Count} lines";
        OnPropertyChanged(nameof(HasSegments));
    }

    public void Dispose()
    {
        _ticker.Stop();
        _toastTimer.Stop();
        if (IsRecordingOrPaused && _recordingSession is not null)
        {
            // Closing the window mid-recording: finish the files so the session is not lost.
            var length = _recorder.Stop();
            _store.CompleteSession(_recordingSession.Id, (long)length.TotalMilliseconds);
        }
        _recorder.Dispose();
        _httpHandler.Dispose();
    }
}

/// <summary>Editable row in the Speakers list. Carries its own command so key bindings in item templates can reach it.</summary>
public sealed partial class SpeakerItem(long id, string name, AudioSource source, Action<SpeakerItem> rename) : ObservableObject
{
    public long Id { get; } = id;
    public AudioSource Source { get; } = source;

    [ObservableProperty] private string _name = name;

    [RelayCommand]
    private void Rename() => rename(this);
}

/// <summary>One transcript line in the chat-style list, with inline editing state.</summary>
public sealed partial class SegmentItem(TranscriptSegment segment, Action<SegmentItem> beginEdit, Action<SegmentItem> save) : ObservableObject
{
    public long Id { get; } = segment.Id;
    public long StartMs { get; } = segment.StartMs;
    public string Clock { get; } = SessionExporter.Clock(segment.StartMs);
    public string SpeakerName { get; } = segment.SpeakerName ?? "Unknown";
    public AudioSource Source { get; } = segment.Source;

    [ObservableProperty] private string _text = segment.Text;
    [ObservableProperty] private string _draft = segment.Text;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private bool _edited = segment.Edited;

    [RelayCommand]
    private void BeginEdit() => beginEdit(this);

    [RelayCommand]
    private void Save() => save(this);

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    public bool Matches(string filter) =>
        string.IsNullOrWhiteSpace(filter)
        || Text.Contains(filter.Trim(), StringComparison.CurrentCultureIgnoreCase)
        || SpeakerName.Contains(filter.Trim(), StringComparison.CurrentCultureIgnoreCase);
}
