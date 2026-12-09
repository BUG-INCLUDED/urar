using System.Text;

namespace Urar.Data.Stores;

/// <summary>One block of a Valve text file (appmanifest, libraryfolders). Keys are case-insensitive.</summary>
public sealed class VdfNode
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Get(string key) => Values.GetValueOrDefault(key);
}

/// <summary>A small reader for Valve's text format: "key" "value" pairs and "key" { ... } blocks.</summary>
public static class Vdf
{
    public static VdfNode Parse(string text)
    {
        var position = 0;
        return ParseBlock(text, ref position);
    }

    private static VdfNode ParseBlock(string text, ref int position)
    {
        var node = new VdfNode();
        while (true)
        {
            var key = NextToken(text, ref position, out var keyKind);
            if (key is null || keyKind == Kind.Close)
            {
                return node;
            }

            if (keyKind == Kind.Open)
            {
                continue;
            }

            var after = NextToken(text, ref position, out var kind);
            if (after is null)
            {
                return node;
            }

            if (kind == Kind.Open)
            {
                node.Children.TryAdd(key, ParseBlock(text, ref position));
            }
            else if (kind == Kind.Text)
            {
                node.Values.TryAdd(key, after);
            }
            else if (kind == Kind.Close)
            {
                return node;
            }
        }
    }

    private enum Kind { Text, Open, Close }

    private static string? NextToken(string text, ref int i, out Kind kind)
    {
        kind = Kind.Text;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else
            {
                break;
            }
        }

        if (i >= text.Length)
        {
            return null;
        }

        switch (text[i])
        {
            case '{':
                i++;
                kind = Kind.Open;
                return "{";
            case '}':
                i++;
                kind = Kind.Close;
                return "}";
            case '"':
                i++;
                var sb = new StringBuilder();
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        sb.Append(text[i] switch { 'n' => '\n', 't' => '\t', var other => other });
                    }
                    else
                    {
                        sb.Append(text[i]);
                    }

                    i++;
                }

                i++;
                return sb.ToString();
            default:
                var start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}'))
                {
                    i++;
                }

                return text[start..i];
        }
    }
}
