using System.IO;
using System.Reflection;

namespace SimpleMDvwr;

// Reads embedded web assets (css/js) by filename suffix, so we don't depend on the
// exact manifest resource name mangling.
internal static class Assets
{
    private static readonly Assembly Asm = typeof(Assets).Assembly;

    public static string Text(string fileName)
    {
        var name = Asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase));
        if (name is null)
            throw new FileNotFoundException($"Embedded asset not found: {fileName}");
        using var s = Asm.GetManifestResourceStream(name)!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}
