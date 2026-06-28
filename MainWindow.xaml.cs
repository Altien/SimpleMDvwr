using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using NLog;

namespace SimpleMDvwr;

public partial class MainWindow : Window
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private const string DocHost = "doc.local";       // current file's folder (relative links/images)
    private const string TreeHost = "tree.local";      // sidebar root (file links)
    private const string AppHost = "appassets.local";  // bundled JS libs (Shiki, mermaid, KaTeX)
    private const string PageHost = "page.local";      // the generated shell page (served from a file)
    private static readonly StringComparison OIC = StringComparison.OrdinalIgnoreCase;

    private readonly string? _initialFile;
    private string? _currentFile;
    private string? _currentDir;
    private string? _rootDir;
    private string? _projectRoot;

    private readonly FileSystemWatcher _watcher = new();      // current file content
    private readonly FileSystemWatcher _treeWatcher = new();  // sidebar tree structure
    private readonly DispatcherTimer _reloadTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private string? _pendingScroll;
    private readonly Settings _settings = Settings.Load();
    private List<Comment> _comments = new();

    public MainWindow(string? filePath)
    {
        _initialFile = filePath;
        InitializeComponent();
        Loaded += OnLoaded;

        // Live reload: editors fire several change events per save, so debounce.
        _reloadTimer.Tick += (_, _) => { _reloadTimer.Stop(); _ = ReloadCurrentAsync(); };
        _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size;
        FileSystemEventHandler bump = (_, _) => Dispatcher.BeginInvoke(() => { _reloadTimer.Stop(); _reloadTimer.Start(); });
        _watcher.Changed += bump;
        _watcher.Created += bump;
        _watcher.Renamed += (_, _) => Dispatcher.BeginInvoke(() => { _reloadTimer.Stop(); _reloadTimer.Start(); });

        // Watch the whole root tree for added/removed/renamed files so the sidebar stays current.
        // ponytail: recursive watch on a big root is a bit chatty during git ops, but it's debounced
        // and only fires on structure changes (not content), so the cost is bounded.
        _treeWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
        _treeWatcher.IncludeSubdirectories = true;
        _treeWatcher.Created += bump;
        _treeWatcher.Deleted += bump;
        _treeWatcher.Renamed += (_, _) => Dispatcher.BeginInvoke(() => { _reloadTimer.Stop(); _reloadTimer.Start(); });
    }

    private string? _watchedRoot;
    private void WatchTree()
    {
        // Arming a recursive watch on a big tree isn't free — only redo it when the root changes.
        if (_rootDir is null || PathEqual(_rootDir, _watchedRoot ?? "")) return;
        try { _treeWatcher.Path = _rootDir; _treeWatcher.EnableRaisingEvents = true; _watchedRoot = _rootDir; }
        catch (Exception ex) { Log.Warn(ex, "Tree watch failed for {0}", _rootDir); }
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

        // Serve the generated shell page from a file (NavigateToString caps at 2 MB; big
        // trees blow past that and crash the renderer with no managed exception).
        _pageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleMDvwr", "page");
        Directory.CreateDirectory(_pageDir);
        Web.CoreWebView2.SetVirtualHostNameToFolderMapping(
            PageHost, _pageDir, CoreWebView2HostResourceAccessKind.Allow);

        Web.CoreWebView2.NavigationStarting += OnNavigationStarting;
        Web.CoreWebView2.WebMessageReceived += OnWebMessage;
        Web.CoreWebView2.NavigationCompleted += OnNavigationCompleted;

        if (_initialFile is not null && File.Exists(_initialFile))
        {
            LoadFile(_initialFile);
            MaybeOfferAssociation();
        }
        else
            ShowPlaceholder();
    }

    // On launch with a file: if we're not the default .md handler, offer to set it
    // (unless the user said don't-ask-again).
    private void MaybeOfferAssociation()
    {
        if (_settings.AssociationPromptDismissed || FileAssociation.IsDefault()) return;
        var r = MessageBox.Show(this,
            "Make SimpleMDvwr the default app for Markdown (.md) files?\n\n" +
            "Yes — choose it as default now\nNo — remind me later\nCancel — don't ask again",
            "SimpleMDvwr", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
            FileAssociation.PromptSetDefault(new WindowInteropHelper(this).Handle);
        else if (r == MessageBoxResult.Cancel)
        {
            _settings.AssociationPromptDismissed = true;
            _settings.Save();
        }
    }

    private void LoadFile(string path)
    {
        path = Path.GetFullPath(path);
        _currentFile = path;
        _comments = Comments.Load(path);
        _currentDir = Path.GetDirectoryName(path)!;
        _projectRoot = FindProjectRoot(_currentDir);

        // First file sets the root to its own folder. Keep an existing root unless the
        // current file falls outside it (e.g. an in-doc link upward).
        if (_rootDir is null || !IsUnder(path, _rootDir))
            _rootDir = _currentDir;

        MapHost(DocHost, _currentDir);
        MapHost(TreeHost, _rootDir);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        WatchTree();
        var tWatch = sw.ElapsedMilliseconds;
        RenderCurrent();
        Title = $"{Path.GetFileName(path)} — SimpleMDvwr";
        Log.Info("Loaded {0} ({1} comment(s)) watch={2}ms render={3}ms", path, _comments.Count, tWatch, sw.ElapsedMilliseconds - tWatch);

        // Watch the now-current file for external edits.
        _reloadTimer.Stop();
        _watcher.EnableRaisingEvents = false;
        _watcher.Path = _currentDir;
        _watcher.Filter = Path.GetFileName(path);
        _watcher.EnableRaisingEvents = true;
    }

    // Re-render the current file in place, preserving the content scroll position.
    private async Task ReloadCurrentAsync()
    {
        if (_currentFile is null || !File.Exists(_currentFile)) return;
        try { _pendingScroll = await Web.CoreWebView2.ExecuteScriptAsync("document.getElementById('content')?.scrollTop"); }
        catch { _pendingScroll = null; }
        try { RenderCurrent(); }
        catch (IOException) { _reloadTimer.Start(); } // file still being written; try again shortly
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_pendingScroll is null) return;
        var scroll = _pendingScroll;
        _pendingScroll = null;
        if (scroll is "null" or "") return;
        try { await Web.CoreWebView2.ExecuteScriptAsync($"{{var c=document.getElementById('content'); if(c) c.scrollTop={scroll};}}"); }
        catch { /* best effort */ }
    }

    private void RenderCurrent()
    {
        try
        {
            var content = ContentBuilder.Build(_currentFile!);
            var tree = Tree.Build(_rootDir!, _currentFile!);
            var showHome = _projectRoot is not null && !PathEqual(_projectRoot, _rootDir!);
            var tooltip = showHome ? $"Reset root to project root: {_projectRoot}" : null;
            var (scripts, styles) = ContentBuilder.AssetUrls(content);
            var commentsJson = JsonSerializer.Serialize(_comments, Comments.Json);
            var html = Renderer.Page(tree, content.Html, $"https://{DocHost}/",
                Path.GetFileName(_rootDir!), tooltip, scripts, styles, _settings.Resolve(), _settings.Theme, commentsJson);
            LoadHtml(html);
        }
        catch (IOException) { throw; }   // let ReloadCurrentAsync retry while the file is mid-write
        catch (Exception ex)
        {
            Log.Error(ex, "Render failed for {0}", _currentFile);
            ShowErrorPage(_currentFile, ex);
        }
    }

    // Load generated HTML by writing it to the page-host folder and navigating to it.
    // Avoids NavigateToString's 2 MB limit; the ?n cache-buster forces a fresh load.
    private string? _pageDir;
    private int _pageSeq;
    private void LoadHtml(string html)
    {
        // Fast path: NavigateToString loads from memory (snappy). It caps at ~2 MB, so only
        // large pages go through the page-host file (slower: disk write + fetch) to avoid the crash.
        if (html.Length <= 1_500_000 || _pageDir is null)
        {
            Web.CoreWebView2.NavigateToString(html);
            return;
        }
        File.WriteAllText(Path.Combine(_pageDir, "page.html"), html);
        Web.CoreWebView2.Navigate($"https://{PageHost}/page.html?n={++_pageSeq}");
    }

    private void ShowErrorPage(string? file, Exception ex)
    {
        var name = WebUtility.HtmlEncode(file ?? "this document");
        var msg = WebUtility.HtmlEncode(ex.Message);
        var html =
            "<!doctype html><meta charset=\"utf-8\"><body style=\"font-family:Segoe UI,system-ui;padding:28px;color:#222\">" +
            "<h2>Couldn't display this file</h2>" +
            $"<p style=\"color:#555\">{name}</p>" +
            $"<pre style=\"white-space:pre-wrap;background:#fbeaea;border:1px solid #e0b4b4;padding:10px;border-radius:6px;color:#a00\">{msg}</pre>" +
            "<p style=\"color:#777;font-size:13px\">Details were written to %LOCALAPPDATA%\\SimpleMDvwr\\logs\\app.log</p></body>";
        try { LoadHtml(html); } catch (Exception ex2) { Log.Error(ex2, "Failed to show error page"); }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        var uri = e.Uri;
        if (string.IsNullOrEmpty(uri) || uri.StartsWith("about:") || uri.StartsWith("data:"))
            return; // our own content load
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u))
            return;
        // Our own shell page and bundled assets — let them load.
        if (u.Host.Equals(PageHost, OIC) || u.Host.Equals(AppHost, OIC))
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
            WatchTree();
            RenderCurrent();
        }
        else if (msg.StartsWith("open:", OIC))
        {
            OpenExternally(msg["open:".Length..]);
        }
        else if (msg == "theme:toggle")
        {
            _settings.Theme = _settings.CycleNext();
            _settings.Save();
            if (_currentFile is not null) RenderCurrent(); else ShowPlaceholder();
        }
        else if (msg.StartsWith("comments:", OIC) && _currentFile is not null)
        {
            try { _comments = JsonSerializer.Deserialize<List<Comment>>(msg["comments:".Length..], Comments.Json) ?? new(); }
            catch { return; }
            Comments.Save(_currentFile, _comments);
        }
        else if (msg.StartsWith("copyone:", OIC) && _currentFile is not null)
        {
            SetClipboard(Comments.Format(_currentFile, _comments, msg["copyone:".Length..]));
        }
        else if (msg.StartsWith("copyall:", OIC) && _currentFile is not null)
        {
            // The viewer passes the ids that actually anchored, so MISSING ones are excluded.
            var ids = msg["copyall:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            SetClipboard(Comments.Format(_currentFile, _comments.Where(c => ids.Contains(c.Id)).ToList()));
        }
        else if (msg == "dictate:start") { _ = StartDictationAsync(); }
        else if (msg == "dictate:stop") { _ = StopDictationAsync(); }
        else if (msg.StartsWith("tree:expand:", OIC) && _rootDir is not null)
        {
            var rel = msg["tree:expand:".Length..];
            var relPath = string.Join(Path.DirectorySeparatorChar.ToString(),
                rel.Split('/').Select(Uri.UnescapeDataString));
            var dir = Path.GetFullPath(Path.Combine(_rootDir, relPath));
            if (IsUnder(dir, _rootDir) && Directory.Exists(dir))
            {
                var childrenHtml = Tree.RenderChildren(dir, _rootDir, _currentFile ?? "");
                _ = RunScriptAsync($"window.__treeChildren({JsonSerializer.Serialize(rel)},{JsonSerializer.Serialize(childrenHtml)})");
            }
        }
    }

    private static void SetClipboard(string text)
    {
        try { Clipboard.SetText(text); } catch { /* clipboard busy/locked */ }
    }

    // ---- voice dictation: Windows on-device speech -> comment textarea ----------
    private Windows.Media.SpeechRecognition.SpeechRecognizer? _speech;

    private async Task StartDictationAsync()
    {
        if (_speech is not null) return;
        try
        {
            Log.Info("Dictation starting");
            var sr = new Windows.Media.SpeechRecognition.SpeechRecognizer();
            await sr.CompileConstraintsAsync();   // no constraints = free-form dictation (on-device)
            sr.ContinuousRecognitionSession.ResultGenerated += (_, e) =>
            {
                var t = e.Result.Text;
                Log.Debug("Dictation result: '{0}'", t);
                if (!string.IsNullOrWhiteSpace(t)) Dispatcher.BeginInvoke(() => PushToWeb("window.__dictation", t));
            };
            sr.ContinuousRecognitionSession.Completed += (s, e) =>
            {
                Log.Info("Dictation session completed: {0}", e.Status);
                Dispatcher.BeginInvoke(() => _ = StopDictationAsync());
            };
            _speech = sr;
            await sr.ContinuousRecognitionSession.StartAsync();
            Log.Info("Dictation listening");
        }
        catch (Exception ex)
        {
            _speech = null;
            Log.Warn(ex, "Dictation start failed (HResult=0x{0:X8})", ex.HResult);
            // SPERR_PRIVACY_POLICY: user hasn't accepted speech privacy. Jump them to the setting.
            if (ex.HResult == unchecked((int)0x80045509) || ex.Message.Contains("privacy", OIC))
            {
                Log.Info("Opening Speech privacy settings");
                OpenExternally("ms-settings:privacy-speech");
                PushToWeb("window.__dictationError", "Turn on Settings ▸ Privacy ▸ Speech ▸ Online speech recognition, then try again.");
            }
            else
                PushToWeb("window.__dictationError", ex.Message);
        }
    }

    private async Task StopDictationAsync()
    {
        var sr = _speech;
        _speech = null;
        if (sr is null) return;
        try { await sr.ContinuousRecognitionSession.StopAsync(); } catch { /* already stopped */ }
        try { sr.Dispose(); } catch { }
        await RunScriptAsync("window.__dictationOff && window.__dictationOff()");
    }

    // Call a JS hook (if present) with one string argument, JSON-escaped.
    private void PushToWeb(string fn, string arg)
    {
        var js = $"{fn} && {fn}({JsonSerializer.Serialize(arg)})";
        _ = RunScriptAsync(js);
    }

    private async Task RunScriptAsync(string js)
    {
        try { await Web.CoreWebView2.ExecuteScriptAsync(js); } catch { /* page navigating */ }
    }

    private void ShowPlaceholder()
    {
        var html = Renderer.RenderMarkdown(
            "# SimpleMDvwr\n\nOpen a `.md` file to view it — double-click one, or drag it onto this window.",
            "about:blank", _settings.Resolve());
        LoadHtml(html);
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
