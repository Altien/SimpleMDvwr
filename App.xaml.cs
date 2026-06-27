using System.IO;
using System.Windows;

namespace SimpleMDvwr;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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

        // Headless two-pane render: --render-page <in.md> <out.html>. Root = file's folder.
        if (e.Args.Length >= 3 && e.Args[0] == "--render-page")
        {
            var file = Path.GetFullPath(e.Args[1]);
            var root = e.Args.Length >= 4 ? Path.GetFullPath(e.Args[3]) : Path.GetDirectoryName(file)!;
            var body = Renderer.MarkdownToContent(File.ReadAllText(file));
            var tree = Tree.Build(root, file);
            File.WriteAllText(e.Args[2],
                Renderer.Page(tree, body, "https://doc.local/", Path.GetFileName(root), null));
            Shutdown(0);
            return;
        }

        var filePath = e.Args.FirstOrDefault(a => !a.StartsWith("--"));
        new MainWindow(filePath).Show();
    }
}
