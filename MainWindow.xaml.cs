using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace SimpleMDvwr;

public partial class MainWindow : Window
{
    private const string DocHost = "doc.local";
    private readonly string? _initialFile;
    private string? _currentDir;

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

        if (_initialFile is not null && File.Exists(_initialFile))
            LoadFile(_initialFile);
        else
            ShowPlaceholder();
    }

    private void LoadFile(string path)
    {
        path = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(path)!;

        // Map the document's folder so relative links/images resolve via the <base> href.
        if (_currentDir != dir)
        {
            Web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                DocHost, dir, CoreWebView2HostResourceAccessKind.Allow);
            _currentDir = dir;
        }

        var html = Renderer.RenderMarkdown(File.ReadAllText(path), $"https://{DocHost}/");
        Web.CoreWebView2.NavigateToString(html);
        Title = $"{Path.GetFileName(path)} — SimpleMDvwr";
    }

    private void ShowPlaceholder()
    {
        var html = Renderer.RenderMarkdown(
            "# SimpleMDvwr\n\nOpen a `.md` file to view it — double-click one, or drag it onto this window.",
            "about:blank");
        Web.CoreWebView2.NavigateToString(html);
    }
}
