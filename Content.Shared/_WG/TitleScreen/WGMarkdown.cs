using System.Linq;
using System.Text;
using Robust.Shared.Utility;

namespace Content.Shared._WG.TitleScreen;

/// <summary>
/// Turns GitHub-flavoured Markdown, as pull request descriptions are written, into the game's rich text markup.
/// Covers headings, emphasis, inline and fenced code, links, lists, task boxes, quotes, rules and simple tables;
/// HTML comments and tags are dropped. Anything else shows as plain text.
/// </summary>
public static class WGMarkdown
{
    /// <summary>Colours the markup uses, so the caller can match its skin.</summary>
    public sealed record Palette(string Link, string Code, string Muted);

    public static readonly Palette Default = new("#56d4dc", "#e5c25b", "#9aa3ad");

    /// <summary>The whole description as markup.</summary>
    public static string ToMarkup(string markdown, Palette? palette = null)
    {
        palette ??= Default;
        var output = new StringBuilder();
        var fenced = false;
        var blank = true;
        foreach (var raw in Lines(markdown))
        {
            var line = raw.TrimEnd();
            if (line.TrimStart().StartsWith("```"))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced)
            {
                Append(output, $"[mono][color={palette.Code}]{FormattedMessage.EscapeText(line)}[/color][/mono]");
                blank = false;
                continue;
            }

            line = StripTags(line);
            if (line.Trim().Length == 0)
            {
                if (!blank)
                    output.Append('\n');
                blank = true;
                continue;
            }

            Append(output, Block(line, palette));
            blank = false;
        }

        return output.ToString().TrimEnd('\n');
    }

    /// <summary>
    /// The text under the heading named <paramref name="heading"/> (any level, case and a trailing colon ignored), up to
    /// the next heading of the same or a higher level; null when there is no such section or it is empty.
    /// A bold line on its own ("**How to test**") counts as a heading too.
    /// </summary>
    public static string? Section(string markdown, string heading)
    {
        var lines = Lines(markdown).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            if (HeadingOf(lines[i]) is not { } found || !SameName(found.Text, heading))
                continue;

            var body = new List<string>();
            for (var j = i + 1; j < lines.Count; j++)
            {
                if (HeadingOf(lines[j]) is { } next && next.Level <= found.Level)
                    break;
                body.Add(lines[j]);
            }

            var text = string.Join("\n", body).Trim();
            return StripTags(text).Trim().Length == 0 ? null : text;
        }

        return null;
    }

    /// <summary>The lines of the text with HTML comments removed, however many lines they span.</summary>
    private static IEnumerable<string> Lines(string markdown)
    {
        var text = markdown.Replace("\r\n", "\n").Replace('\r', '\n');
        var clean = new StringBuilder(text.Length);
        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf("<!--", at, StringComparison.Ordinal);
            if (open < 0)
            {
                clean.Append(text, at, text.Length - at);
                break;
            }

            clean.Append(text, at, open - at);
            var close = text.IndexOf("-->", open + 4, StringComparison.Ordinal);
            at = close < 0 ? text.Length : close + 3;
        }

        return clean.ToString().Split('\n');
    }

    private static void Append(StringBuilder output, string line)
    {
        if (output.Length > 0 && output[^1] != '\n')
            output.Append('\n');
        output.Append(line);
    }

    private static string Block(string line, Palette palette)
    {
        if (HeadingOf(line) is { } heading)
            return $"[head={Math.Min(heading.Level, 3)}]{Inline(heading.Text, palette)}[/head]";

        var trimmed = line.TrimStart();
        var indent = new string(' ', (line.Length - trimmed.Length) / 2 * 3);

        if (IsRule(trimmed))
            return $"[color={palette.Muted}]{new string('—', 12)}[/color]";

        if (trimmed.StartsWith('>'))
            return $"{indent}[color={palette.Muted}]| [italic]{Inline(trimmed.TrimStart('>', ' '), palette)}[/italic][/color]";

        if (trimmed.StartsWith('|'))
            return Table(trimmed, palette);

        if (trimmed.Length > 1 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ')
        {
            var item = trimmed[2..];
            var box = "";
            if (item.StartsWith("[ ] ") || item.StartsWith("[x] ") || item.StartsWith("[X] "))
            {
                box = item[1] == ' ' ? "[mono]\\[ ][/mono] " : $"[mono][color={palette.Link}]\\[x][/color][/mono] ";
                item = item[4..];
            }

            return $"{indent}• {box}{Inline(item, palette)}";
        }

        var digits = trimmed.TakeWhile(char.IsDigit).Count();
        if (digits > 0 && digits + 1 < trimmed.Length && trimmed[digits] is '.' or ')' && trimmed[digits + 1] == ' ')
            return $"{indent}{trimmed[..digits]}. {Inline(trimmed[(digits + 2)..], palette)}";

        return Inline(trimmed, palette);
    }

    private static string Table(string row, Palette palette)
    {
        var cells = row.Trim('|').Split('|').Select(cell => cell.Trim()).ToList();
        // The row under the header, "|---|:--:|", only sets alignment.
        if (cells.All(cell => cell.Length > 0 && cell.All(c => c is '-' or ':' or ' ')))
            return $"[color={palette.Muted}]{new string('—', 12)}[/color]";
        return string.Join($" [color={palette.Muted}]|[/color] ", cells.Select(cell => Inline(cell, palette)));
    }

    private static bool IsRule(string trimmed)
    {
        var marks = trimmed.Replace(" ", "");
        return marks.Length >= 3 && (marks.All(c => c == '-') || marks.All(c => c == '*') || marks.All(c => c == '_'));
    }

    private readonly record struct Heading(int Level, string Text);

    private static Heading? HeadingOf(string line)
    {
        var trimmed = line.Trim();
        var level = trimmed.TakeWhile(c => c == '#').Count();
        if (level is > 0 and <= 6 && trimmed.Length > level && trimmed[level] == ' ')
            return new Heading(level, trimmed[level..].Trim().TrimEnd('#').Trim());

        // A paragraph that is nothing but bold text reads as a heading in many templates.
        if (trimmed.Length > 4 && trimmed.StartsWith("**") && trimmed.EndsWith("**") && trimmed.IndexOf("**", 2, StringComparison.Ordinal) == trimmed.Length - 2)
            return new Heading(4, trimmed[2..^2].Trim());

        return null;
    }

    private static bool SameName(string a, string b)
    {
        static string Norm(string s) => s.Trim().TrimEnd(':').Trim();
        return string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The line without HTML tags; a line break tag becomes a space.</summary>
    private static string StripTags(string line)
    {
        var output = new StringBuilder(line.Length);
        var at = 0;
        while (at < line.Length)
        {
            var open = line.IndexOf('<', at);
            if (open < 0)
            {
                output.Append(line, at, line.Length - at);
                break;
            }

            var close = line.IndexOf('>', open + 1);
            // Only a tag-shaped run is dropped: "<" then a letter or "/", so "a < b" survives.
            if (close < 0 || open + 1 >= line.Length || !(char.IsLetter(line[open + 1]) || line[open + 1] == '/'))
            {
                output.Append(line, at, open + 1 - at);
                at = open + 1;
                continue;
            }

            output.Append(line, at, open - at);
            if (line.AsSpan(open, close - open).ToString().StartsWith("<br", StringComparison.OrdinalIgnoreCase))
                output.Append(' ');
            at = close + 1;
        }

        return output.ToString();
    }

    /// <summary>Emphasis, code spans and links in one line, with everything else escaped.</summary>
    private static string Inline(string text, Palette palette)
    {
        var output = new StringBuilder(text.Length + 16);
        var open = new List<string>();

        void Toggle(string tag)
        {
            var index = open.LastIndexOf(tag);
            if (index < 0)
            {
                open.Add(tag);
                output.Append('[').Append(tag).Append(']');
                return;
            }

            // Close down to the tag, then reopen what sat above it, so the markup stays nested.
            for (var k = open.Count - 1; k >= index; k--)
                output.Append("[/").Append(open[k]).Append(']');
            var above = open.GetRange(index + 1, open.Count - index - 1);
            open.RemoveRange(index, open.Count - index);
            foreach (var tag2 in above)
            {
                open.Add(tag2);
                output.Append('[').Append(tag2).Append(']');
            }
        }

        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];

            if (c == '\\' && i + 1 < text.Length && !char.IsLetterOrDigit(text[i + 1]))
            {
                output.Append(FormattedMessage.EscapeText(text[i + 1].ToString()));
                i += 2;
                continue;
            }

            if (c == '`')
            {
                var end = text.IndexOf('`', i + 1);
                if (end > i)
                {
                    output.Append($"[mono][color={palette.Code}]{FormattedMessage.EscapeText(text[(i + 1)..end])}[/color][/mono]");
                    i = end + 1;
                    continue;
                }
            }

            if (c == '!' && i + 1 < text.Length && text[i + 1] == '[' && Link(text, i + 1) is { } image)
            {
                // Pictures can't be shown here; their alt text stands in when there is one.
                output.Append(FormattedMessage.EscapeText(image.Label));
                i = image.End;
                continue;
            }

            if (c == '[' && Link(text, i) is { } link)
            {
                output.Append($"[color={palette.Link}]{Inline(link.Label, palette)}[/color]");
                i = link.End;
                continue;
            }

            if ((c == '*' || c == '_') && i + 1 < text.Length && text[i + 1] == c)
            {
                Toggle("bold");
                i += 2;
                continue;
            }

            if (c == '~' && i + 1 < text.Length && text[i + 1] == '~')
            {
                i += 2;
                continue;
            }

            if (c == '*' || c == '_' && WordEdge(text, i))
            {
                Toggle("italic");
                i++;
                continue;
            }

            output.Append(FormattedMessage.EscapeText(c.ToString()));
            i++;
        }

        for (var k = open.Count - 1; k >= 0; k--)
            output.Append("[/").Append(open[k]).Append(']');

        return output.ToString();
    }

    /// <summary>An underscore only marks emphasis at a word's edge, so snake_case names stay intact.</summary>
    private static bool WordEdge(string text, int i)
    {
        var before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
        var after = i == text.Length - 1 || !char.IsLetterOrDigit(text[i + 1]);
        return before || after;
    }

    private readonly record struct LinkMatch(string Label, int End);

    /// <summary>"[label](target)" starting at <paramref name="start"/>; the target itself isn't shown.</summary>
    private static LinkMatch? Link(string text, int start)
    {
        var close = text.IndexOf(']', start + 1);
        if (close < 0 || close + 1 >= text.Length || text[close + 1] != '(')
            return null;
        var end = text.IndexOf(')', close + 2);
        return end < 0 ? null : new LinkMatch(text[(start + 1)..close], end + 1);
    }
}
