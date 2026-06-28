using System.IO;
using System.Net;
using System.Text;

namespace SimpleMDvwr;

// Sidebar folder tree, rendered lazily. Only the ancestor chain of the current file is
// expanded inline; every other folder is a collapsed <details data-dir> whose children the
// host fills in on first expand (chrome.js posts "tree:expand:<rel>"). This keeps the initial
// payload small and complete at every level — no depth-first budget starving later siblings.
internal static class Tree
{
    private static readonly StringComparison OIC = StringComparison.OrdinalIgnoreCase;
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "bin", "obj", "node_modules", ".vs", ".idea" };
    private const int MaxPerDir = 5000;   // guard a single pathologically huge folder
    private const string Trunc = "<div class=\"tree-truncated\">… too many entries here — open a subfolder directly</div>";

    public static string Build(string rootDir, string currentFile)
        => RenderChildren(rootDir, rootDir, Path.GetFullPath(currentFile));

    // HTML for the immediate children of `dir`. Folders on the path to `current` are expanded
    // inline (data-loaded); the rest are collapsed and loaded on demand.
    public static string RenderChildren(string dir, string root, string current)
    {
        string[] dirs, files;
        try { dirs = Directory.GetDirectories(dir); files = Directory.GetFiles(dir); }
        catch { return ""; } // unreadable folder -> nothing

        var sb = new StringBuilder();
        var n = 0;
        foreach (var d in Sorted(dirs).Where(Keep))
        {
            if (n++ >= MaxPerDir) { sb.Append(Trunc); return sb.ToString(); }
            var name = WebUtility.HtmlEncode(Path.GetFileName(d));
            var rel = RelHref(root, d);
            if (current.StartsWith(d + Path.DirectorySeparatorChar, OIC))
                sb.Append($"<details open data-dir=\"{rel}\" data-loaded=\"1\"><summary class=\"dir\">{name}</summary>" +
                          $"<div class=\"children\">{RenderChildren(d, root, current)}</div></details>");
            else
                sb.Append($"<details data-dir=\"{rel}\"><summary class=\"dir\">{name}</summary><div class=\"children\"></div></details>");
        }
        foreach (var f in Sorted(files).Where(f => !Path.GetFileName(f).StartsWith('.')))
        {
            if (n++ >= MaxPerDir) { sb.Append(Trunc); break; }
            var name = WebUtility.HtmlEncode(Path.GetFileName(f));
            var cls = string.Equals(f, current, OIC) ? "file current" : "file";
            sb.Append($"<a class=\"{cls}\" href=\"https://tree.local/{RelHref(root, f)}\">{name}</a>");
        }
        return sb.ToString();
    }

    private static IEnumerable<string> Sorted(string[] paths) =>
        paths.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);

    private static bool Keep(string d) =>
        !Skip.Contains(Path.GetFileName(d)) && !Path.GetFileName(d).StartsWith('.');

    // root-relative, '/'-joined, per-segment URL-escaped (matches tree.local hrefs).
    private static string RelHref(string root, string path) =>
        string.Join('/', Path.GetRelativePath(root, path).Replace('\\', '/').Split('/').Select(Uri.EscapeDataString));
}
