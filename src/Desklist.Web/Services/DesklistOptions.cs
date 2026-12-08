namespace Desklist.Web.Services;

/// <summary>Bound from the "Desklist" section of appsettings.json or environment (Desklist__WhisperModelPath=...).</summary>
public sealed class DesklistOptions
{
    public const string Section = "Desklist";

    /// <summary>Folder for the database and uploaded audio. Empty = the same folder the desktop app uses.</summary>
    public string? DataDir { get; set; }

    /// <summary>Path to a whisper.cpp ggml model, e.g. ggml-base.en.bin. Empty = audio upload is disabled.</summary>
    public string? WhisperModelPath { get; set; }

    public NotesOptions Notes { get; set; } = new();

    /// <summary>Largest audio upload in bytes (default 500 MB, about 4 hours of 16 kHz mono WAV).</summary>
    public long MaxUploadBytes { get; set; } = 500L * 1024 * 1024;
}

public sealed class NotesOptions
{
    /// <summary>"extractive" (offline rules, default) or "llm" (local OpenAI-compatible server).</summary>
    public string Provider { get; set; } = "extractive";
    public string BaseUrl { get; set; } = "http://localhost:11434/v1/";
    public string Model { get; set; } = "llama3.2";
}
