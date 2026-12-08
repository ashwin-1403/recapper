using Desklist.Core.Models;
using Desklist.Core.Storage;
using Microsoft.AspNetCore.Mvc;

namespace Desklist.Web.ViewComponents;

public sealed record SessionSidebarModel(IReadOnlyList<Session> Sessions, string? ActiveId, string? Query);

/// <summary>The session list shown in the sidebar on every page.</summary>
public sealed class SessionSidebarViewComponent(DesklistStore store) : ViewComponent
{
    public IViewComponentResult Invoke(string? activeId, string? query) =>
        View(new SessionSidebarModel(store.ListSessions(), activeId, query));
}
