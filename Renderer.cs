using System.IO;
using System.Net;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace SimpleMDvwr;

// Markdown -> HTML. Two outputs: a standalone document (placeholder / headless test) and
// the two-pane app page (sidebar + content) used in the window.
internal static class Renderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()        // GFM: tables, task lists, autolinks, footnotes, ...
        .UseYamlFrontMatter()           // keep frontmatter out of the body (rendered as a card)
        .UseEmojiAndSmiley(false) // :shortcode: emoji, GitHub-style (no ascii smileys)
        .UseMathematics()               // $...$ / $$...$$ -> \(..\) / \[..\] for KaTeX
        .Build();

    private static readonly string Css = Assets.Text("markdown.css") + "\n" + Assets.Text("chrome.css");
    private static readonly string ChromeJs = Assets.Text("chrome.js");
    private static readonly string CommentsJs = Assets.Text("comments.js");

    private static string Nonce() => Guid.NewGuid().ToString("N");

    // Content-Security-Policy: scripts only run with our per-page nonce or from the app
    // asset host — so any <script> or inline handler in a document never executes.
    // Everything else (styles, images, fonts) stays permissive.
    private static string Csp(string nonce) =>
        "default-src 'self' https: data: blob: https://appassets.local https://doc.local https://tree.local; " +
        $"script-src 'nonce-{nonce}' 'unsafe-eval' https://appassets.local; " +
        "style-src 'unsafe-inline' https: data:;";

    public static string MarkdownToBody(string markdown)
    {
        var doc = Markdown.Parse(markdown, Pipeline);
        // Tag each block with its 1-based source line so the viewer can anchor comments.
        foreach (var node in doc.Descendants())
            if (node is Block b && b.Line >= 0)
                b.GetAttributes().AddPropertyIfNotExist("data-line", (b.Line + 1).ToString());
        using var sw = new StringWriter();
        var renderer = new HtmlRenderer(sw);
        Pipeline.Setup(renderer);
        // Mermaid fenced blocks become <pre class="mermaid"> so mermaid (not Shiki) renders them.
        renderer.ObjectRenderers.TryRemove<CodeBlockRenderer>();
        renderer.ObjectRenderers.Add(new MermaidCodeBlockRenderer());
        renderer.Render(doc);
        sw.Flush();
        return sw.ToString();
    }

    // Frontmatter card (if any) + rendered body.
    public static string MarkdownToContent(string markdown) =>
        Frontmatter.CardHtml(markdown) + MarkdownToBody(markdown);

    // Standalone single-pane document (no sidebar).
    public static string RenderMarkdown(string markdown, string baseHref, string theme = "light")
    {
        var safeBase = WebUtility.HtmlEncode(baseHref);
        var nonce = Nonce();
        return $$"""
            <!doctype html>
            <html lang="en" data-theme="{{theme}}">
            <head>
            <meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="{{Csp(nonce)}}">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <base href="{{safeBase}}">
            <style>{{Css}}</style>
            </head>
            <body>
            <article class="markdown-body">
            {{MarkdownToContent(markdown)}}
            </article>
            </body>
            </html>
            """;
    }

    // Two-pane app page. homeTooltip null => Home button hidden.
    // libScripts / libStyles: extra <script>/<link> URLs (Shiki, mermaid, KaTeX), injected only when needed.
    public static string Page(string sidebarHtml, string contentHtml, string baseHref,
        string rootName, string? homeTooltip,
        IEnumerable<string>? libScripts = null, IEnumerable<string>? libStyles = null,
        string theme = "light", string themeMode = "auto", string commentsJson = "[]")
    {
        var safeBase = WebUtility.HtmlEncode(baseHref);
        var homeBtn = homeTooltip is null
            ? ""
            : $"<button id=\"homeBtn\" title=\"{WebUtility.HtmlEncode(homeTooltip)}\">⌂</button>";
        var (themeIcon, themeTip) = themeMode switch
        {
            "light" => ("☀", "Theme: Light — click for Dark"),       // ☀
            "dark" => ("☾", "Theme: Dark — click for Auto"),         // ☾
            _ => ("◑", "Theme: Auto (follow OS) — click for Light"), // ◑
        };
        var themeBtn = $"<button id=\"themeBtn\" title=\"{WebUtility.HtmlEncode(themeTip)}\">{themeIcon}</button>";
        var nonce = Nonce();
        var libs = libScripts is null
            ? ""
            : string.Concat(libScripts.Select(u => $"<script src=\"{WebUtility.HtmlEncode(u)}\"></script>"));
        var styleLinks = libStyles is null
            ? ""
            : string.Concat(libStyles.Select(u => $"<link rel=\"stylesheet\" href=\"{WebUtility.HtmlEncode(u)}\">"));
        return $$"""
            <!doctype html>
            <html lang="en" data-theme="{{theme}}">
            <head>
            <meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="{{Csp(nonce)}}">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <base href="{{safeBase}}">
            <style>{{Css}}</style>
            {{styleLinks}}
            </head>
            <body class="app">
            <nav id="sidebar">
            <div id="sidebar-header"><span class="folder-name">{{WebUtility.HtmlEncode(rootName)}}</span><span class="hdr-btns">{{themeBtn}}{{homeBtn}}</span></div>
            <div id="sidebar-tree">{{sidebarHtml}}</div>
            </nav>
            <main id="content"><article class="markdown-body">{{contentHtml}}</article></main>
            <script nonce="{{nonce}}">window.__comments={{commentsJson}};</script>
            <script nonce="{{nonce}}">{{ChromeJs}}</script>
            <script nonce="{{nonce}}">{{CommentsJs}}</script>
            {{libs}}
            </body>
            </html>
            """;
    }
}

// Renders ```mermaid fenced blocks as <pre class="mermaid"> (raw graph text) instead of a
// highlighted code block, so the mermaid lib renders them and Shiki leaves them alone.
internal sealed class MermaidCodeBlockRenderer : CodeBlockRenderer
{
    protected override void Write(HtmlRenderer renderer, CodeBlock obj)
    {
        if (obj is FencedCodeBlock fenced &&
            string.Equals(fenced.Info, "mermaid", StringComparison.OrdinalIgnoreCase))
        {
            renderer.Write("<pre class=\"mermaid\">");
            renderer.WriteLeafRawLines(obj, writeEndOfLines: true, escape: true);
            renderer.Write("</pre>");
            return;
        }
        base.Write(renderer, obj);
    }
}
