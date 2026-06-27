using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.Serialization;

namespace SimpleMDvwr;

// Renders YAML frontmatter as a generic metadata card. Generic (any frontmatter) but
// tuned for skill files: name/title becomes the heading, lists become chips, nested maps
// get one styled level, anything deeper is shown as compact JSON-ish text.
internal static partial class Frontmatter
{
    private static readonly StringComparison OIC = StringComparison.OrdinalIgnoreCase;

    [GeneratedRegex(@"\A---[ \t]*\r?\n(.*?)\r?\n(?:---|\.\.\.)[ \t]*(?:\r?\n|\z)",
        RegexOptions.Singleline)]
    private static partial Regex FmBlock();

    public static string CardHtml(string markdown)
    {
        var m = FmBlock().Match(markdown);
        if (!m.Success) return "";

        object? root;
        try { root = new DeserializerBuilder().Build().Deserialize<object>(m.Groups[1].Value); }
        catch { return ""; } // malformed frontmatter -> no card; body still renders

        if (root is null) return "";
        if (root is not IDictionary<object, object> map)
            return $"<div class=\"fm-card\">{Compact(root)}</div>";

        var titleKey = map.Keys.FirstOrDefault(k => string.Equals(k?.ToString(), "title", OIC))
                    ?? map.Keys.FirstOrDefault(k => string.Equals(k?.ToString(), "name", OIC));

        var sb = new StringBuilder("<div class=\"fm-card\">");
        if (titleKey is not null && IsScalar(map[titleKey]))
            sb.Append($"<div class=\"fm-title\">{Scalar(map[titleKey])}</div>");

        sb.Append("<div class=\"fm-rows\">");
        foreach (var kv in map)
        {
            if (Equals(kv.Key, titleKey)) continue;
            sb.Append($"<span class=\"fm-key\">{Scalar(kv.Key)}</span>");
            sb.Append($"<span class=\"fm-val\">{ValueHtml(kv.Value)}</span>");
        }
        sb.Append("</div></div>");
        return sb.ToString();
    }

    private static string ValueHtml(object? v)
    {
        if (IsScalar(v)) return Scalar(v);

        if (v is IList<object> list)
            return list.All(IsScalar) ? Chips(list) : Compact(v);

        if (v is IDictionary<object, object> map)
        {
            var sb = new StringBuilder("<div class=\"fm-sub\">");
            foreach (var kv in map)
            {
                string val = IsScalar(kv.Value) ? Scalar(kv.Value)
                    : (kv.Value is IList<object> l && l.All(IsScalar)) ? Chips(l)
                    : Compact(kv.Value);
                sb.Append($"<div class=\"fm-subrow\"><span class=\"fm-subkey\">{Scalar(kv.Key)}</span><span>{val}</span></div>");
            }
            sb.Append("</div>");
            return sb.ToString();
        }
        return Compact(v);
    }

    private static bool IsScalar(object? v) =>
        v is null || (v is not IDictionary<object, object> && v is not IList<object>);

    private static string Scalar(object? v) => WebUtility.HtmlEncode(v?.ToString() ?? "");

    private static string Chips(IEnumerable<object> items) =>
        string.Join("", items.Select(i => $"<span class=\"fm-chip\">{Scalar(i)}</span>"));

    private static string Compact(object? v)
    {
        var ser = new SerializerBuilder().JsonCompatible().Build();
        return $"<code class=\"fm-compact\">{WebUtility.HtmlEncode(ser.Serialize(v).Trim())}</code>";
    }
}
