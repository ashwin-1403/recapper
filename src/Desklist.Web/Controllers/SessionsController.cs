using System.Text;
using Desklist.Core.Export;
using Desklist.Core.Import;
using Desklist.Core.Models;
using Desklist.Core.Storage;
using Desklist.Core.Transcription;
using Desklist.Web.Models;
using Desklist.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Desklist.Web.Controllers;

public sealed class SessionsController(
    DesklistStore store,
    ProcessingQueue queue,
    SessionFolders folders,
    DesklistOptions options) : Controller
{
    private bool CanTranscribe => !string.IsNullOrWhiteSpace(options.WhisperModelPath) && System.IO.File.Exists(options.WhisperModelPath);

    [HttpGet]
    public IActionResult Index(string? q)
    {
        var hits = string.IsNullOrWhiteSpace(q) ? [] : store.Search(q);
        return View(new SessionListViewModel(store.ListSessions(), q, hits));
    }

    [HttpGet]
    public IActionResult Details(string id)
    {
        var session = store.GetSession(id);
        if (session is null) return NotFound();
        var notes = store.GetNotes(id);
        return View(new SessionDetailsViewModel(session, store.GetSegments(id), store.GetSpeakers(id),
            notes?.Markdown, notes?.Structured, notes?.Model, notes?.Edited ?? false,
            CanTranscribe && System.IO.File.Exists(Path.Combine(session.AudioDir, SessionTranscriber.SystemFile))));
    }

    [HttpGet]
    public IActionResult Import() => View(new ImportViewModel { CanTranscribe = CanTranscribe });

    [HttpPost]
    public async Task<IActionResult> Import(ImportViewModel model, CancellationToken ct)
    {
        model.CanTranscribe = CanTranscribe;
        int sources = (string.IsNullOrWhiteSpace(model.TranscriptText) ? 0 : 1) + (model.TranscriptFile is null ? 0 : 1) + (model.AudioFile is null ? 0 : 1);
        if (sources != 1) ModelState.AddModelError("", "Give exactly one source: pasted text, a transcript file, or a WAV recording.");
        if (model.AudioFile is not null && !CanTranscribe) ModelState.AddModelError(nameof(model.AudioFile), "Audio needs a Whisper model. Set Desklist:WhisperModelPath in appsettings.json.");
        if (model.AudioFile is not null && !model.AudioFile.FileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            ModelState.AddModelError(nameof(model.AudioFile), "Only WAV files are supported.");
        if (!ModelState.IsValid) return View(model);

        var dir = folders.New();
        Directory.CreateDirectory(dir);

        if (model.AudioFile is not null)
        {
            // Store the upload as the "system" track: it is everyone in the room, not just the user's mic.
            await using (var fs = System.IO.File.Create(Path.Combine(dir, SessionTranscriber.SystemFile)))
                await model.AudioFile.CopyToAsync(fs, ct);
            var audioSession = store.CreateSession(model.Title ?? Path.GetFileNameWithoutExtension(model.AudioFile.FileName), dir, SessionStatus.Imported);
            queue.Enqueue(new ProcessingJob(audioSession.Id, model.GenerateNotes ? JobKind.TranscribeThenNotes : JobKind.Transcribe));
            return RedirectToAction(nameof(Details), new { id = audioSession.Id });
        }

        string text = model.TranscriptText ?? "";
        if (model.TranscriptFile is not null)
        {
            using var reader = new StreamReader(model.TranscriptFile.OpenReadStream(), Encoding.UTF8);
            text = await reader.ReadToEndAsync(ct);
        }
        var segments = TranscriptParser.Parse(text);
        if (segments.Count == 0)
        {
            ModelState.AddModelError("", "No lines could be read from that transcript.");
            Directory.Delete(dir);
            return View(model);
        }

        var session = store.CreateSession(model.Title ?? model.TranscriptFile?.FileName ?? "", dir, SessionStatus.Imported);
        store.ReplaceSegments(session.Id, segments);
        store.CompleteSession(session.Id, segments.Max(s => s.EndMs), SessionStatus.Imported);
        if (model.GenerateNotes) queue.Enqueue(new ProcessingJob(session.Id, JobKind.Notes));
        return RedirectToAction(nameof(Details), new { id = session.Id });
    }

    [HttpPost]
    public IActionResult GenerateNotes(string id)
    {
        if (store.GetSession(id) is null) return NotFound();
        queue.Enqueue(new ProcessingJob(id, JobKind.Notes));
        TempData["Message"] = "Notes are being generated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public IActionResult Retranscribe(string id)
    {
        if (store.GetSession(id) is null) return NotFound();
        if (!CanTranscribe) { TempData["Error"] = "No Whisper model is configured."; return RedirectToAction(nameof(Details), new { id }); }
        queue.Enqueue(new ProcessingJob(id, JobKind.Transcribe));
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public IActionResult SaveNotes(string id, string markdown)
    {
        if (store.GetSession(id) is null) return NotFound();
        store.SaveEditedNotes(id, markdown ?? "");
        TempData["Message"] = "Notes saved.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public IActionResult Rename(string id, string title)
    {
        if (store.GetSession(id) is null) return NotFound();
        if (string.IsNullOrWhiteSpace(title)) { TempData["Error"] = "Title cannot be empty."; }
        else
        {
            store.RenameSession(id, title);
            TempData["Message"] = "Renamed.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public IActionResult RenameSpeaker(string id, long speakerId, string name)
    {
        if (!store.GetSpeakers(id).Any(s => s.Id == speakerId)) return NotFound();
        if (string.IsNullOrWhiteSpace(name)) TempData["Error"] = "Speaker name cannot be empty.";
        else
        {
            store.RenameSpeaker(speakerId, name);
            TempData["Message"] = $"Speaker renamed to {name.Trim()}.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public IActionResult EditSegment(string id, long segmentId, string text)
    {
        if (!store.GetSegments(id).Any(s => s.Id == segmentId)) return NotFound();
        if (!string.IsNullOrWhiteSpace(text))
        {
            store.EditSegment(segmentId, text);
            TempData["Message"] = "Line updated.";
        }
        // Land back on the edited line, in the Transcript tab.
        return RedirectToAction(nameof(Details), null, new { id }, $"seg-{segmentId}");
    }

    [HttpGet]
    public IActionResult Export(string id, ExportFormat format = ExportFormat.Markdown)
    {
        var session = store.GetSession(id);
        if (session is null) return NotFound();
        var content = SessionExporter.Export(format, session, store.GetSegments(id), store.GetNotes(id)?.Markdown);
        var mime = format == ExportFormat.Markdown ? "text/markdown" : "text/plain";
        return File(Encoding.UTF8.GetBytes(content), mime + "; charset=utf-8", SessionExporter.SafeFileName(session.Title) + SessionExporter.FileExtension(format));
    }

    [HttpPost]
    public IActionResult Delete(string id)
    {
        if (store.GetSession(id) is null) return NotFound();
        store.DeleteSession(id);
        TempData["Message"] = "Session deleted.";
        return RedirectToAction(nameof(Index));
    }
}
