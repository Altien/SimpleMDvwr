using System.IO;
using System.Net;

namespace SimpleMDvwr;

// Picks a renderer by extension and builds the content-pane HTML.
// NeedsShiki signals the host to lazy-load the Shiki bundle for this page.
internal static class ContentBuilder
{
    public record Result(string Html, bool NeedsShiki, bool NeedsMermaid = false, bool NeedsMath = false);

    public const string AssetBase = "https://appassets.local/";
    private static readonly StringComparison OIC = StringComparison.OrdinalIgnoreCase;

    // Library <script>/<link> URLs needed for this content (lazy: only what's used).
    public static (List<string> Scripts, List<string> Styles) AssetUrls(Result r)
    {
        var scripts = new List<string>();
        var styles = new List<string>();
        if (r.NeedsShiki) scripts.Add(AssetBase + "shiki.js");
        if (r.NeedsMermaid) scripts.Add(AssetBase + "mermaid.js");
        if (r.NeedsMath)
        {
            styles.Add(AssetBase + "katex/katex.min.css");
            scripts.Add(AssetBase + "katex/katex.min.js");
            scripts.Add(AssetBase + "katex/contrib/auto-render.min.js");
            scripts.Add(AssetBase + "katex-init.js");
        }
        return (scripts, styles);
    }

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".svg" };

    private static readonly HashSet<string> HtmlExts = new(StringComparer.OrdinalIgnoreCase)
        { ".html", ".htm", ".xhtml" };

    // Extension -> Shiki language id. Anything text-like not listed falls back to "text".
    private static readonly Dictionary<string, string> LangByExt = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = "csharp", [".fs"] = "fsharp", [".fsx"] = "fsharp", [".fsi"] = "fsharp",
        [".js"] = "javascript", [".mjs"] = "javascript", [".cjs"] = "javascript",
        [".ts"] = "typescript", [".jsx"] = "jsx", [".tsx"] = "tsx", [".json"] = "json",
        [".py"] = "python", [".html"] = "html", [".htm"] = "html", [".css"] = "css", [".scss"] = "scss",
        [".sh"] = "bash", [".bash"] = "bash", [".zsh"] = "bash", [".ps1"] = "powershell", [".psm1"] = "powershell",
        [".yml"] = "yaml", [".yaml"] = "yaml", [".xml"] = "xml", [".csproj"] = "xml", [".props"] = "xml",
        [".targets"] = "xml", [".fsproj"] = "xml", [".slnx"] = "xml", [".config"] = "xml",
        [".sql"] = "sql", [".go"] = "go", [".rs"] = "rust", [".java"] = "java",
        [".c"] = "c", [".h"] = "c", [".cpp"] = "cpp", [".cc"] = "cpp", [".hpp"] = "cpp",
        [".rb"] = "ruby", [".php"] = "php", [".toml"] = "toml", [".diff"] = "diff", [".patch"] = "diff",
        [".ini"] = "ini", [".cfg"] = "ini", [".kt"] = "kotlin", [".kts"] = "kotlin", [".swift"] = "swift",
    };

    // Plain-text extensions we render as a "text" code block (no language).
    private static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".log", ".csv", ".tsv", ".env", ".gitignore", ".editorconfig", ".markdown_old" };

    public static bool IsMarkdown(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".md", OIC) || ext.Equals(".markdown", OIC);
    }

    // Above this, text/code is rendered plain (no Shiki) to avoid jank on huge files.
    private const long HighlightCap = 2 * 1024 * 1024;   // 2 MB
    // Above this, don't load the file into the DOM at all; show the open-with card.
    private const long RenderCap = 25 * 1024 * 1024;     // 25 MB

    public static Result Build(string path)
    {
        var ext = Path.GetExtension(path);
        long size = 0;
        try { size = new FileInfo(path).Length; } catch { }

        if (IsMarkdown(path))
        {
            if (size > RenderCap) return FileCard(path, ext, size, $"Too large to render ({FormatSize(size)})");
            var md = File.ReadAllText(path);
            var html = Renderer.MarkdownToContent(md);
            return new Result(html,
                NeedsShiki: html.Contains("language-", OIC),       // code blocks / code file
                NeedsMermaid: html.Contains("class=\"mermaid\"", OIC),
                NeedsMath: html.Contains("class=\"math\"", OIC));
        }

        // HTML: render it live in an iframe (relative assets resolve via the doc.local <base>),
        // with a toggle to the syntax-highlighted source.
        if (HtmlExts.Contains(ext))
        {
            if (size > RenderCap) return FileCard(path, ext, size, $"Too large to render ({FormatSize(size)})");
            var src = Uri.EscapeDataString(Path.GetFileName(path));
            var highlight = size <= HighlightCap;
            var codeOpen = highlight ? "<code class=\"language-html\">" : "<code>";
            var code = WebUtility.HtmlEncode(File.ReadAllText(path));
            var html =
                "<div class=\"htmlview\">" +
                  "<div class=\"viewbar\"><button class=\"view-source-btn\" type=\"button\">View source</button></div>" +
                  $"<iframe class=\"htmlframe\" src=\"{src}\" sandbox=\"allow-same-origin allow-scripts allow-popups allow-forms allow-modals\"></iframe>" +
                  $"<div class=\"htmlsource\" hidden><pre>{codeOpen}{code}</code></pre></div>" +
                "</div>";
            return new Result(html, NeedsShiki: highlight);
        }

        // PDF: Chromium's built-in viewer renders it in the iframe.
        if (ext.Equals(".pdf", OIC))
        {
            if (size > RenderCap) return FileCard(path, ext, size, $"Too large to render ({FormatSize(size)})");
            var src = Uri.EscapeDataString(Path.GetFileName(path));
            return new Result($"<div class=\"pdfview\"><iframe class=\"pdfframe\" src=\"{src}\" title=\"PDF\"></iframe></div>", false);
        }

        if (ImageExts.Contains(ext))
        {
            var src = Uri.EscapeDataString(Path.GetFileName(path)); // resolved via the doc.local <base>
            return new Result(
                $"<div class=\"imageview\"><img src=\"{src}\" alt=\"{WebUtility.HtmlEncode(Path.GetFileName(path))}\"></div>",
                false);
        }

        if (LangByExt.TryGetValue(ext, out var lang) || TextExts.Contains(ext))
        {
            if (size > RenderCap) return FileCard(path, ext, size, $"Too large to render ({FormatSize(size)})");
            lang ??= "text";
            var code = WebUtility.HtmlEncode(File.ReadAllText(path));
            if (size > HighlightCap)
                return new Result(
                    $"<div class=\"codefile\"><div class=\"note\">Syntax highlighting off (large file, {FormatSize(size)})</div><pre><code>{code}</code></pre></div>",
                    false);
            return new Result(
                $"<div class=\"codefile\"><pre><code class=\"language-{lang}\">{code}</code></pre></div>",
                true);
        }

        // Unknown / binary: metadata + open-with button.
        return FileCard(path, ext, size, null);
    }

    private static Result FileCard(string path, string ext, long size, string? note)
    {
        var noteHtml = note is null ? "" : $"<div class=\"note\">{WebUtility.HtmlEncode(note)}</div>";
        return new Result(
            $"""
             <div class="filecard">
               <div class="filename">{WebUtility.HtmlEncode(Path.GetFileName(path))}</div>
               <div class="fileinfo">{(string.IsNullOrEmpty(ext) ? "file" : WebUtility.HtmlEncode(ext))} · {FormatSize(size)}</div>
               {noteHtml}
               <button class="open-external" data-path="{WebUtility.HtmlEncode(path)}">Open with default app</button>
             </div>
             """,
            false);
    }

    private static string FormatSize(long bytes)
    {
        string[] u = { "B", "KB", "MB", "GB" };
        double n = bytes; int i = 0;
        while (n >= 1024 && i < u.Length - 1) { n /= 1024; i++; }
        return $"{n:0.#} {u[i]}";
    }
}
