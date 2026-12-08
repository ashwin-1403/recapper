using Desklist.Core;
using Desklist.Core.Notes;
using Desklist.Core.Processing;
using Desklist.Core.Storage;
using Desklist.Core.Transcription;
using Desklist.Web.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection(DesklistOptions.Section).Get<DesklistOptions>() ?? new DesklistOptions();
builder.Services.AddSingleton(options);

builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = options.MaxUploadBytes);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = options.MaxUploadBytes);

var dataDir = string.IsNullOrWhiteSpace(options.DataDir) ? AppPaths.DataDir : options.DataDir;
builder.Services.AddSingleton(new DesklistStore(Path.Combine(dataDir, "desklist.db")));
builder.Services.AddSingleton(new SessionFolders(Path.Combine(dataDir, "sessions")));

// Notes: a local OpenAI-compatible LLM (llama.cpp server, Ollama, LM Studio) or the offline rule-based generator.
builder.Services.AddHttpClient("llm", c =>
{
    c.BaseAddress = new Uri(options.Notes.BaseUrl.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromMinutes(5);
});
builder.Services.AddSingleton<INotesGenerator>(sp => options.Notes.Provider.Equals("llm", StringComparison.OrdinalIgnoreCase)
    ? new LocalLlmNotesGenerator(sp.GetRequiredService<IHttpClientFactory>().CreateClient("llm"), options.Notes.Model)
    : new ExtractiveNotesGenerator());

builder.Services.AddSingleton<Func<ITranscriber?>>(_ => () =>
    string.IsNullOrWhiteSpace(options.WhisperModelPath) || !File.Exists(options.WhisperModelPath)
        ? null
        : new WhisperTranscriber(options.WhisperModelPath));
builder.Services.AddSingleton<SessionProcessor>();
builder.Services.AddSingleton<ProcessingQueue>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ProcessingQueue>());

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();
app.MapStaticAssets();

// Small read-only JSON API (handy for scripts and for a future SPA/mobile client).
var api = app.MapGroup("/api");
api.MapGet("/sessions", (DesklistStore store) => store.ListSessions());
api.MapGet("/sessions/{id}", (string id, DesklistStore store) =>
    store.GetSession(id) is { } s
        ? Results.Ok(new { session = s, segments = store.GetSegments(id), notes = store.GetNotes(id)?.Markdown })
        : Results.NotFound());
api.MapGet("/search", (string q, DesklistStore store) => store.Search(q));

app.MapControllerRoute(name: "default", pattern: "{controller=Sessions}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

/// <summary>Where uploaded recordings are stored, one folder per session.</summary>
public sealed record SessionFolders(string Root)
{
    public string New() => Path.Combine(Root, Guid.NewGuid().ToString("N"));
}

public partial class Program;
