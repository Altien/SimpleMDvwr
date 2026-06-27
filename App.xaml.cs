using System.IO;
using System.Windows;

namespace SimpleMDvwr;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // File-association management (no window).
        switch (e.Args.FirstOrDefault())
        {
            case "--register": FileAssociation.Register(); FileAssociation.PromptSetDefault(IntPtr.Zero); Shutdown(0); return;
            case "--register-quiet": FileAssociation.Register(); Shutdown(0); return;  // registry only (tests)
            case "--unregister": FileAssociation.Unregister(); Shutdown(0); return;
        }

        // Headless render mode (testing/debugging): --render-to-html <in.md> <out.html>
        // Renders without showing a window, then exits. Doubles as the slice's self-check.
        if (e.Args.Length >= 3 && e.Args[0] == "--render-to-html")
        {
            var md = File.ReadAllText(e.Args[1]);
            var baseHref = "file:///" + Path.GetDirectoryName(Path.GetFullPath(e.Args[1]))!.Replace('\\', '/') + "/";
            File.WriteAllText(e.Args[2], Renderer.RenderMarkdown(md, baseHref));
            Shutdown(0);
            return;
        }

        // Headless two-pane render of any file: --render-page <in> <out.html> [rootDir].
        if (e.Args.Length >= 3 && e.Args[0] == "--render-page")
        {
            var file = Path.GetFullPath(e.Args[1]);
            var root = e.Args.Length >= 4 ? Path.GetFullPath(e.Args[3]) : Path.GetDirectoryName(file)!;
            var content = ContentBuilder.Build(file);
            var tree = Tree.Build(root, file);
            var (scripts, styles) = ContentBuilder.AssetUrls(content);
            File.WriteAllText(e.Args[2],
                Renderer.Page(tree, content.Html, "https://doc.local/", Path.GetFileName(root), null, scripts, styles));
            Shutdown(0);
            return;
        }

        var filePath = e.Args.FirstOrDefault(a => !a.StartsWith("--"));
        new MainWindow(filePath).Show();
    }
}
