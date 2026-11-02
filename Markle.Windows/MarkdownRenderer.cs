using System.Collections.Concurrent;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace Markle.Windows;

internal sealed record TocEntry(string Title, int Level, int Position)
{
    public override string ToString() => Title;
}

internal static partial class MarkdownRenderer
{
    private static readonly Color BodyColor = Color.FromArgb(230, 237, 243);
    private static readonly Color MutedColor = Color.FromArgb(139, 148, 158);
    private static readonly Color HeadingColor = Color.FromArgb(121, 192, 255);
    private static readonly Color AccentColor = Color.FromArgb(126, 231, 135);
    private static readonly Color CodeColor = Color.FromArgb(201, 209, 217);
    private static readonly Color CodeBack = Color.FromArgb(22, 27, 34);
    private static readonly Color LinkColor = Color.FromArgb(121, 192, 255);
    private static readonly Color BorderColor = Color.FromArgb(48, 54, 61);

    // Font cache to prevent GDI resource exhaustion and eliminate GC allocation on every render
    private static readonly ConcurrentDictionary<(string FontFamily, int SizeKey, FontStyle Style), Font> FontCache = new();

    private static Font GetCachedFont(string fontFamily, float size, FontStyle style)
    {
        var sizeKey = (int)Math.Round(size * 10);
        return FontCache.GetOrAdd((fontFamily, sizeKey, style), static key =>
            new Font(key.FontFamily, key.SizeKey / 10f, key.Style, GraphicsUnit.Point));
    }

    [GeneratedRegex(@"(\*\*.+?\*\*|~~.+?~~|`[^`]+`|\*[^*]+\*|\[[^\]]+\]\([^)]+\))", RegexOptions.Compiled)]
    private static partial Regex GetInlinePattern();

    [GeneratedRegex(@"\b(class|struct|interface|enum|public|private|protected|internal|static|void|int|string|bool|var|let|const|function|return|if|else|for|foreach|while|using|namespace|new|true|false|null|async|await|def|import|from|print|try|catch|throw)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex GetKeywordPattern();

    [GeneratedRegex(@"(""[^""]*""|'[^']*')", RegexOptions.Compiled)]
    private static partial Regex GetStringPattern();

    [GeneratedRegex(@"(//.*$|#.*$)", RegexOptions.Compiled)]
    private static partial Regex GetCommentPattern();

    [GeneratedRegex(@"^(#{1,3})\s+(.+?)\s*#*\s*$", RegexOptions.Compiled)]
    private static partial Regex GetHeadingPattern();

    [GeneratedRegex(@"^(---+|\*\*\*+|___+)$", RegexOptions.Compiled)]
    private static partial Regex GetDividerPattern();

    [GeneratedRegex(@"^\s*([-+*])\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex GetBulletPattern();

    [GeneratedRegex(@"^\s*(\d+[.)])\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex GetNumberedPattern();

    [GeneratedRegex(@"^\[(?<label>[^\]]+)\]\((?<url>[^)]+)\)$", RegexOptions.Compiled)]
    private static partial Regex GetLinkPattern();

    [GeneratedRegex(@"(`[^`]+`|\*\*.+?\*\*|\*.+?\*|~~.+?~~|\[(?<label>[^\]]+)\]\([^)]+\))", RegexOptions.Compiled)]
    private static partial Regex GetCellInlinePattern();

    public static List<TocEntry> Render(string markdown, RichTextBox box)
    {
        box.SuspendLayout();
        box.Clear();
        box.BackColor = Color.FromArgb(13, 17, 23);

        var toc = new List<TocEntry>();
        var lines = SplitLines(markdown);
        var inCode = false;
        var codeLanguage = "";

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex];
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                if (!inCode) codeLanguage = line.Trim().TrimStart('`').Trim();
                inCode = !inCode;
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            if (inCode)
            {
                AppendCodeLine(box, line, codeLanguage);
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            var heading = GetHeadingPattern().Match(line);
            if (heading.Success)
            {
                var level = heading.Groups[1].Length;
                var title = heading.Groups[2].Value;
                toc.Add(new TocEntry(title, level, box.TextLength));
                var size = level switch { 1 => 22f, 2 => 17f, _ => 13.5f };
                AppendInline(box, title, HeadingColor, FontStyle.Bold, size);
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            if (GetDividerPattern().IsMatch(line.Trim()))
            {
                Append(box, "────────────────────────────────────────\n", BorderColor, FontStyle.Regular, 9f);
                continue;
            }

            if (trimmed.StartsWith('>'))
            {
                AppendInline(box, "│  " + trimmed.TrimStart('>').TrimStart(), MutedColor, FontStyle.Italic, box.Font.Size);
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            var bullet = GetBulletPattern().Match(line);
            if (bullet.Success)
            {
                Append(box, "  •  ", AccentColor, FontStyle.Bold, box.Font.Size);
                AppendInline(box, bullet.Groups[2].Value, BodyColor, FontStyle.Regular, box.Font.Size);
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            var numbered = GetNumberedPattern().Match(line);
            if (numbered.Success)
            {
                Append(box, "  " + numbered.Groups[1].Value + "  ", AccentColor, FontStyle.Bold, box.Font.Size);
                AppendInline(box, numbered.Groups[2].Value, BodyColor, FontStyle.Regular, box.Font.Size);
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            // Robust Markdown Table parsing
            if (TryRenderTable(lines, lineIndex, box, out var consumedLines))
            {
                lineIndex += consumedLines - 1;
                continue;
            }

            if (trimmed.StartsWith('|') || trimmed.StartsWith('｜'))
            {
                AppendInline(box, line, CodeColor, FontStyle.Regular, 9.5f);
                Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
                continue;
            }

            AppendInline(box, line, BodyColor, FontStyle.Regular, box.Font.Size);
            Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);
        }

        box.Select(0, 0);
        box.ResumeLayout();
        return toc;
    }

    private static string[] SplitLines(string text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var list = new List<string>();
        var span = text.AsSpan();
        while (!span.IsEmpty)
        {
            var idx = span.IndexOfAny('\r', '\n');
            if (idx < 0)
            {
                list.Add(span.ToString());
                break;
            }

            list.Add(span[..idx].ToString());
            if (span[idx] == '\r' && idx + 1 < span.Length && span[idx + 1] == '\n')
                span = span[(idx + 2)..];
            else
                span = span[(idx + 1)..];
        }
        return list.ToArray();
    }

    private enum TableAlignment { Left, Center, Right }

    private static bool IsSeparatorCell(string cell)
    {
        var trimmed = cell.Trim();
        if (trimmed.Length == 0) return false;
        var hasHyphen = false;
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (c is '-' or '―' or 'ー' or '—' or '─')
            {
                hasHyphen = true;
            }
            else if (c is not ':')
            {
                return false;
            }
        }
        return hasHyphen;
    }

    private static bool TryRenderTable(string[] lines, int startLine, RichTextBox box, out int consumedLines)
    {
        consumedLines = 0;
        if (startLine + 1 >= lines.Length) return false;

        // Try splitting header and separator rows
        if (!TrySplitTableCells(lines[startLine], out var headers) ||
            !TrySplitTableCells(lines[startLine + 1], out var separators))
            return false;

        // Check if second row is a valid separator row
        if (headers.Count == 0 || separators.Count == 0) return false;
        if (!separators.All(IsSeparatorCell)) return false;

        // Determine column count
        var columnCount = Math.Max(headers.Count, separators.Count);
        while (headers.Count < columnCount) headers.Add("");
        while (separators.Count < columnCount) separators.Add("---");

        var alignments = separators.Select(cell =>
        {
            var trimmed = cell.Trim();
            var left = trimmed.StartsWith(':');
            var right = trimmed.EndsWith(':');
            return left && right ? TableAlignment.Center : right ? TableAlignment.Right : TableAlignment.Left;
        }).ToArray();

        var rows = new List<IReadOnlyList<string>>();
        var nextLine = startLine + 2;
        while (nextLine < lines.Length && !string.IsNullOrWhiteSpace(lines[nextLine]) &&
               TrySplitTableCells(lines[nextLine], out var cells))
        {
            if (cells.Count > columnCount) cells = cells.Take(columnCount).ToList();
            while (cells.Count < columnCount) cells.Add("");
            rows.Add(cells);
            nextLine++;
        }

        var rtfTable = BuildTableRtf(headers, rows, alignments);
        box.Select(box.TextLength, 0);
        box.SelectedRtf = rtfTable;
        box.Select(box.TextLength, 0);
        Append(box, "\n", BodyColor, FontStyle.Regular, box.Font.Size);

        consumedLines = nextLine - startLine;
        return true;
    }

    private static bool TrySplitTableCells(string line, out List<string> cells)
    {
        cells = [];
        var trimmed = line.Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;

        // Line must contain at least one pipe (half-width or full-width)
        if (!trimmed.Contains('|') && !trimmed.Contains('｜')) return false;

        // Normalize full-width pipes to standard pipes
        var normalized = trimmed.Replace('｜', '|');

        // Remove leading and trailing pipes if present
        var span = normalized.AsSpan();
        if (span.StartsWith("|")) span = span[1..];
        if (span.EndsWith("|") && (span.Length == 1 || span[^2] != '\\')) span = span[..^1];

        var cell = new StringBuilder();
        var inCode = false;
        for (var index = 0; index < span.Length; index++)
        {
            var character = span[index];
            if (character == '`')
            {
                inCode = !inCode;
                cell.Append(character);
                continue;
            }
            if (character == '|' && !inCode)
            {
                if (index > 0 && span[index - 1] == '\\')
                {
                    if (cell.Length > 0) cell.Length--;
                    cell.Append('|');
                }
                else
                {
                    cells.Add(cell.ToString().Trim());
                    cell.Clear();
                }
                continue;
            }
            cell.Append(character);
        }
        cells.Add(cell.ToString().Trim());
        return cells.Count >= 2 || (cells.Count == 1 && (trimmed.StartsWith('|') || trimmed.StartsWith('｜') || trimmed.EndsWith('|') || trimmed.EndsWith('｜')));
    }

    private static string StripMarkdownSyntax(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var val = GetCellInlinePattern().Replace(text, m =>
        {
            var s = m.Value;
            if (s.StartsWith('`') && s.EndsWith('`')) return s[1..^1];
            if (s.StartsWith("**", StringComparison.Ordinal) && s.EndsWith("**", StringComparison.Ordinal)) return s[2..^2];
            if (s.StartsWith('*') && s.EndsWith('*')) return s[1..^1];
            if (s.StartsWith("~~", StringComparison.Ordinal) && s.EndsWith("~~", StringComparison.Ordinal)) return s[2..^2];
            var lm = GetLinkPattern().Match(s);
            if (lm.Success) return lm.Groups["label"].Value;
            return s;
        });
        return val.Replace('\t', ' ');
    }

    private static int DisplayWidth(string value)
    {
        var width = 0;
        for (var index = 0; index < value.Length; index++)
        {
            var codePoint = (int)value[index];
            if (char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                codePoint = char.ConvertToUtf32(value[index], value[++index]);

            width += codePoint is >= 0x1100 and <= 0x11FF or
                >= 0x2E80 and <= 0xA4CF or
                >= 0xAC00 and <= 0xD7A3 or
                >= 0xF900 and <= 0xFAFF or
                >= 0xFE10 and <= 0xFE6F or
                >= 0xFF01 and <= 0xFF60 or
                >= 0xFFE0 and <= 0xFFE6 or
                >= 0x1F300 and <= 0x1FAFF ? 2 : 1;
        }
        return width;
    }

    private static string EscapeRtf(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\') sb.Append(@"\\");
            else if (c == '{') sb.Append(@"\{");
            else if (c == '}') sb.Append(@"\}");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string FormatCellContent(string raw, bool isHeader)
    {
        var trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed)) return "";

        var baseColorCmd = isHeader ? @"\cf2" : @"\cf1";
        var sb = new StringBuilder();
        var cursor = 0;
        foreach (Match m in GetCellInlinePattern().Matches(trimmed))
        {
            if (m.Index > cursor)
                sb.Append(EscapeRtf(trimmed[cursor..m.Index]));

            var val = m.Value;
            if (val.StartsWith('`') && val.EndsWith('`'))
            {
                var codeText = val[1..^1];
                sb.Append(@"\f1\cf6 ").Append(EscapeRtf(codeText)).Append(@"\f0").Append(baseColorCmd).Append(' ');
            }
            else if (val.StartsWith("**", StringComparison.Ordinal) && val.EndsWith("**", StringComparison.Ordinal))
            {
                var boldText = val[2..^2];
                sb.Append(@"\b ").Append(EscapeRtf(boldText)).Append(@"\b0 ");
            }
            else if (val.StartsWith('*') && val.EndsWith('*'))
            {
                var italicText = val[1..^1];
                sb.Append(@"\i ").Append(EscapeRtf(italicText)).Append(@"\i0 ");
            }
            else if (val.StartsWith("~~", StringComparison.Ordinal) && val.EndsWith("~~", StringComparison.Ordinal))
            {
                var strikeText = val[2..^2];
                sb.Append(@"\strike\cf8 ").Append(EscapeRtf(strikeText)).Append(@"\strike0").Append(baseColorCmd).Append(' ');
            }
            else
            {
                var linkMatch = GetLinkPattern().Match(val);
                if (linkMatch.Success)
                {
                    var label = linkMatch.Groups["label"].Value;
                    sb.Append(@"\cf7\ul ").Append(EscapeRtf(label)).Append(@"\ul0").Append(baseColorCmd).Append(' ');
                }
                else
                {
                    sb.Append(EscapeRtf(val));
                }
            }
            cursor = m.Index + m.Length;
        }

        if (cursor < trimmed.Length)
            sb.Append(EscapeRtf(trimmed[cursor..]));

        return sb.ToString();
    }

    private static string BuildTableRtf(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        IReadOnlyList<TableAlignment> alignments)
    {
        var columnCount = headers.Count;
        var widths = new int[columnCount];
        for (var c = 0; c < columnCount; c++)
        {
            widths[c] = Math.Max(4, DisplayWidth(StripMarkdownSyntax(headers[c])));
            foreach (var r in rows)
            {
                if (c < r.Count)
                    widths[c] = Math.Max(widths[c], DisplayWidth(StripMarkdownSyntax(r[c])));
            }
        }

        // Calculate twip column boundaries (cellx)
        // 1 pt = 20 twips; ~165 twips per character display width
        // Min 1500 twips (~100 px), max 5500 twips (~366 px)
        var cellx = new int[columnCount];
        var running = 100; // left margin twips
        for (var c = 0; c < columnCount; c++)
        {
            var colTwips = Math.Clamp(widths[c] * 165, 1500, 5500);
            running += colTwips;
            cellx[c] = running;
        }

        var rtf = new StringBuilder();
        rtf.Append(@"{\rtf1\ansi\ansicpg932\deff0\nouicompat");
        rtf.Append(@"{\fonttbl{\f0\fnil\fcharset128 Segoe UI;}{\f1\fnil\fcharset128 Cascadia Mono;}}");
        // Colors:
        // 1: BodyColor #E6EDF3 (\red230\green237\blue243)
        // 2: HeaderTextColor #7EE787 (\red126\green231\blue135)
        // 3: BorderColor #484F58 (\red72\green79\blue88)
        // 4: HeaderBg #161B22 (\red22\green27\blue34)
        // 5: CellBg #0D1117 (\red13\green17\blue23)
        // 6: CodeColor #A5D6FF (\red165\green214\blue255)
        // 7: LinkColor #79C0FF (\red121\green192\blue255)
        // 8: MutedColor #8B949E (\red139\green148\blue158)
        rtf.Append(@"{\colortbl ;\red230\green237\blue243;\red126\green231\blue135;\red72\green79\blue88;\red22\green27\blue34;\red13\green17\blue23;\red165\green214\blue255;\red121\green192\blue255;\red139\green148\blue158;}");
        rtf.Append("\n");

        void AppendRow(IReadOnlyList<string> cells, bool isHeader)
        {
            rtf.Append(@"\trowd\trgaph108\trleft100");
            rtf.Append(@"\trbrdrt\brdrs\brdrw20\brdrcf3\trbrdrb\brdrs\brdrw20\brdrcf3\trbrdrl\brdrs\brdrw20\brdrcf3\trbrdrr\brdrs\brdrw20\brdrcf3\trbrdrh\brdrs\brdrw20\brdrcf3\trbrdrv\brdrs\brdrw20\brdrcf3");

            var bgIndex = isHeader ? 4 : 5;
            for (var c = 0; c < columnCount; c++)
            {
                rtf.Append(@"\clcbpat").Append(bgIndex);
                rtf.Append(@"\clbrdrt\brdrs\brdrw20\brdrcf3\clbrdrl\brdrs\brdrw20\brdrcf3\clbrdrb\brdrs\brdrw20\brdrcf3\clbrdrr\brdrs\brdrw20\brdrcf3");
                rtf.Append(@"\cellx").Append(cellx[c]);
            }
            rtf.Append("\n");

            for (var c = 0; c < columnCount; c++)
            {
                var align = c < alignments.Count ? alignments[c] : TableAlignment.Left;
                var alignCmd = align switch
                {
                    TableAlignment.Right => @"\qr",
                    TableAlignment.Center => @"\qc",
                    _ => @"\ql"
                };

                var rawContent = c < cells.Count ? cells[c] : "";
                var formatted = FormatCellContent(rawContent, isHeader);

                if (isHeader)
                {
                    rtf.Append(alignCmd).Append(@"\b\cf2\fs21 ").Append(formatted).Append(@"\b0\cell ");
                }
                else
                {
                    rtf.Append(alignCmd).Append(@"\cf1\fs21 ").Append(formatted).Append(@"\cell ");
                }
            }
            rtf.Append(@"\row").Append("\n");
        }

        AppendRow(headers, isHeader: true);
        foreach (var row in rows)
        {
            AppendRow(row, isHeader: false);
        }

        rtf.Append("}");
        return rtf.ToString();
    }

    private static void AppendCodeLine(RichTextBox box, string line, string language)
    {
        var start = box.TextLength;
        Append(box, "  " + line + "\n", CodeColor, FontStyle.Regular, 9.5f, CodeBack);
        var offset = start + 2;
        ColorMatches(box, offset, line, GetCommentPattern(), MutedColor, FontStyle.Italic, 9.5f, CodeBack);
        ColorMatches(box, offset, line, GetStringPattern(), AccentColor, FontStyle.Regular, 9.5f, CodeBack);
        ColorMatches(box, offset, line, GetKeywordPattern(), HeadingColor, FontStyle.Bold, 9.5f, CodeBack);
        box.Select(box.TextLength, 0);
    }

    private static void AppendInline(RichTextBox box, string text, Color color, FontStyle style, float size)
    {
        var cursor = 0;
        foreach (Match match in GetInlinePattern().Matches(text))
        {
            if (match.Index > cursor) Append(box, text[cursor..match.Index], color, style, size);
            var value = match.Value;
            if (value.StartsWith("**", StringComparison.Ordinal) && value.EndsWith("**", StringComparison.Ordinal))
                Append(box, value[2..^2], color, style | FontStyle.Bold, size);
            else if (value.StartsWith("~~", StringComparison.Ordinal))
                Append(box, value[2..^2], MutedColor, style, size);
            else if (value.StartsWith('`'))
                Append(box, value[1..^1], AccentColor, FontStyle.Regular, 9.5f, CodeBack);
            else if (value.StartsWith('*'))
                Append(box, value[1..^1], color, style | FontStyle.Italic, size);
            else
            {
                var link = GetLinkPattern().Match(value);
                Append(box, link.Success ? link.Groups["label"].Value : value, LinkColor, style | FontStyle.Underline, size);
            }
            cursor = match.Index + match.Length;
        }
        if (cursor < text.Length) Append(box, text[cursor..], color, style, size);
    }

    private static void Append(RichTextBox box, string text, Color color, FontStyle style, float size, Color? background = null, string? fontFamily = null)
    {
        if (text.Length == 0) return;
        var start = box.TextLength;
        box.AppendText(text);
        box.Select(start, text.Length);
        box.SelectionColor = color;
        box.SelectionFont = GetCachedFont(fontFamily ?? box.Font.FontFamily.Name, size, style);
        box.SelectionBackColor = background ?? box.BackColor;
        box.Select(box.TextLength, 0);
    }

    private static void ColorMatches(RichTextBox box, int baseOffset, string text, Regex regex, Color color, FontStyle style, float size, Color background)
    {
        foreach (Match match in regex.Matches(text))
        {
            if (match.Length == 0) continue;
            box.Select(baseOffset + match.Index, match.Length);
            box.SelectionColor = color;
            box.SelectionFont = GetCachedFont(box.Font.FontFamily.Name, size, style);
            box.SelectionBackColor = background;
        }
    }
}
