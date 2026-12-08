// Recapper web UI: progressive enhancement only. Every form still works without JavaScript.
(() => {
    "use strict";
    const $ = (sel, root = document) => root.querySelector(sel);
    const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];
    const isTyping = (el) => el && (el.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName));

    // ---------- Toasts ----------
    function dismiss(toast) {
        if (!toast || toast.classList.contains("out")) return;
        toast.classList.add("out");
        toast.addEventListener("animationend", () => toast.remove(), { once: true });
    }
    function toast(message, isError = false) {
        const t = document.createElement("div");
        t.className = "toast" + (isError ? " toast-error" : "");
        const text = document.createElement("span");
        text.textContent = message;
        const x = document.createElement("button");
        x.type = "button"; x.className = "toast-x"; x.setAttribute("aria-label", "Dismiss"); x.textContent = "✕";
        t.append(text, x);
        $("#toasts").append(t);
        setTimeout(() => dismiss(t), 3500);
    }
    $$(".toast").forEach((t) => setTimeout(() => dismiss(t), 4000));
    document.addEventListener("click", (e) => {
        const x = e.target.closest(".toast-x");
        if (x) dismiss(x.closest(".toast"));
    });

    // ---------- Theme ----------
    function toggleTheme() {
        const next = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
        document.documentElement.dataset.theme = next;
        localStorage.setItem("desklist-theme", next);
    }
    $$("[data-theme-toggle]").forEach((b) => b.addEventListener("click", toggleTheme));

    // ---------- Dialogs ----------
    $$("[data-open-dialog]").forEach((b) => b.addEventListener("click", () => document.getElementById(b.dataset.openDialog)?.showModal()));
    $$("[data-close-dialog]").forEach((b) => b.addEventListener("click", () => b.closest("dialog")?.close()));
    $$("dialog").forEach((d) => d.addEventListener("click", (e) => { if (e.target === d) d.close(); }));

    // ---------- Mobile sidebar ----------
    const sidebar = $("#sidebar");
    $$("[data-toggle-sidebar]").forEach((b) => b.addEventListener("click", () => sidebar.classList.toggle("open")));
    document.addEventListener("click", (e) => {
        if (sidebar.classList.contains("open") && !sidebar.contains(e.target) && !e.target.closest("[data-toggle-sidebar]")) sidebar.classList.remove("open");
    });

    // ---------- Sidebar: live title filter while typing; Enter = full-text search ----------
    const search = $("#global-search");
    if (search) {
        const items = $$(".session-item");
        const noMatch = $("#side-nomatch");
        const hint = $("#search-hint");
        const filterTitles = () => {
            const q = search.value.trim().toLowerCase();
            let shown = 0;
            items.forEach((a) => { const hit = !q || a.dataset.title.includes(q); a.hidden = !hit; if (hit) shown++; });
            if (noMatch) noMatch.hidden = shown > 0 || items.length === 0;
            if (hint) hint.hidden = !q;
        };
        search.addEventListener("input", filterTitles);
        search.addEventListener("keydown", (e) => { if (e.key === "Escape") { search.value = ""; filterTitles(); search.blur(); } });
        search.addEventListener("blur", () => { if (hint) hint.hidden = true; });
        // Keep the active session in view in a long list.
        $(".session-item.active")?.scrollIntoView({ block: "nearest" });
    }

    // ---------- Confirm before destructive forms ----------
    $$("form[data-confirm]").forEach((f) => f.addEventListener("submit", (e) => { if (!confirm(f.dataset.confirm)) e.preventDefault(); }));

    // ---------- Copy ----------
    $$("[data-copy]").forEach((b) => b.addEventListener("click", async () => {
        const src = $(b.dataset.copy);
        try {
            await navigator.clipboard.writeText(src?.value ?? src?.textContent ?? "");
            toast("Copied to the clipboard.");
        } catch { toast("Could not copy. Your browser blocked clipboard access.", true); }
    }));

    // ---------- Inline title rename: Enter or leaving the field saves; Esc reverts ----------
    $$("form[data-autosave]").forEach((form) => {
        const input = $("input[name=title]", form);
        const original = input.value;
        input.addEventListener("keydown", (e) => { if (e.key === "Escape") { input.value = original; input.blur(); } });
        input.addEventListener("blur", () => { if (input.value.trim() && input.value !== original) form.requestSubmit(); });
    });

    // ---------- Tabs (Notes / Transcript) ----------
    const tabs = $$('[role="tab"][data-tab]');
    function selectTab(name, focus = false) {
        tabs.forEach((t) => {
            const on = t.dataset.tab === name;
            t.setAttribute("aria-selected", on);
            t.tabIndex = on ? 0 : -1;
            const panel = document.getElementById(t.getAttribute("aria-controls"));
            if (panel) panel.hidden = !on;
            if (on && focus) t.focus();
        });
        if (tabs.length) sessionStorage.setItem("desklist-tab", name);
    }
    tabs.forEach((t, i) => {
        t.addEventListener("click", () => selectTab(t.dataset.tab));
        t.addEventListener("keydown", (e) => {
            if (e.key !== "ArrowRight" && e.key !== "ArrowLeft") return;
            const next = tabs[(i + (e.key === "ArrowRight" ? 1 : tabs.length - 1)) % tabs.length];
            selectTab(next.dataset.tab, true);
        });
    });
    if (tabs.length) {
        // A #seg-… link (search hit, edited line) opens the transcript at that line.
        const target = location.hash.startsWith("#seg-") ? document.getElementById(location.hash.slice(1)) : null;
        if (target) {
            selectTab("transcript");
            target.classList.add("target");
            requestAnimationFrame(() => target.scrollIntoView({ block: "center" }));
        } else {
            selectTab(sessionStorage.getItem("desklist-tab") === "transcript" ? "transcript" : "notes");
        }
    }

    // ---------- Transcript filter ----------
    const filter = $("#transcript-filter");
    const lines = $$(".line");
    if (filter) {
        const count = $("[data-line-count]");
        const empty = $("#filter-empty");
        const total = Number(count?.dataset.total ?? lines.length);
        filter.addEventListener("input", () => {
            const q = filter.value.trim().toLowerCase();
            let shown = 0;
            lines.forEach((li) => { const hit = !q || li.dataset.search.includes(q); li.hidden = !hit; if (hit) shown++; });
            if (count) count.textContent = q ? `${shown} of ${total} lines` : `${total} lines · ${count.dataset.words} words`;
            if (empty) empty.hidden = shown > 0;
        });
        filter.addEventListener("keydown", (e) => { if (e.key === "Escape") { filter.value = ""; filter.dispatchEvent(new Event("input")); } });
    }

    // ---------- Inline line editing ----------
    function editLine(li) {
        $$(".line.editing").forEach((other) => other !== li && cancelLine(other));
        li.classList.add("editing");
        $(".line-text", li).hidden = true;
        const form = $(".line-form", li);
        form.hidden = false;
        const ta = $("textarea", form);
        ta.focus();
        ta.setSelectionRange(ta.value.length, ta.value.length);
    }
    function cancelLine(li) {
        const form = $(".line-form", li);
        $("textarea", form).value = $(".line-text", li).textContent;
        form.hidden = true;
        $(".line-text", li).hidden = false;
        li.classList.remove("editing");
    }
    lines.forEach((li) => {
        $("[data-line-edit]", li)?.addEventListener("click", () => editLine(li));
        $(".line-text", li)?.addEventListener("dblclick", () => editLine(li));
        $("[data-line-cancel]", li)?.addEventListener("click", () => cancelLine(li));
        $(".line-form textarea", li)?.addEventListener("keydown", (e) => {
            if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); e.target.form.requestSubmit(); }
            if (e.key === "Escape") { e.preventDefault(); cancelLine(li); }
        });
    });

    // ---------- Notes: edit mode, unsaved changes, Ctrl+S ----------
    const notesForm = $("[data-notes-form]");
    const notesView = $("[data-notes-view]");
    const editBtn = $("[data-notes-edit]");
    const dirtyBadge = $("[data-dirty-badge]");
    let notesDirty = false;
    function setNotesEditing(on) {
        if (!notesForm) return;
        notesForm.hidden = !on;
        if (notesView) notesView.hidden = on;
        if (editBtn) editBtn.hidden = on;
        if (on) { selectTab("notes"); $("textarea", notesForm).focus(); }
    }
    if (notesForm) {
        const ta = $("textarea", notesForm);
        const original = ta.value;
        editBtn?.addEventListener("click", () => setNotesEditing(true));
        $("[data-notes-cancel]", notesForm)?.addEventListener("click", () => {
            if (notesDirty && !confirm("Discard your changes to the notes?")) return;
            ta.value = original; notesDirty = false; dirtyBadge.hidden = true; setNotesEditing(false);
        });
        ta.addEventListener("input", () => { notesDirty = ta.value !== original; dirtyBadge.hidden = !notesDirty; });
        notesForm.addEventListener("submit", () => { notesDirty = false; });
        window.addEventListener("beforeunload", (e) => { if (notesDirty) { e.preventDefault(); e.returnValue = ""; } });
    }

    // Action-item checkboxes are a personal to-do aid: remembered in this browser only.
    $$("[data-local-check]").forEach((box, i) => {
        const key = `desklist-todo:${location.pathname}:${i}`;
        box.checked = localStorage.getItem(key) === "1";
        box.addEventListener("change", () => box.checked ? localStorage.setItem(key, "1") : localStorage.removeItem(key));
    });

    // ---------- Poll background work instead of reloading the page ----------
    const poll = $("[data-poll]");
    if (poll) {
        const labels = { 1: "Queued. Waiting for the processor…", 2: "Transcribing with Whisper…", 3: "Writing notes…" };
        const text = $("[data-poll-text]", poll);
        const tick = async () => {
            try {
                const res = await fetch(`/api/sessions/${encodeURIComponent(poll.dataset.poll)}`, { headers: { Accept: "application/json" } });
                if (res.ok) {
                    const status = (await res.json()).session.processingStatus;
                    if (labels[status]) { text.textContent = labels[status]; }
                    else if (!notesDirty) { location.reload(); return; }
                }
            } catch { /* offline for a moment; try again */ }
            setTimeout(tick, 2000);
        };
        setTimeout(tick, 2000);
    }

    // ---------- Import page: source tabs, drop zones, line counter ----------
    const importForm = $("#import-form");
    if (importForm) {
        const sourceTabs = $$("[data-source-tab]", importForm);
        const panels = $$("[data-source-panel]", importForm);
        const pick = (name) => {
            sourceTabs.forEach((t) => t.setAttribute("aria-selected", t.dataset.sourceTab === name));
            panels.forEach((p) => { p.hidden = p.dataset.sourcePanel !== name; });
            importForm.dataset.source = name;
        };
        sourceTabs.forEach((t) => t.addEventListener("click", () => pick(t.dataset.sourceTab)));
        pick(importForm.dataset.source || "paste");
        // The server wants exactly one source: send only the visible one.
        importForm.addEventListener("submit", () => {
            panels.forEach((p) => $$("input, textarea", p).forEach((el) => { el.disabled = p.hidden; }));
        });

        $$("[data-dropzone]", importForm).forEach((zone) => {
            const input = $("input[type=file]", zone);
            const name = $("[data-dz-name]", zone);
            const show = () => {
                const f = input.files[0];
                zone.classList.toggle("has-file", !!f);
                if (f) name.textContent = `${f.name} · ${(f.size / 1024).toFixed(f.size > 1048576 ? 0 : 1)} KB`;
            };
            input.addEventListener("change", show);
            ["dragenter", "dragover"].forEach((ev) => zone.addEventListener(ev, (e) => { e.preventDefault(); zone.classList.add("over"); }));
            ["dragleave", "drop"].forEach((ev) => zone.addEventListener(ev, () => zone.classList.remove("over")));
            zone.addEventListener("drop", (e) => {
                e.preventDefault();
                if (e.dataTransfer.files.length) { input.files = e.dataTransfer.files; show(); }
            });
        });

        const counter = $("[data-line-counter]", importForm);
        const out = $("[data-line-counter-out]", importForm);
        if (counter && out) {
            const help = out.innerHTML;
            const update = () => {
                const n = counter.value.split(/\r?\n/).filter((l) => l.trim()).length;
                if (n) out.textContent = `${n} ${n === 1 ? "line" : "lines"} ready to import`; else out.innerHTML = help;
            };
            counter.addEventListener("input", update);
            update();
        }
    }

    // ---------- Keyboard shortcuts ----------
    document.addEventListener("keydown", (e) => {
        if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); search?.focus(); search?.select(); return; }
        if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s" && notesForm && !notesForm.hidden) { e.preventDefault(); notesForm.requestSubmit(); return; }
        if (e.ctrlKey || e.metaKey || e.altKey || isTyping(document.activeElement) || $("dialog[open]")) return;
        switch (e.key) {
            case "/": e.preventDefault(); search?.focus(); break;
            case "?": $("#shortcuts")?.showModal(); break;
            case "t": case "T": toggleTheme(); break;
            case "n": case "N": location.href = "/Sessions/Import"; break;
            case "1": if (tabs.length) selectTab("notes"); break;
            case "2": if (tabs.length) selectTab("transcript"); break;
            case "e": case "E": if (notesForm) { e.preventDefault(); setNotesEditing(true); } break;
            case "f": case "F": if (filter) { e.preventDefault(); selectTab("transcript"); filter.focus(); } break;
        }
    });
})();
