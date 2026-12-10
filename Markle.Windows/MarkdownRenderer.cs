using System.Text;
using System.Text.RegularExpressions;

namespace Markle.Windows;

internal enum SyncTokenKind
{
    SkipText,
    InlineBadge,
    HeadingAnchor,
    Hyperlink
}

internal sealed record SyncToken(SyncTokenKind Kind, string PlainText, string? Extra = null, int TocIndex = -1);

internal sealed record TocEntry(string Title, int Level, int SourceLineIndex)
{
    public int PreviewCharIndex { get; set; }
    public override string ToString() => Title;
}

internal sealed record RenderResult(string Rtf, List<TocEntry> Toc, List<SyncToken> Tokens);

internal static partial class MarkdownRenderer
{
    [GeneratedRegex(@"(!\[[^\]]*\]\([^)]+\)|\*\*.+?\*\*|~~.+?~~|`[^`]+`|\*[^*]+\*|\[[^\]]+\]\([^)]+\))", RegexOptions.Compiled)]
    private static partial Regex GetInlinePattern();

    [GeneratedRegex(@"\b(fn|let|mut|pub|impl|trait|type|struct|enum|match|use|mod|crate|super|self|where|ref|move|dyn|async|await|class|interface|record|public|private|protected|internal|static|void|int|long|float|double|string|bool|char|byte|var|const|def|function|return|if|else|elif|for|foreach|while|loop|break|continue|using|namespace|new|true|false|null|nil|None|try|catch|finally|throw|raise|except|import|from|as|in|is|not|and|or|package|func|select|switch|case|default|go|defer)\b", RegexOptions.Compiled)]
    private static partial Regex GetKeywordPattern();

    [GeneratedRegex(@"(@""[^""]*""|""[^""\\]*(?:\\.[^""\\]*)*""|'[^'\\]*(?:\\.[^'\\]*)*')", RegexOptions.Compiled)]
    private static partial Regex GetStringPattern();

    [GeneratedRegex(@"(//.*$|#.*$|/\*.*?\*/)", RegexOptions.Compiled)]
    private static partial Regex GetCommentPattern();

    [GeneratedRegex(@"\b\d+(\.\d+)?\b", RegexOptions.Compiled)]
    private static partial Regex GetNumberPattern();

    [GeneratedRegex(@"^(#{1,6})\s+(.+?)\s*#*\s*$", RegexOptions.Compiled)]
    private static partial Regex GetHeadingPattern();

    [GeneratedRegex(@"^(---+|\*\*\*+|___+)$", RegexOptions.Compiled)]
    private static partial Regex GetDividerPattern();

    [GeneratedRegex(@"^\s*[-+*]\s+\[([ xX])\]\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex GetTaskPattern();

    [GeneratedRegex(@"^\s*([-+*])\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex GetBulletPattern();

    [GeneratedRegex(@"^\s*(\d+[.)])\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex GetNumberedPattern();

    [GeneratedRegex(@"^\[(?<label>[^\]]+)\]\((?<url>[^)]+)\)$", RegexOptions.Compiled)]
    private static partial Regex GetLinkPattern();

    [GeneratedRegex(@"^!\[(?<alt>[^\]]*)\]\((?<url>[^)]+)\)$", RegexOptions.Compiled)]
    private static partial Regex GetImagePattern();

    [GeneratedRegex(@"(!\[[^\]]*\]\([^)]+\)|`[^`]+`|\*\*.+?\*\*|\*.+?\*|~~.+?~~|\[(?<label>[^\]]+)\]\([^)]+\))", RegexOptions.Compiled)]
    private static partial Regex GetCellInlinePattern();

    [GeneratedRegex(@"^\[!(?<type>NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]\s*(?<rest>.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex GetAlertHeaderPattern();

    private sealed record TokenSpan(int Start, int Length, int ColorIndex, bool Bold, bool Italic);

    private const string DividerLine = "────────────────────────────────────────────────────────";

    /// <summary>
    /// スレッドセーフかつ純粋インメモリで Markdown を RTF へ変換し、目次および座標同期トークンを生成する。
    /// UI コントロールには一切触れずバックグラウンドスレッドから高速実行できる。
    /// </summary>
    public static RenderResult BuildRtf(
        string markdown,
        int clientWidthPx,
        string fontFamily = "Yu Gothic UI",
        bool isDarkTheme = true)
    {
        var toc = new List<TocEntry>();
        var tokens = new List<SyncToken>();
        var lines = SplitLines(markdown);

        // 入力中の再確保を抑えるため十分な初期容量を確保
        var sb = new StringBuilder(Math.Max(1024, markdown.Length * 3));

        // RTF ヘッダーおよびフォントテーブル
        //   \f0: ユーザー選択フォント（本文・見出し）
        //   \f1: Cascadia Mono（コードブロック）
        //   \f2: Segoe UI（フォールバック）
        //   \f3: Consolas（インラインコード・コンパクト行メトリクス）
        sb.Append(@"{\rtf1\ansi\ansicpg932\deff0\nouicompat");
        var safeFont = string.IsNullOrWhiteSpace(fontFamily) ? "Yu Gothic UI" : fontFamily;
        sb.Append(@"{\fonttbl{\f0\fnil\fcharset128 ");
        AppendEscapedRtf(sb, safeFont);
        sb.Append(@";}{\f1\fnil\fcharset128 Cascadia Mono;}{\f2\fnil\fcharset0 Segoe UI;}{\f3\fnil\fcharset0 Consolas;}}");

        if (isDarkTheme)
        {
            // ダークパレット（1〜9は既存配色を維持、10〜12はアラート用）
            // 1: Body #E6EDF3, 2: Heading/Keyword/Note #79C0FF, 3: Border #30363D,
            // 4: CodeBack #161B22, 5: Muted/Comment #8B949E, 6: Accent/String/Tip #7EE787,
            // 7: HeaderBg #1F242C, 8: Number #FFA657, 9: InlineCodeBack #2D333B,
            // 10: Important #D2A8FF, 11: Warning #D29922, 12: Caution #F85149
            sb.Append(@"{\colortbl ;\red230\green237\blue243;\red121\green192\blue255;\red48\green54\blue61;\red22\green27\blue34;\red139\green148\blue158;\red126\green231\blue135;\red31\green36\blue44;\red255\green166\blue87;\red45\green51\blue59;\red210\green168\blue255;\red210\green153\blue34;\red248\green81\blue73;}");
        }
        else
        {
            // ライトパレット（1〜9は既存配色を維持、10〜12はアラート用）
            // 1: Body #1F2328, 2: Heading/Keyword/Note #0969DA, 3: Border #D0D7DE,
            // 4: CodeBack #F6F8FA, 5: Muted/Comment #656D76, 6: Accent/String/Tip #116329,
            // 7: HeaderBg #EAEEF2, 8: Number #953800, 9: InlineCodeBack #E1E4E8,
            // 10: Important #8250DF, 11: Warning #9A6700, 12: Caution #CF222E
            sb.Append(@"{\colortbl ;\red31\green35\blue40;\red9\green105\blue218;\red208\green215\blue222;\red246\green248\blue250;\red101\green109\blue118;\red17\green99\blue41;\red234\green238\blue242;\red149\green56\blue0;\red225\green228\blue232;\red130\green80\blue223;\red154\green103\blue0;\red207\green34\blue46;}");
        }

        sb.Append(@"\viewkind4\uc1");
        sb.Append("\n");

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex];
            var trimmed = line.TrimStart();

            // 1. コードブロック (``` ... ```)
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                var lang = trimmed.TrimStart('`').Trim();
                var codeLines = new List<string>();
                lineIndex++;
                while (lineIndex < lines.Length)
                {
                    var nextLine = lines[lineIndex];
                    if (nextLine.TrimStart().StartsWith("```", StringComparison.Ordinal))
                    {
                        break;
                    }
                    codeLines.Add(nextLine);
                    lineIndex++;
                }

                AppendCodeBlockRtf(sb, codeLines, lang, clientWidthPx, tokens);
                continue;
            }

            // 2. 空行
            if (string.IsNullOrWhiteSpace(line))
            {
                sb.Append(@"\pard\sa120\par").Append("\n");
                continue;
            }

            // 3. 見出し (# ～ ######)
            var heading = GetHeadingPattern().Match(line);
            if (heading.Success)
            {
                var level = heading.Groups[1].Length;
                var rawTitle = heading.Groups[2].Value;
                var cleanTitle = StripMarkdownSyntax(rawTitle);
                var tocIdx = toc.Count;
                toc.Add(new TocEntry(string.IsNullOrWhiteSpace(cleanTitle) ? rawTitle : cleanTitle, level, lineIndex));
                tokens.Add(new SyncToken(SyncTokenKind.HeadingAnchor, "", TocIndex: tocIdx));

                var fs = level switch { 1 => 44, 2 => 34, 3 => 28, 4 => 24, 5 => 21, _ => 20 };
                var sbBefore = level switch { 1 => 240, 2 => 190, 3 => 150, 4 => 120, _ => 90 };
                var saAfter = level switch { 1 => 160, 2 => 130, 3 => 110, 4 => 80, _ => 60 };
                var colorIndex = level == 6 ? 5 : 2;

                sb.Append(@"\pard\sb").Append(sbBefore).Append(@"\sa").Append(saAfter)
                  .Append(@"\b\fs").Append(fs).Append(@"\cf").Append(colorIndex).Append(' ');
                FormatInline(sb, rawTitle, colorIndex, tokens, fs, baseBold: true);
                sb.Append(@"\b0\fs21\cf1\par").Append("\n");
                continue;
            }

            // 4. 水平区切り線 (---, ***, ___)
            if (GetDividerPattern().IsMatch(line.Trim()))
            {
                sb.Append(@"\pard\sa140\sb140\cf3 ").Append(DividerLine).Append(@"\cf1\par").Append("\n");
                AddSkipText(tokens, DividerLine);
                continue;
            }

            // 5. 引用および GitHub アラート (> ... / > [!NOTE] ...)
            if (trimmed.StartsWith('>'))
            {
                if (TryRenderQuoteOrAlert(lines, lineIndex, sb, clientWidthPx, tokens, out var consumedQuoteLines))
                {
                    lineIndex += consumedQuoteLines - 1;
                    continue;
                }
            }

            // 6. タスクリスト (- [ ] / - [x]) — 通常の箇条書きより先に判定
            var task = GetTaskPattern().Match(line);
            if (task.Success)
            {
                var isChecked = task.Groups[1].Value is "x" or "X";
                var content = task.Groups[2].Value;
                var nestLevel = Math.Min(6, CountIndentColumns(line) / 2);
                var li = 360 + nestLevel * 240;
                var glyphCode = isChecked ? @"\u9745?" : @"\u9744?";
                var glyphChar = isChecked ? "\u2611" : "\u2610";
                var glyphColor = isChecked ? 6 : 5;
                var textColor = isChecked ? 5 : 1;

                sb.Append(@"\pard\li").Append(li).Append(@"\fi-260\sa60\sb20\cf").Append(glyphColor)
                  .Append(@"\b").Append(glyphCode).Append(@"  \b0\cf").Append(textColor).Append(' ');
                AddSkipText(tokens, glyphChar);
                FormatInline(sb, content, textColor, tokens);
                sb.Append(@"\cf1\par").Append("\n");
                continue;
            }

            // 7. 箇条書きリスト (- ..., * ..., + ...) — ネスト対応
            var bullet = GetBulletPattern().Match(line);
            if (bullet.Success)
            {
                var nestLevel = Math.Min(6, CountIndentColumns(line) / 2);
                var li = 360 + nestLevel * 240;
                var (bulletRtf, bulletChar) = nestLevel switch
                {
                    0 => (@"\u8226?", "\u2022"),
                    1 => (@"\u9702?", "\u25E6"),
                    _ => (@"\u9642?", "\u25AA")
                };

                sb.Append(@"\pard\li").Append(li).Append(@"\fi-240\sa60\sb20\cf6\b")
                  .Append(bulletRtf).Append(@"  \b0\cf1 ");
                AddSkipText(tokens, bulletChar);
                FormatInline(sb, bullet.Groups[2].Value, 1, tokens);
                sb.Append(@"\par").Append("\n");
                continue;
            }

            // 8. 番号付きリスト (1. ...) — ネスト対応
            var numbered = GetNumberedPattern().Match(line);
            if (numbered.Success)
            {
                var num = numbered.Groups[1].Value;
                var nestLevel = Math.Min(6, CountIndentColumns(line) / 2);
                var li = 400 + nestLevel * 240;

                sb.Append(@"\pard\li").Append(li).Append(@"\fi-280\sa60\sb20\cf6\b ");
                AppendEscapedRtf(sb, num);
                AddSkipText(tokens, num);
                sb.Append(@"  \b0\cf1 ");
                FormatInline(sb, numbered.Groups[2].Value, 1, tokens);
                sb.Append(@"\par").Append("\n");
                continue;
            }

            // 9. Markdown テーブル
            if (TryRenderTable(lines, lineIndex, sb, clientWidthPx, tokens, out var consumedLines))
            {
                lineIndex += consumedLines - 1;
                continue;
            }

            // 10. 通常段落
            sb.Append(@"\pard\sa120\sb20\fs21\cf1 ");
            FormatInline(sb, line, 1, tokens);
            sb.Append(@"\par").Append("\n");
        }

        sb.Append(@"\pard\par}");
        return new RenderResult(sb.ToString(), toc, tokens);
    }

    /// <summary>
    /// 互換用エントリーポイント。
    /// </summary>
    public static List<TocEntry> Render(
        string markdown,
        RichTextBox box,
        string fontFamily = "Yu Gothic UI",
        bool isDarkTheme = true)
    {
        var result = BuildRtf(markdown, box.ClientSize.Width, fontFamily, isDarkTheme);
        box.Rtf = result.Rtf;
        return result.Toc;
    }

    private static int CountIndentColumns(string line)
    {
        var cols = 0;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == ' ') cols++;
            else if (line[i] == '\t') cols += 4;
            else break;
        }
        return cols;
    }

    private static void AddSkipText(List<SyncToken> tokens, string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var cleaned = text.Replace("\r", "", StringComparison.Ordinal);
        if (cleaned.IndexOf('\n') >= 0)
        {
            foreach (var part in cleaned.Split('\n'))
            {
                if (!string.IsNullOrWhiteSpace(part))
                {
                    tokens.Add(new SyncToken(SyncTokenKind.SkipText, part));
                }
            }
            return;
        }

        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            tokens.Add(new SyncToken(SyncTokenKind.SkipText, cleaned));
        }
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

    private static void AppendEscapedRtf(StringBuilder sb, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\')
            {
                sb.Append(@"\\");
            }
            else if (c == '{')
            {
                sb.Append(@"\{");
            }
            else if (c == '}')
            {
                sb.Append(@"\}");
            }
            else if (c == '\r')
            {
                // CR はスキップ
            }
            else if (c == '\n')
            {
                sb.Append(@"\line ");
            }
            else if (c > 127)
            {
                sb.Append(@"\u").Append((short)c).Append('?');
            }
            else
            {
                sb.Append(c);
            }
        }
    }

    private static void FormatInline(
        StringBuilder sb,
        string text,
        int baseColorIndex,
        List<SyncToken> tokens,
        int baseFontSizeHalfPt = 21,
        bool baseBold = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        var cursor = 0;
        foreach (Match m in GetInlinePattern().Matches(text))
        {
            if (m.Index > cursor)
            {
                var plain = text[cursor..m.Index];
                AppendEscapedRtf(sb, plain);
                AddSkipText(tokens, plain);
            }

            var val = m.Value;
            if (val.StartsWith("![", StringComparison.Ordinal))
            {
                var im = GetImagePattern().Match(val);
                if (im.Success)
                {
                    var alt = im.Groups["alt"].Value.Trim();
                    var label = string.IsNullOrEmpty(alt) ? "[画像]" : $"[画像: {alt}]";
                    sb.Append(@"\cf5 ");
                    AppendEscapedRtf(sb, label);
                    sb.Append(@"\cf").Append(baseColorIndex).Append(' ');
                    AddSkipText(tokens, label);
                }
                else
                {
                    AppendEscapedRtf(sb, val);
                    AddSkipText(tokens, val);
                }
            }
            else if (val.StartsWith("**", StringComparison.Ordinal) && val.EndsWith("**", StringComparison.Ordinal))
            {
                var inner = val[2..^2];
                if (!baseBold) sb.Append(@"\b ");
                AppendEscapedRtf(sb, inner);
                if (!baseBold) sb.Append(@"\b0 ");
                AddSkipText(tokens, inner);
            }
            else if (val.StartsWith('*') && val.EndsWith('*'))
            {
                var inner = val[1..^1];
                sb.Append(@"\i ");
                AppendEscapedRtf(sb, inner);
                sb.Append(@"\i0 ");
                AddSkipText(tokens, inner);
            }
            else if (val.StartsWith("~~", StringComparison.Ordinal) && val.EndsWith("~~", StringComparison.Ordinal))
            {
                var inner = val[2..^2];
                sb.Append(@"\strike\cf5 ");
                AppendEscapedRtf(sb, inner);
                sb.Append(@"\strike0\cf").Append(baseColorIndex).Append(' ');
                AddSkipText(tokens, inner);
            }
            else if (val.StartsWith('`') && val.EndsWith('`'))
            {
                // 角丸ピルバッジ用インラインコード（Consolas 9pt、前後スペース1文字のパディング）
                var code = val[1..^1];
                if (baseBold) sb.Append(@"\b0");
                sb.Append(@"\f3\fs18\cf6  ");
                AppendEscapedRtf(sb, code);
                sb.Append(@" \cf").Append(baseColorIndex).Append(@"\f0\fs").Append(baseFontSizeHalfPt);
                if (baseBold) sb.Append(@"\b");
                sb.Append(' ');
                tokens.Add(new SyncToken(SyncTokenKind.InlineBadge, " " + code + " ", Extra: code));
            }
            else
            {
                var lm = GetLinkPattern().Match(val);
                if (lm.Success)
                {
                    var label = lm.Groups["label"].Value;
                    var url = lm.Groups["url"].Value.Trim();
                    sb.Append(@"\cf2\ul ");
                    AppendEscapedRtf(sb, label);
                    sb.Append(@"\ul0\cf").Append(baseColorIndex).Append(' ');
                    tokens.Add(new SyncToken(SyncTokenKind.Hyperlink, label, Extra: url));
                }
                else
                {
                    AppendEscapedRtf(sb, val);
                    AddSkipText(tokens, val);
                }
            }

            cursor = m.Index + m.Length;
        }

        if (cursor < text.Length)
        {
            var tail = text[cursor..];
            AppendEscapedRtf(sb, tail);
            AddSkipText(tokens, tail);
        }
    }

    private static bool TryRenderQuoteOrAlert(
        string[] lines,
        int startLine,
        StringBuilder sb,
        int clientWidthPx,
        List<SyncToken> tokens,
        out int consumedLines)
    {
        var firstRaw = lines[startLine].TrimStart().TrimStart('>').TrimStart();
        var alertMatch = GetAlertHeaderPattern().Match(firstRaw);

        if (!alertMatch.Success)
        {
            // 通常引用行
            sb.Append(@"\pard\li360\sa100\sb40\i\cf5\u9474?  \cf1 ");
            AddSkipText(tokens, "\u2502");
            FormatInline(sb, firstRaw, 1, tokens);
            sb.Append(@"\i0\par").Append("\n");
            consumedLines = 1;
            return true;
        }

        // GitHub アラート: 連続する > 行をまとめて収集
        var quoteContents = new List<string>();
        var rest = alertMatch.Groups["rest"].Value.Trim();
        if (!string.IsNullOrEmpty(rest))
        {
            quoteContents.Add(rest);
        }

        var nextLine = startLine + 1;
        while (nextLine < lines.Length)
        {
            var trimmedNext = lines[nextLine].TrimStart();
            if (!trimmedNext.StartsWith('>')) break;
            quoteContents.Add(trimmedNext.TrimStart('>').TrimStart());
            nextLine++;
        }

        consumedLines = nextLine - startLine;

        var alertType = alertMatch.Groups["type"].Value.ToUpperInvariant();
        var (colorIndex, label) = alertType switch
        {
            "TIP" => (6, "TIP"),
            "IMPORTANT" => (10, "IMPORTANT"),
            "WARNING" => (11, "WARNING"),
            "CAUTION" => (12, "CAUTION"),
            _ => (2, "NOTE")
        };

        var widthPx = Math.Max(240, clientWidthPx - 36);
        var blockTwips = widthPx * 15;

        sb.Append(@"\pard\sa120\sb100\trowd\trgaph140\trleft100");
        sb.Append(@"\clcbpat4\clbrdrt\brdrs\brdrw10\brdrcf3\clbrdrb\brdrs\brdrw10\brdrcf3\clbrdrr\brdrs\brdrw10\brdrcf3");
        sb.Append(@"\clbrdrl\brdrs\brdrw45\brdrcf").Append(colorIndex);
        sb.Append(@"\cellx").Append(blockTwips).Append("\n");

        var headerText = $"\u25CF {label}";
        sb.Append(@"\pard\intbl\ql\b\cf").Append(colorIndex).Append(@"\fs20 ");
        AppendEscapedRtf(sb, headerText);
        AddSkipText(tokens, headerText);
        sb.Append(@"\b0\cf1\fs21");

        for (var i = 0; i < quoteContents.Count; i++)
        {
            sb.Append(@"\line ");
            var qLine = quoteContents[i];
            if (string.IsNullOrWhiteSpace(qLine)) continue;

            var innerHeading = GetHeadingPattern().Match(qLine);
            if (innerHeading.Success)
            {
                sb.Append(@"\b ");
                FormatInline(sb, innerHeading.Groups[2].Value, 1, tokens, baseFontSizeHalfPt: 21, baseBold: true);
                sb.Append(@"\b0 ");
            }
            else
            {
                FormatInline(sb, qLine, 1, tokens);
            }
        }

        sb.Append(@"\cell\row").Append("\n");
        sb.Append(@"\pard\sa100\par").Append("\n");
        return true;
    }

    private static void AppendCodeBlockRtf(
        StringBuilder sb,
        IReadOnlyList<string> lines,
        string language,
        int clientWidthPx,
        List<SyncToken> tokens)
    {
        // クライアント幅に合わせて動的に幅を算出 (1px = 15 twips @ 96 DPI)
        var widthPx = Math.Max(240, clientWidthPx - 36);
        var blockTwips = widthPx * 15;

        sb.Append(@"\pard\sa140\sb100\trowd\trgaph108\trleft100");
        sb.Append(@"\clcbpat4\clbrdrt\brdrs\brdrw15\brdrcf3\clbrdrb\brdrs\brdrw15\brdrcf3\clbrdrl\brdrs\brdrw15\brdrcf3\clbrdrr\brdrs\brdrw15\brdrcf3");
        sb.Append(@"\cellx").Append(blockTwips).Append("\n");

        var hasLang = !string.IsNullOrWhiteSpace(language);
        if (hasLang)
        {
            var langLower = language.ToLowerInvariant();
            sb.Append(@"\pard\intbl\ql\f1\fs16\cf5  ");
            AppendEscapedRtf(sb, langLower);
            AddSkipText(tokens, langLower);
            sb.Append(@"\line ");
        }
        else
        {
            sb.Append(@"\pard\intbl\ql ");
        }

        var effectiveLines = lines.Count > 0 ? lines : new[] { "" };
        for (var i = 0; i < effectiveLines.Count; i++)
        {
            var codeLine = effectiveLines[i];
            sb.Append(@"\f1\fs19  ");
            HighlightCodeLineToRtf(sb, codeLine);
            AddSkipText(tokens, codeLine);
            if (i < effectiveLines.Count - 1)
            {
                sb.Append(@"\line ");
            }
        }

        sb.Append(@"\cell\row").Append("\n");
        sb.Append(@"\pard\sa100\par").Append("\n");
    }

    private static void HighlightCodeLineToRtf(StringBuilder sb, string line)
    {
        if (string.IsNullOrEmpty(line))
        {
            sb.Append(' ');
            return;
        }

        var tokens = new List<TokenSpan>();

        foreach (Match m in GetCommentPattern().Matches(line))
        {
            tokens.Add(new TokenSpan(m.Index, m.Length, 5, false, true)); // 5: Comment
        }

        foreach (Match m in GetStringPattern().Matches(line))
        {
            if (!tokens.Exists(t => m.Index >= t.Start && m.Index < t.Start + t.Length))
            {
                tokens.Add(new TokenSpan(m.Index, m.Length, 6, false, false)); // 6: String
            }
        }

        foreach (Match m in GetKeywordPattern().Matches(line))
        {
            if (!tokens.Exists(t => m.Index >= t.Start && m.Index < t.Start + t.Length))
            {
                tokens.Add(new TokenSpan(m.Index, m.Length, 2, true, false)); // 2: Keyword
            }
        }

        foreach (Match m in GetNumberPattern().Matches(line))
        {
            if (!tokens.Exists(t => m.Index >= t.Start && m.Index < t.Start + t.Length))
            {
                tokens.Add(new TokenSpan(m.Index, m.Length, 8, false, false)); // 8: Number
            }
        }

        tokens.Sort((a, b) => a.Start.CompareTo(b.Start));

        var cursor = 0;
        foreach (var tok in tokens)
        {
            if (tok.Start < cursor) continue;
            if (tok.Start > cursor)
            {
                sb.Append(@"\cf1 ");
                AppendEscapedRtf(sb, line.Substring(cursor, tok.Start - cursor));
            }

            var text = line.Substring(tok.Start, tok.Length);
            sb.Append(@"\cf").Append(tok.ColorIndex);
            if (tok.Bold) sb.Append(@"\b ");
            if (tok.Italic) sb.Append(@"\i ");
            if (!tok.Bold && !tok.Italic) sb.Append(' ');

            AppendEscapedRtf(sb, text);

            if (tok.Bold) sb.Append(@"\b0 ");
            if (tok.Italic) sb.Append(@"\i0 ");
            sb.Append(@"\cf1 ");

            cursor = tok.Start + tok.Length;
        }

        if (cursor < line.Length)
        {
            sb.Append(@"\cf1 ");
            AppendEscapedRtf(sb, line.Substring(cursor));
        }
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

    private static bool TryRenderTable(
        string[] lines,
        int startLine,
        StringBuilder sb,
        int clientWidthPx,
        List<SyncToken> tokens,
        out int consumedLines)
    {
        consumedLines = 0;
        if (startLine + 1 >= lines.Length) return false;

        if (!TrySplitTableCells(lines[startLine], out var headers) ||
            !TrySplitTableCells(lines[startLine + 1], out var separators))
            return false;

        if (headers.Count == 0 || separators.Count == 0) return false;
        if (!separators.All(IsSeparatorCell)) return false;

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

        AppendTableRtf(sb, headers, rows, alignments, clientWidthPx, tokens);
        consumedLines = nextLine - startLine;
        return true;
    }

    private static void AppendTableRtf(
        StringBuilder sb,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        IReadOnlyList<TableAlignment> alignments,
        int clientWidthPx,
        List<SyncToken> tokens)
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

        var cellx = new int[columnCount];
        var running = 100;
        var maxTableWidthTwips = Math.Max(3000, (clientWidthPx - 36) * 15);
        var avgColTwips = maxTableWidthTwips / columnCount;

        for (var c = 0; c < columnCount; c++)
        {
            var colTwips = Math.Clamp(widths[c] * 165, 1200, Math.Max(3500, avgColTwips));
            running += colTwips;
            cellx[c] = running;
        }

        // ヘッダー行
        sb.Append(@"\pard\sa40\sb100\trowd\trgaph108\trleft100");
        for (var c = 0; c < columnCount; c++)
        {
            sb.Append(@"\clcbpat7\clbrdrt\brdrs\brdrw15\brdrcf3\clbrdrb\brdrs\brdrw15\brdrcf3\clbrdrl\brdrs\brdrw15\brdrcf3\clbrdrr\brdrs\brdrw15\brdrcf3\cellx").Append(cellx[c]);
        }
        sb.Append("\n");

        for (var c = 0; c < columnCount; c++)
        {
            var alignCmd = alignments[c] switch
            {
                TableAlignment.Center => @"\qc",
                TableAlignment.Right => @"\qr",
                _ => @"\ql"
            };
            sb.Append(@"\pard\intbl").Append(alignCmd).Append(@"\b\cf2\fs21 ");
            FormatCellContent(sb, headers[c], isHeader: true, tokens);
            sb.Append(@"\b0\cell ");
        }
        sb.Append(@"\row").Append("\n");

        // データ行
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            sb.Append(@"\trowd\trgaph108\trleft100");
            for (var c = 0; c < columnCount; c++)
            {
                sb.Append(@"\clcbpat4\clbrdrt\brdrs\brdrw15\brdrcf3\clbrdrb\brdrs\brdrw15\brdrcf3\clbrdrl\brdrs\brdrw15\brdrcf3\clbrdrr\brdrs\brdrw15\brdrcf3\cellx").Append(cellx[c]);
            }
            sb.Append("\n");

            for (var c = 0; c < columnCount; c++)
            {
                var alignCmd = alignments[c] switch
                {
                    TableAlignment.Center => @"\qc",
                    TableAlignment.Right => @"\qr",
                    _ => @"\ql"
                };
                sb.Append(@"\pard\intbl").Append(alignCmd).Append(@"\cf1\fs21 ");
                var text = c < row.Count ? row[c] : "";
                FormatCellContent(sb, text, isHeader: false, tokens);
                sb.Append(@"\cell ");
            }
            sb.Append(@"\row").Append("\n");
        }

        sb.Append(@"\pard\sa120\par").Append("\n");
    }

    private static void FormatCellContent(StringBuilder sb, string raw, bool isHeader, List<SyncToken> tokens)
    {
        var trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed)) return;

        var baseColorCmd = isHeader ? @"\cf2" : @"\cf1";
        var cursor = 0;
        foreach (Match m in GetCellInlinePattern().Matches(trimmed))
        {
            if (m.Index > cursor)
            {
                var plain = trimmed[cursor..m.Index];
                AppendEscapedRtf(sb, plain);
                AddSkipText(tokens, plain);
            }

            var val = m.Value;
            if (val.StartsWith("![", StringComparison.Ordinal))
            {
                var im = GetImagePattern().Match(val);
                if (im.Success)
                {
                    var alt = im.Groups["alt"].Value.Trim();
                    var label = string.IsNullOrEmpty(alt) ? "[画像]" : $"[画像: {alt}]";
                    sb.Append(@"\cf5 ");
                    AppendEscapedRtf(sb, label);
                    sb.Append(baseColorCmd).Append(' ');
                    AddSkipText(tokens, label);
                }
                else
                {
                    AppendEscapedRtf(sb, val);
                    AddSkipText(tokens, val);
                }
            }
            else if (val.StartsWith('`') && val.EndsWith('`'))
            {
                // テーブル内インラインコードは SkipText として記録し、本文の角丸バッジ誤検出を防ぐ
                var codeText = val[1..^1];
                sb.Append(@"\f3\fs18\highlight9\cf6  ");
                AppendEscapedRtf(sb, codeText);
                sb.Append(@" \highlight0").Append(baseColorCmd).Append(@"\f0\fs21 ");
                AddSkipText(tokens, " " + codeText + " ");
            }
            else if (val.StartsWith("**", StringComparison.Ordinal) && val.EndsWith("**", StringComparison.Ordinal))
            {
                var boldText = val[2..^2];
                if (!isHeader) sb.Append(@"\b ");
                AppendEscapedRtf(sb, boldText);
                if (!isHeader) sb.Append(@"\b0 ");
                AddSkipText(tokens, boldText);
            }
            else if (val.StartsWith('*') && val.EndsWith('*'))
            {
                var italicText = val[1..^1];
                sb.Append(@"\i ");
                AppendEscapedRtf(sb, italicText);
                sb.Append(@"\i0 ");
                AddSkipText(tokens, italicText);
            }
            else if (val.StartsWith("~~", StringComparison.Ordinal) && val.EndsWith("~~", StringComparison.Ordinal))
            {
                var strikeText = val[2..^2];
                sb.Append(@"\strike\cf5 ");
                AppendEscapedRtf(sb, strikeText);
                sb.Append(@"\strike0").Append(baseColorCmd).Append(' ');
                AddSkipText(tokens, strikeText);
            }
            else
            {
                var linkMatch = GetLinkPattern().Match(val);
                if (linkMatch.Success)
                {
                    var label = linkMatch.Groups["label"].Value;
                    var url = linkMatch.Groups["url"].Value.Trim();
                    sb.Append(@"\cf2\ul ");
                    AppendEscapedRtf(sb, label);
                    sb.Append(@"\ul0").Append(baseColorCmd).Append(' ');
                    tokens.Add(new SyncToken(SyncTokenKind.Hyperlink, label, Extra: url));
                }
                else
                {
                    AppendEscapedRtf(sb, val);
                    AddSkipText(tokens, val);
                }
            }
            cursor = m.Index + m.Length;
        }

        if (cursor < trimmed.Length)
        {
            var tail = trimmed[cursor..];
            AppendEscapedRtf(sb, tail);
            AddSkipText(tokens, tail);
        }
    }

    private static bool TrySplitTableCells(string line, out List<string> cells)
    {
        cells = [];
        var trimmed = line.Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;

        if (!trimmed.Contains('|') && !trimmed.Contains('｜')) return false;

        var normalized = trimmed.Replace('｜', '|');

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
            if (s.StartsWith("![", StringComparison.Ordinal))
            {
                var im = GetImagePattern().Match(s);
                if (im.Success)
                {
                    var alt = im.Groups["alt"].Value.Trim();
                    return string.IsNullOrEmpty(alt) ? "[画像]" : $"[画像: {alt}]";
                }
            }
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
}
