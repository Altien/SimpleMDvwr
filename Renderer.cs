using System.Net;
using Markdig;

namespace SimpleMDvwr;

// Markdown -> HTML. Two outputs: a standalone document (placeholder / headless test) and
// the two-pane app page (sidebar + content) used in the window.
internal static class Renderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()   // GFM: tables, task lists, autolinks, footnotes, ...
        .UseYamlFrontMatter()      // keep frontmatter out of the rendered body (card comes later)
        .Build();

    private static readonly string Css = Assets.Text("markdown.css") + "\n" + Assets.Text("chrome.css");
    private static readonly string ChromeJs = Assets.Text("chrome.js");

    public static string MarkdownToBody(string markdown) => Markdown.ToHtml(markdown, Pipeline);

    // Frontmatter card (if any) + rendered body.
    public static string MarkdownToContent(string markdown) =>
        Frontmatter.CardHtml(markdown) + MarkdownToBody(markdown);

    // Standalone single-pane document (no sidebar).
    public static string RenderMarkdown(string markdown, string baseHref)
    {
        var safeBase = WebUtility.HtmlEncode(baseHref);
        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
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
    // libScripts: extra <script src> URLs (e.g. the Shiki bundle), injected only when needed.
    public static string Page(string sidebarHtml, string contentHtml, string baseHref,
        string rootName, string? homeTooltip, IEnumerable<string>? libScripts = null)
    {
        var safeBase = WebUtility.HtmlEncode(baseHref);
        var homeBtn = homeTooltip is null
            ? ""
            : $"<button id=\"homeBtn\" title=\"{WebUtility.HtmlEncode(homeTooltip)}\">⌂</button>";
        var libs = libScripts is null
            ? ""
            : string.Concat(libScripts.Select(u => $"<script src=\"{WebUtility.HtmlEncode(u)}\"></script>"));
        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <base href="{{safeBase}}">
            <style>{{Css}}</style>
            </head>
            <body class="app">
            <nav id="sidebar">
            <div id="sidebar-header"><span class="folder-name">{{WebUtility.HtmlEncode(rootName)}}</span>{{homeBtn}}</div>
            <div id="sidebar-tree">{{sidebarHtml}}</div>
            </nav>
            <main id="content"><article class="markdown-body">{{contentHtml}}</article></main>
            <script>{{ChromeJs}}</script>
            {{libs}}
            </body>
            </html>
            """;
    }
}
