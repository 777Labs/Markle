using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Markle.Windows;

internal enum AppTheme
{
    System,
    Dark,
    Light
}

internal sealed record Palette(
    Color WindowColor,
    Color SurfaceColor,
    Color BorderColor,
    Color TextColor,
    Color MutedColor,
    Color AccentColor,
    Color HeadingColor,
    Color ButtonActiveBg,
    Color ButtonActiveBorder,
    Color ButtonHoverBg,
    bool IsDark
);

internal sealed partial class MainForm : Form
{
    internal static readonly Palette DarkPalette = new(
        WindowColor: Color.FromArgb(13, 17, 23),
        SurfaceColor: Color.FromArgb(22, 27, 34),
        BorderColor: Color.FromArgb(48, 54, 61),
        TextColor: Color.FromArgb(230, 237, 243),
        MutedColor: Color.FromArgb(139, 148, 158),
        AccentColor: Color.FromArgb(126, 231, 135),
        HeadingColor: Color.FromArgb(121, 192, 255),
        ButtonActiveBg: Color.FromArgb(35, 75, 54),
        ButtonActiveBorder: Color.FromArgb(46, 160, 67),
        ButtonHoverBg: Color.FromArgb(38, 45, 54),
        IsDark: true
    );

    internal static readonly Palette LightPalette = new(
        WindowColor: Color.FromArgb(255, 255, 255),
        SurfaceColor: Color.FromArgb(246, 248, 250),
        BorderColor: Color.FromArgb(208, 215, 222),
        TextColor: Color.FromArgb(31, 35, 40),
        MutedColor: Color.FromArgb(101, 109, 118),
        AccentColor: Color.FromArgb(26, 127, 55),
        HeadingColor: Color.FromArgb(9, 105, 218),
        ButtonActiveBg: Color.FromArgb(220, 245, 230),
        ButtonActiveBorder: Color.FromArgb(31, 136, 61),
        ButtonHoverBg: Color.FromArgb(235, 238, 242),
        IsDark: false
    );

    private Palette _palette = DarkPalette;
    private AppTheme _themeMode = AppTheme.System;

    private readonly RichTextBox _editor = new();
    private readonly PreviewRichTextBox _preview = new();
    private readonly ListBox _toc = new();
    private readonly Panel _tocPanel = new();
    private readonly Label _tocHeading = new();
    private readonly SplitContainer _mainSplit = new();
    private readonly SplitContainer _split = new();
    private readonly FlowLayoutPanel _toolbar = new();
    private readonly StatusStrip _statusStrip = new();
    private readonly ToolStripStatusLabel _statusText = new("準備完了");
    private readonly ToolStripStatusLabel _statusCounts = new("") { Spring = true, TextAlign = ContentAlignment.MiddleRight };
    private readonly ToolStripButton _zoomOutButton = new("－") { AutoToolTip = true, ToolTipText = "縮小 (Ctrl + -)" };
    private readonly ToolStripButton _zoomStatusButton = new("100%") { AutoToolTip = true, ToolTipText = "ズームリセット (Ctrl + 0)" };
    private readonly ToolStripButton _zoomInButton = new("＋") { AutoToolTip = true, ToolTipText = "拡大 (Ctrl + +)" };
    private readonly ToolTip _toolTip = new();

    private readonly System.Windows.Forms.Timer _renderTimer = new() { Interval = 90 };
    private readonly System.Windows.Forms.Timer _resizeTimer = new() { Interval = 60 };
    private readonly ConcurrentQueue<string?> _incomingRequests = new();

    private readonly string _statePath;
    private string? _currentPath;
    private string _savedText = "";
    private string _currentNewLine = "\r\n";
    private Encoding _currentEncoding = new UTF8Encoding(false);
    private bool _suppressChanges;
    private bool _restoringState;
    private bool _syncingScroll;

    private int _tocWidth = 240;
    private int _preferredSplit = 560;

    private bool _tocVisible = true;
    private bool _editorVisible = true;
    private bool _previewVisible = true;
    private bool _editorWordWrap = true;

    private string _fontFamilyName = "Yu Gothic UI";
    private float _zoomFactor = 1.0f;

    private Button _btnRecent = null!;
    private Button _btnToc = null!;
    private Button _btnEditor = null!;
    private Button _btnPreview = null!;
    private Button _btnWordWrap = null!;
    private Button _btnFont = null!;
    private Button _btnTheme = null!;
    private readonly List<Button> _allButtons = [];
    private readonly List<Control> _separators = [];

    private Panel _editorContainer = null!;
    private Panel _previewContainer = null!;

    private List<TocEntry> _entries = [];
    private CancellationTokenSource? _renderCts;
    private string _lastRenderedText = "";
    private int _lastRenderedWidth = 0;

    public MainForm(string? initialPath)
    {
        Text = "Markle";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 520);
        Size = new Size(1180, 780);
        KeyPreview = true;
        AllowDrop = true;
        _statePath = AppPaths.GetSettingsPathWithMigration();
        SetApplicationIcon();

        BuildInterface();
        InitializeFeatures();

        // ウィンドウおよび各コントロール全体でドラッグ＆ドロップを受け付ける
        Control[] dropTargets =
        [
            this, _toolbar, _tocPanel, _toc, _tocHeading,
            _editorContainer, _editor, _previewContainer, _preview, _statusStrip
        ];
        foreach (var target in dropTargets)
        {
            ConfigureDrop(target);
        }

        _editor.TextChanged += (_, _) => OnEditorChanged();
        _editor.KeyDown += HandleEditorKeyDown;

        _renderTimer.Tick += (_, _) =>
        {
            _renderTimer.Stop();
            RenderPreviewAsync(force: false, preserveScroll: true);
        };

        _resizeTimer.Tick += (_, _) =>
        {
            _resizeTimer.Stop();
            RenderPreviewAsync(force: true, preserveScroll: true);
        };

        _preview.Resize += (_, _) => OnPreviewSizeChanged();

        // スプリッター操作時に即座に幅を記憶・永続化
        _mainSplit.SplitterMoved += (_, _) =>
        {
            if (!_restoringState && !_mainSplit.Panel1Collapsed && _mainSplit.SplitterDistance > 100)
            {
                _tocWidth = _mainSplit.SplitterDistance;
                SaveWindowState();
            }
            OnPreviewSizeChanged();
        };

        _split.SplitterMoved += (_, _) =>
        {
            if (!_restoringState && !_split.Panel1Collapsed && !_split.Panel2Collapsed && _split.SplitterDistance > 150)
            {
                _preferredSplit = _split.SplitterDistance;
                SaveWindowState();
            }
            OnPreviewSizeChanged();
        };

        _editor.VScroll += (_, _) => SynchronizeScrollFromEditor();
        _preview.VScroll += (_, _) => SynchronizeScrollFromPreview();
        _preview.LinkClicked += (_, e) => OpenSafeUrl(e.LinkText);
        _preview.SafeLinkRequested += OpenSafeUrl;

        // Ctrl + マウスホイールによるズーム操作
        _editor.MouseWheel += OnBoxMouseWheel;
        _preview.MouseWheel += OnBoxMouseWheel;
        _split.Panel1.MouseWheel += OnBoxMouseWheel;
        _split.Panel2.MouseWheel += OnBoxMouseWheel;

        _toc.DrawItem += DrawTocItem;
        _toc.SelectedIndexChanged += (_, _) => JumpToSelectedHeading();

        SystemEvents.UserPreferenceChanged += (_, _) =>
        {
            if (_themeMode == AppTheme.System && IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(new Action(() => ApplyTheme(AppTheme.System))); } catch { }
            }
        };

        Shown += (_, _) =>
        {
            RestoreWindowState();
            ApplyEditorWordWrap();
            ApplyTheme(_themeMode);
            ApplyPanesLayout();
            UpdateViewButtons();
            ApplyZoom();
            BeginInvoke(new Action(() =>
            {
                ApplyPreferredTocSplit();
                ApplyPreferredSplit();
            }));

            if (!string.IsNullOrWhiteSpace(initialPath))
            {
                OpenFile(initialPath, askBeforeDiscard: false);
            }
            else
            {
                UpdateTitle();
                UpdateStatus();
                RenderPreviewAsync(force: true, preserveScroll: false);
            }
            DrainIncomingRequests();
        };

        FormClosing += OnFormClosing;
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Normal && !_restoringState)
            {
                ApplyPreferredTocSplit();
                ApplyPreferredSplit();
            }
        };
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        Controls.Add(root);

        // ツールバー
        _toolbar.Dock = DockStyle.Fill;
        _toolbar.WrapContents = false;
        _toolbar.AutoScroll = true;
        _toolbar.Padding = new Padding(10, 8, 8, 5);
        _toolbar.Margin = Padding.Empty;

        // グループ 1: ファイル操作
        AddToolbarButton("新規", NewDocument);
        AddToolbarButton("開く", OpenDialog);
        _btnRecent = AddToolbarButton("履歴", ShowRecentFilesMenu, width: 58);
        _toolTip.SetToolTip(_btnRecent, "最近開いたファイル履歴を表示");
        AddToolbarButton("保存", () => Save());
        AddToolbarButton("別名保存", () => SaveAs());

        AddToolbarSeparator();

        // グループ 2: ペイン表示切替（「目次」「編集」「プレビュー」の順序を維持）
        _btnToc = AddToolbarButton("目次", ToggleToc);
        _btnEditor = AddToolbarButton("編集", ToggleEditor);
        _btnPreview = AddToolbarButton("プレビュー", TogglePreview);

        AddToolbarSeparator();

        // グループ 3: 表示・編集設定
        _btnWordWrap = AddToolbarButton("折り返し", ToggleWordWrap, width: 78);
        _toolTip.SetToolTip(_btnWordWrap, "右端で折り返す (Alt + Z)");

        _btnFont = AddToolbarButton("フォント", ShowFontMenu);
        _toolTip.SetToolTip(_btnFont, $"フォントの変更 (現在: {_fontFamilyName})");

        _btnTheme = AddToolbarButton("テーマ: システム", ShowThemeMenu);
        _toolTip.SetToolTip(_btnTheme, "カラーテーマの切り替え (システム依存 / ダーク / ライト)");

        root.Controls.Add(_toolbar, 0, 0);

        // 文書内検索・置換バー（初期非表示）
        BuildSearchBar();
        root.Controls.Add(_searchBarPanel, 0, 1);

        // 2段スプリッター構成（Level 1: 目次 | 右領域, Level 2: エディター | プレビュー）
        _mainSplit.Dock = DockStyle.Fill;
        _mainSplit.Orientation = Orientation.Vertical;
        _mainSplit.FixedPanel = FixedPanel.Panel1;
        _mainSplit.SplitterWidth = 4;

        BuildTocPanel();
        _mainSplit.Panel1.Controls.Add(_tocPanel);

        _split.Dock = DockStyle.Fill;
        _split.Orientation = Orientation.Vertical;
        _split.FixedPanel = FixedPanel.Panel1;
        _split.SplitterWidth = 4;

        _editorContainer = ConfigureTextBox(_editor, readOnly: false);
        _previewContainer = ConfigureTextBox(_preview, readOnly: true);
        _split.Panel1.Controls.Add(_editorContainer);
        _split.Panel2.Controls.Add(_previewContainer);

        _mainSplit.Panel2.Controls.Add(_split);
        root.Controls.Add(_mainSplit, 0, 2);

        // ステータスバー（文字数・ズームコントロール）
        _statusStrip.Dock = DockStyle.Fill;
        _statusStrip.SizingGrip = false;
        _statusStrip.Padding = new Padding(8, 0, 8, 0);
        _statusStrip.Items.Add(_statusText);
        _statusStrip.Items.Add(new ToolStripStatusLabel("•"));
        _statusStrip.Items.Add(_statusCounts);

        _zoomOutButton.Click += (_, _) => SetZoom(_zoomFactor - 0.1f);
        _zoomInButton.Click += (_, _) => SetZoom(_zoomFactor + 0.1f);
        _zoomStatusButton.Click += (_, _) => ShowZoomMenu();

        _statusStrip.Items.Add(new ToolStripStatusLabel(" "));
        _statusStrip.Items.Add(_zoomOutButton);
        _statusStrip.Items.Add(_zoomStatusButton);
        _statusStrip.Items.Add(_zoomInButton);

        root.Controls.Add(_statusStrip, 0, 3);
    }

    private void BuildTocPanel()
    {
        _tocPanel.Dock = DockStyle.Fill;
        _tocPanel.Padding = new Padding(10, 8, 8, 8);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _tocHeading.Text = "目次";
        _tocHeading.Dock = DockStyle.Fill;
        _tocHeading.Font = new Font("Segoe UI Semibold", 10);
        _tocHeading.TextAlign = ContentAlignment.MiddleLeft;

        _toc.Dock = DockStyle.Fill;
        _toc.BorderStyle = BorderStyle.None;
        _toc.Font = new Font("Segoe UI", 9.5f);
        _toc.DrawMode = DrawMode.OwnerDrawFixed;
        _toc.ItemHeight = 28;
        _toc.IntegralHeight = false;

        layout.Controls.Add(_tocHeading, 0, 0);
        layout.Controls.Add(_toc, 0, 1);
        _tocPanel.Controls.Add(layout);
    }

    private Panel ConfigureTextBox(RichTextBox box, bool readOnly)
    {
        var wrap = readOnly || _editorWordWrap;
        box.Dock = DockStyle.Fill;
        box.BorderStyle = BorderStyle.None;
        box.Font = new Font(_fontFamilyName, readOnly ? 10.5f : 10f);
        box.AcceptsTab = !readOnly;
        box.ReadOnly = readOnly;
        box.DetectUrls = readOnly;
        box.HideSelection = false;
        box.WordWrap = wrap;
        box.ScrollBars = wrap ? RichTextBoxScrollBars.Vertical : RichTextBoxScrollBars.Both;

        var container = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(readOnly ? 18 : 16, 8, 0, 8)
        };
        container.Controls.Add(box);
        container.Click += (_, _) => box.Focus();
        return container;
    }

    private Button AddToolbarButton(string text, Action action, int? width = null)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Width = width ?? (text.Length > 5 ? 108 : (text.Length > 3 ? 84 : 68)),
            Height = 32,
            Margin = new Padding(0, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f),
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        _allButtons.Add(button);
        _toolbar.Controls.Add(button);
        return button;
    }

    private void AddToolbarSeparator()
    {
        var sep = new Panel
        {
            Width = 1,
            Height = 22,
            Margin = new Padding(4, 5, 8, 5)
        };
        _separators.Add(sep);
        _toolbar.Controls.Add(sep);
    }

    #region テーマ管理 (ライト / ダーク / システム)

    private static bool GetSystemIsDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
            {
                return val == 0;
            }
        }
        catch { }
        return true;
    }

    private void ApplyTheme(AppTheme theme)
    {
        _themeMode = theme;
        var isDark = theme switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => GetSystemIsDarkTheme()
        };

        _palette = isDark ? DarkPalette : LightPalette;

        BackColor = _palette.WindowColor;
        ForeColor = _palette.TextColor;

        _toolbar.BackColor = _palette.SurfaceColor;

        _mainSplit.BackColor = _palette.BorderColor;
        _mainSplit.Panel1.BackColor = _palette.SurfaceColor;
        _mainSplit.Panel2.BackColor = _palette.WindowColor;

        _split.BackColor = _palette.BorderColor;
        _split.Panel1.BackColor = _palette.SurfaceColor;
        _split.Panel2.BackColor = _palette.WindowColor;

        _editorContainer.BackColor = _palette.SurfaceColor;
        _previewContainer.BackColor = _palette.WindowColor;

        _editor.BackColor = _palette.SurfaceColor;
        _editor.ForeColor = _palette.TextColor;
        _preview.BackColor = _palette.WindowColor;
        _preview.ForeColor = _palette.TextColor;
        _preview.Palette = _palette;

        _tocPanel.BackColor = _palette.SurfaceColor;
        _tocHeading.ForeColor = _palette.TextColor;
        _toc.BackColor = _palette.SurfaceColor;
        _toc.ForeColor = _palette.TextColor;
        _toc.Invalidate();

        _statusStrip.BackColor = _palette.SurfaceColor;
        _statusStrip.ForeColor = _palette.MutedColor;
        _statusText.ForeColor = _palette.MutedColor;
        _statusCounts.ForeColor = _palette.MutedColor;
        _zoomOutButton.ForeColor = _palette.TextColor;
        _zoomStatusButton.ForeColor = _palette.TextColor;
        _zoomInButton.ForeColor = _palette.TextColor;

        foreach (var sep in _separators)
        {
            sep.BackColor = _palette.BorderColor;
        }

        foreach (var btn in _allButtons)
        {
            btn.FlatAppearance.BorderColor = _palette.BorderColor;
            btn.FlatAppearance.MouseOverBackColor = _palette.ButtonHoverBg;
            btn.BackColor = _palette.SurfaceColor;
            btn.ForeColor = _palette.TextColor;
        }

        _btnTheme.Text = "テーマ: " + GetThemeLabel(_themeMode);
        _toolTip.SetToolTip(_btnTheme, $"テーマ切り替え (現在: {GetThemeLabel(_themeMode)})");

        ApplySearchBarTheme();
        UpdateTitleBarTheme(isDark);
        UpdateViewButtons();
        RenderPreviewAsync(force: true, preserveScroll: true);
    }

    private void UpdateTitleBarTheme(bool isDark)
    {
        if (!OperatingSystem.IsWindows() || !IsHandleCreated) return;
        try
        {
            var value = isDark ? 1 : 0;
            // DWMWA_USE_IMMERSIVE_DARK_MODE = 20
            DwmSetWindowAttribute(Handle, 20, ref value, sizeof(int));
        }
        catch { }
    }

    private static string GetThemeLabel(AppTheme theme) => theme switch
    {
        AppTheme.Dark => "ダーク",
        AppTheme.Light => "ライト",
        _ => "システム"
    };

    private void ShowThemeMenu()
    {
        var menu = CreateThemedContextMenu();

        var itemSystem = new ToolStripMenuItem(
            (_themeMode == AppTheme.System ? "✓ " : "    ") + "システム依存",
            null,
            (_, _) => { ApplyTheme(AppTheme.System); SaveWindowState(); });

        var itemDark = new ToolStripMenuItem(
            (_themeMode == AppTheme.Dark ? "✓ " : "    ") + "ダークモード",
            null,
            (_, _) => { ApplyTheme(AppTheme.Dark); SaveWindowState(); });

        var itemLight = new ToolStripMenuItem(
            (_themeMode == AppTheme.Light ? "✓ " : "    ") + "ライトモード",
            null,
            (_, _) => { ApplyTheme(AppTheme.Light); SaveWindowState(); });

        menu.Items.AddRange([itemSystem, itemDark, itemLight]);
        menu.Show(_btnTheme, new Point(0, _btnTheme.Height));
    }

    private ContextMenuStrip CreateThemedContextMenu()
    {
        var menu = new ContextMenuStrip
        {
            BackColor = _palette.SurfaceColor,
            ForeColor = _palette.TextColor,
            ShowImageMargin = false
        };
        menu.Closed += (_, _) =>
        {
            if (!menu.IsDisposed && IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(new Action(() => { if (!menu.IsDisposed) menu.Dispose(); })); } catch { }
            }
        };
        return menu;
    }

    #endregion

    #region ペイン表示切替・右端折り返し

    private void ToggleEditor()
    {
        _editorVisible = !_editorVisible;
        if (!_editorVisible && !_previewVisible)
        {
            _previewVisible = true;
        }
        ApplyPanesLayout();
        UpdateViewButtons();
        SaveWindowState();
    }

    private void TogglePreview()
    {
        _previewVisible = !_previewVisible;
        if (!_editorVisible && !_previewVisible)
        {
            _editorVisible = true;
        }
        ApplyPanesLayout();
        UpdateViewButtons();
        SaveWindowState();
    }

    private void SetViewMode(bool showEditor, bool showPreview)
    {
        _editorVisible = showEditor;
        _previewVisible = showPreview;
        ApplyPanesLayout();
        UpdateViewButtons();
        SaveWindowState();
    }

    private void ApplyPanesLayout()
    {
        _mainSplit.Panel1Collapsed = !_tocVisible;
        if (_tocVisible)
        {
            BeginInvoke(new Action(ApplyPreferredTocSplit));
        }

        if (_editorVisible && _previewVisible)
        {
            _split.Panel1Collapsed = false;
            _split.Panel2Collapsed = false;
            BeginInvoke(new Action(ApplyPreferredSplit));
            RenderPreviewAsync(force: true, preserveScroll: true);
        }
        else if (_editorVisible)
        {
            _split.Panel1Collapsed = false;
            _split.Panel2Collapsed = true;
            _editor.Focus();
        }
        else
        {
            _split.Panel2Collapsed = false;
            _split.Panel1Collapsed = true;
            RenderPreviewAsync(force: true, preserveScroll: true);
            _preview.Focus();
        }
    }

    private void UpdateViewButtons()
    {
        SetButtonActiveState(_btnToc, _tocVisible);
        SetButtonActiveState(_btnEditor, _editorVisible);
        SetButtonActiveState(_btnPreview, _previewVisible);
        SetButtonActiveState(_btnWordWrap, _editorWordWrap);
    }

    private void SetButtonActiveState(Button button, bool active)
    {
        if (active)
        {
            button.BackColor = _palette.ButtonActiveBg;
            button.ForeColor = _palette.AccentColor;
            button.FlatAppearance.BorderColor = _palette.ButtonActiveBorder;
        }
        else
        {
            button.BackColor = _palette.SurfaceColor;
            button.ForeColor = _palette.TextColor;
            button.FlatAppearance.BorderColor = _palette.BorderColor;
        }
    }

    private void ToggleToc()
    {
        _tocVisible = !_tocVisible;
        _mainSplit.Panel1Collapsed = !_tocVisible;
        if (_tocVisible)
        {
            BeginInvoke(new Action(ApplyPreferredTocSplit));
        }
        UpdateViewButtons();
        SaveWindowState();
    }

    private void ToggleWordWrap()
    {
        _editorWordWrap = !_editorWordWrap;
        ApplyEditorWordWrap();
        UpdateViewButtons();
        SaveWindowState();
    }

    private void ApplyEditorWordWrap()
    {
        var targetBars = _editorWordWrap ? RichTextBoxScrollBars.Vertical : RichTextBoxScrollBars.Both;
        if (_editor.WordWrap == _editorWordWrap && _editor.ScrollBars == targetBars) return;

        var selStart = _editor.SelectionStart;
        var selLen = _editor.SelectionLength;
        _suppressChanges = true;
        try
        {
            _editor.WordWrap = _editorWordWrap;
            _editor.ScrollBars = targetBars;
            _editor.AllowDrop = true;
            ReapplyZoom(_editor);
            var maxLen = _editor.TextLength;
            var safeStart = Math.Clamp(selStart, 0, maxLen);
            var safeLen = Math.Clamp(selLen, 0, Math.Max(0, maxLen - safeStart));
            _editor.Select(safeStart, safeLen);
        }
        finally
        {
            _suppressChanges = false;
        }
    }

    private void ApplyPreferredTocSplit()
    {
        if (_mainSplit.IsDisposed || _mainSplit.Panel1Collapsed || _mainSplit.ClientSize.Width <= 400) return;
        try
        {
            const int min1 = 140;
            const int min2 = 260;
            var max1 = Math.Max(min1, _mainSplit.ClientSize.Width - min2);
            _mainSplit.SplitterDistance = Math.Clamp(_tocWidth, min1, max1);
        }
        catch { }
    }

    private void ApplyPreferredSplit()
    {
        if (_split.IsDisposed || _split.Panel1Collapsed || _split.Panel2Collapsed || _split.ClientSize.Width <= 440) return;
        try
        {
            const int min1 = 200;
            const int min2 = 200;
            var max1 = Math.Max(min1, _split.ClientSize.Width - min2 - _split.SplitterWidth);
            _split.SplitterDistance = Math.Clamp(_preferredSplit, min1, max1);
        }
        catch { }
    }

    #endregion

    #region フォント選択

    private void SetFontFamily(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName)) return;
        _fontFamilyName = familyName;

        var oldEditorFont = _editor.Font;
        var oldPreviewFont = _preview.Font;

        _editor.Font = new Font(familyName, 10f);
        _preview.Font = new Font(familyName, 10.5f);

        oldEditorFont?.Dispose();
        oldPreviewFont?.Dispose();

        ReapplyZoom(_editor);
        RenderPreviewAsync(force: true, preserveScroll: true);
        _toolTip.SetToolTip(_btnFont, $"フォントの変更 (現在: {_fontFamilyName})");
        SaveWindowState();
    }

    private void ShowFontMenu()
    {
        var menu = CreateThemedContextMenu();

        var itemChoose = new ToolStripMenuItem("すべてのフォントから選択...", null, (_, _) => ShowFontDialog());
        menu.Items.Add(itemChoose);
        menu.Items.Add(new ToolStripSeparator());

        var candidates = new[]
        {
            "Yu Gothic UI",
            "メイリオ",
            "BIZ UDPゴシック",
            "Yu Gothic",
            "Cascadia Mono",
            "Cascadia Code",
            "Segoe UI",
            "MS ゴシック"
        };

        using var ifc = new InstalledFontCollection();
        var installedSet = new HashSet<string>(ifc.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

        foreach (var font in candidates)
        {
            if (installedSet.Contains(font))
            {
                var isCurrent = font.Equals(_fontFamilyName, StringComparison.OrdinalIgnoreCase);
                var item = new ToolStripMenuItem(
                    (isCurrent ? "✓ " : "    ") + font,
                    null,
                    (_, _) => SetFontFamily(font));
                menu.Items.Add(item);
            }
        }

        menu.Show(_btnFont, new Point(0, _btnFont.Height));
    }

    private void ShowFontDialog()
    {
        using var fontCopy = new Font(_fontFamilyName, 10.5f);
        using var dialog = new FontDialog
        {
            Font = fontCopy,
            ShowColor = false,
            ShowEffects = false,
            AllowScriptChange = true,
            FontMustExist = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            SetFontFamily(dialog.Font.FontFamily.Name);
        }
    }

    #endregion

    #region ズーム機能 (Ctrl + ホイール / +/-/0 / ステータスバー)

    private void SetZoom(float factor)
    {
        factor = Math.Clamp((float)Math.Round(factor, 2), 0.5f, 3.0f);
        _zoomFactor = factor;
        ApplyZoom();
        SaveWindowState();
    }

    private void ApplyZoom()
    {
        try
        {
            ReapplyZoom(_editor);
            ReapplyZoom(_preview);
            _zoomStatusButton.Text = $"{(int)Math.Round(_zoomFactor * 100)}%";
        }
        catch { }
    }

    private void ReapplyZoom(RichTextBox box)
    {
        try
        {
            // Rtf / Font / WordWrap 変更時に RichEdit 側の倍率が 1.0 へリセットされるのを確実に防止
            if (Math.Abs(_zoomFactor - 1.0f) > 0.001f)
            {
                box.ZoomFactor = 1.0f;
            }
            box.ZoomFactor = _zoomFactor;
        }
        catch { }
    }

    private void OnBoxMouseWheel(object? sender, MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) == Keys.Control)
        {
            if (e.Delta > 0)
            {
                SetZoom(_zoomFactor + 0.1f);
            }
            else if (e.Delta < 0)
            {
                SetZoom(_zoomFactor - 0.1f);
            }
            if (e is HandledMouseEventArgs he) he.Handled = true;
        }
    }

    private void ShowZoomMenu()
    {
        var menu = CreateThemedContextMenu();

        var levels = new[] { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };
        foreach (var z in levels)
        {
            var isCurrent = Math.Abs(_zoomFactor - z) < 0.05f;
            var label = $"{(int)(z * 100)}%" + (z == 1.0f ? " (標準)" : "");
            var item = new ToolStripMenuItem(
                (isCurrent ? "✓ " : "    ") + label,
                null,
                (_, _) => SetZoom(z));
            menu.Items.Add(item);
        }

        menu.Show(_statusStrip, new Point(_zoomStatusButton.Bounds.Left, _statusStrip.Height - menu.PreferredSize.Height));
    }

    #endregion

    private void OnEditorChanged()
    {
        if (_suppressChanges) return;
        _renderTimer.Stop();
        _renderTimer.Start();
        UpdateDirtyState();
        UpdateStatus();
        RefreshSearchCountIfVisible();
    }

    private void OnPreviewSizeChanged()
    {
        if (_preview.ClientSize.Width <= 0 || !_previewVisible) return;
        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    private static string? _lastOpenedUrl;
    private static long _lastOpenedUrlTick;

    internal static void OpenSafeUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return;
        if (uri.Scheme is not ("http" or "https" or "mailto")) return;

        var nowTick = Environment.TickCount64;
        if (string.Equals(_lastOpenedUrl, uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase) &&
            nowTick - _lastOpenedUrlTick < 400)
        {
            return;
        }
        _lastOpenedUrl = uri.AbsoluteUri;
        _lastOpenedUrlTick = nowTick;

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch { }
    }

    private async void RenderPreviewAsync(bool force = false, bool preserveScroll = true)
    {
        if (!_preview.IsHandleCreated || _preview.IsDisposed) return;

        var text = _editor.Text;
        var width = Math.Max(200, _preview.ClientSize.Width);

        if (!force && text == _lastRenderedText && Math.Abs(width - _lastRenderedWidth) < 8)
        {
            return;
        }

        _renderCts?.Cancel();
        var cts = new CancellationTokenSource();
        _renderCts = cts;

        try
        {
            var font = _fontFamilyName;
            var isDark = _palette.IsDark;

            // バックグラウンドスレッドで RTF を生成（UI スレッドをブロックしない）
            var result = await Task.Run(() => MarkdownRenderer.BuildRtf(text, width, font, isDark), cts.Token);
            if (cts.Token.IsCancellationRequested || IsDisposed || !_preview.IsHandleCreated) return;

            _lastRenderedText = text;
            _lastRenderedWidth = width;

            // 更新前のスクロール座標を退避
            var scrollPos = new Point();
            if (preserveScroll)
            {
                NativeMethods.SendMessage(_preview.Handle, NativeMethods.EM_GETSCROLLPOS, IntPtr.Zero, ref scrollPos);
            }

            // 再描画ロック中に RTF 反映とズーム再適用を行い、チラつきと倍率戻りを抑止
            NativeMethods.SendMessage(_preview.Handle, NativeMethods.WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);

            _preview.Rtf = result.Rtf;
            ReapplyZoom(_preview);
            _preview.ApplyRenderTokens(result.Toc, result.Tokens);

            if (preserveScroll)
            {
                NativeMethods.SendMessage(_preview.Handle, NativeMethods.EM_SETSCROLLPOS, IntPtr.Zero, ref scrollPos);
            }

            NativeMethods.SendMessage(_preview.Handle, NativeMethods.WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            _preview.Invalidate();

            UpdateToc(result.Toc);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
    }

    private void UpdateToc(List<TocEntry> newEntries)
    {
        // 行番号の更新のみ反映するため、タイトルとレベルが同一でも最新エントリ参照は保持する
        if (TocEqual(_entries, newEntries))
        {
            _entries = newEntries;
            return;
        }

        _entries = newEntries;
        _toc.BeginUpdate();
        _toc.Items.Clear();
        foreach (var entry in newEntries) _toc.Items.Add(entry);
        _toc.EndUpdate();
    }

    private static bool TocEqual(List<TocEntry> a, List<TocEntry> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Title != b[i].Title || a[i].Level != b[i].Level) return false;
        }
        return true;
    }

    private void SynchronizeScrollFromEditor()
    {
        if (_syncingScroll || !_editorVisible || !_previewVisible || !_preview.IsHandleCreated || !_editor.IsHandleCreated) return;

        try
        {
            _syncingScroll = true;

            var siEditor = new NativeMethods.SCROLLINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.SCROLLINFO>(), fMask = NativeMethods.SIF_ALL };
            NativeMethods.GetScrollInfo(_editor.Handle, NativeMethods.SB_VERT, ref siEditor);

            var siPreview = new NativeMethods.SCROLLINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.SCROLLINFO>(), fMask = NativeMethods.SIF_ALL };
            NativeMethods.GetScrollInfo(_preview.Handle, NativeMethods.SB_VERT, ref siPreview);

            var maxEditor = siEditor.nMax - (int)siEditor.nPage;
            var maxPreview = siPreview.nMax - (int)siPreview.nPage;

            if (maxEditor > 0 && maxPreview > 0)
            {
                var ratio = Math.Clamp((double)siEditor.nPos / maxEditor, 0.0, 1.0);
                var targetPreviewY = (int)Math.Round(ratio * maxPreview);

                var pt = new Point(0, targetPreviewY);
                NativeMethods.SendMessage(_preview.Handle, NativeMethods.EM_SETSCROLLPOS, IntPtr.Zero, ref pt);
            }
        }
        catch { }
        finally
        {
            _syncingScroll = false;
        }
    }

    private void SynchronizeScrollFromPreview()
    {
        if (_syncingScroll || !_editorVisible || !_previewVisible || !_preview.IsHandleCreated || !_editor.IsHandleCreated) return;

        try
        {
            _syncingScroll = true;

            var siEditor = new NativeMethods.SCROLLINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.SCROLLINFO>(), fMask = NativeMethods.SIF_ALL };
            NativeMethods.GetScrollInfo(_editor.Handle, NativeMethods.SB_VERT, ref siEditor);

            var siPreview = new NativeMethods.SCROLLINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.SCROLLINFO>(), fMask = NativeMethods.SIF_ALL };
            NativeMethods.GetScrollInfo(_preview.Handle, NativeMethods.SB_VERT, ref siPreview);

            var maxEditor = siEditor.nMax - (int)siEditor.nPage;
            var maxPreview = siPreview.nMax - (int)siPreview.nPage;

            if (maxEditor > 0 && maxPreview > 0)
            {
                var ratio = Math.Clamp((double)siPreview.nPos / maxPreview, 0.0, 1.0);
                var targetEditorY = (int)Math.Round(ratio * maxEditor);

                var pt = new Point(0, targetEditorY);
                NativeMethods.SendMessage(_editor.Handle, NativeMethods.EM_SETSCROLLPOS, IntPtr.Zero, ref pt);
            }
        }
        catch { }
        finally
        {
            _syncingScroll = false;
        }
    }

    private void DrawTocItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index >= 0 && e.Index < _toc.Items.Count && _toc.Items[e.Index] is TocEntry entry)
        {
            var indent = Math.Max(0, entry.Level - 1) * 14;
            var color = (e.State & DrawItemState.Selected) != 0 ? _palette.AccentColor : _palette.TextColor;
            TextRenderer.DrawText(e.Graphics, entry.Title, _toc.Font, new Rectangle(e.Bounds.X + 8 + indent, e.Bounds.Y, e.Bounds.Width - indent - 8, e.Bounds.Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        e.DrawFocusRectangle();
    }

    private void JumpToSelectedHeading()
    {
        if (_toc.SelectedIndex < 0 || _toc.SelectedIndex >= _entries.Count) return;
        var entry = _entries[_toc.SelectedIndex];

        // 1. プレビュー側を見出しの先頭文字位置へ正確に移動
        if (_previewVisible && _preview.IsHandleCreated)
        {
            _preview.Select(Math.Clamp(entry.PreviewCharIndex, 0, Math.Max(0, _preview.TextLength)), 0);
            _preview.ScrollToCaret();
        }

        // 2. エディター側を論理行番号ベースで正確に移動（WordWrap 有効時や同名見出しの重複でもズレない）
        if (_editorVisible && _editor.IsHandleCreated && entry.SourceLineIndex >= 0)
        {
            var charIdx = GetCharIndexForLogicalLine(_editor.Text, entry.SourceLineIndex);
            _editor.Select(charIdx, 0);
            _editor.ScrollToCaret();
        }
    }

    private void UpdateStatus()
    {
        var text = _editor.Text;
        CountWordsAndLines(text, out var words, out var lines);
        _statusText.Text = _currentPath is null ? "新規ドキュメント" : Path.GetFileName(_currentPath);
        _statusCounts.Text = $"{text.Length:N0} 文字  •  {words:N0} 単語  •  {lines:N0} 行";
    }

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
        StopFileWatcher();
        _suppressChanges = true;
        _currentPath = null;
        _currentNewLine = "\r\n";
        _currentEncoding = new UTF8Encoding(false);
        _editor.Clear();
        _savedText = "";
        _suppressChanges = false;
        UpdateDirtyState();
        UpdateStatus();
        RefreshSearchCountIfVisible();
        RenderPreviewAsync(force: true, preserveScroll: false);
        _editor.Focus();
    }

    private void OpenDialog()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog
        {
            Filter = "Markdown (*.md;*.markdown;*.mdown;*.mkdn;*.mkd;*.mdx)|*.md;*.markdown;*.mdown;*.mkdn;*.mkd;*.mdx|テキストファイル (*.txt;*.text)|*.txt;*.text|すべてのファイル (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName, askBeforeDiscard: false);
    }

    private static (string Content, Encoding Encoding, string NewLine) ReadTextFileWithMetadata(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Encoding encoding;
        string text;

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            text = encoding.GetString(bytes, 3, bytes.Length - 3);
        }
        else
        {
            try
            {
                var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                text = strictUtf8.GetString(bytes);
                encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            }
            catch (DecoderFallbackException)
            {
                encoding = Encoding.GetEncoding(932);
                text = encoding.GetString(bytes);
            }
        }

        var hasCrlf = text.Contains("\r\n", StringComparison.Ordinal);
        var hasLfOnly = !hasCrlf && text.Contains('\n');
        var newLine = hasLfOnly ? "\n" : "\r\n";
        return (text, encoding, newLine);
    }

    private void OpenFile(string path, bool askBeforeDiscard)
    {
        try
        {
            path = Path.GetFullPath(path);
            if (askBeforeDiscard && !ConfirmDiscard()) return;

            var (contents, encoding, newLine) = ReadTextFileWithMetadata(path);
            _suppressChanges = true;
            _editor.Text = contents;
            _currentPath = path;
            _currentEncoding = encoding;
            _currentNewLine = newLine;
            // RichTextBox が改行正規化した後の文字列を基準にすることで未保存誤判定を防止
            _savedText = _editor.Text;
            _suppressChanges = false;

            AddRecentFile(path);
            SetupFileWatcher(path);
            SaveWindowState();

            UpdateDirtyState();
            UpdateStatus();
            RefreshSearchCountIfVisible();
            RenderPreviewAsync(force: true, preserveScroll: false);
            _editor.SelectionStart = 0;
            _editor.SelectionLength = 0;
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
            _ignoreWatcherUntilUtc = DateTime.UtcNow.AddMilliseconds(1500);
            var normalizedLf = _editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            var textToWrite = _currentNewLine == "\r\n"
                ? normalizedLf.Replace("\n", "\r\n", StringComparison.Ordinal)
                : normalizedLf;

            File.WriteAllText(_currentPath, textToWrite, _currentEncoding);
            _savedText = _editor.Text;
            UpdateDirtyState();
            UpdateStatus();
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
        using var dialog = new SaveFileDialog
        {
            Filter = "Markdown (*.md)|*.md|テキストファイル (*.txt)|*.txt|すべてのファイル (*.*)|*.*",
            DefaultExt = "md",
            AddExtension = true,
            FileName = _currentPath is null ? "Untitled.md" : Path.GetFileName(_currentPath)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        _currentPath = Path.GetFullPath(dialog.FileName);
        if (!Save()) return false;

        AddRecentFile(_currentPath);
        SetupFileWatcher(_currentPath);
        SaveWindowState();
        return true;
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
        StopFileWatcher();
        _watcherTimer.Stop();
        _renderTimer.Stop();
        _resizeTimer.Stop();
        _renderCts?.Cancel();
    }

    private void ConfigureDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && Program.IsDroppableTextFile(files[0]))
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        };
        control.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && Program.IsDroppableTextFile(files[0]))
            {
                OpenFile(files[0], askBeforeDiscard: true);
            }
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
            if (!string.IsNullOrWhiteSpace(path) && (Program.IsMarkdownPath(path) || Program.IsDroppableTextFile(path)) && File.Exists(path))
            {
                OpenFile(path, askBeforeDiscard: true);
            }
            else
            {
                ShowAndActivate();
            }
        }
    }

    private void ShowAndActivate()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (!Visible) Show();
        Activate();
        BringToFront();
        TopMost = true;
        TopMost = false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.N)) { NewDocument(); return true; }
        if (keyData == (Keys.Control | Keys.O)) { OpenDialog(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { Save(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.S)) { SaveAs(); return true; }

        // 表示切替
        if (keyData == (Keys.Control | Keys.D1)) { SetViewMode(showEditor: true, showPreview: true); return true; }
        if (keyData == (Keys.Control | Keys.D2)) { SetViewMode(showEditor: true, showPreview: false); return true; }
        if (keyData == (Keys.Control | Keys.D3)) { SetViewMode(showEditor: false, showPreview: true); return true; }
        if (keyData == Keys.F10)
        {
            if (_editorVisible && _previewVisible) SetViewMode(showEditor: false, showPreview: true);
            else SetViewMode(showEditor: true, showPreview: true);
            return true;
        }
        if (keyData == (Keys.Control | Keys.Shift | Keys.T)) { ToggleToc(); return true; }
        if (keyData == (Keys.Alt | Keys.Z)) { ToggleWordWrap(); return true; }

        // 検索・置換ショートカット
        if (keyData == (Keys.Control | Keys.F)) { OpenSearchBar(showReplace: false); return true; }
        if (keyData == (Keys.Control | Keys.H)) { OpenSearchBar(showReplace: true); return true; }
        if (keyData == Keys.F3) { FindNextMatch(); return true; }
        if (keyData == (Keys.Shift | Keys.F3)) { FindPreviousMatch(); return true; }
        if (keyData == Keys.Escape && _searchBarPanel.Visible) { CloseSearchBar(); return true; }

        // エディター執筆アシスト装飾ショートカット
        if (_editor.Focused && HandleEditorFormattingShortcut(keyData))
        {
            return true;
        }

        // ズームショートカット
        if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add))
        {
            SetZoom(_zoomFactor + 0.1f);
            return true;
        }
        if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract))
        {
            SetZoom(_zoomFactor - 0.1f);
            return true;
        }
        if (keyData == (Keys.Control | Keys.D0) || keyData == (Keys.Control | Keys.NumPad0))
        {
            SetZoom(1.0f);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void RestoreWindowState()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            var state = JsonSerializer.Deserialize<WindowSettings>(File.ReadAllText(_statePath));
            if (state is null) return;

            _restoringState = true;

            if (state.Width >= MinimumSize.Width && state.Height >= MinimumSize.Height)
            {
                var bounds = new Rectangle(state.X, state.Y, state.Width, state.Height);
                if (Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds)))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = bounds;
                }
            }

            if (state.TocWidth >= 140 && state.TocWidth <= 600) _tocWidth = state.TocWidth;
            if (state.SplitterDistance >= 200) _preferredSplit = state.SplitterDistance;

            if (state.Maximized) WindowState = FormWindowState.Maximized;

            _tocVisible = state.TocVisible;
            _editorVisible = state.EditorVisible;
            _previewVisible = state.PreviewVisible;
            if (!_editorVisible && !_previewVisible) _editorVisible = true;

            if (!string.IsNullOrWhiteSpace(state.FontFamily)) _fontFamilyName = state.FontFamily;
            if (state.ZoomFactor >= 0.5f && state.ZoomFactor <= 3.0f) _zoomFactor = state.ZoomFactor;

            if (Enum.TryParse<AppTheme>(state.ThemeMode, out var theme)) _themeMode = theme;

            _editorWordWrap = state.EditorWordWrap;

            _recentFiles.Clear();
            if (state.RecentFiles is not null)
            {
                foreach (var f in state.RecentFiles)
                {
                    if (!string.IsNullOrWhiteSpace(f))
                    {
                        _recentFiles.Add(f);
                    }
                }
            }

            _restoringState = false;
        }
        catch { _restoringState = false; }
    }

    private void SaveWindowState()
    {
        try
        {
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var state = new WindowSettings(
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height,
                WindowState == FormWindowState.Maximized,
                _preferredSplit,
                _tocVisible,
                _editorVisible,
                _previewVisible,
                _fontFamilyName,
                _zoomFactor,
                _themeMode.ToString(),
                _tocWidth,
                _editorWordWrap,
                _recentFiles.ToList()
            );
            File.WriteAllText(_statePath, JsonSerializer.Serialize(state), new UTF8Encoding(false));
        }
        catch { }
    }

    private void SetApplicationIcon()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream("icon.ico")
                ?? assembly.GetManifestResourceStream("Markle.Windows.icon.ico");
            if (stream is not null)
            {
                Icon = new Icon(stream);
                return;
            }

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

            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            if (File.Exists(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null) Icon = extracted;
            }
        }
        catch { }
    }

    private sealed record WindowSettings(
        int X,
        int Y,
        int Width,
        int Height,
        bool Maximized,
        int SplitterDistance,
        bool TocVisible = true,
        bool EditorVisible = true,
        bool PreviewVisible = true,
        string? FontFamily = null,
        float ZoomFactor = 1.0f,
        string? ThemeMode = null,
        int TocWidth = 240,
        bool EditorWordWrap = true,
        List<string>? RecentFiles = null
    );

    internal static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Point lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetScrollInfo(IntPtr hWnd, int fnBar, ref SCROLLINFO lpsi);

        public const int WM_SETREDRAW = 0x000B;
        public const int EM_GETSCROLLPOS = 0x04DD;
        public const int EM_SETSCROLLPOS = 0x04DE;
        public const int SB_VERT = 1;
        public const uint SIF_RANGE = 0x0001;
        public const uint SIF_PAGE = 0x0002;
        public const uint SIF_POS = 0x0004;
        public const uint SIF_ALL = SIF_RANGE | SIF_PAGE | SIF_POS;

        [StructLayout(LayoutKind.Sequential)]
        public struct SCROLLINFO
        {
            public uint cbSize;
            public uint fMask;
            public int nMin;
            public int nMax;
            public uint nPage;
            public int nPos;
            public int nTrackPos;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}

internal sealed class PreviewRichTextBox : RichTextBox
{
    public sealed record BadgeSpan(int Start, int Length, string Text);
    public sealed record LinkSpan(int Start, int Length, string Url);

    private readonly List<BadgeSpan> _badges = new();
    private readonly List<LinkSpan> _links = new();
    private Palette _palette = MainForm.DarkPalette;

    public event Action<string>? SafeLinkRequested;

    public Palette Palette
    {
        get => _palette;
        set
        {
            _palette = value;
            Invalidate();
        }
    }

    /// <summary>
    /// レンダラーが生成した同期トークンを順番に照合し、目次位置・角丸バッジ座標・リンク範囲を正確に確定する。
    /// </summary>
    public void ApplyRenderTokens(List<TocEntry> toc, IReadOnlyList<SyncToken> tokens)
    {
        _badges.Clear();
        _links.Clear();

        var text = Text;
        if (string.IsNullOrEmpty(text) || tokens.Count == 0)
        {
            Invalidate();
            return;
        }

        var searchPos = 0;
        var pendingHeadings = new List<TocEntry>();

        foreach (var tok in tokens)
        {
            if (tok.Kind == SyncTokenKind.HeadingAnchor)
            {
                if (tok.TocIndex >= 0 && tok.TocIndex < toc.Count)
                {
                    var entry = toc[tok.TocIndex];
                    entry.PreviewCharIndex = searchPos;
                    pendingHeadings.Add(entry);
                }
                continue;
            }

            if (string.IsNullOrEmpty(tok.PlainText)) continue;

            var idx = text.IndexOf(tok.PlainText, searchPos, StringComparison.Ordinal);
            if (idx < 0) continue;

            if (pendingHeadings.Count > 0)
            {
                foreach (var heading in pendingHeadings)
                {
                    heading.PreviewCharIndex = idx;
                }
                pendingHeadings.Clear();
            }

            if (tok.Kind == SyncTokenKind.InlineBadge)
            {
                _badges.Add(new BadgeSpan(idx, tok.PlainText.Length, tok.Extra ?? tok.PlainText.Trim()));
            }
            else if (tok.Kind == SyncTokenKind.Hyperlink && !string.IsNullOrWhiteSpace(tok.Extra))
            {
                _links.Add(new LinkSpan(idx, tok.PlainText.Length, tok.Extra));
            }

            searchPos = idx + tok.PlainText.Length;
        }

        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var onLink = FindLinkAtPoint(e.Location) is not null;
        var desired = onLink ? Cursors.Hand : Cursors.IBeam;
        if (Cursor != desired)
        {
            Cursor = desired;
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        if (mevent.Button == MouseButtons.Left && SelectionLength == 0)
        {
            var link = FindLinkAtPoint(mevent.Location);
            if (link is not null)
            {
                SafeLinkRequested?.Invoke(link.Url);
            }
        }
    }

    private LinkSpan? FindLinkAtPoint(Point pt)
    {
        if (_links.Count == 0 || TextLength == 0) return null;
        var idx = GetCharIndexFromPosition(pt);
        foreach (var link in _links)
        {
            if (idx >= link.Start && idx < link.Start + link.Length)
            {
                var pStart = GetPositionFromCharIndex(link.Start);
                var pEnd = GetPositionFromCharIndex(Math.Min(TextLength, link.Start + link.Length));
                if (Math.Abs(pStart.Y - pEnd.Y) <= 14)
                {
                    var lineH = (int)Math.Round(24 * Math.Clamp(ZoomFactor, 0.5f, 4.0f));
                    if (pt.Y >= pStart.Y - 2 && pt.Y <= pStart.Y + lineH &&
                        pt.X >= pStart.X - 2 && pt.X <= pEnd.X + 4)
                    {
                        return link;
                    }
                }
                else
                {
                    return link;
                }
            }
        }
        return null;
    }

    private const int WM_PAINT = 0x000F;
    private const int WM_PRINT = 0x0317;
    private const int WM_PRINTCLIENT = 0x0318;
    private const int WM_VSCROLL = 0x0115;
    private const int WM_HSCROLL = 0x0114;
    private const int WM_MOUSEWHEEL = 0x020A;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg is WM_VSCROLL or WM_HSCROLL or WM_MOUSEWHEEL)
        {
            Invalidate();
            return;
        }

        if (_badges.Count == 0) return;

        if (m.Msg == WM_PAINT)
        {
            using var g = Graphics.FromHwnd(Handle);
            PaintBadges(g);
        }
        else if (m.Msg is WM_PRINT or WM_PRINTCLIENT)
        {
            if (m.WParam != IntPtr.Zero)
            {
                using var g = Graphics.FromHdc(m.WParam);
                PaintBadges(g);
            }
        }
    }

    private void PaintBadges(Graphics g)
    {
        if (_badges.Count == 0 || TextLength == 0) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var zoom = Math.Clamp(ZoomFactor, 0.5f, 4.0f);
        var badgeHeight = (int)Math.Round(18 * zoom);
        var fontSize = 9.0f * zoom;
        var radius = (int)Math.Max(2, Math.Round(3.5 * zoom));

        var bg = _palette.IsDark ? Color.FromArgb(22, 27, 34) : Color.FromArgb(239, 241, 243);
        using var bgBrush = new SolidBrush(bg);
        using var borderPen = new Pen(_palette.BorderColor, 1f);
        using var font = new Font("Consolas", fontSize, FontStyle.Regular);

        var clientH = ClientSize.Height;

        foreach (var badge in _badges)
        {
            if (badge.Start >= TextLength || badge.Start + badge.Length > TextLength) continue;

            var pStart = GetPositionFromCharIndex(badge.Start);
            var pEnd = GetPositionFromCharIndex(badge.Start + badge.Length);

            // 行またぎや座標異常時の安全ガード
            if (Math.Abs(pStart.Y - pEnd.Y) > 8) continue;

            var width = pEnd.X - pStart.X;
            if (width <= 0 || width > 600) continue;

            var badgeY = pStart.Y + (int)Math.Round(3.5 * zoom);
            if (badgeY + badgeHeight < 0 || badgeY > clientH) continue;

            var rect = new Rectangle(pStart.X, badgeY, width, badgeHeight);

            using var path = CreateRoundedRectangle(rect, radius);
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);

            // 周囲の日本語本文とベースラインを揃える垂直オフセット (+1.5px)
            var textRect = new Rectangle(rect.X, rect.Y + (int)Math.Max(1, Math.Round(1.5 * zoom)), rect.Width, rect.Height);

            TextRenderer.DrawText(
                g,
                badge.Text,
                font,
                textRect,
                _palette.AccentColor,
                Color.Transparent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
            );
        }
    }

    private static GraphicsPath CreateRoundedRectangle(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
