using System.Net;
using Markdig;

namespace SimpleMDvwr;

// Markdown -> full HTML document. The shell inlines the markdown CSS and sets a <base>
// so relative links/images resolve against the document's folder (served via a WebView2
// virtual host by the host window).
internal static class Renderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()   // GFM: tables, task lists, autolinks, footnotes, ...
        .UseYamlFrontMatter()      // keep frontmatter out of the rendered body (card comes later)
        .Build();

    private static readonly string Css = Assets.Text("markdown.css");

    public static string RenderMarkdown(string markdown, string baseHref)
    {
        var body = Markdown.ToHtml(markdown, Pipeline);
        return Shell(body, baseHref);
    }

    public static string Shell(string bodyHtml, string baseHref)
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
            {{bodyHtml}}
            </article>
            </body>
            </html>
            """;
    }
}
