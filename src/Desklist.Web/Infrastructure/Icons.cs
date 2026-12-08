using Microsoft.AspNetCore.Html;

namespace Desklist.Web.Infrastructure;

/// <summary>Small inline SVG icon set (stroke icons on a 24px grid), so the UI needs no icon font or CDN.</summary>
public static class Icons
{
    private static readonly Dictionary<string, string> Paths = new(StringComparer.Ordinal)
    {
        ["mic"] = """<rect x="9" y="3" width="6" height="11" rx="3"/><path d="M5 11a7 7 0 0 0 14 0M12 18v3M8 21h8"/>""",
        ["search"] = """<circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/>""",
        ["upload"] = """<path d="M12 15V4M7 9l5-5 5 5M5 15v4a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-4"/>""",
        ["download"] = """<path d="M12 4v11M7 10l5 5 5-5M5 15v4a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-4"/>""",
        ["notes"] = """<path d="M6 3h9l4 4v14H6z"/><path d="M14 3v5h5M9 13h7M9 17h5"/>""",
        ["message"] = """<path d="M4 5h16v11H9l-5 4z"/>""",
        ["zap"] = """<path d="M13 3 5 14h6l-1 7 8-11h-6z"/>""",
        ["refresh"] = """<path d="M20 11a8 8 0 1 0-2.3 5.7M20 4v7h-7"/>""",
        ["trash"] = """<path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13"/>""",
        ["pencil"] = """<path d="M4 20h4L19 9l-4-4L4 16z"/>""",
        ["check"] = """<path d="m5 12 5 5 9-10"/>""",
        ["x"] = """<path d="M6 6l12 12M18 6 6 18"/>""",
        ["copy"] = """<rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15V5a1 1 0 0 1 1-1h9"/>""",
        ["clock"] = """<circle cx="12" cy="12" r="8"/><path d="M12 8v4l3 2"/>""",
        ["calendar"] = """<rect x="4" y="5" width="16" height="15" rx="2"/><path d="M4 10h16M9 3v4M15 3v4"/>""",
        ["users"] = """<circle cx="9" cy="8" r="3.5"/><path d="M3 20a6 6 0 0 1 12 0M16 4.5a3.5 3.5 0 0 1 0 7M21 20a6 6 0 0 0-4-5.6"/>""",
        ["text"] = """<path d="M5 6h14M5 12h14M5 18h9"/>""",
        ["alert"] = """<path d="M12 4 2.5 20h19z"/><path d="M12 10v4M12 17v.5"/>""",
        ["sun"] = """<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/>""",
        ["moon"] = """<path d="M20 14.5A8 8 0 0 1 9.5 4 8 8 0 1 0 20 14.5z"/>""",
        ["keyboard"] = """<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h.01M10 10h.01M14 10h.01M18 10h.01M7 14h10"/>""",
        ["shield"] = """<path d="M12 3 5 6v6c0 4.5 3 7.5 7 9 4-1.5 7-4.5 7-9V6z"/>""",
        ["back"] = """<path d="M15 5l-7 7 7 7"/>""",
        ["plus"] = """<path d="M12 5v14M5 12h14"/>""",
        ["filter"] = """<path d="M4 5h16l-6 8v6l-4-2v-4z"/>""",
        ["wave"] = """<path d="M3 12h2M7 8v8M11 5v14M15 9v6M19 11v2"/>""",
        ["file"] = """<path d="M6 3h9l4 4v14H6z"/><path d="M14 3v5h5"/>""",
        ["check-circle"] = """<circle cx="12" cy="12" r="9"/><path d="m8 12 3 3 5-6"/>""",
        ["list"] = """<path d="M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01"/>""",
        ["help"] = """<circle cx="12" cy="12" r="9"/><path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.6.3-1 .9-1 1.6v.6M12 17v.5"/>""",
        ["menu"] = """<path d="M4 6h16M4 12h16M4 18h16"/>""",
    };

    /// <summary>Returns an inline, decorative (aria-hidden) SVG. Unknown names render nothing.</summary>
    public static IHtmlContent Get(string name, int size = 16, string? cssClass = null) =>
        Paths.TryGetValue(name, out var body)
            ? new HtmlString($"""<svg class="ic {cssClass}" width="{size}" height="{size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">{body}</svg>""")
            : HtmlString.Empty;
}
