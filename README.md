# Recapper

Meeting notes that stay on your computer. Recapper records your microphone and system audio, transcribes them with [Whisper](https://github.com/ggerganov/whisper.cpp), turns the transcript into structured notes, and lets you search all of it.

Nothing leaves the machine unless you point note generation at an LLM endpoint yourself.

> The code uses the original project name, **Desklist**: you'll see it in namespaces, project names, and the data folder.

## Features

- **Two-track recording** (Windows desktop app): your microphone and WASAPI loopback (everyone else) are saved as separate, aligned WAV files. Each track is transcribed on its own, so the transcript shows who said what without speaker diarization.
- **Local transcription** with whisper.cpp through [Whisper.net](https://github.com/sandrohanea/whisper.net), using any ggml model (for example `ggml-base.en.bin`).
- **Structured notes**: a summary, key points, decisions, Q&A, action items (with owner and due date), open questions, and follow-ups. Notes come from one of two generators:
  - `extractive`: offline, rule-based, and deterministic. This is the default and needs no model.
  - `llm`: any local OpenAI-compatible chat endpoint (llama.cpp `llama-server`, Ollama, LM Studio). Long meetings are summarised in chunks and then merged. If the model returns unusable output, Recapper falls back to the extractive generator.
- **Import** transcripts made elsewhere: SRT, WebVTT, or plain text such as `Alice: hello` and `[00:01:05] Alice: hello` (Teams, Zoom, and Meet exports work).
- **Full-text search** across every session (SQLite FTS).
- **Editing**: rename sessions and speakers, correct transcript lines, and edit notes. Renamed speakers keep their names when a session is transcribed again.
- **Export** to Markdown, plain text, or SRT, one session at a time or in bulk.

## Projects

| Project | What it is | Runs on |
|---|---|---|
| [src/Desklist.Core](src/Desklist.Core) | All business logic: storage and migrations, transcription, notes, import/export, audio DSP, recording state machine. No UI. | Any OS (`net10.0`) |
| [src/Desklist.Desktop](src/Desklist.Desktop) | WPF app (MVVM, CommunityToolkit.Mvvm) for recording, transcribing, and reviewing meetings. Uses NAudio. | Windows |
| [src/Desklist.Web](src/Desklist.Web) | ASP.NET Core MVC app for importing transcripts or WAV recordings, browsing, editing, and exporting. Also has a small read-only JSON API. | Any OS |
| [src/Desklist.Exporter.VB](src/Desklist.Exporter.VB) | VB.NET WinForms tool that bulk-exports sessions from a Recapper database. | Windows |
| [tests/Desklist.Core.Tests](tests/Desklist.Core.Tests) | xUnit tests for Core. | Any OS |

All apps share the same database, so a meeting recorded on the desktop shows up in the web app.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows, to run the desktop app or the VB exporter. They still build on macOS and Linux (`EnableWindowsTargeting`).
- Optional: a Whisper ggml model file, for transcription. Download one from the [whisper.cpp models page](https://huggingface.co/ggerganov/whisper.cpp/tree/main); `ggml-base.en.bin` is a good starting point.
- Optional: a local LLM server with an OpenAI-compatible API, for LLM notes. For example, [Ollama](https://ollama.com) with `ollama pull llama3.2`.

## Getting started

```bash
dotnet restore Desklist.slnx
dotnet build Desklist.slnx
dotnet test Desklist.slnx
```

### Desktop app (Windows)

```bash
dotnet run --project src/Desklist.Desktop
```

Open **Settings** to choose a Whisper model file and a notes provider (`extractive` or `llm`, plus the LLM's base URL and model). Settings are saved in the database. If no model is set, recordings are still saved, and you can transcribe them later.

### Web app

```bash
dotnet run --project src/Desklist.Web
```

Then open http://localhost:5063. Go to **Import** and paste a transcript, upload a transcript file, or upload a WAV recording. WAV upload only works when a Whisper model is configured. Transcription and note generation run in a background queue, so the page never waits on them.

### Bulk exporter (Windows)

```bash
dotnet run --project src/Desklist.Exporter.VB
```

Browse to a `desklist.db` file, choose a format, and export the selected sessions or all of them to a folder.

## Configuration

### Data location

Everything is kept in one folder:

| OS | Default path |
|---|---|
| Windows | `%LOCALAPPDATA%\Desklist` |
| macOS | `~/Library/Application Support/Desklist` |
| Linux | `~/.local/share/Desklist` |

It contains `desklist.db` (SQLite), `sessions/` (audio, one folder per session), and `models/`. Set the `DESKLIST_DATA_DIR` environment variable to use a different folder.

### Web app settings

The web app reads the `Desklist` section of [appsettings.json](src/Desklist.Web/appsettings.json):

```json
"Desklist": {
  "DataDir": "",
  "WhisperModelPath": "C:/models/ggml-base.en.bin",
  "MaxUploadBytes": 524288000,
  "Notes": {
    "Provider": "extractive",
    "BaseUrl": "http://localhost:11434/v1/",
    "Model": "llama3.2"
  }
}
```

| Key | Meaning |
|---|---|
| `DataDir` | Database and upload folder. Leave empty to share the desktop app's folder. |
| `WhisperModelPath` | Path to a ggml model. Leave empty to turn off audio upload. |
| `MaxUploadBytes` | Largest upload allowed. The default is 500 MB, about 4 hours of 16 kHz mono WAV. |
| `Notes:Provider` | `extractive` (offline) or `llm`. |
| `Notes:BaseUrl` / `Notes:Model` | The OpenAI-compatible endpoint and model to use when the provider is `llm`. |

Any key can also be set with an environment variable, for example `Desklist__WhisperModelPath=/models/ggml-base.en.bin` or `Desklist__Notes__Provider=llm`.

### JSON API

| Endpoint | Returns |
|---|---|
| `GET /api/sessions` | All sessions |
| `GET /api/sessions/{id}` | One session with its transcript segments and notes |
| `GET /api/search?q=...` | Full-text search results |

## Development

Ground rules (the full set is in [.cursor/rules](.cursor/rules)):

- New logic goes in **Core**, with a test. The UI projects only wire things up, and web controllers stay thin: validate, call Core, redirect.
- To change the schema, append a step to [Migrations.cs](src/Desklist.Core/Storage/Migrations.cs). Never edit a step that has shipped.
- All SQL is parameterised. User search text goes through `DesklistStore.ToFtsQuery`.
- Long-running work (Whisper, LLM) never runs on the UI thread or inside a web request. Use `Task.Run` in WPF and `ProcessingQueue` in the web app.
- Warnings are treated as errors. Before you push, `dotnet build` must report zero warnings and `dotnet test` must pass.

CI ([.github/workflows/ci.yml](.github/workflows/ci.yml)) restores, builds in Release, and runs the tests on `windows-latest` for every push to `main` and every pull request.
