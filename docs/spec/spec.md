# SimpleMDvwr — Spec

A lightweight Windows app that opens `.md` files on double-click and renders them as
GitHub-flavored markdown, with a folder-tree sidebar for browsing adjacent files. It
also renders code/text files with VS-Code-quality syntax highlighting, shows YAML
frontmatter (e.g. skill files) as a styled metadata header, and live-reloads on edit.

## Goals
- Double-click a `.md` → it opens, rendered, instantly (first paint never blocks on JS).
- Best-in-class GitHub fidelity: GFM (tables, task lists, autolinks, footnotes, fenced
  code) **plus** GitHub's rendered extras — emoji, mermaid diagrams, math.
- Recognise semi-structured markdown (YAML frontmatter / skill files) and render the
  header block as a distinct metadata card, body below.
- Render code & text files too, with VS Code-grade highlighting.
- Live-reload the open file when it changes on disk, preserving scroll position.
- Lightweight at runtime: thin .NET host over WebView2, no bundled browser, no server.
- Browse adjacent files via a folder-tree sidebar.

## Non-goals (YAGNI — add only if asked)
- Editing. This is a *viewer*. No save, no in-app edit.
- Multi-tab / multi-window. One file, one window. Re-launch for more.
- Settings UI beyond the theme toggle (settings live in one small JSON).
- Cross-platform. Windows 11 only.
- Print/export.

## Stack
- **.NET 10** (`net10.0-windows`), WPF host, published **framework-dependent, single-file,
  win-x64**. Small binary; requires the **.NET 10 Desktop Runtime** present on the machine.
  (Self-contained is a publish-flag swap if ever shipping to a box without .NET 10 — but
  that build is 60–150 MB because WPF bundles the runtime; framework-dependent is the default.)
- **WebView2** for rendering — preinstalled on Windows 11, so no Chromium ship.
- **Markdig** for markdown → HTML. `UseAdvancedExtensions()` (full GFM) + `UseYamlFrontMatter()`
  (expose frontmatter) + emoji extension. **YamlDotNet** to parse the frontmatter block.
- **github-markdown-css** for authentic GitHub look (light + dark variants, embedded).
- **Shiki** (bundled JS in the WebView2) for code highlighting — VS Code's real TextMate
  grammars + themes. Covers fenced code blocks and standalone code files.
- **mermaid.js** + **KaTeX** (bundled JS) for diagrams and math.

All client-side JS (Shiki, mermaid, KaTeX) is **lazy-loaded only when the rendered page
actually contains that block type** — a plain prose doc loads none of it, keeping first
paint instant. Everything embedded; fully offline.

Rationale: every piece is already-solved and already-on-Win11. No custom parser, no
bundled browser, no reinvented highlighter, no server.

## Architecture — no server
Everything is in-process. Markdig runs in C#; the rendered HTML is shown in WebView2 via a
local virtual-host page (`SetVirtualHostNameToFolderMapping` maps the file's folder so
relative links/images resolve). The JS libs run inside that page. **No HTTP server, no
localhost port, no background service.** The exe is the whole app.

UI events that aren't navigations (Home button, folder expand/collapse, theme toggle,
"open with default app", "set as default") call back to C# via WebView2 host messaging
(`window.chrome.webview.postMessage`). Link clicks are handled via `NavigationStarting`
(see Behavior).

## UI layout
Single window, single WebView2 filling it. The sidebar is **HTML/CSS inside the WebView2**,
not a native split pane — keeps the host to one control.

```
+-------------------------------------------------+
| [folder name]    [⌂]  |  ── metadata card ──    |
|  ├ README.md          |  name / description ...  |
|  ├ guide.md   <-sel    | ─────────────────────── |
|  └ sub/               |  # Rendered markdown     |
|     └ notes.md        |  GitHub-styled HTML      |
|  (folder tree)        |  (content, scrollable)   |
+-------------------------------------------------+
```
CSS grid: fixed-width sidebar, scrollable content. `[⌂]` = Home button (see sidebar).

## Content types — how each is rendered
Extension picks a renderer; all output flows through the same github-css + theme shell.

| Type | Examples | Render |
|---|---|---|
| **Markdown** | `.md`, `.markdown` | Markdig → HTML. Frontmatter → metadata card. |
| **Code/text** | `.cs`, `.js`, `.ts`, `.py`, `.json`, `.yml`, `.xml`, `.ps1`, `.sh`, `.txt`, … | Raw → one Shiki block + line numbers, grammar by extension. |
| **Image** | `.png`, `.jpg`, `.gif`, `.svg`, `.webp` | `<img>` in a centered frame. |
| **Other** | unknown / binary | File info + "Open with default app" button; no render attempt. |

Language detection = extension → Shiki language id (small lookup map; fall back to plain
text). Any language VS Code highlights, we highlight.

## Semi-structured markdown (frontmatter / skill files)
- `UseYamlFrontMatter()` + YamlDotNet parse the leading `---`…`---` block.
- Rendered as a **generic metadata card** at the top, body below. The card is generic
  (any frontmatter — skills, Jekyll, Obsidian, our PRDs) but **tuned and tested against
  skill files** so the common skill shape reads cleanly.
- Rendering rules: scalars → key/value rows; lists → inline chips; nested maps → one
  indent level styled, anything deeper shown as compact YAML text (never handle arbitrary
  depth). Card heading uses `name`/`title` if present.
- The raw `---` block is removed from the body (the card replaces it).
- No frontmatter → no card.

## Sidebar & navigation
- **Initial root = the opened file's own folder** (focused, fast). Subfolders + all
  viewable files (md, code, text, images), lazy-expand on click. Current file highlighted.
- **Home button** in the sidebar header: tooltip `Reset root to project root: <path>`.
  Project root = nearest `.git` ancestor (walk up from the file). Click → re-root the tree
  there and redraw, current file still highlighted in context. **Hidden if no project root
  is found.**
- **Navigation** (`NavigationStarting`, cancel + handle ourselves):
  - Click a viewable file (sidebar or in-doc link) → render it, update sidebar.
  - Click a relative image/asset in a doc → resolve against current file's folder.
  - Click a folder in sidebar → expand/collapse.
  - External `http(s)` link → open in default browser, don't navigate.
  - "Other"/binary file → open with its OS default app.
- **Window title** = current file name.

## Live reload
- `FileSystemWatcher` on the **currently displayed file only**. On change → re-render and
  **restore scroll position**. Makes it a write-while-you-watch preview, not a one-shot.

## Theme
- **Follow OS** light/dark by default (`prefers-color-scheme`), serving matched pairs:
  github-markdown light/dark + Shiki `github-light`/`github-dark`. Metadata card uses the
  same palette tokens so it flips too.
- **Manual toggle** in the chrome overrides the OS choice; persisted.

## Settings (one small JSON)
`%LOCALAPPDATA%\SimpleMDvwr\settings.json` — the only persisted state:
- `theme`: `auto` (default) | `light` | `dark`.
- `associationPromptDismissed`: bool (the "don't ask again" for the default-handler offer).

No settings UI beyond the theme toggle.

## Rendering boundaries (robustness)
- **Big files**: code/text over ~1–2 MB → plain `<pre>`, no Shiki, with a "highlighting off
  (large file)" note. Anything over ~25 MB → don't load into the DOM; show file info +
  "Open with default app" (as binary). Markdown renders via Markdig regardless; its fenced
  blocks respect the highlight cap.
- **Document scripts**: raw HTML in markdown is rendered for fidelity, but a
  **Content-Security-Policy meta tag** allows only our own nonce'd chrome JS. Doc-supplied
  `<script>` / `onclick=` never execute — no sanitizer dependency, the engine enforces it.

## File association
- `--register` / `--unregister` flags the exe runs on itself. `--register` writes a per-user
  ProgID + app icon + "Open with" entry under `HKCU\Software\Classes` (no admin), then
  triggers the **Windows default-handler picker** for `.md` and `.markdown`. User confirms
  once; thereafter double-click just works. Reversible, survives Windows updates (we do **not**
  forge the `UserChoice` hash).
- **Fixed install dir** `%LOCALAPPDATA%\SimpleMDvwr\` so the ProgID's exe path stays valid.
- **On launch**: if not currently the default for `.md`, auto-offer to set it (a prompt/banner),
  honoring `associationPromptDismissed` so it can't nag.

## Open / deferred decisions
- Sidebar resize handle (default: fixed width; add if it chafes).
- In-page find / TOC (default: rely on Ctrl+F in WebView2; revisit if wanted).

## Acceptance check
- Double-clicking a `.md` with GFM (table, task list, fenced code, relative image, an emoji,
  a mermaid block) renders all correctly; the sidebar shows the folder's other files; clicking
  one switches the view. First paint appears before Shiki/mermaid finish loading.
- A skill `.md` with `---` frontmatter shows a clean metadata card above the body.
- Double-clicking a `.cs`/`.json` renders it Shiki-highlighted; a >2 MB one renders plain
  with the note; a >25 MB one shows the open-with fallback.
- The Home button re-roots the tree to the `.git` root and is hidden outside a repo.
- Editing the open file in another editor updates the view in place, scroll preserved.
- OS dark mode flips both page and code blocks; the manual toggle overrides and persists.
