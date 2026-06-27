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

        var filePath = e.Args.FirstOrDefault(a => !a.StartsWith("--"));
        new MainWindow(filePath).Show();
    }
}
