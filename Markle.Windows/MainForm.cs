using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Markle.Windows;

internal sealed class MainForm : Form
{
    private readonly RichTextBox _editor = new();
    private readonly RichTextBox _preview = new();
    private readonly ListBox _toc = new();
    private readonly Panel _tocPanel = new();
    private readonly TableLayoutPanel _workspace = new();
    private readonly SplitContainer _split = new();
    private readonly ToolStripStatusLabel _statusText = new("準備完了");
    private readonly ToolStripStatusLabel _statusCounts = new("") { Spring = true, TextAlign = ContentAlignment.MiddleRight };
    private readonly System.Windows.Forms.Timer _renderTimer = new() { Interval = 180 };
    private readonly ConcurrentQueue<string?> _incomingRequests = new();
    private readonly string _statePath;
    private string? _currentPath;
    private string _savedText = "";
    private bool _suppressChanges;
    private bool _tocVisible = true;
    private bool _restoringState;
    private int _preferredSplit = 560;
    private List<TocEntry> _entries = [];
    private enum ViewMode { Both, Editor, Preview }
    private ViewMode _viewMode = ViewMode.Both;

    private static readonly Color WindowColor = Color.FromArgb(13, 17, 23);
    private static readonly Color SurfaceColor = Color.FromArgb(22, 27, 34);
    private static readonly Color BorderColor = Color.FromArgb(48, 54, 61);
    private static readonly Color TextColor = Color.FromArgb(230, 237, 243);
    private static readonly Color MutedColor = Color.FromArgb(139, 148, 158);
    private static readonly Color AccentColor = Color.FromArgb(126, 231, 135);

    public MainForm(string? initialPath)
    {
        Text = "Markle";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 520);
        Size = new Size(1180, 780);
        BackColor = WindowColor;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;
        AllowDrop = true;
        _statePath = GetStatePath();
        SetApplicationIcon();

        BuildInterface();
        ConfigureDrop(this);
        ConfigureDrop(_editor);
        ConfigureDrop(_preview);
        _editor.TextChanged += (_, _) => OnEditorChanged();
        _renderTimer.Tick += (_, _) => { _renderTimer.Stop(); RenderPreview(); };
        _toc.DrawItem += DrawTocItem;
        _toc.SelectedIndexChanged += (_, _) => JumpToSelectedHeading();
        Shown += (_, _) =>
        {
            RestoreWindowState();
            BeginInvoke(new Action(ApplyPreferredSplit));
            if (!string.IsNullOrWhiteSpace(initialPath)) OpenFile(initialPath, askBeforeDiscard: false);
            else { UpdateTitle(); UpdateStatus(); RenderPreview(); }
            DrainIncomingRequests();
        };
        FormClosing += OnFormClosing;
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Normal && !_restoringState && _split.ClientSize.Width > 520)
                _preferredSplit = Math.Clamp(_split.SplitterDistance, 260, Math.Max(260, _split.ClientSize.Width - 260));
        };
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = WindowColor, Margin = Padding.Empty, Padding = Padding.Empty };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        Controls.Add(root);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, BackColor = SurfaceColor, Padding = new Padding(10, 8, 8, 5), Margin = Padding.Empty };
        AddToolbarButton(toolbar, "新規", NewDocument);
        AddToolbarButton(toolbar, "開く", OpenDialog);
        AddToolbarButton(toolbar, "保存", () => Save());
        AddToolbarButton(toolbar, "別名保存", () => SaveAs());
        AddToolbarButton(toolbar, "両ペイン", () => SetView(ViewMode.Both), accent: true);
        AddToolbarButton(toolbar, "編集", () => SetView(ViewMode.Editor));
        AddToolbarButton(toolbar, "プレビュー", () => SetView(ViewMode.Preview));
        AddToolbarButton(toolbar, "目次", ToggleToc);
        root.Controls.Add(toolbar, 0, 0);

        _workspace.Dock = DockStyle.Fill;
        _workspace.ColumnCount = 2;
        _workspace.RowCount = 1;
        _workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        _workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _workspace.BackColor = WindowColor;
        root.Controls.Add(_workspace, 0, 1);

        BuildTocPanel();
        _workspace.Controls.Add(_tocPanel, 0, 0);

        _split.Dock = DockStyle.Fill;
        _split.Orientation = Orientation.Vertical;
        _split.BackColor = BorderColor;
        _split.Panel1.BackColor = SurfaceColor;
        _split.Panel2.BackColor = WindowColor;
        _split.Panel1.Controls.Add(ConfigureTextBox(_editor, readOnly: false));
        _split.Panel2.Controls.Add(ConfigureTextBox(_preview, readOnly: true));
        _workspace.Controls.Add(_split, 1, 0);

        var status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false, BackColor = SurfaceColor, ForeColor = MutedColor, Padding = new Padding(8, 0, 8, 0) };
        status.Items.Add(_statusText);
        status.Items.Add(new ToolStripStatusLabel("•") { ForeColor = BorderColor });
        status.Items.Add(_statusCounts);
        root.Controls.Add(status, 0, 2);
    }

    private void BuildTocPanel()
    {
        _tocPanel.Dock = DockStyle.Fill;
        _tocPanel.BackColor = SurfaceColor;
        _tocPanel.Padding = new Padding(10, 8, 8, 8);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = SurfaceColor, Margin = Padding.Empty, Padding = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var heading = new Label { Text = "目次", Dock = DockStyle.Fill, Font = new Font("Segoe UI Semibold", 10), ForeColor = TextColor, TextAlign = ContentAlignment.MiddleLeft };
        _toc.Dock = DockStyle.Fill;
        _toc.BorderStyle = BorderStyle.None;
        _toc.BackColor = SurfaceColor;
        _toc.ForeColor = TextColor;
        _toc.Font = new Font("Segoe UI", 9.5f);
        _toc.DrawMode = DrawMode.OwnerDrawFixed;
        _toc.ItemHeight = 28;
        _toc.IntegralHeight = false;
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(_toc, 0, 1);
        _tocPanel.Controls.Add(layout);
    }

    private static Control ConfigureTextBox(RichTextBox box, bool readOnly)
    {
        box.Dock = DockStyle.Fill;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = readOnly ? WindowColor : SurfaceColor;
        box.ForeColor = TextColor;
        box.Font = new Font(readOnly ? "Segoe UI" : "Cascadia Mono", readOnly ? 10.5f : 10f);
        box.AcceptsTab = !readOnly;
        box.ReadOnly = readOnly;
        box.DetectUrls = readOnly;
        box.HideSelection = false;
        box.WordWrap = readOnly;
        box.ScrollBars = RichTextBoxScrollBars.Both;

        var container = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = readOnly ? WindowColor : SurfaceColor,
            Padding = new Padding(readOnly ? 18 : 16, 8, 0, 8)
        };
        container.Controls.Add(box);
        container.Click += (_, _) => box.Focus();
        return container;
    }

    private static void AddToolbarButton(FlowLayoutPanel panel, string text, Action action, bool accent = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Width = text.Length > 3 ? 84 : 68,
            Height = 32,
            Margin = new Padding(0, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = accent ? Color.FromArgb(35, 75, 54) : SurfaceColor,
            ForeColor = accent ? AccentColor : TextColor,
            Font = new Font("Segoe UI", 9f),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderColor = BorderColor;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(38, 45, 54);
        button.Click += (_, _) => action();
        panel.Controls.Add(button);
    }

    private void OnEditorChanged()
    {
        if (_suppressChanges) return;
        _renderTimer.Stop();
        _renderTimer.Start();
        UpdateDirtyState();
        UpdateStatus();
    }

    private void RenderPreview()
    {
        _entries = MarkdownRenderer.Render(_editor.Text, _preview);
        _toc.BeginUpdate();
        _toc.Items.Clear();
        foreach (var entry in _entries) _toc.Items.Add(entry);
        _toc.EndUpdate();
    }

    private void DrawTocItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index >= 0 && e.Index < _toc.Items.Count && _toc.Items[e.Index] is TocEntry entry)
        {
            var indent = Math.Max(0, entry.Level - 1) * 14;
            var color = (e.State & DrawItemState.Selected) != 0 ? AccentColor : TextColor;
            TextRenderer.DrawText(e.Graphics, entry.Title, _toc.Font, new Rectangle(e.Bounds.X + 8 + indent, e.Bounds.Y, e.Bounds.Width - indent - 8, e.Bounds.Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        e.DrawFocusRectangle();
    }

    private void JumpToSelectedHeading()
    {
        if (_toc.SelectedItem is not TocEntry entry) return;
        _preview.Select(Math.Clamp(entry.Position, 0, Math.Max(0, _preview.TextLength)), 0);
        _preview.ScrollToCaret();
    }

    private void UpdateStatus()
    {
        var text = _editor.Text;
        CountWordsAndLines(text, out var words, out var lines);
        _statusText.Text = _currentPath is null ? "新規ドキュメント" : Path.GetFileName(_currentPath);
        _statusCounts.Text = $"{text.Length:N0} 文字  •  {words:N0} 単語  •  {lines:N0} 行";
    }

    // Zero-allocation word & line counter
    private static void CountWordsAndLines(string text, out int wordCount, out int lineCount)
    {
        if (string.IsNullOrEmpty(text))
        {
            wordCount = 0;
            lineCount = 1;
            return;
        }

        var words = 0;
        var lines = 1;
        var inWord = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '\n')
            {
                lines++;
            }

            if (char.IsWhiteSpace(ch))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                words++;
            }
        }

        wordCount = words;
        lineCount = lines;
    }

    private bool IsDirty => !string.Equals(_editor.Text, _savedText, StringComparison.Ordinal);

    private void UpdateDirtyState()
    {
        var name = _currentPath is null ? "Untitled.md" : Path.GetFileName(_currentPath);
        Text = $"{(IsDirty ? "*" : "")}{name} — Markle";
    }

    private void UpdateTitle() => UpdateDirtyState();

    private void NewDocument()
    {
        if (!ConfirmDiscard()) return;
        _suppressChanges = true;
        _currentPath = null;
        _editor.Clear();
        _savedText = "";
        _suppressChanges = false;
        UpdateDirtyState(); UpdateStatus(); RenderPreview();
        _editor.Focus();
    }

    private void OpenDialog()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog { Filter = "Markdown (*.md;*.markdown;*.mdown)|*.md;*.markdown;*.mdown|All files (*.*)|*.*", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName, askBeforeDiscard: false);
    }

    private void OpenFile(string path, bool askBeforeDiscard)
    {
        try
        {
            path = Path.GetFullPath(path);
            if (askBeforeDiscard && !ConfirmDiscard()) return;
            var contents = File.ReadAllText(path, Encoding.UTF8);
            _suppressChanges = true;
            _editor.Text = contents;
            _currentPath = path;
            _savedText = contents;
            _suppressChanges = false;
            UpdateDirtyState(); UpdateStatus(); RenderPreview();
            _editor.SelectionStart = 0; _editor.SelectionLength = 0;
            _editor.Focus();
            ShowAndActivate();
        }
        catch (Exception ex)
        {
            _suppressChanges = false;
            MessageBox.Show(this, $"ファイルを開けませんでした。\n{ex.Message}", "Markle", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool Save()
    {
        if (_currentPath is null) return SaveAs();
        try
        {
            File.WriteAllText(_currentPath, _editor.Text, new UTF8Encoding(false));
            _savedText = _editor.Text;
            UpdateDirtyState(); UpdateStatus();
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"保存できませんでした。\n{ex.Message}", "Markle", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private bool SaveAs()
    {
        using var dialog = new SaveFileDialog { Filter = "Markdown (*.md)|*.md|All files (*.*)|*.*", DefaultExt = "md", AddExtension = true, FileName = _currentPath is null ? "Untitled.md" : Path.GetFileName(_currentPath) };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        _currentPath = dialog.FileName;
        return Save();
    }

    private bool ConfirmDiscard()
    {
        if (!IsDirty) return true;
        var result = MessageBox.Show(this, "未保存の変更があります。保存しますか？", "Markle", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        if (result == DialogResult.Cancel) return false;
        return result == DialogResult.No || Save();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!ConfirmDiscard()) { e.Cancel = true; return; }
        SaveWindowState();
        _renderTimer.Stop();
    }

    private void SetView(ViewMode mode)
    {
        _viewMode = mode;
        if (mode == ViewMode.Both)
        {
            _split.Panel1Collapsed = false;
            _split.Panel2Collapsed = false;
            BeginInvoke(new Action(ApplyPreferredSplit));
        }
        else if (mode == ViewMode.Editor)
        {
            _split.Panel1Collapsed = false;
            _split.Panel2Collapsed = true;
            _editor.Focus();
        }
        else
        {
            _split.Panel2Collapsed = false;
            _split.Panel1Collapsed = true;
            _preview.Focus();
        }
    }

    private void ApplyPreferredSplit()
    {
        if (_split.IsDisposed || _split.ClientSize.Width <= 520 || _split.Panel1Collapsed || _split.Panel2Collapsed) return;
        try
        {
            _split.Panel1MinSize = 240;
            _split.Panel2MinSize = 240;
            _split.SplitterDistance = Math.Clamp(_preferredSplit, _split.Panel1MinSize, _split.ClientSize.Width - _split.Panel2MinSize - _split.SplitterWidth);
        }
        catch (ArgumentOutOfRangeException) { }
    }

    private void ToggleToc()
    {
        _tocVisible = !_tocVisible;
        _tocPanel.Visible = _tocVisible;
        _workspace.ColumnStyles[0].Width = _tocVisible ? 220 : 0;
    }

    private void ConfigureDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        control.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && Program.IsMarkdownPath(files[0]))
                OpenFile(files[0], askBeforeDiscard: true);
        };
    }

    public void AcceptOpenRequest(string? path)
    {
        _incomingRequests.Enqueue(path);
        if (IsHandleCreated && !IsDisposed)
        {
            try { BeginInvoke(new Action(DrainIncomingRequests)); } catch (InvalidOperationException) { }
        }
    }

    private void DrainIncomingRequests()
    {
        while (_incomingRequests.TryDequeue(out var path))
        {
            if (!string.IsNullOrWhiteSpace(path) && Program.IsMarkdownPath(path) && File.Exists(path)) OpenFile(path, askBeforeDiscard: true);
            else ShowAndActivate();
        }
    }

    private void ShowAndActivate()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (!Visible) Show();
        Activate(); BringToFront();
        TopMost = true; TopMost = false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.N)) { NewDocument(); return true; }
        if (keyData == (Keys.Control | Keys.O)) { OpenDialog(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { Save(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.S)) { SaveAs(); return true; }
        if (keyData == (Keys.Control | Keys.D1)) { SetView(ViewMode.Both); return true; }
        if (keyData == (Keys.Control | Keys.D2)) { SetView(ViewMode.Editor); return true; }
        if (keyData == (Keys.Control | Keys.D3)) { SetView(ViewMode.Preview); return true; }
        if (keyData == Keys.F10) { SetView(_viewMode == ViewMode.Both ? ViewMode.Preview : ViewMode.Both); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.T)) { ToggleToc(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private string GetStatePath()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) local = Path.GetTempPath();
        var directory = Path.Combine(local, "Markle");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "window.json");
    }

    private void RestoreWindowState()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            var state = JsonSerializer.Deserialize<WindowSettings>(File.ReadAllText(_statePath));
            if (state is null || state.Width < MinimumSize.Width || state.Height < MinimumSize.Height) return;
            var bounds = new Rectangle(state.X, state.Y, state.Width, state.Height);
            if (!Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds))) return;
            _restoringState = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            _preferredSplit = Math.Clamp(state.SplitterDistance, 260, Math.Max(260, Width - 260));
            if (state.Maximized) WindowState = FormWindowState.Maximized;
            _restoringState = false;
        }
        catch { _restoringState = false; }
    }

    private void SaveWindowState()
    {
        try
        {
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var state = new WindowSettings(bounds.X, bounds.Y, bounds.Width, bounds.Height, WindowState == FormWindowState.Maximized, _preferredSplit);
            File.WriteAllText(_statePath, JsonSerializer.Serialize(state), new UTF8Encoding(false));
        }
        catch { }
    }

    private void SetApplicationIcon()
    {
        try
        {
            // 1. Try embedded resource (works perfectly in single-file published EXE)
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream("icon.ico")
                ?? assembly.GetManifestResourceStream("Markle.Windows.icon.ico");
            if (stream is not null)
            {
                Icon = new Icon(stream);
                return;
            }

            // 2. Try adjacent or parent directory assets/icon.ico
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var candidates = new[]
            {
                Path.Combine(baseDir, "assets", "icon.ico"),
                Path.Combine(baseDir, "..", "assets", "icon.ico"),
                Path.Combine(baseDir, "..", "..", "..", "assets", "icon.ico")
            };
            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    Icon = new Icon(candidate);
                    return;
                }
            }

            // 3. Fallback to extracting icon from the running executable
            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            if (File.Exists(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null) Icon = extracted;
            }
        }
        catch { }
    }

    private sealed record WindowSettings(int X, int Y, int Width, int Height, bool Maximized, int SplitterDistance);
}
