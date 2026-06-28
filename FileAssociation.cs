using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SimpleMDvwr;

// Per-user file association (no admin). Registers a ProgID + "Open with" entry under
// HKCU\Software\Classes for .md/.markdown, then lets the user confirm the default via the
// Windows "Open with" dialog. We never forge the UserChoice hash, so it survives updates.
// ponytail: registers the currently-running exe path; an installer copying to
// %LOCALAPPDATA%\SimpleMDvwr is the upgrade path if you want a stable location.
internal static class FileAssociation
{
    private const string ProgId = "SimpleMDvwr.Document";
    private static readonly string[] Exts = { ".md", ".markdown" };

    private static string ExePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SimpleMDvwr.exe");

    public static void Register()
    {
        using (var pk = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
        {
            pk.SetValue("", "Markdown Document");
            using (var ic = pk.CreateSubKey("DefaultIcon")) ic.SetValue("", $"\"{ExePath}\",0");
            using (var cmd = pk.CreateSubKey(@"shell\open\command")) cmd.SetValue("", $"\"{ExePath}\" \"%1\"");
        }
        foreach (var ext in Exts)
            using (var ek = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids"))
                ek.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);

        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Unregister()
    {
        foreach (var ext in Exts)
        {
            using var ek = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids", writable: true);
            ek?.DeleteValue(ProgId, throwOnMissingValue: false);
        }
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", throwOnMissingSubKey: false);
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
    }

    // Are we the current default handler for .md?
    public static bool IsDefault()
    {
        try
        {
            // The default handler lives under Explorer\FileExts, not Software\Classes.
            // Classic scheme: UserChoice has a "ProgId" value. Newer Win11 builds use
            // UserChoiceLatest with a "ProgId" subkey holding a "ProgId" value.
            const string baseKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.md";
            using (var uc = Registry.CurrentUser.OpenSubKey($@"{baseKey}\UserChoice"))
                if (uc?.GetValue("ProgId") as string == ProgId) return true;
            using (var ucl = Registry.CurrentUser.OpenSubKey($@"{baseKey}\UserChoiceLatest\ProgId"))
                if (ucl?.GetValue("ProgId") as string == ProgId) return true;
            return false;
        }
        catch { return false; }
    }

    // Show the Windows "How do you want to open .md files?" dialog so the user can pick us
    // as default. Uses a sample file so it works even with no document open.
    public static void PromptSetDefault(IntPtr hwnd)
    {
        Register();
        var info = new OPENASINFO
        {
            pcszFile = SampleFile(),
            pcszClass = null,
            oaifInFlags = OAIF.ALLOW_REGISTRATION | OAIF.REGISTER_EXT,
        };
        try { SHOpenWithDialog(hwnd, ref info); }
        catch { /* user cancelled the dialog */ }
    }

    private static string SampleFile()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleMDvwr");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "sample.md");
        if (!File.Exists(path)) File.WriteAllText(path, "# SimpleMDvwr\n\nSample markdown file.\n");
        return path;
    }

    private const int SHCNE_ASSOCCHANGED = 0x08000000;

    [Flags]
    private enum OAIF
    {
        ALLOW_REGISTRATION = 0x01,
        REGISTER_EXT = 0x02,
        EXEC = 0x04,
        HIDE_REGISTRATION = 0x20,
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENASINFO
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string pcszFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pcszClass;
        public OAIF oaifInFlags;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHOpenWithDialog(IntPtr hwnd, ref OPENASINFO oainfo);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
