using System.IO;
using System.Net;
using System.Text;

namespace SimpleMDvwr;

// Builds the sidebar folder tree as HTML. Folders are native <details> (collapse with
// no JS); the ancestor chain of the current file is open. File links point at the
// "tree.local" virtual host so the host window can map them back to real paths.
// ponytail: eager full recursion under the root. Root defaults to the file's own folder
// (small); a big repo via Home renders the whole tree each navigation. Make it lazy
// (expand-on-demand via host messaging) only if large repos make it sluggish.
internal static class Tree
{
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "bin", "obj", "node_modules", ".vs", ".idea" };

    // Cap total nodes so a huge corpus can't produce a multi-MB sidebar (which also bogs the DOM).
    private const int MaxNodes = 8000;

    public static string Build(string rootDir, string currentFile)
    {
        var sb = new StringBuilder();
        var budget = MaxNodes;
        RenderDir(sb, rootDir, rootDir, Path.GetFullPath(currentFile), ref budget);
        if (budget <= 0)
            sb.Append("<div class=\"tree-truncated\">… too many files to list — open a subfolder directly</div>");
        return sb.ToString();
    }

    private static void RenderDir(StringBuilder sb, string dir, string root, string current, ref int budget)
    {
        if (budget <= 0) return;
        string[] dirs, files;
        try
        {
            dirs = Directory.GetDirectories(dir);
            files = Directory.GetFiles(dir);
        }
        catch { return; } // unreadable folder -> skip silently

        foreach (var d in dirs
                     .Where(d => !Skip.Contains(Path.GetFileName(d)) && !Path.GetFileName(d).StartsWith('.'))
                     .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            if (budget-- <= 0) return;
            var name = WebUtility.HtmlEncode(Path.GetFileName(d));
            var open = current.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                ? " open" : "";
            sb.Append($"<details{open}><summary class=\"dir\">{name}</summary><div class=\"children\">");
            RenderDir(sb, d, root, current, ref budget);
            sb.Append("</div></details>");
        }

        foreach (var f in files
                     .Where(f => !Path.GetFileName(f).StartsWith('.'))
                     .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            if (budget-- <= 0) return;
            var name = WebUtility.HtmlEncode(Path.GetFileName(f));
            var rel = Path.GetRelativePath(root, f).Replace('\\', '/');
            var href = "https://tree.local/" + string.Join('/', rel.Split('/').Select(Uri.EscapeDataString));
            var cls = string.Equals(f, current, StringComparison.OrdinalIgnoreCase) ? "file current" : "file";
            sb.Append($"<a class=\"{cls}\" href=\"{href}\">{name}</a>");
        }
    }
}
