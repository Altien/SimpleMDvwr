using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SimpleMDvwr;

// One margin note: the source line it anchors to, the highlighted text, and the user's note.
internal sealed class Comment
{
    public string Id { get; set; } = "";
    public int Line { get; set; }
    public string Text { get; set; } = "";   // the highlighted document text
    public string Body { get; set; } = "";   // the user's comment
}

// Comments live outside the user's file: %LOCALAPPDATA%\SimpleMDvwr\comments\<hash>.json,
// keyed by the document's full path. The doc is never modified.
internal static class Comments
{
    public static readonly JsonSerializerOptions Json =
        new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SimpleMDvwr", "comments");

    private static string FileFor(string docPath)
    {
        var full = Path.GetFullPath(docPath).ToLowerInvariant();
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(full)));
        return Path.Combine(Dir, hash + ".json");
    }

    public static List<Comment> Load(string docPath)
    {
        try
        {
            var f = FileFor(docPath);
            if (File.Exists(f))
                return JsonSerializer.Deserialize<List<Comment>>(File.ReadAllText(f), Json) ?? new();
        }
        catch { /* corrupt/unreadable -> none */ }
        return new();
    }

    public static void Save(string docPath, List<Comment> comments)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FileFor(docPath), JsonSerializer.Serialize(comments, Json));
        }
        catch { /* best effort */ }
    }

    // The copy payload. onlyId null => every comment, sorted by line.
    public static string Format(string docPath, List<Comment> comments, string? onlyId = null)
    {
        var sb = new StringBuilder();
        sb.Append($"Comments for file {Path.GetFullPath(docPath)}\n\n");
        foreach (var c in comments.Where(c => onlyId is null || c.Id == onlyId).OrderBy(c => c.Line))
            sb.Append($"Comment on line: {c.Line}\nCommented text: {c.Text}\nCOMMENT: {c.Body}\n\n");
        return sb.ToString();
    }
}
