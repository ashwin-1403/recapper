using System.ComponentModel.DataAnnotations;
using Desklist.Core.Models;
using Desklist.Core.Notes;

namespace Desklist.Web.Models;

public sealed record SessionListViewModel(IReadOnlyList<Session> Sessions, string? Query, IReadOnlyList<SearchHit> Hits);

public sealed record SessionDetailsViewModel(
    Session Session,
    IReadOnlyList<TranscriptSegment> Segments,
    IReadOnlyList<Speaker> Speakers,
    string? NotesMarkdown,
    StructuredNotes? Notes,
    string? NotesModel,
    bool NotesEdited,
    bool CanRetranscribe)
{
    public bool IsBusy => Session.ProcessingStatus is ProcessingStatus.Queued or ProcessingStatus.Transcribing or ProcessingStatus.Summarizing;
}

public sealed class ImportViewModel
{
    [StringLength(200)]
    public string? Title { get; set; }

    [Display(Name = "Paste a transcript")]
    public string? TranscriptText { get; set; }

    [Display(Name = "…or upload a transcript file (.txt, .srt, .vtt)")]
    public IFormFile? TranscriptFile { get; set; }

    [Display(Name = "…or upload a WAV recording")]
    public IFormFile? AudioFile { get; set; }

    [Display(Name = "Generate notes right away")]
    public bool GenerateNotes { get; set; } = true;

    public bool CanTranscribe { get; set; }
}
