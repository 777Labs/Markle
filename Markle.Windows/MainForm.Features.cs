using System.Text;
using System.Text.RegularExpressions;

namespace Markle.Windows;

internal sealed partial class MainForm
{
    private const int MaxRecentFiles = 12;

    // 検索・置換バー関連コントロール
    private readonly Panel _searchBarPanel = new();
    private readonly FlowLayoutPanel _searchRow = new();
    private readonly FlowLayoutPanel _replaceRow = new();
    private readonly Label _lblSearchPrefix = new();
    private readonly TextBox _txtSearch = new();
    private readonly Button _btnSearchPrev = new();
    private readonly Button _btnSearchNext = new();
    private readonly CheckBox _chkMatchCase = new();
    private readonly Label _lblSearchCount = new();
    private readonly Button _btnToggleReplace = new();
    private readonly Button _btnCloseSearch = new();
    private readonly Label _lblReplacePrefix = new();
    private readonly TextBox _txtReplace = new();
    private readonly Button _btnReplaceOne = new();
    private readonly Button _btnReplaceAll = new();

    // 外部更新監視関連
    private readonly System.Windows.Forms.Timer _watcherTimer = new() { Interval = 350 };
    private FileSystemWatcher? _fileWatcher;
    private DateTime _ignoreWatcherUntilUtc = DateTime.MinValue;
    private bool _reloadPromptOpen;

    // 最近開いたファイル履歴
    private readonly List<string> _recentFiles = [];

    private void InitializeFeatures()
    {
        _watcherTimer.Tick += (_, _) =>
        {
            _watcherTimer.Stop();
            OnExternalFileChanged();
        };
    }

    /// <summary>
    /// 論理行インデックス（\n 区切り）からエディター内の先頭文字インデックスを算出する。
    /// WordWrap が有効でも物理折り返し行の影響を受けない。
    /// </summary>
    private static int GetCharIndexForLogicalLine(string text, int targetLineIndex)
    {
        if (targetLineIndex <= 0 || string.IsNullOrEmpty(text)) return 0;

        var currentLine = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                currentLine++;
                if (currentLine == targetLineIndex)
                {
                    return i + 1;
                }
            }
        }
        return text.Length;
    }

    #region A1: 文書内検索・置換バー

    private void BuildSearchBar()
    {
        _searchBarPanel.Dock = DockStyle.Fill;
        _searchBarPanel.AutoSize = true;
        _searchBarPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _searchBarPanel.Padding = new Padding(10, 4, 10, 4);
        _searchBarPanel.Margin = Padding.Empty;
        _searchBarPanel.Visible = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 1行目: 検索行
        _searchRow.AutoSize = true;
        _searchRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _searchRow.WrapContents = false;
        _searchRow.Margin = Padding.Empty;
        _searchRow.Padding = new Padding(0, 2, 0, 2);

        _lblSearchPrefix.Text = "検索:";
        _lblSearchPrefix.Width = 42;
        _lblSearchPrefix.Height = 26;
        _lblSearchPrefix.TextAlign = ContentAlignment.MiddleLeft;
        _lblSearchPrefix.Font = new Font("Segoe UI", 9f);
        _lblSearchPrefix.Margin = new Padding(0, 0, 4, 0);

        _txtSearch.Width = 240;
        _txtSearch.Height = 24;
        _txtSearch.BorderStyle = BorderStyle.FixedSingle;
        _txtSearch.Font = new Font("Segoe UI", 9.5f);
        _txtSearch.Margin = new Padding(0, 2, 6, 0);
        _txtSearch.TextChanged += (_, _) => RefreshSearchCountIfVisible(jumpToFirst: true);
        _txtSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                if (e.Shift) FindPreviousMatch();
                else FindNextMatch();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                CloseSearchBar();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        ConfigureSmallSearchButton(_btnSearchPrev, "▲", 30, "前の一致 (Shift + F3)", FindPreviousMatch);
        ConfigureSmallSearchButton(_btnSearchNext, "▼", 30, "次の一致 (F3)", FindNextMatch);

        _chkMatchCase.Text = "Aa";
        _chkMatchCase.Appearance = Appearance.Button;
        _chkMatchCase.FlatStyle = FlatStyle.Flat;
        _chkMatchCase.Width = 34;
        _chkMatchCase.Height = 26;
        _chkMatchCase.TextAlign = ContentAlignment.MiddleCenter;
        _chkMatchCase.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _chkMatchCase.Margin = new Padding(0, 0, 6, 0);
        _chkMatchCase.Cursor = Cursors.Hand;
        _toolTip.SetToolTip(_chkMatchCase, "大文字と小文字を区別する");
        _chkMatchCase.CheckedChanged += (_, _) =>
        {
            ApplySearchBarTheme();
            RefreshSearchCountIfVisible(jumpToFirst: true);
        };

        _lblSearchCount.Text = "0 件";
        _lblSearchCount.Width = 96;
        _lblSearchCount.Height = 26;
        _lblSearchCount.TextAlign = ContentAlignment.MiddleLeft;
        _lblSearchCount.Font = new Font("Segoe UI", 8.5f);
        _lblSearchCount.Margin = new Padding(0, 0, 6, 0);

        ConfigureSmallSearchButton(_btnToggleReplace, "置換 ▾", 68, "置換欄を表示/非表示 (Ctrl + H)", () =>
        {
            var next = !_replaceRow.Visible;
            _replaceRow.Visible = next;
            _btnToggleReplace.Text = next ? "置換 ▴" : "置換 ▾";
            if (next)
            {
                if (!_editorVisible)
                {
                    _editorVisible = true;
                    ApplyPanesLayout();
                    UpdateViewButtons();
                }
                _txtReplace.Focus();
            }
        });
        ConfigureSmallSearchButton(_btnCloseSearch, "✕", 28, "検索バーを閉じる (Esc)", CloseSearchBar);

        _searchRow.Controls.AddRange([
            _lblSearchPrefix, _txtSearch, _btnSearchPrev, _btnSearchNext,
            _chkMatchCase, _lblSearchCount, _btnToggleReplace, _btnCloseSearch
        ]);

        // 2行目: 置換行
        _replaceRow.AutoSize = true;
        _replaceRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _replaceRow.WrapContents = false;
        _replaceRow.Margin = Padding.Empty;
        _replaceRow.Padding = new Padding(0, 2, 0, 2);
        _replaceRow.Visible = false;

        _lblReplacePrefix.Text = "置換:";
        _lblReplacePrefix.Width = 42;
        _lblReplacePrefix.Height = 26;
        _lblReplacePrefix.TextAlign = ContentAlignment.MiddleLeft;
        _lblReplacePrefix.Font = new Font("Segoe UI", 9f);
        _lblReplacePrefix.Margin = new Padding(0, 0, 4, 0);

        _txtReplace.Width = 240;
        _txtReplace.Height = 24;
        _txtReplace.BorderStyle = BorderStyle.FixedSingle;
        _txtReplace.Font = new Font("Segoe UI", 9.5f);
        _txtReplace.Margin = new Padding(0, 2, 6, 0);
        _txtReplace.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                ReplaceCurrent();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                CloseSearchBar();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        ConfigureSmallSearchButton(_btnReplaceOne, "置換", 64, "現在の選択を置換", ReplaceCurrent);
        ConfigureSmallSearchButton(_btnReplaceAll, "すべて置換", 92, "一致するすべてを置換", ReplaceAll);

        _replaceRow.Controls.AddRange([_lblReplacePrefix, _txtReplace, _btnReplaceOne, _btnReplaceAll]);

        layout.Controls.Add(_searchRow, 0, 0);
        layout.Controls.Add(_replaceRow, 0, 1);
        _searchBarPanel.Controls.Add(layout);
    }

    private void ConfigureSmallSearchButton(Button btn, string text, int width, string tooltip, Action onClick)
    {
        btn.Text = text;
        btn.Width = width;
        btn.Height = 26;
        btn.FlatStyle = FlatStyle.Flat;
        btn.Font = new Font("Segoe UI", 8.5f);
        btn.Margin = new Padding(0, 0, 6, 0);
        btn.Cursor = Cursors.Hand;
        btn.Click += (_, _) => onClick();
        _toolTip.SetToolTip(btn, tooltip);
    }

    private void ApplySearchBarTheme()
    {
        _searchBarPanel.BackColor = _palette.SurfaceColor;
        _searchRow.BackColor = _palette.SurfaceColor;
        _replaceRow.BackColor = _palette.SurfaceColor;

        _lblSearchPrefix.ForeColor = _palette.MutedColor;
        _lblReplacePrefix.ForeColor = _palette.MutedColor;
        _lblSearchCount.ForeColor = _palette.MutedColor;

        _txtSearch.BackColor = _palette.WindowColor;
        _txtSearch.ForeColor = _palette.TextColor;
        _txtReplace.BackColor = _palette.WindowColor;
        _txtReplace.ForeColor = _palette.TextColor;

        Button[] searchButtons =
        [
            _btnSearchPrev, _btnSearchNext, _btnToggleReplace, _btnCloseSearch,
            _btnReplaceOne, _btnReplaceAll
        ];
        foreach (var b in searchButtons)
        {
            b.BackColor = _palette.WindowColor;
            b.ForeColor = _palette.TextColor;
            b.FlatAppearance.BorderColor = _palette.BorderColor;
            b.FlatAppearance.MouseOverBackColor = _palette.ButtonHoverBg;
        }

        if (_chkMatchCase.Checked)
        {
            _chkMatchCase.BackColor = _palette.ButtonActiveBg;
            _chkMatchCase.ForeColor = _palette.AccentColor;
            _chkMatchCase.FlatAppearance.BorderColor = _palette.ButtonActiveBorder;
        }
        else
        {
            _chkMatchCase.BackColor = _palette.WindowColor;
            _chkMatchCase.ForeColor = _palette.TextColor;
            _chkMatchCase.FlatAppearance.BorderColor = _palette.BorderColor;
        }
    }

    private void OpenSearchBar(bool showReplace)
    {
        if (showReplace && !_editorVisible)
        {
            _editorVisible = true;
            ApplyPanesLayout();
            UpdateViewButtons();
        }

        var activeBox = GetActiveSearchTarget();
        var selected = activeBox.SelectedText;
        if (!string.IsNullOrEmpty(selected) && !selected.Contains('\n') && selected.Length <= 120)
        {
            _txtSearch.Text = selected;
        }

        _searchBarPanel.Visible = true;
        _replaceRow.Visible = showReplace;
        _btnToggleReplace.Text = showReplace ? "置換 ▴" : "置換 ▾";

        RefreshSearchCountIfVisible(jumpToFirst: false);
        _txtSearch.Focus();
        _txtSearch.SelectAll();
    }

    private void CloseSearchBar()
    {
        if (!_searchBarPanel.Visible) return;
        _searchBarPanel.Visible = false;
        if (_editorVisible) _editor.Focus();
        else _preview.Focus();
    }

    private RichTextBox GetActiveSearchTarget() => _editorVisible ? _editor : _preview;

    private List<int> CollectMatchIndices(string text, string query)
    {
        var indices = new List<int>();
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return indices;

        var comparison = _chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var pos = 0;
        while (pos <= text.Length - query.Length)
        {
            var found = text.IndexOf(query, pos, comparison);
            if (found < 0) break;
            indices.Add(found);
            pos = found + Math.Max(1, query.Length);
        }
        return indices;
    }

    private void RefreshSearchCountIfVisible(bool jumpToFirst = false)
    {
        if (!_searchBarPanel.Visible) return;
        var query = _txtSearch.Text;
        if (string.IsNullOrEmpty(query))
        {
            _lblSearchCount.Text = "0 件";
            return;
        }

        var target = GetActiveSearchTarget();
        var matches = CollectMatchIndices(target.Text, query);
        if (matches.Count == 0)
        {
            _lblSearchCount.Text = "0 件";
            return;
        }

        var curStart = target.SelectionStart;
        var exactIdx = matches.IndexOf(curStart);
        if (exactIdx >= 0 && !jumpToFirst)
        {
            _lblSearchCount.Text = $"{exactIdx + 1} / {matches.Count} 件";
            return;
        }

        if (jumpToFirst)
        {
            var nextIdx = matches.FindIndex(i => i >= curStart);
            if (nextIdx < 0) nextIdx = 0;
            target.Select(matches[nextIdx], query.Length);
            target.ScrollToCaret();
            _lblSearchCount.Text = $"{nextIdx + 1} / {matches.Count} 件";
        }
        else
        {
            _lblSearchCount.Text = $"{matches.Count} 件";
        }
    }

    private void FindNextMatch() => NavigateSearchMatch(forward: true);

    private void FindPreviousMatch() => NavigateSearchMatch(forward: false);

    private void NavigateSearchMatch(bool forward)
    {
        if (!_searchBarPanel.Visible)
        {
            OpenSearchBar(showReplace: false);
            return;
        }

        var query = _txtSearch.Text;
        if (string.IsNullOrEmpty(query))
        {
            _lblSearchCount.Text = "0 件";
            return;
        }

        var target = GetActiveSearchTarget();
        var matches = CollectMatchIndices(target.Text, query);
        if (matches.Count == 0)
        {
            _lblSearchCount.Text = "0 件";
            return;
        }

        int pickIdx;
        if (forward)
        {
            var searchFrom = target.SelectionStart + (target.SelectionLength > 0 ? 1 : 0);
            pickIdx = matches.FindIndex(i => i >= searchFrom);
            if (pickIdx < 0) pickIdx = 0;
        }
        else
        {
            var searchBefore = target.SelectionStart;
            pickIdx = matches.FindLastIndex(i => i < searchBefore);
            if (pickIdx < 0) pickIdx = matches.Count - 1;
        }

        target.Select(matches[pickIdx], query.Length);
        target.ScrollToCaret();
        _lblSearchCount.Text = $"{pickIdx + 1} / {matches.Count} 件";
    }

    private void ReplaceCurrent()
    {
        var query = _txtSearch.Text;
        if (string.IsNullOrEmpty(query)) return;

        if (!_editorVisible)
        {
            _editorVisible = true;
            ApplyPanesLayout();
            UpdateViewButtons();
        }

        var comparison = _chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (string.Equals(_editor.SelectedText, query, comparison))
        {
            _editor.SelectedText = _txtReplace.Text;
        }

        NavigateSearchMatch(forward: true);
    }

    private void ReplaceAll()
    {
        var query = _txtSearch.Text;
        if (string.IsNullOrEmpty(query)) return;

        if (!_editorVisible)
        {
            _editorVisible = true;
            ApplyPanesLayout();
            UpdateViewButtons();
        }

        var text = _editor.Text;
        var comparison = _chkMatchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var matches = CollectMatchIndices(text, query);
        if (matches.Count == 0)
        {
            _lblSearchCount.Text = "0 件";
            return;
        }

        var replacement = _txtReplace.Text;
        var sb = new StringBuilder(text.Length);
        var cursor = 0;
        foreach (var idx in matches)
        {
            sb.Append(text, cursor, idx - cursor);
            sb.Append(replacement);
            cursor = idx + query.Length;
        }
        sb.Append(text, cursor, text.Length - cursor);

        // SelectedText 置換により Ctrl+Z の 1 回で一括元戻しを可能にする
        _editor.SelectAll();
        _editor.SelectedText = sb.ToString();
        _editor.Select(0, 0);

        _statusText.Text = $"{matches.Count} 件置換しました";
        RefreshSearchCountIfVisible(jumpToFirst: false);
    }

    #endregion

    #region A2: DocBase 風執筆アシスト (装飾ショートカット・リスト自動継続・Tab インデント)

    [GeneratedRegex(@"^(?<indent>\s*)(?<bullet>[-+*])\s+\[[ xX]\]\s*(?<body>.*)$", RegexOptions.Compiled)]
    private static partial Regex GetAssistTaskRegex();

    [GeneratedRegex(@"^(?<indent>\s*)(?<bullet>[-+*])\s+(?<body>.*)$", RegexOptions.Compiled)]
    private static partial Regex GetAssistBulletRegex();

    [GeneratedRegex(@"^(?<indent>\s*)(?<num>\d+)(?<delim>[.)])\s+(?<body>.*)$", RegexOptions.Compiled)]
    private static partial Regex GetAssistNumberedRegex();

    [GeneratedRegex(@"^(?<prefix>\s*>\s*)(?<body>.*)$", RegexOptions.Compiled)]
    private static partial Regex GetAssistQuoteRegex();

    private bool HandleEditorFormattingShortcut(Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.B))
        {
            ToggleWrapSelection("**", "**");
            return true;
        }
        if (keyData == (Keys.Control | Keys.I))
        {
            ToggleWrapSelection("*", "*");
            return true;
        }
        if (keyData == (Keys.Control | Keys.E))
        {
            ToggleWrapSelection("`", "`");
            return true;
        }
        if (keyData == (Keys.Control | Keys.K))
        {
            InsertLinkTemplate();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Shift | Keys.C))
        {
            InsertCodeBlockTemplate();
            return true;
        }
        return false;
    }

    private void ToggleWrapSelection(string prefix, string suffix)
    {
        var start = _editor.SelectionStart;
        var len = _editor.SelectionLength;
        var sel = _editor.SelectedText;
        var text = _editor.Text;

        // 選択範囲自体がマーカーで囲まれている場合は解除
        if (sel.Length >= prefix.Length + suffix.Length &&
            sel.StartsWith(prefix, StringComparison.Ordinal) &&
            sel.EndsWith(suffix, StringComparison.Ordinal))
        {
            var inner = sel[prefix.Length..^suffix.Length];
            _editor.SelectedText = inner;
            _editor.Select(start, inner.Length);
            return;
        }

        // 選択範囲のすぐ外側にマーカーがある場合も解除
        if (start >= prefix.Length &&
            start + len + suffix.Length <= text.Length &&
            text.AsSpan(start - prefix.Length, prefix.Length).SequenceEqual(prefix) &&
            text.AsSpan(start + len, suffix.Length).SequenceEqual(suffix))
        {
            _editor.Select(start - prefix.Length, len + prefix.Length + suffix.Length);
            _editor.SelectedText = sel;
            _editor.Select(start - prefix.Length, len);
            return;
        }

        // マーカーを付与
        _editor.SelectedText = prefix + sel + suffix;
        if (len == 0)
        {
            _editor.Select(start + prefix.Length, 0);
        }
        else
        {
            _editor.Select(start + prefix.Length, len);
        }
    }

    private void InsertLinkTemplate()
    {
        var start = _editor.SelectionStart;
        var sel = _editor.SelectedText;

        if (!string.IsNullOrEmpty(sel) && !sel.Contains('\n'))
        {
            var inserted = $"[{sel}](https://)";
            _editor.SelectedText = inserted;
            _editor.Select(start + sel.Length + 3, "https://".Length);
        }
        else
        {
            const string placeholder = "リンクテキスト";
            var inserted = $"[{placeholder}](https://)";
            _editor.SelectedText = inserted;
            _editor.Select(start + 1, placeholder.Length);
        }
    }

    private void InsertCodeBlockTemplate()
    {
        var start = _editor.SelectionStart;
        var sel = _editor.SelectedText;
        _editor.SelectedText = $"```\n{sel}\n```";
        // 言語指定を入力できるよう開始 ``` の直後へカーソルを配置
        _editor.Select(start + 3, 0);
    }

    private void HandleEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None && _editor.SelectionLength == 0)
        {
            if (TryHandleListContinuation())
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            return;
        }

        if (e.KeyCode == Keys.Tab && (e.Modifiers == Keys.None || e.Modifiers == Keys.Shift))
        {
            if (TryHandleTabIndent((e.Modifiers & Keys.Shift) == Keys.Shift))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }
    }

    private bool TryHandleListContinuation()
    {
        var text = _editor.Text;
        var selStart = _editor.SelectionStart;
        var lineStart = selStart > 0 ? text.LastIndexOf('\n', selStart - 1) + 1 : 0;
        var lineEnd = text.IndexOf('\n', selStart);
        if (lineEnd < 0) lineEnd = text.Length;

        var fullLine = text[lineStart..lineEnd];
        var beforeCaret = text[lineStart..selStart];

        // 1. タスクリスト
        var taskFull = GetAssistTaskRegex().Match(fullLine);
        if (taskFull.Success)
        {
            if (string.IsNullOrWhiteSpace(taskFull.Groups["body"].Value))
            {
                ClearCurrentLine(lineStart, lineEnd);
                return true;
            }
            var taskBefore = GetAssistTaskRegex().Match(beforeCaret);
            if (taskBefore.Success)
            {
                _editor.SelectedText = $"\n{taskBefore.Groups["indent"].Value}{taskBefore.Groups["bullet"].Value} [ ] ";
                return true;
            }
        }

        // 2. 箇条書きリスト
        var bulletFull = GetAssistBulletRegex().Match(fullLine);
        if (bulletFull.Success)
        {
            if (string.IsNullOrWhiteSpace(bulletFull.Groups["body"].Value))
            {
                ClearCurrentLine(lineStart, lineEnd);
                return true;
            }
            var bulletBefore = GetAssistBulletRegex().Match(beforeCaret);
            if (bulletBefore.Success)
            {
                _editor.SelectedText = $"\n{bulletBefore.Groups["indent"].Value}{bulletBefore.Groups["bullet"].Value} ";
                return true;
            }
        }

        // 3. 番号付きリスト
        var numFull = GetAssistNumberedRegex().Match(fullLine);
        if (numFull.Success)
        {
            if (string.IsNullOrWhiteSpace(numFull.Groups["body"].Value))
            {
                ClearCurrentLine(lineStart, lineEnd);
                return true;
            }
            var numBefore = GetAssistNumberedRegex().Match(beforeCaret);
            if (numBefore.Success && int.TryParse(numBefore.Groups["num"].Value, out var curNum))
            {
                _editor.SelectedText = $"\n{numBefore.Groups["indent"].Value}{curNum + 1}{numBefore.Groups["delim"].Value} ";
                return true;
            }
        }

        // 4. 引用ブロック
        var quoteFull = GetAssistQuoteRegex().Match(fullLine);
        if (quoteFull.Success)
        {
            if (string.IsNullOrWhiteSpace(quoteFull.Groups["body"].Value))
            {
                ClearCurrentLine(lineStart, lineEnd);
                return true;
            }
            var quoteBefore = GetAssistQuoteRegex().Match(beforeCaret);
            if (quoteBefore.Success)
            {
                _editor.SelectedText = $"\n{quoteBefore.Groups["prefix"].Value}";
                return true;
            }
        }

        return false;
    }

    private void ClearCurrentLine(int lineStart, int lineEnd)
    {
        _editor.Select(lineStart, lineEnd - lineStart);
        _editor.SelectedText = "";
    }

    private bool TryHandleTabIndent(bool isShift)
    {
        var text = _editor.Text;
        var selStart = _editor.SelectionStart;
        var selLen = _editor.SelectionLength;

        var blockStart = selStart > 0 ? text.LastIndexOf('\n', selStart - 1) + 1 : 0;
        var selEnd = selStart + selLen;
        var lineEnd = selEnd < text.Length ? text.IndexOf('\n', selEnd) : text.Length;
        if (lineEnd < 0) lineEnd = text.Length;

        var singleLine = text[blockStart..lineEnd];
        var isListLine = GetAssistTaskRegex().IsMatch(singleLine) ||
                         GetAssistBulletRegex().IsMatch(singleLine) ||
                         GetAssistNumberedRegex().IsMatch(singleLine);

        // 単一カーソルかつ通常テキスト行での Tab は Markdown 標準の半角スペース2つを挿入
        if (!isShift && selLen == 0 && !isListLine)
        {
            _editor.SelectedText = "  ";
            return true;
        }

        var blockText = text[blockStart..lineEnd];
        var lines = blockText.Split('\n');
        var totalDeltaFirstLine = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (!isShift)
            {
                lines[i] = "  " + line;
                if (i == 0) totalDeltaFirstLine = 2;
            }
            else
            {
                if (line.StartsWith("  ", StringComparison.Ordinal))
                {
                    lines[i] = line[2..];
                    if (i == 0) totalDeltaFirstLine = -2;
                }
                else if (line.StartsWith(' ') || line.StartsWith('\t'))
                {
                    lines[i] = line[1..];
                    if (i == 0) totalDeltaFirstLine = -1;
                }
            }
        }

        var updated = string.Join('\n', lines);
        _editor.Select(blockStart, lineEnd - blockStart);
        _editor.SelectedText = updated;

        if (selLen == 0)
        {
            var newCaret = Math.Max(blockStart, selStart + totalDeltaFirstLine);
            _editor.Select(Math.Min(newCaret, _editor.TextLength), 0);
        }
        else
        {
            _editor.Select(blockStart, updated.Length);
        }
        return true;
    }

    #endregion

    #region A5: 外部ファイル更新の自動検知・リロード

    private void SetupFileWatcher(string? filePath)
    {
        StopFileWatcher();
        if (string.IsNullOrWhiteSpace(filePath)) return;

        try
        {
            var full = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(full);
            var name = Path.GetFileName(full);
            if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(name) || !Directory.Exists(dir))
            {
                return;
            }

            var watcher = new FileSystemWatcher(dir, name)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };

            FileSystemEventHandler onChanged = (_, e) => QueueWatcherCheck(e.FullPath);
            RenamedEventHandler onRenamed = (_, e) => QueueWatcherCheck(e.FullPath);

            watcher.Changed += onChanged;
            watcher.Created += onChanged;
            watcher.Renamed += onRenamed;
            _fileWatcher = watcher;
        }
        catch { }
    }

    private void StopFileWatcher()
    {
        _watcherTimer.Stop();
        if (_fileWatcher is not null)
        {
            try
            {
                _fileWatcher.EnableRaisingEvents = false;
                _fileWatcher.Dispose();
            }
            catch { }
            _fileWatcher = null;
        }
    }

    private void QueueWatcherCheck(string changedPath)
    {
        if (_currentPath is null) return;
        if (!string.Equals(Path.GetFullPath(changedPath), _currentPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (IsHandleCreated && !IsDisposed)
        {
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed)
                    {
                        _watcherTimer.Stop();
                        _watcherTimer.Start();
                    }
                }));
            }
            catch { }
        }
    }

    private void OnExternalFileChanged()
    {
        if (DateTime.UtcNow < _ignoreWatcherUntilUtc ||
            _currentPath is null ||
            !File.Exists(_currentPath) ||
            _reloadPromptOpen)
        {
            return;
        }

        try
        {
            var (contents, encoding, newLine) = ReadTextFileWithMetadata(_currentPath);
            var normalizedExternal = contents.Replace("\r\n", "\n", StringComparison.Ordinal);

            if (string.Equals(normalizedExternal, _editor.Text, StringComparison.Ordinal))
            {
                _currentEncoding = encoding;
                _currentNewLine = newLine;
                _savedText = _editor.Text;
                UpdateDirtyState();
                return;
            }

            if (!IsDirty)
            {
                ReloadEditorFromExternal(contents, encoding, newLine);
                _statusText.Text = $"{Path.GetFileName(_currentPath)} (外部更新を反映)";
                return;
            }

            _reloadPromptOpen = true;
            try
            {
                var answer = MessageBox.Show(
                    this,
                    $"ファイルが外部プログラムによって変更されました。\n編集中の内容を破棄して最新の状態を再読み込みしますか？\n\n{_currentPath}",
                    "Markle — 外部更新の検知",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer == DialogResult.Yes)
                {
                    ReloadEditorFromExternal(contents, encoding, newLine);
                    _statusText.Text = $"{Path.GetFileName(_currentPath)} (外部更新を再読込)";
                }
                else
                {
                    _savedText = normalizedExternal;
                    UpdateDirtyState();
                }
            }
            finally
            {
                _reloadPromptOpen = false;
            }
        }
        catch (IOException)
        {
            // 外部プロセスが書き込み中の場合は次回イベントを待つ
        }
        catch { }
    }

    private void ReloadEditorFromExternal(string contents, Encoding encoding, string newLine)
    {
        var scrollPos = new Point();
        if (_editor.IsHandleCreated)
        {
            NativeMethods.SendMessage(_editor.Handle, NativeMethods.EM_GETSCROLLPOS, IntPtr.Zero, ref scrollPos);
        }
        var oldCaret = _editor.SelectionStart;

        _suppressChanges = true;
        try
        {
            _editor.Text = contents;
            _currentEncoding = encoding;
            _currentNewLine = newLine;
            _savedText = _editor.Text;

            var clampedCaret = Math.Clamp(oldCaret, 0, _editor.TextLength);
            _editor.Select(clampedCaret, 0);
            if (_editor.IsHandleCreated)
            {
                NativeMethods.SendMessage(_editor.Handle, NativeMethods.EM_SETSCROLLPOS, IntPtr.Zero, ref scrollPos);
            }
        }
        finally
        {
            _suppressChanges = false;
        }

        UpdateDirtyState();
        UpdateStatus();
        RenderPreviewAsync(force: true, preserveScroll: true);
    }

    #endregion

    #region A6: 最近開いたファイル履歴

    private void AddRecentFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var full = Path.GetFullPath(path);
        _recentFiles.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        _recentFiles.Insert(0, full);
        if (_recentFiles.Count > MaxRecentFiles)
        {
            _recentFiles.RemoveRange(MaxRecentFiles, _recentFiles.Count - MaxRecentFiles);
        }
    }

    private void ShowRecentFilesMenu()
    {
        var menu = CreateThemedContextMenu();
        var existing = _recentFiles.Where(File.Exists).ToList();

        if (existing.Count == 0)
        {
            var emptyItem = new ToolStripMenuItem("(最近開いたファイルはありません)") { Enabled = false };
            menu.Items.Add(emptyItem);
        }
        else
        {
            for (var i = 0; i < existing.Count; i++)
            {
                var path = existing[i];
                var fileName = Path.GetFileName(path);
                var parent = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
                var label = string.IsNullOrEmpty(parent) ? $"{i + 1}. {fileName}" : $"{i + 1}. {fileName}  ({parent})";
                var item = new ToolStripMenuItem(label, null, (_, _) => OpenFile(path, askBeforeDiscard: true))
                {
                    ToolTipText = path
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());
            var clearItem = new ToolStripMenuItem("履歴をクリア", null, (_, _) =>
            {
                _recentFiles.Clear();
                SaveWindowState();
            });
            menu.Items.Add(clearItem);
        }

        menu.Show(_btnRecent, new Point(0, _btnRecent.Height));
    }

    #endregion
}
