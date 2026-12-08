using Desklist.Core.Audio;
using Desklist.Core.Export;
using Desklist.Core.Import;
using Desklist.Core.Models;
using Desklist.Core.Notes;
using Desklist.Core.Processing;
using Desklist.Core.Recording;
using Desklist.Core.Storage;
using Desklist.Core.Transcription;

namespace Desklist.Core.Tests;

public sealed class StoreFixture : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "desklist-tests-" + Guid.NewGuid().ToString("N"));
    public DesklistStore Store { get; }
    public StoreFixture() => Store = new DesklistStore(Path.Combine(Dir, "test.db"));
    public void Dispose() { try { Directory.Delete(Dir, true); } catch (IOException) { } }
}

public class StoreTests : IDisposable
{
    private readonly StoreFixture _f = new();
    public void Dispose() => _f.Dispose();

    private Session NewSession(string title = "Planning") => _f.Store.CreateSession(title, Path.Combine(_f.Dir, Guid.NewGuid().ToString("N")));

    [Fact]
    public void Creates_lists_and_completes_sessions()
    {
        var s = NewSession();
        _f.Store.CompleteSession(s.Id, 90_000);
        var loaded = _f.Store.GetSession(s.Id)!;
        Assert.Equal("Planning", loaded.Title);
        Assert.Equal(SessionStatus.Completed, loaded.Status);
        Assert.Equal(TimeSpan.FromSeconds(90), loaded.Duration);
        Assert.Single(_f.Store.ListSessions());
    }

    [Fact]
    public void Blank_title_gets_a_default()
    {
        Assert.StartsWith("Conversation ", NewSession("  ").Title);
    }

    [Fact]
    public void Segments_are_stored_in_time_order_with_speakers()
    {
        var s = NewSession();
        _f.Store.ReplaceSegments(s.Id, [
            new NewSegment(5000, 6000, AudioSource.System, "Remote", "Second"),
            new NewSegment(1000, 2000, AudioSource.Mic, "You", "First"),
        ]);
        var segs = _f.Store.GetSegments(s.Id);
        Assert.Equal(["First", "Second"], segs.Select(x => x.Text));
        Assert.Equal(["You", "Remote"], segs.Select(x => x.SpeakerName));
        Assert.Equal(2, _f.Store.GetSpeakers(s.Id).Count);
    }

    [Fact]
    public void Renamed_speakers_survive_retranscription()
    {
        var s = NewSession();
        _f.Store.ReplaceSegments(s.Id, [new NewSegment(0, 1000, AudioSource.System, "Remote", "hello")]);
        var speaker = _f.Store.GetSpeakers(s.Id).Single();
        _f.Store.RenameSpeaker(speaker.Id, "Priya");

        _f.Store.ReplaceSegments(s.Id, [new NewSegment(0, 1000, AudioSource.System, "Remote", "hello again")]);

        Assert.Equal("Priya", _f.Store.GetSegments(s.Id).Single().SpeakerName);
        Assert.True(_f.Store.GetSpeakers(s.Id).Single().Renamed);
    }

    [Fact]
    public void Full_text_search_finds_prefixes_and_follows_edits()
    {
        var s = NewSession("Budget review");
        _f.Store.ReplaceSegments(s.Id, [new NewSegment(0, 1000, AudioSource.Mic, "You", "The quarterly budget is approved")]);

        var hit = Assert.Single(_f.Store.Search("quarter"));
        Assert.Equal("Budget review", hit.SessionTitle);
        Assert.Contains("[quarterly]", hit.Snippet);

        _f.Store.EditSegment(hit.SegmentId, "The yearly plan is approved");
        Assert.Empty(_f.Store.Search("quarterly"));
        Assert.Single(_f.Store.Search("yearly"));
        Assert.True(_f.Store.GetSegments(s.Id).Single().Edited);
    }

    [Theory]
    [InlineData("budget OR x", "\"budget\"* \"OR\"* \"x\"*")]
    [InlineData("\"quoted\" NEAR(", "\"quoted\"* \"NEAR\"*")]
    [InlineData("  ", "")]
    public void Search_input_cannot_inject_fts_operators(string input, string expected)
    {
        Assert.Equal(expected, DesklistStore.ToFtsQuery(input));
        _f.Store.Search(input); // must not throw
    }

    [Fact]
    public void Notes_round_trip_and_hand_edits_are_kept()
    {
        var s = NewSession();
        var notes = new StructuredNotes { Summary = "We shipped.", Decisions = ["Ship Friday"] };
        _f.Store.SaveNotes(s.Id, notes, "extractive");

        var saved = _f.Store.GetNotes(s.Id)!.Value;
        Assert.Equal("Ship Friday", saved.Structured!.Decisions.Single());
        Assert.False(saved.Edited);

        _f.Store.SaveEditedNotes(s.Id, "## Summary\n\nEdited.");
        var edited = _f.Store.GetNotes(s.Id)!.Value;
        Assert.True(edited.Edited);
        Assert.Contains("Edited.", edited.Markdown);
    }

    [Fact]
    public void Deleting_a_session_cascades_and_removes_audio()
    {
        var s = NewSession();
        Directory.CreateDirectory(s.AudioDir);
        File.WriteAllText(Path.Combine(s.AudioDir, "mic.wav"), "x");
        _f.Store.ReplaceSegments(s.Id, [new NewSegment(0, 1, AudioSource.Mic, "You", "searchable words")]);
        _f.Store.SaveNotes(s.Id, new StructuredNotes(), "extractive");

        _f.Store.DeleteSession(s.Id);

        Assert.Null(_f.Store.GetSession(s.Id));
        Assert.Empty(_f.Store.GetSegments(s.Id));
        Assert.Null(_f.Store.GetNotes(s.Id));
        Assert.Empty(_f.Store.Search("searchable"));
        Assert.False(Directory.Exists(s.AudioDir));
    }

    [Fact]
    public void Settings_upsert()
    {
        _f.Store.SetSetting("whisper.model", "a");
        _f.Store.SetSetting("whisper.model", "b");
        Assert.Equal("b", _f.Store.GetSetting("whisper.model"));
        Assert.Null(_f.Store.GetSetting("missing"));
    }

    [Fact]
    public void Reopening_the_database_does_not_rerun_migrations()
    {
        var s = NewSession();
        var reopened = new DesklistStore(Path.Combine(_f.Dir, "test.db"));
        Assert.NotNull(reopened.GetSession(s.Id));
    }
}

public class TranscriptParserTests
{
    [Fact]
    public void Parses_srt_with_speaker_prefix()
    {
        var srt = "1\n00:00:01,500 --> 00:00:03,000\nAlice: Hello there\n\n2\n00:00:04,000 --> 00:00:05,250\nBob: Hi\n";
        var segs = TranscriptParser.Parse(srt);
        Assert.Equal(2, segs.Count);
        Assert.Equal((1500L, 3000L, "Alice", "Hello there"), (segs[0].StartMs, segs[0].EndMs, segs[0].SpeakerLabel, segs[0].Text));
        Assert.Equal("Bob", segs[1].SpeakerLabel);
    }

    [Fact]
    public void Parses_webvtt_voice_tags()
    {
        var vtt = "WEBVTT\n\n00:01.000 --> 00:02.500\n<v Priya Shah>Can we ship Friday?</v>\n";
        var seg = Assert.Single(TranscriptParser.Parse(vtt));
        Assert.Equal("Priya Shah", seg.SpeakerLabel);
        Assert.Equal("Can we ship Friday?", seg.Text);
        Assert.Equal(1000, seg.StartMs);
    }

    [Fact]
    public void Parses_plain_lines_with_and_without_timestamps()
    {
        var segs = TranscriptParser.Parse("[00:10] Alice: First point\n\n[01:05] Bob: Second\njust words\r\n");
        Assert.Equal(3, segs.Count);
        Assert.Equal(10_000, segs[0].StartMs);
        Assert.True(segs[0].EndMs <= 65_000); // never overlaps the next timestamped line
        Assert.Equal(65_000, segs[1].StartMs);
        Assert.Equal(TranscriptParser.UnknownSpeaker, segs[2].SpeakerLabel);
    }

    [Fact]
    public void Empty_input_gives_no_segments() => Assert.Empty(TranscriptParser.Parse(""));
}

public class NotesTests
{
    private static TranscriptSegment Seg(long start, string speaker, string text) =>
        new(start, "s", start * 1000, start * 1000 + 900, null, speaker, AudioSource.Imported, text, text, null, false);

    private static readonly TranscriptSegment[] Meeting =
    [
        Seg(0, "Alice", "Can we ship the release on Friday?"),
        Seg(1, "Bob", "Yes, the tests are green and QA signed off."),
        Seg(2, "Alice", "Great, we decided to ship on Friday."),
        Seg(3, "Bob", "I'll update the changelog by Thursday."),
        Seg(4, "Alice", "Who owns the migration guide?"),
    ];

    [Fact]
    public async Task Extractive_notes_find_questions_decisions_and_actions()
    {
        var n = await new ExtractiveNotesGenerator().GenerateAsync(Meeting);
        var qa = Assert.Single(n.Questions);
        Assert.Equal("Yes, the tests are green and QA signed off.", qa.Answer);
        Assert.Equal("Great, we decided to ship on Friday.", Assert.Single(n.Decisions));
        var action = Assert.Single(n.ActionItems);
        Assert.Equal(("Bob", "by Thursday"), (action.Owner, action.Due));
        Assert.Equal("Who owns the migration guide?", Assert.Single(n.OpenQuestions));
        Assert.Contains("2 speaker(s)", n.Summary);
    }

    [Fact]
    public async Task Extractive_notes_split_multi_sentence_segments()
    {
        // Real Whisper output: a question, an answer and a decision in one segment.
        var n = await new ExtractiveNotesGenerator().GenerateAsync(
            [Seg(0, "Remote", "Can we ship on Friday? Yes, the tests are green. We decided to ship on Friday.")]);
        Assert.Equal("We decided to ship on Friday.", Assert.Single(n.Decisions));
        Assert.Equal("Can we ship on Friday?", Assert.Single(n.OpenQuestions)); // same speaker, so not an answer
    }

    [Fact]
    public async Task Extractive_notes_handle_an_empty_transcript()
    {
        var n = await new ExtractiveNotesGenerator().GenerateAsync([]);
        Assert.Equal("The transcript is empty.", n.Summary);
    }

    [Fact]
    public void Parses_model_json_inside_code_fences_and_drops_blanks()
    {
        var raw = "Sure!\n```json\n{\"summary\":\"S\",\"key_points\":[\"a\",\"\"],\"action_items\":[{\"task\":\"Do it\",\"owner\":null},{\"task\":\"\"}]}\n```";
        var n = StructuredNotes.TryParse(raw)!;
        Assert.Equal("S", n.Summary);
        Assert.Equal(["a"], n.KeyPoints);
        Assert.Equal("Do it", Assert.Single(n.ActionItems).Task);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("no json here")]
    [InlineData("{not valid json}")]
    public void Unusable_model_output_returns_null(string? raw) => Assert.Null(StructuredNotes.TryParse(raw));

    [Fact]
    public void Markdown_has_every_section()
    {
        var md = new StructuredNotes { Summary = "S", ActionItems = [new ActionItem("Task", "Bob", "Friday")] }.ToMarkdown();
        foreach (var h in new[] { "## Summary", "## Key points", "## Decisions", "## Questions & answers", "## Action items", "## Open questions", "## Follow-up topics" })
            Assert.Contains(h, md);
        Assert.Contains("- [ ] Task — Bob (due Friday)", md);
    }

    [Fact]
    public void Chunking_never_splits_a_line()
    {
        var text = string.Concat(Enumerable.Range(0, 100).Select(i => $"[00:{i:00}] A: line number {i}\n"));
        var chunks = LocalLlmNotesGenerator.Chunk(text, 200);
        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Length <= 200));
        Assert.Equal(text, string.Concat(chunks));
    }

    [Fact]
    public async Task Llm_generator_falls_back_when_the_model_returns_garbage()
    {
        var http = new HttpClient(new StubHandler("""{"choices":[{"message":{"content":"I cannot do that"}}]}"""))
            { BaseAddress = new Uri("http://localhost/v1/") };
        var n = await new LocalLlmNotesGenerator(http, "test-model").GenerateAsync(Meeting);
        Assert.Single(n.Decisions); // came from the extractive fallback
    }

    [Fact]
    public async Task Llm_generator_uses_model_json()
    {
        var http = new HttpClient(new StubHandler("""{"choices":[{"message":{"content":"{\"summary\":\"From the model\"}"}}]}"""))
            { BaseAddress = new Uri("http://localhost/v1/") };
        var n = await new LocalLlmNotesGenerator(http, "test-model").GenerateAsync(Meeting);
        Assert.Equal("From the model", n.Summary);
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}

public class RecordingStateMachineTests
{
    [Fact]
    public void Happy_path_with_pause()
    {
        var sm = new RecordingStateMachine();
        foreach (var s in new[] { RecordingState.Initializing, RecordingState.Recording, RecordingState.Paused, RecordingState.Recording,
                                  RecordingState.Finalizing, RecordingState.Completed, RecordingState.Idle })
            sm.TransitionTo(s);
        Assert.Equal(RecordingState.Idle, sm.State);
    }

    [Fact]
    public void Cannot_start_twice()
    {
        var sm = new RecordingStateMachine();
        sm.TransitionTo(RecordingState.Initializing);
        var ex = Assert.Throws<InvalidRecordingTransitionException>(() => sm.TransitionTo(RecordingState.Initializing));
        Assert.Equal(RecordingState.Initializing, ex.From);
        Assert.False(sm.TryTransitionTo(RecordingState.Completed));
    }

    [Fact]
    public void Raises_changed_event()
    {
        var sm = new RecordingStateMachine();
        (RecordingState, RecordingState)? seen = null;
        sm.Changed += (a, b) => seen = (a, b);
        sm.TransitionTo(RecordingState.Initializing);
        Assert.Equal((RecordingState.Idle, RecordingState.Initializing), seen);
    }
}

public class AudioTests
{
    [Fact]
    public void Wav_round_trip_16_bit()
    {
        var input = new AudioBuffer([0f, 0.5f, -0.5f, 0.25f], 48_000, 2);
        using var ms = new MemoryStream();
        WavFile.Write(ms, input);
        ms.Position = 0;
        var output = WavFile.Read(ms);
        Assert.Equal((48_000, 2, 4), (output.SampleRate, output.Channels, output.Samples.Length));
        Assert.All(input.Samples.Zip(output.Samples), p => Assert.Equal(p.First, p.Second, 0.001f));
    }

    [Fact]
    public void Truncated_wav_header_is_tolerated()
    {
        using var ms = new MemoryStream();
        WavFile.Write(ms, new AudioBuffer(new float[100], 16_000, 1));
        var bytes = ms.ToArray();
        BitConverter.GetBytes(0).CopyTo(bytes, 40); // crash before the data size was written
        Assert.Equal(100, WavFile.Read(new MemoryStream(bytes)).Samples.Length);
    }

    [Fact]
    public void Converts_48k_stereo_to_16k_mono()
    {
        var stereo = new float[48_000 * 2];
        var result = AudioDsp.ToWhisperInput(new AudioBuffer(stereo, 48_000, 2));
        Assert.Equal(16_000, result.Length);
    }

    [Fact]
    public void Downmix_averages_channels() => Assert.Equal([0.5f], AudioDsp.Downmix([1f, 0f], 2));

    [Fact]
    public void Mix_pads_the_shorter_track_and_clamps()
    {
        var mixed = AudioDsp.Mix([1f, 1f], [1f]);
        Assert.Equal(2, mixed.Length);
        Assert.All(mixed, s => Assert.InRange(s, -1f, 1f));
    }

    [Fact]
    public void Silence_is_minus_100_db() => Assert.Equal(-100, AudioDsp.RmsDb(new float[10]));
}

public class ExportTests
{
    private static readonly Session S = new("id", "Weekly sync", DateTimeOffset.Parse("2026-01-05T10:00:00Z"), null, 65_000,
        SessionStatus.Completed, ProcessingStatus.Done, null, "", null);

    private static readonly TranscriptSegment[] Segs =
        [new(1, "id", 1_500, 3_000, 1, "Alice", AudioSource.Mic, "Hello", "Hello", null, false)];

    [Fact]
    public void Srt_uses_comma_milliseconds()
    {
        Assert.Contains("00:00:01,500 --> 00:00:03,000", SessionExporter.ToSrt(Segs));
    }

    [Fact]
    public void Markdown_includes_header_notes_and_transcript()
    {
        var md = SessionExporter.ToMarkdown(S, Segs, "## Summary\n\nDone.");
        Assert.StartsWith("# Weekly sync", md);
        Assert.Contains("**Duration:** 01:05", md);
        Assert.Contains("## Summary", md);
        Assert.Contains("**[00:01] Alice:** Hello", md);
    }

    [Fact]
    public void Exported_srt_can_be_imported_again()
    {
        var back = Assert.Single(TranscriptParser.Parse(SessionExporter.ToSrt(Segs)));
        Assert.Equal(("Alice", "Hello", 1500L), (back.SpeakerLabel, back.Text, back.StartMs));
    }

    [Theory]
    [InlineData("Q1: plan/review?", "Q1_ plan_review_")]
    [InlineData("...", "session")]
    public void Safe_file_names(string title, string expected) => Assert.Equal(expected, SessionExporter.SafeFileName(title));
}

public class SessionProcessorTests : IDisposable
{
    private readonly StoreFixture _f = new();
    public void Dispose() => _f.Dispose();

    private sealed class FakeTranscriber : ITranscriber
    {
        public Task<IReadOnlyList<TranscribedSpan>> TranscribeAsync(float[] samples, string? language, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TranscribedSpan>>([new TranscribedSpan(0, 1000, "We decided to hire two engineers.", 0.9)]);
    }

    [Fact]
    public async Task Transcribes_both_tracks_and_generates_notes()
    {
        var dir = Path.Combine(_f.Dir, "s1");
        Directory.CreateDirectory(dir);
        var tone = Enumerable.Range(0, 16_000).Select(i => (float)Math.Sin(i * 0.1) * 0.3f).ToArray();
        WavFile.Write(Path.Combine(dir, SessionTranscriber.MicFile), new AudioBuffer(tone, 16_000, 1));
        WavFile.Write(Path.Combine(dir, SessionTranscriber.SystemFile), new AudioBuffer(tone, 16_000, 1));
        var s = _f.Store.CreateSession("Hiring", dir);

        var p = new SessionProcessor(_f.Store, new ExtractiveNotesGenerator(), () => new FakeTranscriber());
        await p.TranscribeAsync(s.Id);
        var notes = await p.GenerateNotesAsync(s.Id);

        Assert.Equal(["You", "Remote"], _f.Store.GetSegments(s.Id).Select(x => x.SpeakerName).Order().Reverse());
        Assert.NotEmpty(notes.Decisions);
        Assert.Equal(ProcessingStatus.Done, _f.Store.GetSession(s.Id)!.ProcessingStatus);
    }

    [Fact]
    public async Task Silent_tracks_are_skipped()
    {
        var dir = Path.Combine(_f.Dir, "s2");
        Directory.CreateDirectory(dir);
        WavFile.Write(Path.Combine(dir, SessionTranscriber.MicFile), new AudioBuffer(new float[16_000], 16_000, 1));
        var s = _f.Store.CreateSession("Quiet", dir);
        await new SessionProcessor(_f.Store, new ExtractiveNotesGenerator(), () => new FakeTranscriber()).TranscribeAsync(s.Id);
        Assert.Empty(_f.Store.GetSegments(s.Id));
    }

    [Fact]
    public async Task Missing_model_gives_a_clear_error()
    {
        var s = _f.Store.CreateSession("x", _f.Dir);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SessionProcessor(_f.Store, new ExtractiveNotesGenerator(), () => null).TranscribeAsync(s.Id));
        Assert.Contains("Whisper model", ex.Message);
    }

    [Fact]
    public async Task Notes_need_a_transcript()
    {
        var s = _f.Store.CreateSession("x", _f.Dir);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SessionProcessor(_f.Store, new ExtractiveNotesGenerator(), () => null).GenerateNotesAsync(s.Id));
    }
}
