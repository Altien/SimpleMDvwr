# SimpleMDvwr

A lightweight Windows markdown viewer. Double-click a `.md` file and it opens, rendered as
GitHub-flavored markdown, with a folder-tree sidebar for browsing adjacent files. It also
renders code/text files (VS-Code-quality highlighting), images, and shows YAML frontmatter
(e.g. skill files) as a styled metadata card. Live-reloads on edit.

See [`docs/spec/spec.md`](docs/spec/spec.md) for the full design.

## Features

- **GitHub fidelity** — GFM via Markdig, plus emoji, mermaid diagrams, and KaTeX math.
- **Frontmatter card** — `---` YAML rendered as a metadata header (tuned for skill files).
- **Any file** — code/text with Shiki highlighting, images inline, others via an open-with card.
- **Sidebar** — folder tree rooted at the file's folder; a Home button re-roots to the `.git`
  project root.
- **Themes** — follows the OS light/dark setting, with a manual toggle override (persisted).
- **Live reload** — edits on disk re-render in place, preserving scroll position.
- **Lightweight** — thin .NET host over the WebView2 already on Windows 11. No bundled
  browser, no server. Heavy JS libs (Shiki/mermaid/KaTeX) are lazy-loaded only when needed.

## Requirements

- Windows 11 (WebView2 runtime is preinstalled).
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) to run; .NET 10 SDK to build.

## Install

Per-user, no admin required:

```sh
powershell -ExecutionPolicy Bypass -File installer\install.ps1
```

Copies to `%LOCALAPPDATA%\Programs\SimpleMDvwr`, adds a Start Menu shortcut and a
Programs & Features entry, and registers for `.md`/`.markdown`. Uninstall via
Settings > Apps, or `installer\install.ps1 -Uninstall`.

## Build & run

```sh
dotnet build
dotnet run -- path\to\file.md
```

Publish a small single-file exe (framework-dependent):

```sh
dotnet publish -c Release -r win-x64
# -> bin/Release/net10.0-windows/win-x64/publish/SimpleMDvwr.exe (+ web/lib assets)
```

## File association

```sh
SimpleMDvwr.exe --register     # adds to "Open with" + opens the Windows default-app picker
SimpleMDvwr.exe --unregister   # removes it
```

Per-user (no admin). On a normal launch, if SimpleMDvwr isn't the default for `.md`, it offers
to set it (with a don't-ask-again option).

## Vendored web assets

The Shiki, mermaid, and KaTeX bundles in `web/lib/` are generated and checked in, so a normal
build needs no Node. To regenerate them (e.g. to add a Shiki language):

```sh
cd build
npm install
npm run build                  # rebuilds web/lib/shiki.js
node ... # see build/ for the mermaid bundle + KaTeX copy steps
```

## Settings

`%LOCALAPPDATA%\SimpleMDvwr\settings.json` — theme preference and the association
prompt's don't-ask-again flag. That's the only persisted state.
