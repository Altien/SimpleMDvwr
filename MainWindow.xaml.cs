using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace SimpleMDvwr;

public partial class MainWindow : Window
{
    private const string DocHost = "doc.local";       // current file's folder (relative links/images)
    private const string TreeHost = "tree.local";      // sidebar root (file links)
    private const string AppHost = "appassets.local";  // bundled JS libs (Shiki, ...)
    private static readonly string ShikiUrl = $"https://{AppHost}/shiki.js";
    private static readonly StringComparison OIC = StringComparison.OrdinalIgnoreCase;

    private readonly string? _initialFile;
    private string? _currentFile;
    private string? _currentDir;
    private string? _rootDir;
    private string? _projectRoot;

    public MainWindow(string? filePath)
    {
        _initialFile = filePath;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SimpleMDvwr", "WebView2");
        Directory.CreateDirectory(userData);
        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
        await Web.EnsureCoreWebView2Async(env);

        // Serve bundled JS libs (read-only) from the app's web/lib folder.
        Web.CoreWebView2.SetVirtualHostNameToFolderMapping(
            AppHost, Path.Combine(AppContext.BaseDirectory, "web", "lib"),
            CoreWebView2HostResourceAccessKind.Allow);

        Web.CoreWebView2.NavigationStarting += OnNavigationStarting;
        Web.CoreWebView2.WebMessageReceived += OnWebMessage;

        if (_initialFile is not null && File.Exists(_initialFile))
            LoadFile(_initialFile);
        else
            ShowPlaceholder();
    }

    private void LoadFile(string path)
    {
        path = Path.GetFullPath(path);
        _currentFile = path;
        _currentDir = Path.GetDirectoryName(path)!;
        _projectRoot = FindProjectRoot(_currentDir);

        // First file sets the root to its own folder. Keep an existing root unless the
        // current file falls outside it (e.g. an in-doc link upward).
        if (_rootDir is null || !IsUnder(path, _rootDir))
            _rootDir = _currentDir;

        MapHost(DocHost, _currentDir);
        MapHost(TreeHost, _rootDir);
        RenderCurrent();
        Title = $"{Path.GetFileName(path)} — SimpleMDvwr";
    }

    private void RenderCurrent()
    {
        var content = ContentBuilder.Build(_currentFile!);
        var tree = Tree.Build(_rootDir!, _currentFile!);
        var showHome = _projectRoot is not null && !PathEqual(_projectRoot, _rootDir!);
        var tooltip = showHome ? $"Reset root to project root: {_projectRoot}" : null;
        var scripts = content.NeedsShiki ? new[] { ShikiUrl } : null;
        var html = Renderer.Page(tree, content.Html, $"https://{DocHost}/",
            Path.GetFileName(_rootDir!), tooltip, scripts);
        Web.CoreWebView2.NavigateToString(html);
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        var uri = e.Uri;
        if (string.IsNullOrEmpty(uri) || uri.StartsWith("about:") || uri.StartsWith("data:"))
            return; // our own NavigateToString content load
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u))
            return;

        // Local click into one of our virtual hosts (sidebar or in-doc link).
        string? baseDir = u.Host.Equals(TreeHost, OIC) ? _rootDir
                        : u.Host.Equals(DocHost, OIC) ? _currentDir
                        : null;
        if (baseDir is not null)
        {
            e.Cancel = true;
            var rel = Uri.UnescapeDataString(u.AbsolutePath).TrimStart('/');
            var local = Path.GetFullPath(Path.Combine(baseDir, rel));
            if (Directory.Exists(local)) return;     // folders handled by <details>
            if (File.Exists(local))
                Dispatcher.BeginInvoke(() => LoadFile(local)); // all types render in-app
            return;
        }

        // External link -> system browser.
        if (u.Scheme is "http" or "https" or "mailto")
        {
            e.Cancel = true;
            OpenExternally(uri);
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var msg = e.TryGetWebMessageAsString();
        if (msg is null) return;

        if (msg == "home" && _projectRoot is not null)
        {
            _rootDir = _projectRoot;
            MapHost(TreeHost, _rootDir);
            RenderCurrent();
        }
        else if (msg.StartsWith("open:", OIC))
        {
            OpenExternally(msg["open:".Length..]);
        }
    }

    private void ShowPlaceholder()
    {
        var html = Renderer.RenderMarkdown(
            "# SimpleMDvwr\n\nOpen a `.md` file to view it — double-click one, or drag it onto this window.",
            "about:blank");
        Web.CoreWebView2.NavigateToString(html);
    }

    private void MapHost(string host, string dir)
    {
        try { Web.CoreWebView2.ClearVirtualHostNameToFolderMapping(host); } catch { /* not mapped yet */ }
        Web.CoreWebView2.SetVirtualHostNameToFolderMapping(host, dir, CoreWebView2HostResourceAccessKind.Allow);
    }

    private static void OpenExternally(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch { /* nothing sensible to do if the shell can't open it */ }
    }

    private static string? FindProjectRoot(string startDir)
    {
        for (var d = new DirectoryInfo(startDir); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, ".git")) ||
                File.Exists(Path.Combine(d.FullName, ".git")))   // .git file = worktree/submodule
                return d.FullName;
        return null;
    }

    private static bool IsUnder(string path, string dir) =>
        path.StartsWith(dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, OIC);

    private static bool PathEqual(string a, string b) =>
        string.Equals(a.TrimEnd(Path.DirectorySeparatorChar), b.TrimEnd(Path.DirectorySeparatorChar), OIC);
}
