using System.IO;
using System.Windows;
using NLog;

namespace SimpleMDvwr;

public partial class App : Application
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Logging.Init();
        Log.Info("Startup args=[{0}]", string.Join(' ', e.Args));
        DispatcherUnhandledException += (_, ex) => { Log.Fatal(ex.Exception, "Unhandled UI exception"); LogManager.Flush(); };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => { Log.Fatal(ex.ExceptionObject as Exception, "Unhandled exception"); LogManager.Flush(); };

        // File-association management (no window).
        switch (e.Args.FirstOrDefault())
        {
            case "--register": FileAssociation.Register(); FileAssociation.PromptSetDefault(IntPtr.Zero); Shutdown(0); return;
            case "--register-quiet": FileAssociation.Register(); Shutdown(0); return;  // registry only (tests)
            case "--unregister": FileAssociation.Unregister(); Shutdown(0); return;
            case "--selftest-comments": Shutdown(SelfTestComments()); return;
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

    // Self-check for the comment copy formatting (sorting + exact layout).
    private static int SelfTestComments()
    {
        var list = new List<Comment>
        {
            new() { Id = "b", Line = 5, Text = "hello", Body = "note B" },
            new() { Id = "a", Line = 2, Text = "world", Body = "note A" },
        };
        var all = Comments.Format(@"C:\x\doc.md", list);
        var expectedAll = "Comments for file C:\\x\\doc.md\n\n" +
            "Comment on line: 2\nCommented text: world\nCOMMENT: note A\n\n" +
            "Comment on line: 5\nCommented text: hello\nCOMMENT: note B\n\n";
        var one = Comments.Format(@"C:\x\doc.md", list, "b");
        var expectedOne = "Comments for file C:\\x\\doc.md\n\n" +
            "Comment on line: 5\nCommented text: hello\nCOMMENT: note B\n\n";
        if (all != expectedAll || one != expectedOne)
        {
            Console.Error.WriteLine("selftest-comments FAILED\n--- all ---\n" + all + "\n--- one ---\n" + one);
            return 1;
        }
        Console.Error.WriteLine("selftest-comments OK");
        return 0;
    }
}
