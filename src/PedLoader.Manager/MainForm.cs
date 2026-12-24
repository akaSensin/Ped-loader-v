using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using PedLoader.Installer;

namespace PedLoader.Manager
{
    internal sealed class MainForm : Form
    {
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 350, ReshowDelay = 150, AutoPopDelay = 6000 };

        // Header
        private readonly Label _lblTitle = new Label();
        private readonly Label _lblVersion = new Label();
        private readonly Label _lblGame = new Label();
        private readonly ThemedComboBox _cboLanguage = new ThemedComboBox();
        private readonly FlatButton _btnAccent = new FlatButton();
        private readonly FlatButton _btnText = new FlatButton();
        private readonly FlatButton _btnResetColors = new FlatButton();
        private readonly FlatButton _btnTheme = new FlatButton();
        private readonly FlatButton _btnGame = new FlatButton();

        // Left sidebar
        private readonly Label _lblPedSection = Styling.SectionLabel("Installed peds");
        private readonly Label _lblPedCount = new Label();
        private readonly InputFrame _searchFrame = new InputFrame();
        private readonly CardPanel _listCard = new CardPanel();
        private readonly PedListBox _list = new PedListBox();
        private readonly FlatButton _btnAdd = Styling.Primary("Add ped...", VectorIcon.Plus);
        private readonly FlatButton _btnRemove = Styling.Danger("Remove", VectorIcon.Trash);
        private readonly FlatButton _btnRefresh = Styling.Secondary("Refresh", VectorIcon.Refresh);
        private readonly FlatButton _btnOpen = Styling.Secondary("Open peds folder", VectorIcon.Folder);

        // Right: detail card
        private readonly Label _lblDetailSection = Styling.SectionLabel("Ped details");
        private readonly TableLayoutPanel _detailGrid = new TableLayoutPanel();
        private readonly Panel _detailEmpty = new Panel();
        private readonly Label _lblEmptyTitle = new Label();
        private readonly Label _lblEmptyHint = new Label();
        private readonly InputFrame _displayFrame = new InputFrame();
        private readonly InputFrame _modelFrame = new InputFrame();
        private readonly Label _lblKind = Styling.FieldLabel(string.Empty);
        private readonly SegmentedToggle _segKind = new SegmentedToggle("Auto", "Male", "Female", "Animal");
        private readonly ThemedComboBox _cboLayout = new ThemedComboBox();
        private readonly Label _lblMeta = Styling.FieldLabel(string.Empty);
        private readonly Label _lblFiles = Styling.FieldLabel(string.Empty);
        private readonly FlatButton _btnSave = Styling.Secondary("Save changes", VectorIcon.Save);
        private readonly Label _lblSaveNote = new Label();
        private readonly Panel _previewPane = new Panel();
        private readonly PictureBox _picPreview = new PictureBox();
        private readonly Label _lblNoPreview = new Label();
        private readonly FlatButton _btnSetPreview = Styling.Secondary("Set image...");
        private readonly FlatButton _btnClearPreview = Styling.Ghost("Clear", VectorIcon.Clear);
        private const int MaxPreviewSize = 720;

        // Right: action bar
        private readonly FlatButton _btnBuild = Styling.Primary("Build & install", VectorIcon.Build);
        private readonly Label _lblBuildHint = new Label();
        private readonly FlatButton _btnCheck = Styling.Secondary("Check install", VectorIcon.Shield);
        private readonly FlatCheckBox _chkDryRun = new FlatCheckBox();

        // Right: log card
        private readonly Label _lblLogSection = Styling.SectionLabel("Build log");
        private readonly FlatButton _btnCopyLog = Styling.Ghost("Copy", VectorIcon.Copy);
        private readonly FlatButton _btnClearLog = Styling.Ghost("Clear", VectorIcon.Clear);
        private readonly FlatButton _btnOpenLog = Styling.Ghost("Open log", VectorIcon.Folder);
        private readonly TextBox _txtLog = new TextBox();

        // Footer status bar
        private readonly Panel _statusDot = new Panel();
        private readonly Label _lblStatus = new Label();
        private readonly Label _lblCredit = new Label();

        private readonly List<KeyValuePair<Control, string>> _localized = new List<KeyValuePair<Control, string>>();
        private readonly HashSet<string> _autoSpawnModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private List<PedDefinition> _peds = new List<PedDefinition>();
        private PedDefinition _selected;
        private bool _building;
        private bool _suppress;
        private bool _dryRun;
        private bool _selectedDirty;
        private string _statusKind = "muted";
        private string _gameDir;
        private string _pedsRoot;
        private string _logPath;
        private string _settingsPath;
        private Action _layoutHeader;
        private Action _layoutActionBar;
        private Action _layoutLogHeader;
        private Control _pedTopBar;
        private Image _headerIcon;
        private bool _applyingLanguage;
        private int _logLineCount;

        public MainForm()
        {
            Text = "Ped Loader V";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1160, 740);
            MinimumSize = new Size(1000, 640);
            Font = Styling.Body;
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            try
            {
                using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream("PedLoader.Manager.app_icon.png"))
                {
                    if (stream != null) _headerIcon = Image.FromStream(stream);
                }
            }
            catch { }

            _settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PedLoader.manager.ini");

            BuildLayout();
            RegisterLocalizedControls();
            ApplyTheme();

            Shown += (s, e) => InitializeGameFolder();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Log.LineWritten -= OnLogLine;
                _headerIcon?.Dispose();
                _headerIcon = null;
                _picPreview.Image?.Dispose();
                _picPreview.Image = null;
                _tips.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_building)
            {
                MessageBox.Show(this, "A build is still running. Please wait for it to finish before closing.",
                    "Ped Loader V", MessageBoxButtons.OK, MessageBoxIcon.Information);
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DwmHelper.ApplyWindowTheme(this, Theme.Current);
        }

        private void BuildLayout()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 326f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));

            var header = BuildHeader();
            root.Controls.Add(header, 0, 0);
            root.SetColumnSpan(header, 2);

            root.Controls.Add(BuildLeftPanel(), 0, 1);
            root.Controls.Add(BuildRightPanel(), 1, 1);

            var statusBar = BuildStatusBar();
            root.Controls.Add(statusBar, 0, 2);
            root.SetColumnSpan(statusBar, 2);

            Controls.Add(root);
        }

        private Control BuildHeader()
        {
            var panel = new CardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 0f,
                ShowBottomBorderOnly = true,
                DrawBorder = true,
                Margin = new Padding(0)
            };

            // Embedded black & white Ped Loader V icon in the header.
            panel.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                var mark = new Rectangle(18, 17, 30, 30);
                if (_headerIcon != null)
                {
                    g.DrawImage(_headerIcon, mark);
                }
                else
                {
                    var p = Theme.Current;
                    GdiHelper.FillRoundedRect(g, p.SurfaceAlt, mark, 6f);
                    GdiHelper.DrawRoundedRect(g, p.BorderFocus, mark, 6f, 1f);
                }
            };

            _lblTitle.Text = "PED LOADER V";
            _lblTitle.Font = Styling.Title;
            _lblTitle.AutoSize = true;
            _lblTitle.Location = new Point(56, 12);

            _lblVersion.Text = "MANAGER";
            _lblVersion.Font = Styling.Badge;
            _lblVersion.Tag = "dim";
            _lblVersion.AutoSize = true;
            _lblVersion.Location = new Point(168, 21);

            _lblGame.Text = "Locating GTA V...";
            _lblGame.Font = Styling.Small;
            _lblGame.Tag = "muted";
            _lblGame.AutoEllipsis = true;
            _lblGame.AutoSize = false;
            _lblGame.Location = new Point(57, 36);
            _lblGame.Size = new Size(340, 18);

            // Right toolbar
            _cboLanguage.Items.AddRange(new object[] { "English", "العربية", "Русский", "Español", "Deutsch", "Português", "中文" });
            _cboLanguage.SelectedIndex = 0;
            _cboLanguage.Size = new Size(106, 28);
            _cboLanguage.SelectedIndexChanged += (s, e) => OnLanguageChanged();

            _btnAccent.Variant = ButtonVariant.Swatch;
            _btnAccent.Text = "Accent";
            _btnAccent.Font = Styling.Small;
            _btnAccent.Size = new Size(80, 30);
            _btnAccent.Click += (s, e) => PickColor(true);

            _btnText.Variant = ButtonVariant.Swatch;
            _btnText.Text = "Text";
            _btnText.Font = Styling.Small;
            _btnText.Size = new Size(68, 30);
            _btnText.Click += (s, e) => PickColor(false);

            _btnResetColors.Variant = ButtonVariant.Ghost;
            _btnResetColors.Icon = VectorIcon.Reset;
            _btnResetColors.IconOnly = true;
            _btnResetColors.Size = new Size(30, 30);
            _btnResetColors.Click += (s, e) => ResetColors();
            _tips.SetToolTip(_btnResetColors, Strings.Get("ResetColours"));

            var divider = new Panel { Tag = "divider", Size = new Size(1, 20) };

            _btnTheme.Variant = ButtonVariant.Secondary;
            _btnTheme.Icon = VectorIcon.Sun;
            _btnTheme.Text = "Light";
            _btnTheme.Font = Styling.Small;
            _btnTheme.Size = new Size(76, 30);
            _btnTheme.Click += (s, e) => ToggleTheme();

            _btnGame.Variant = ButtonVariant.Secondary;
            _btnGame.Icon = VectorIcon.Folder;
            _btnGame.Text = "Game folder";
            _btnGame.Font = Styling.Small;
            _btnGame.Size = new Size(116, 30);
            _btnGame.Click += (s, e) => ChooseGameFolder();

            panel.Controls.Add(_lblTitle);
            panel.Controls.Add(_lblVersion);
            panel.Controls.Add(_lblGame);
            panel.Controls.Add(_cboLanguage);
            panel.Controls.Add(_btnAccent);
            panel.Controls.Add(_btnText);
            panel.Controls.Add(_btnResetColors);
            panel.Controls.Add(divider);
            panel.Controls.Add(_btnTheme);
            panel.Controls.Add(_btnGame);

            _layoutHeader = () =>
            {
                _btnGame.Width = MeasureButton(_btnGame, 110, 26);
                _btnTheme.Width = MeasureButton(_btnTheme, 74, 24);
                _btnAccent.Width = MeasureButton(_btnAccent, 76, 22);
                _btnText.Width = MeasureButton(_btnText, 64, 22);

                int cy = (panel.Height - 30) / 2;
                int x = panel.Width - 18;

                _btnGame.Location = new Point(x - _btnGame.Width, cy);
                x = _btnGame.Left - 6;

                _btnTheme.Location = new Point(x - _btnTheme.Width, cy);
                x = _btnTheme.Left - 10;

                divider.Location = new Point(x - 1, (panel.Height - divider.Height) / 2);
                x = divider.Left - 10;

                _btnResetColors.Location = new Point(x - _btnResetColors.Width, cy);
                x = _btnResetColors.Left - 6;

                _btnText.Location = new Point(x - _btnText.Width, cy);
                x = _btnText.Left - 6;

                _btnAccent.Location = new Point(x - _btnAccent.Width, cy);
                x = _btnAccent.Left - 8;

                _cboLanguage.Location = new Point(x - _cboLanguage.Width, cy + 1);

                _lblVersion.Location = new Point(_lblTitle.Right + 8, 21);
                _lblVersion.Visible = _lblVersion.Right < _cboLanguage.Left - 8;
                _lblGame.Width = Math.Max(0, _cboLanguage.Left - _lblGame.Left - 14);
                _lblGame.Visible = _lblGame.Width >= 40;
            };
            panel.Resize += (s, e) => _layoutHeader();

            return panel;
        }

        private Control BuildLeftPanel()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 8, 14) };

            var topBar = new Panel { Dock = DockStyle.Top, Height = 24, Tag = "transparent" };
            _pedTopBar = topBar;
            _lblPedSection.AutoSize = false;
            _lblPedSection.AutoEllipsis = true;
            _lblPedSection.Location = new Point(2, 4);
            _lblPedSection.Size = new Size(200, 16);

            _lblPedCount.Text = "0";
            _lblPedCount.Font = Styling.Badge;
            _lblPedCount.Tag = "muted";
            _lblPedCount.TextAlign = ContentAlignment.MiddleCenter;
            _lblPedCount.Size = new Size(28, 18);
            _lblPedCount.Paint += (s, e) =>
            {
                var p = Theme.Current;
                var rect = new RectangleF(0.5f, 0.5f, _lblPedCount.Width - 2f, _lblPedCount.Height - 2f);
                GdiHelper.FillRoundedRect(e.Graphics, p.SurfaceAlt, rect, 4f);
                GdiHelper.DrawRoundedRect(e.Graphics, p.Border, rect, 4f, 1f);
                TextRenderer.DrawText(e.Graphics, _lblPedCount.Text, _lblPedCount.Font,
                    new Rectangle(0, 0, _lblPedCount.Width, _lblPedCount.Height), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            topBar.Resize += (s, e) =>
            {
                _lblPedCount.Location = new Point(topBar.Width - _lblPedCount.Width - 2, 2);
                _lblPedSection.Width = Math.Max(40, _lblPedCount.Left - _lblPedSection.Left - 8);
            };
            topBar.Controls.Add(_lblPedSection);
            topBar.Controls.Add(_lblPedCount);

            var searchSpacer = new Panel { Dock = DockStyle.Top, Height = 6, Tag = "transparent" };

            _searchFrame.Dock = DockStyle.Top;
            _searchFrame.Height = 31;
            _searchFrame.Placeholder = Strings.Get("Search");
            _searchFrame.Box.TextChanged += (s, e) => PopulateList(_selected?.Model);
            _searchFrame.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && _searchFrame.Box.Text.Length > 0)
                {
                    _searchFrame.Box.Clear();
                    e.SuppressKeyPress = true;
                }
            };

            var listSpacerTop = new Panel { Dock = DockStyle.Top, Height = 10, Tag = "transparent" };

            _listCard.Dock = DockStyle.Fill;
            _listCard.Padding = new Padding(1, 5, 1, 5);
            _listCard.AllowDrop = true;

            _list.Dock = DockStyle.Fill;
            _list.IsAutoSpawn = model => _autoSpawnModels.Contains(model);
            _list.SelectedIndexChanged += (s, e) => ShowSelected();
            _list.AllowDrop = true;
            _list.DragEnter += OnDragEnter;
            _list.DragLeave += (s, e) => { _listCard.HighlightBorder = false; _listCard.Invalidate(); };
            _list.DragDrop += OnDragDrop;
            _listCard.Controls.Add(_list);

            var listSpacerBottom = new Panel { Dock = DockStyle.Bottom, Height = 10, Tag = "transparent" };

            // Properly spaced button grid (avoids jammed Dock=Top controls).
            var buttons = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 112,
                ColumnCount = 2,
                RowCount = 3,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
            buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));

            _btnAdd.Dock = DockStyle.Fill;
            _btnAdd.Margin = new Padding(0, 0, 0, 6);
            _btnAdd.Click += (s, e) => AddPed();

            _btnRemove.Dock = DockStyle.Fill;
            _btnRemove.Margin = new Padding(0, 0, 3, 6);
            _btnRemove.Click += (s, e) => RemovePed();

            _btnRefresh.Dock = DockStyle.Fill;
            _btnRefresh.Margin = new Padding(3, 0, 0, 6);
            _btnRefresh.Click += (s, e) => ReloadPeds();

            _btnOpen.Dock = DockStyle.Fill;
            _btnOpen.Margin = new Padding(0, 0, 0, 0);
            _btnOpen.Click += (s, e) => OpenFolder(_pedsRoot);

            buttons.Controls.Add(_btnAdd, 0, 0);
            buttons.SetColumnSpan(_btnAdd, 2);
            buttons.Controls.Add(_btnRemove, 0, 1);
            buttons.Controls.Add(_btnRefresh, 1, 1);
            buttons.Controls.Add(_btnOpen, 0, 2);
            buttons.SetColumnSpan(_btnOpen, 2);

            panel.Controls.Add(_listCard);
            panel.Controls.Add(listSpacerTop);
            panel.Controls.Add(_searchFrame);
            panel.Controls.Add(searchSpacer);
            panel.Controls.Add(topBar);
            panel.Controls.Add(listSpacerBottom);
            panel.Controls.Add(buttons);

            return panel;
        }

        private Control BuildRightPanel()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(8, 14, 16, 14),
                Margin = new Padding(0)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 340f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            root.Controls.Add(BuildDetailPanel(), 0, 0);
            root.Controls.Add(BuildActionPanel(), 0, 2);
            root.Controls.Add(BuildLogPanel(), 0, 4);

            return root;
        }

        private Control BuildDetailPanel()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 14, 18, 12),
                Margin = new Padding(0)
            };

            var header = new Panel { Dock = DockStyle.Top, Height = 26, Tag = "transparent" };
            _lblDetailSection.Location = new Point(0, 4);
            header.Controls.Add(_lblDetailSection);

            _detailGrid.Dock = DockStyle.Fill;
            _detailGrid.ColumnCount = 2;
            _detailGrid.RowCount = 7;
            _detailGrid.Padding = new Padding(0, 6, 0, 4);
            _detailGrid.Margin = new Padding(0);
            _detailGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124f));
            _detailGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            void AddRow(int index, string key, Control field, int height = 34)
            {
                var caption = Styling.FieldLabel(string.IsNullOrEmpty(key) ? string.Empty : Strings.Get(key));
                _detailGrid.Controls.Add(caption, 0, index);
                _detailGrid.Controls.Add(field, 1, index);
                _detailGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
                field.Dock = DockStyle.Fill;
                field.Margin = new Padding(0, 3, 0, 3);
                if (!string.IsNullOrEmpty(key)) _localized.Add(new KeyValuePair<Control, string>(caption, key));
            }

            _modelFrame.IsReadOnly = true;
            _modelFrame.IsMono = true;

            _displayFrame.Box.TextChanged += (s, e) =>
            {
                if (!_suppress && _selected != null) _selectedDirty = true;
            };

            _segKind.SelectedIndexChanged += (s, e) =>
            {
                if (_suppress) return;
                if (_selected != null) _selectedDirty = true;
                if (_segKind.SelectedIndex == 3)
                {
                    SetStatus("Animal peds need their own .ymt metadata; without it the build will refuse this ped.", "warning");
                }
            };

            _cboLayout.Items.AddRange(new object[]
            {
                "Auto (detected)",
                "Body parts in a folder",
                "One model, no folder"
            });
            _cboLayout.SelectedIndexChanged += (s, e) =>
            {
                if (_suppress || _selected == null) return;
                _selectedDirty = true;
            };

            _lblKind.AutoEllipsis = true;
            _lblKind.Font = Styling.Body;
            _lblMeta.AutoEllipsis = true;
            _lblMeta.Font = Styling.Small;
            _lblFiles.AutoEllipsis = true;
            _lblFiles.Font = Styling.MonoSmall;

            AddRow(0, "DisplayName", _displayFrame, 37);
            AddRow(1, "Model", _modelFrame, 37);
            AddRow(2, "DetectedAs", _lblKind, 28);
            AddRow(3, "Gender", _segKind, 37);
            AddRow(4, "Layout", _cboLayout, 36);
            AddRow(5, "Metadata", _lblMeta, 30);
            AddRow(6, "Files", _lblFiles, 26);

            // Empty state shown when no ped is selected.
            _detailEmpty.Dock = DockStyle.Fill;
            _detailEmpty.Tag = "transparent";
            _detailEmpty.Visible = false;

            _lblEmptyTitle.Text = Strings.Get("NoSelectionTitle");
            _lblEmptyTitle.Font = Styling.BodyBold;
            _lblEmptyTitle.Tag = "muted";
            _lblEmptyTitle.TextAlign = ContentAlignment.BottomCenter;
            _lblEmptyTitle.Dock = DockStyle.Top;
            _lblEmptyTitle.Height = 96;

            _lblEmptyHint.Text = Strings.Get("NoSelectionHint");
            _lblEmptyHint.Font = Styling.Small;
            _lblEmptyHint.Tag = "dim";
            _lblEmptyHint.TextAlign = ContentAlignment.TopCenter;
            _lblEmptyHint.Dock = DockStyle.Fill;
            _lblEmptyHint.Padding = new Padding(40, 6, 40, 0);

            _detailEmpty.Controls.Add(_lblEmptyHint);
            _detailEmpty.Controls.Add(_lblEmptyTitle);

            // Bottom save bar inside the detail card
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 38, Tag = "transparent", Padding = new Padding(0, 6, 0, 0) };
            _lblSaveNote.Text = string.Empty;
            _lblSaveNote.Font = Styling.Small;
            _lblSaveNote.Tag = "dim";
            _lblSaveNote.Dock = DockStyle.Fill;
            _lblSaveNote.TextAlign = ContentAlignment.MiddleLeft;
            _lblSaveNote.AutoEllipsis = true;

            _btnSave.Size = new Size(138, 30);
            _btnSave.Dock = DockStyle.Right;
            _btnSave.Click += (s, e) => SaveSelected();

            footer.Controls.Add(_lblSaveNote);
            footer.Controls.Add(_btnSave);

            // Right-hand preview image column inside the detail card.
            _previewPane.Dock = DockStyle.Right;
            _previewPane.Width = 176;
            _previewPane.Padding = new Padding(14, 6, 0, 4);
            _previewPane.Tag = "transparent";

            var previewFrame = new CardPanel
            {
                Dock = DockStyle.Fill,
                UseLogSurface = true,
                Padding = new Padding(4),
                Margin = new Padding(0)
            };

            _picPreview.Dock = DockStyle.Fill;
            _picPreview.SizeMode = PictureBoxSizeMode.Zoom;
            _picPreview.BackColor = Color.Transparent;

            _lblNoPreview.Text = "No preview";
            _lblNoPreview.Font = Styling.Small;
            _lblNoPreview.Tag = "dim";
            _lblNoPreview.TextAlign = ContentAlignment.MiddleCenter;
            _lblNoPreview.Dock = DockStyle.Fill;
            _lblNoPreview.Cursor = Cursors.Hand;
            _lblNoPreview.Click += (s, e) => ChoosePreviewImage();

            _picPreview.Cursor = Cursors.Hand;
            _picPreview.Click += (s, e) => ChoosePreviewImage();

            previewFrame.Controls.Add(_lblNoPreview);
            previewFrame.Controls.Add(_picPreview);

            var previewBtns = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0, 6, 0, 0)
            };
            previewBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            previewBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34f));

            _btnSetPreview.Dock = DockStyle.Fill;
            _btnSetPreview.Font = Styling.Small;
            _btnSetPreview.Margin = new Padding(0, 0, 4, 0);
            _btnSetPreview.Click += (s, e) => ChoosePreviewImage();

            _btnClearPreview.Dock = DockStyle.Fill;
            _btnClearPreview.IconOnly = true;
            _btnClearPreview.Margin = new Padding(0);
            _btnClearPreview.Click += (s, e) => ClearPreviewImage();
            _tips.SetToolTip(_btnClearPreview, "Remove preview image");

            previewBtns.Controls.Add(_btnSetPreview, 0, 0);
            previewBtns.Controls.Add(_btnClearPreview, 1, 0);

            _previewPane.Controls.Add(previewFrame);
            _previewPane.Controls.Add(previewBtns);

            var detailBody = new Panel { Dock = DockStyle.Fill, Tag = "transparent" };
            detailBody.Controls.Add(_detailGrid);
            detailBody.Controls.Add(_previewPane);

            card.Controls.Add(detailBody);
            card.Controls.Add(_detailEmpty);
            card.Controls.Add(footer);
            card.Controls.Add(header);

            return card;
        }

        private Control BuildActionPanel()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                UseAltSurface = false,
                Padding = new Padding(16, 12, 16, 12),
                Margin = new Padding(0)
            };

            _btnBuild.Size = new Size(184, 42);
            _btnBuild.Click += (s, e) => BuildNow();

            _lblBuildHint.Text = Strings.Get("BuildHint");
            _lblBuildHint.Font = Styling.Small;
            _lblBuildHint.Tag = "muted";
            _lblBuildHint.AutoSize = false;
            _lblBuildHint.TextAlign = ContentAlignment.MiddleLeft;

            _btnCheck.Size = new Size(130, 30);
            _btnCheck.Font = Styling.Small;
            _btnCheck.Click += (s, e) => ShowStatus();

            _chkDryRun.Text = Strings.Get("VerifyOnly");
            _chkDryRun.Size = new Size(192, 22);
            _chkDryRun.CheckedChanged += (s, e) => _dryRun = _chkDryRun.Checked;

            card.Controls.Add(_btnBuild);
            card.Controls.Add(_lblBuildHint);
            card.Controls.Add(_btnCheck);
            card.Controls.Add(_chkDryRun);

            _layoutActionBar = () =>
            {
                _btnBuild.Width = Math.Max(184, MeasureButton(_btnBuild, 184, 34));
                _btnBuild.Location = new Point(16, (card.Height - _btnBuild.Height) / 2);

                _btnCheck.Width = Math.Max(124, MeasureButton(_btnCheck, 124, 28));
                int chkTextW = TextRenderer.MeasureText(_chkDryRun.Text ?? string.Empty, _chkDryRun.Font).Width;
                _chkDryRun.Width = Math.Max(170, Math.Min(320, chkTextW + 28));

                _btnCheck.Location = new Point(card.Width - _btnCheck.Width - 16, 12);
                _chkDryRun.Location = new Point(card.Width - _chkDryRun.Width - 14, 46);
                int rightEdge = Math.Min(_btnCheck.Left, _chkDryRun.Left);

                _lblBuildHint.Location = new Point(_btnBuild.Right + 16, 12);
                int hintW = rightEdge - _btnBuild.Right - 30;
                _lblBuildHint.Size = new Size(Math.Max(0, hintW), card.Height - 24);
                _lblBuildHint.Visible = hintW >= 60;
            };
            card.Resize += (s, e) => _layoutActionBar();

            return card;
        }

        private Control BuildLogPanel()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                UseLogSurface = true,
                Padding = new Padding(1),
                Margin = new Padding(0)
            };

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                Tag = "transparent",
                Padding = new Padding(14, 0, 10, 0)
            };

            var headerRule = new Panel
            {
                Dock = DockStyle.Top,
                Height = 1,
                Tag = "divider"
            };

            _lblLogSection.Location = new Point(14, 9);

            _btnCopyLog.Size = new Size(64, 22);
            _btnCopyLog.Click += (s, e) => CopyLog();

            _btnClearLog.Size = new Size(64, 22);
            _btnClearLog.Click += (s, e) => { _txtLog.Clear(); _logLineCount = 0; };

            _btnOpenLog.Size = new Size(82, 22);
            _btnOpenLog.Click += (s, e) => OpenLogFile();

            header.Controls.Add(_lblLogSection);
            header.Controls.Add(_btnCopyLog);
            header.Controls.Add(_btnClearLog);
            header.Controls.Add(_btnOpenLog);

            _layoutLogHeader = () =>
            {
                _btnOpenLog.Width = MeasureButton(_btnOpenLog, 76, 22);
                _btnClearLog.Width = MeasureButton(_btnClearLog, 58, 22);
                _btnCopyLog.Width = MeasureButton(_btnCopyLog, 58, 22);

                int cy = (header.Height - 22) / 2;
                int x = header.Width - 8;
                _btnOpenLog.Location = new Point(x - _btnOpenLog.Width, cy);
                x = _btnOpenLog.Left - 4;
                _btnClearLog.Location = new Point(x - _btnClearLog.Width, cy);
                x = _btnClearLog.Left - 4;
                _btnCopyLog.Location = new Point(x - _btnCopyLog.Width, cy);
            };
            header.Resize += (s, e) => _layoutLogHeader();

            var logPad = new Panel { Dock = DockStyle.Fill, Tag = "transparent", Padding = new Padding(14, 10, 8, 10) };

            _txtLog.Dock = DockStyle.Fill;
            _txtLog.Tag = "log";
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.WordWrap = false;
            _txtLog.Font = Styling.Mono;
            _txtLog.BorderStyle = BorderStyle.None;

            logPad.Controls.Add(_txtLog);

            card.Controls.Add(logPad);
            card.Controls.Add(headerRule);
            card.Controls.Add(header);

            return card;
        }

        private Control BuildStatusBar()
        {
            var bar = new CardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 0f,
                ShowTopBorderOnly = true,
                DrawBorder = true,
                Padding = new Padding(18, 0, 18, 0),
                Margin = new Padding(0)
            };

            _statusDot.Size = new Size(8, 8);
            _statusDot.Tag = "transparent";
            _statusDot.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var c = StatusColor();
                using (var b = new SolidBrush(c))
                {
                    e.Graphics.FillEllipse(b, 0, 0, 7, 7);
                }
            };

            _lblStatus.Text = "Ready";
            _lblStatus.Font = Styling.Small;
            _lblStatus.Tag = "muted";
            _lblStatus.AutoEllipsis = true;
            _lblStatus.AutoSize = false;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;

            _lblCredit.Text = "Made by Sensin (akaSensin on GitHub)";
            _lblCredit.Font = Styling.Small;
            _lblCredit.Tag = "dim";
            _lblCredit.AutoSize = true;
            _lblCredit.TextAlign = ContentAlignment.MiddleRight;

            bar.Controls.Add(_statusDot);
            bar.Controls.Add(_lblStatus);
            bar.Controls.Add(_lblCredit);

            bar.Resize += (s, e) =>
            {
                _statusDot.Location = new Point(18, (bar.Height - _statusDot.Height) / 2);
                _lblCredit.Location = new Point(bar.Width - _lblCredit.Width - 18, (bar.Height - _lblCredit.Height) / 2);
                _lblStatus.Location = new Point(_statusDot.Right + 8, 1);
                _lblStatus.Size = new Size(Math.Max(120, _lblCredit.Left - _lblStatus.Left - 16), bar.Height - 2);
            };

            return bar;
        }

        private Color StatusColor()
        {
            var p = Theme.Current;
            switch (_statusKind)
            {
                case "danger": return p.Danger;
                case "warning": return p.Warning;
                case "success": return p.Success;
                default: return p.TextDim;
            }
        }

        private void CopyLog()
        {
            if (string.IsNullOrEmpty(_txtLog.Text)) return;
            try
            {
                Clipboard.SetText(_txtLog.Text);
                SetStatus("Build log copied to clipboard.", "success");
            }
            catch (Exception ex)
            {
                SetStatus("Could not copy log: " + ex.Message, "danger");
            }
        }

        private void OpenLogFile()
        {
            if (string.IsNullOrEmpty(_logPath) || !File.Exists(_logPath))
            {
                SetStatus("No log file found yet.", "muted");
                return;
            }
            try { Process.Start("explorer.exe", "/select,\"" + _logPath + "\""); } catch { }
        }

        private void ShowStatus()
        {
            if (string.IsNullOrEmpty(_gameDir))
            {
                SetStatus("Choose the game folder first.", "danger");
                return;
            }

            try
            {
                var report = new List<string>();
                StatusReport.Run(_gameDir, line => report.Add(line));
                MessageBox.Show(this, string.Join(Environment.NewLine, report),
                    "Install check", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not run the check: " + ex.Message,
                    "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplyTheme()
        {
            Styling.Apply(this);
            UpdateThemeButton();
            RefreshSwatches();
            UpdateStatusAppearance();
            UpdateDetailColors();
            _list.Invalidate();
        }

        private void UpdateDetailColors()
        {
            if (_selected == null) return;
            _lblKind.ForeColor = _selected.DetectedKind == "animal"
                ? Theme.Current.Warning
                : Theme.Current.Text;
            _lblMeta.ForeColor = !string.IsNullOrEmpty(_selected.Error)
                ? Theme.Current.Danger
                : (_selected.DetectedKind == "animal" && _selected.SourceItem == null
                    ? Theme.Current.Warning
                    : Theme.Current.TextMuted);
            _lblFiles.ForeColor = Theme.Current.TextMuted;
        }

        private void RefreshSwatches()
        {
            _btnAccent.SwatchColor = Theme.Current.Accent;
            _btnText.SwatchColor = Theme.Current.Text;
            _btnAccent.Invalidate();
            _btnText.Invalidate();
        }

        private void UpdateThemeButton()
        {
            bool isDark = Theme.Current == Theme.Dark;
            _btnTheme.Text = isDark ? "Light" : "Dark";
            _btnTheme.Icon = isDark ? VectorIcon.Sun : VectorIcon.Moon;
            _btnTheme.Invalidate();
        }

        private void ToggleTheme()
        {
            Theme.Use(Theme.Current == Theme.Dark ? "light" : "dark");
            ApplyTheme();
            SaveTheme();
        }

        private void SaveTheme()
        {
            var updates = new Dictionary<string, string> { ["Theme"] = Theme.Current.Name };
            if (!string.IsNullOrWhiteSpace(_gameDir)) updates["GameFolder"] = _gameDir;
            SaveSettings(updates);
        }

        private void SaveSettings(IDictionary<string, string> updates)
        {
            try
            {
                var lines = new List<string>();
                if (File.Exists(_settingsPath)) lines.AddRange(File.ReadAllLines(_settingsPath));

                foreach (var pair in updates)
                {
                    lines.RemoveAll(l => l.StartsWith(pair.Key + "=", StringComparison.OrdinalIgnoreCase));
                    var clean = (pair.Value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
                    if (!string.IsNullOrWhiteSpace(clean)) lines.Add(pair.Key + "=" + clean);
                }

                var temp = _settingsPath + ".tmp";
                File.WriteAllLines(temp, lines);
                if (File.Exists(_settingsPath)) File.Replace(temp, _settingsPath, null);
                else File.Move(temp, _settingsPath);
            }
            catch
            {
                try { var temp = _settingsPath + ".tmp"; if (File.Exists(temp)) File.Delete(temp); } catch { }
                // Settings are a convenience; never fail the UI over them.
            }
        }

        private string LoadSetting(string key)
        {
            try
            {
                if (!File.Exists(_settingsPath)) return null;
                foreach (var line in File.ReadAllLines(_settingsPath))
                {
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring(key.Length + 1).Trim();
                    }
                }
            }
            catch
            {
                // ignore
            }
            return null;
        }

        private string IniPath
        {
            get { return string.IsNullOrEmpty(_gameDir) ? null : Path.Combine(_gameDir, "PedLoader", "PedLoader.ini"); }
        }

        private void RegisterLocalizedControls()
        {
            _localized.Add(new KeyValuePair<Control, string>(_lblPedSection, "InstalledPeds"));
            _localized.Add(new KeyValuePair<Control, string>(_lblDetailSection, "PedDetails"));
            _localized.Add(new KeyValuePair<Control, string>(_lblLogSection, "BuildLog"));
            _localized.Add(new KeyValuePair<Control, string>(_btnAdd, "AddPed"));
            _localized.Add(new KeyValuePair<Control, string>(_btnRemove, "Remove"));
            _localized.Add(new KeyValuePair<Control, string>(_btnRefresh, "Refresh"));
            _localized.Add(new KeyValuePair<Control, string>(_btnOpen, "OpenFolder"));
            _localized.Add(new KeyValuePair<Control, string>(_btnGame, "GameFolder"));
            _localized.Add(new KeyValuePair<Control, string>(_btnSave, "Save"));
            _localized.Add(new KeyValuePair<Control, string>(_btnCheck, "Check"));
            _localized.Add(new KeyValuePair<Control, string>(_chkDryRun, "VerifyOnly"));
            _localized.Add(new KeyValuePair<Control, string>(_lblBuildHint, "BuildHint"));
            _localized.Add(new KeyValuePair<Control, string>(_btnCopyLog, "CopyLog"));
            _localized.Add(new KeyValuePair<Control, string>(_btnClearLog, "ClearLog"));
            _localized.Add(new KeyValuePair<Control, string>(_btnOpenLog, "OpenLog"));
            _localized.Add(new KeyValuePair<Control, string>(_lblEmptyTitle, "NoSelectionTitle"));
            _localized.Add(new KeyValuePair<Control, string>(_lblEmptyHint, "NoSelectionHint"));
            _localized.Add(new KeyValuePair<Control, string>(_btnSetPreview, "SetImage"));
            _localized.Add(new KeyValuePair<Control, string>(_lblNoPreview, "NoPreview"));
        }

        private void ApplyLanguage()
        {
            if (_applyingLanguage || IsDisposed) return;
            _applyingLanguage = true;
            SuspendLayout();
            try
            {
                Strings.Language = CurrentLanguageCode();

                foreach (var pair in _localized)
                {
                    if (pair.Key == null || pair.Key.IsDisposed) continue;
                    var value = Strings.Get(pair.Value);
                    if (pair.Key == _lblPedSection || pair.Key == _lblDetailSection || pair.Key == _lblLogSection)
                    {
                        pair.Key.Text = value.ToUpperInvariant();
                    }
                    else
                    {
                        pair.Key.Text = value;
                    }
                }

                _searchFrame.Placeholder = Strings.Get("Search");
                _list.EmptyTitle = Strings.Get("NoPedsTitle");
                _list.EmptyHint = Strings.Get("NoPedsHint");
                _tips.SetToolTip(_btnAccent, Strings.Get("Accent"));
                _tips.SetToolTip(_btnText, Strings.Get("TextColour"));
                _tips.SetToolTip(_btnResetColors, Strings.Get("ResetColours"));

                _btnBuild.Text = _building ? Strings.Get("Building") : Strings.Get("Build");
                UpdateThemeButton();

                // Do NOT toggle Form.RightToLeftLayout at runtime: WinForms destroys
                // and recreates every child HWND, causing flicker glitches and crashes
                // with owner-drawn controls. Update reading direction smoothly instead.
                var targetRtl = Strings.RightToLeft ? RightToLeft.Yes : RightToLeft.No;
                if (_displayFrame.Box.RightToLeft != targetRtl) _displayFrame.Box.RightToLeft = targetRtl;
                if (_searchFrame.Box.RightToLeft != targetRtl) _searchFrame.Box.RightToLeft = targetRtl;

                _layoutHeader?.Invoke();
                _layoutActionBar?.Invoke();
                _layoutLogHeader?.Invoke();
            }
            finally
            {
                ResumeLayout(true);
                _applyingLanguage = false;
                Invalidate(true);
            }
        }

        private static int MeasureButton(FlatButton button, int minWidth, int extraPadding)
        {
            int textW = TextRenderer.MeasureText(button.Text ?? string.Empty, button.Font,
                new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            int iconW = (button.Icon != VectorIcon.None || button.Variant == ButtonVariant.Swatch) ? 18 : 0;
            return Math.Max(minWidth, textW + iconW + extraPadding);
        }

        private string CurrentLanguageCode()
        {
            switch (_cboLanguage.SelectedIndex)
            {
                case 1: return "ar";
                case 2: return "ru";
                case 3: return "es";
                case 4: return "de";
                case 5: return "pt";
                case 6: return "zh";
                default: return "en";
            }
        }

        private void OnLanguageChanged()
        {
            if (_suppress || _applyingLanguage) return;
            ApplyLanguage();

            if (string.IsNullOrEmpty(IniPath)) return;

            try
            {
                PedLoaderIni.Write(IniPath, new Dictionary<string, string>
                {
                    ["Language"] = CurrentLanguageCode()
                });
            }
            catch (Exception ex)
            {
                SetStatus("Could not save PedLoader.ini: " + ex.Message, "danger");
            }
        }

        private void PickColor(bool accent)
        {
            using (var dialog = new ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.AnyColor = true;
                dialog.Color = accent ? Theme.Current.Accent : Theme.Current.Text;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                if (accent) Theme.ApplyCustomColors(dialog.Color, null);
                else Theme.ApplyCustomColors(null, dialog.Color);

                ApplyTheme();
                SaveColors();
            }
        }

        private void ResetColors()
        {
            Theme.ResetColors();
            ApplyTheme();
            SaveColors();
        }

        private void SaveColors()
        {
            if (string.IsNullOrEmpty(IniPath)) return;

            try
            {
                PedLoaderIni.Write(IniPath, new Dictionary<string, string>
                {
                    ["AccentColor"] = Theme.HasCustomAccent ? ToHex(Theme.Current.Accent) : string.Empty,
                    ["TextColor"] = Theme.HasCustomText ? ToHex(Theme.Current.Text) : string.Empty
                });
            }
            catch (Exception ex)
            {
                SetStatus("Could not save PedLoader.ini: " + ex.Message, "danger");
            }
        }

        private static string ToHex(Color color)
        {
            return color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        private static Color FromHex(string value, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;

            var text = value.Trim().TrimStart('#');
            if (text.Length != 6) return fallback;

            try
            {
                int r = Convert.ToInt32(text.Substring(0, 2), 16);
                int g = Convert.ToInt32(text.Substring(2, 2), 16);
                int b = Convert.ToInt32(text.Substring(4, 2), 16);
                return Color.FromArgb(r, g, b);
            }
            catch
            {
                return fallback;
            }
        }

        private void LoadAppearance()
        {
            if (string.IsNullOrEmpty(IniPath)) return;

            var values = PedLoaderIni.ReadAll(IniPath);

            if (values.TryGetValue("Language", out var language))
            {
                _suppress = true;
                try
                {
                    switch (language.ToLowerInvariant())
                    {
                        case "ar": _cboLanguage.SelectedIndex = 1; break;
                        case "ru": _cboLanguage.SelectedIndex = 2; break;
                        case "es": _cboLanguage.SelectedIndex = 3; break;
                        case "de": _cboLanguage.SelectedIndex = 4; break;
                        case "pt": _cboLanguage.SelectedIndex = 5; break;
                        case "zh": _cboLanguage.SelectedIndex = 6; break;
                        default: _cboLanguage.SelectedIndex = 0; break;
                    }
                }
                finally
                {
                    _suppress = false;
                }
            }

            values.TryGetValue("AccentColor", out var accentHex);
            values.TryGetValue("TextColor", out var textHex);
            Color? accent = !string.IsNullOrWhiteSpace(accentHex) ? TryFromHex(accentHex) : null;
            Color? text = !string.IsNullOrWhiteSpace(textHex) ? TryFromHex(textHex) : null;

            if (accent.HasValue || text.HasValue)
            {
                Theme.ApplyCustomColors(accent, text);
            }

            ApplyLanguage();
            ApplyTheme();
        }

        private static Color? TryFromHex(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var text = value.Trim().TrimStart('#');
            if (text.Length != 6) return null;
            try
            {
                int r = Convert.ToInt32(text.Substring(0, 2), 16);
                int g = Convert.ToInt32(text.Substring(2, 2), 16);
                int b = Convert.ToInt32(text.Substring(4, 2), 16);
                return Color.FromArgb(r, g, b);
            }
            catch
            {
                return null;
            }
        }

        private void RefreshAutoSpawnCache()
        {
            _autoSpawnModels.Clear();
            if (string.IsNullOrEmpty(IniPath)) return;

            try
            {
                var values = PedLoaderIni.ReadAll(IniPath);
                if (!values.TryGetValue("AutoSpawn", out var list)) return;

                foreach (var model in PedLoaderIni.SplitList(list))
                {
                    _autoSpawnModels.Add(model);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Could not read the AutoSpawn list: " + ex.Message);
            }
        }

        private void InitializeGameFolder()
        {
            Theme.Use(LoadSetting("Theme"));
            ApplyTheme();

            var saved = LoadSetting("GameFolder");
            if (!string.IsNullOrWhiteSpace(saved) && GameLocator.IsGameFolder(saved))
            {
                SetGameFolder(saved);
                return;
            }

            try
            {
                SetGameFolder(GameLocator.Find(null));
            }
            catch
            {
                _lblGame.Text = "GTA V not found — click \"Game folder...\" to choose it.";
                SetStatus("Choose your GTA V folder to continue.", "danger");
            }
        }

        private void ChooseGameFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select the Grand Theft Auto V folder (the one that contains GTA5.exe)";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                if (!GameLocator.IsGameFolder(dialog.SelectedPath))
                {
                    MessageBox.Show(this, "That folder does not contain GTA5.exe. Pick the game folder itself.",
                        "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                SetGameFolder(dialog.SelectedPath);
                SaveTheme();
            }
        }

        private void SetGameFolder(string dir)
        {
            var normalized = GameLocator.Normalize(dir);
            var pedsRoot = BuildPipeline.DefaultPedsRoot(normalized);

            try
            {
                Directory.CreateDirectory(pedsRoot);
                PedIni.WriteReadme(pedsRoot);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot create " + pedsRoot + ": " + ex.Message, "danger");
                return;
            }

            _gameDir = normalized;
            _pedsRoot = pedsRoot;
            _lblGame.Text = "GTA V  ·  " + _gameDir;

            var runtimeDir = Path.Combine(_gameDir, "PedLoader");
            try { Directory.CreateDirectory(runtimeDir); } catch { }

            _logPath = Path.Combine(runtimeDir, "PedLoader.install.log");
            Log.Init(_logPath, true, true);
            Log.LineWritten -= OnLogLine;
            Log.LineWritten += OnLogLine;

            LoadAppearance();

            if (!File.Exists(Path.Combine(_gameDir, "ScriptHookV.dll")))
            {
                Log.Warn("ScriptHookV.dll is not in the game folder; PedLoader.asi cannot load without it.");
            }

            CopyAsiIfPresent();
            ReloadPeds();
        }

        private void CopyAsiIfPresent()
        {
            try { BuildPipeline.CopyAsi(_gameDir); }
            catch (Exception ex) { Log.Warn("Could not install PedLoader.asi: " + ex.Message); }
        }

        private void OnLogLine(string line)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(OnLogLine), line); } catch { }
                return;
            }
            if (_txtLog.IsDisposed) return;

            _txtLog.AppendText(line + Environment.NewLine);
            _logLineCount++;

            if (_logLineCount > 4000)
            {
                var text = _txtLog.Text;
                int drop = _logLineCount - 3000;
                int idx = -1;
                for (int i = 0; i < drop; i++)
                {
                    idx = text.IndexOf('\n', idx + 1);
                    if (idx < 0) break;
                }
                if (idx >= 0)
                {
                    _txtLog.Text = text.Substring(idx + 1);
                    _logLineCount = 3000;
                }
            }

            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        private void ReloadPeds()
        {
            if (string.IsNullOrEmpty(_pedsRoot)) return;

            var keepModel = _selected?.Model;
            try
            {
                _peds = PedScanner.Scan(_pedsRoot);
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, "danger");
                _peds = new List<PedDefinition>();
            }

            RefreshAutoSpawnCache();
            PopulateList(keepModel);

            var usable = _peds.Count(p => string.IsNullOrEmpty(p.Error));
            var broken = _peds.Count - usable;
            SetStatus(broken > 0
                ? usable + " usable, " + broken + " need attention"
                : usable + " ped(s) ready", broken > 0 ? "danger" : (usable > 0 ? "success" : "muted"));
        }

        private void PopulateList(string keepModel)
        {
            var query = (_searchFrame.Box.Text ?? string.Empty).Trim();
            var filtered = _peds
                .Where(p => string.IsNullOrEmpty(query) ||
                            (p.DisplayName ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            (p.Model ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            (p.DetectedKind ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _suppress = true;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var ped in filtered)
            {
                _list.Items.Add(ped);
            }
            _list.EndUpdate();
            _suppress = false;

            _lblPedCount.Text = filtered.Count == _peds.Count
                ? _peds.Count.ToString()
                : filtered.Count + "/" + _peds.Count;
            _lblPedCount.Width = Math.Max(28, TextRenderer.MeasureText(_lblPedCount.Text, _lblPedCount.Font).Width + 10);
            if (_pedTopBar != null)
            {
                _lblPedCount.Location = new Point(_pedTopBar.Width - _lblPedCount.Width - 2, 2);
                _lblPedSection.Width = Math.Max(40, _lblPedCount.Left - _lblPedSection.Left - 8);
            }
            _lblPedCount.Invalidate();

            if (keepModel != null)
            {
                var index = _list.Items.Cast<PedDefinition>()
                    .Select((p, i) => new { p, i })
                    .FirstOrDefault(x => string.Equals(x.p.Model, keepModel, StringComparison.OrdinalIgnoreCase))?.i ?? -1;

                if (index >= 0) _list.SelectedIndex = index;
            }

            if (_list.SelectedIndex < 0 && _list.Items.Count > 0) _list.SelectedIndex = 0;
            ShowSelected();
        }

        private void ShowSelected()
        {
            _selected = _list.SelectedItem as PedDefinition;
            _suppress = true;

            if (_selected == null)
            {
                _detailGrid.Visible = false;
                _previewPane.Visible = false;
                _detailEmpty.Visible = true;
                SetPreviewDisplay(null);
                _btnSave.Enabled = false;
                _btnRemove.Enabled = false;
                _lblSaveNote.Text = string.Empty;
                _suppress = false;
                return;
            }

            _detailGrid.Visible = true;
            _previewPane.Visible = true;
            _detailEmpty.Visible = false;
            LoadPreviewFor(_selected.Model);

            _displayFrame.Box.Text = _selected.DisplayName;
            _modelFrame.Box.Text = _selected.Model;

            _lblKind.Text = string.IsNullOrEmpty(_selected.DetectedKind)
                ? "-"
                : _selected.DetectedKind + "  ·  " + _selected.DetectionSource;
            _lblKind.ForeColor = _selected.DetectedKind == "animal"
                ? Theme.Current.Warning
                : Theme.Current.Text;

            _lblMeta.Text = !string.IsNullOrEmpty(_selected.Error)
                ? _selected.Error
                : (_selected.SourceItem != null
                    ? "Using the ped's own metadata"
                    : _selected.DetectedKind == "animal"
                        ? "Animal ped without .ymt metadata — the build will refuse it."
                        : "No usable metadata — built-in " + _selected.Profile + " profile");

            _lblMeta.ForeColor = !string.IsNullOrEmpty(_selected.Error)
                ? Theme.Current.Danger
                : (_selected.DetectedKind == "animal" && _selected.SourceItem == null
                    ? Theme.Current.Warning
                    : Theme.Current.TextMuted);

            var extSummary = _selected.Files
                .Select(f => Path.GetExtension(f).ToLowerInvariant())
                .Where(ext => !string.IsNullOrEmpty(ext))
                .Distinct()
                .OrderBy(ext => ext)
                .ToList();
            _lblFiles.Text = _selected.Files.Count + " asset file(s)" +
                (extSummary.Count > 0 ? "  ·  " + string.Join(", ", extSummary) : string.Empty);
            _lblFiles.ForeColor = Theme.Current.TextMuted;

            if (_selected.KindHint == "animal" || _selected.DetectedKind == "animal") _segKind.SetSelectedIndexSilent(3);
            else if (!_selected.ProfileExplicit) _segKind.SetSelectedIndexSilent(0);
            else if (_selected.Profile == "female") _segKind.SetSelectedIndexSilent(2);
            else _segKind.SetSelectedIndexSilent(1);

            if (_selected.IsStreamedGfx.HasValue)
            {
                _cboLayout.SelectedIndex = _selected.IsStreamedGfx.Value ? 1 : 2;
            }
            else
            {
                _cboLayout.SelectedIndex = 0;
            }

            _lblSaveNote.Text = _selected.FolderName != null ? "Folder: peds\\" + _selected.FolderName : string.Empty;
            _cboLayout.Enabled = !_building;
            _segKind.Enabled = !_building;
            _displayFrame.Enabled = !_building;
            _btnSetPreview.Enabled = !_building;
            _btnClearPreview.Enabled = !_building && _picPreview.Image != null;
            _btnSave.Enabled = !_building;
            _btnRemove.Enabled = !_building;
            _selectedDirty = false;
            _suppress = false;
        }

        private bool SaveSelected()
        {
            if (_selected == null) return true;

            var display = _displayFrame.Box.Text.Trim();
            if (display.Length == 0)
            {
                SetStatus("Display name cannot be empty.", "danger");
                return false;
            }

            if (display.Length > 60) display = display.Substring(0, 60);

            _selected.DisplayName = display;

            var seg = _segKind.SelectedIndex;
            var animal = seg == 3;
            _selected.KindHint = animal ? "animal" : string.Empty;

            if (animal || seg == 0)
            {
                _selected.ProfileExplicit = false;
                _selected.Profile = "male";
            }
            else
            {
                _selected.ProfileExplicit = true;
                _selected.Profile = seg == 2 ? "female" : "male";
            }

            _selected.IsStreamedGfx = _cboLayout.SelectedIndex == 0 ? (bool?)null
                : _cboLayout.SelectedIndex == 1;

            try
            {
                PedIni.Write(_selected);
                _selectedDirty = false;
                SetStatus("Saved " + _selected.Model + ".", "success");
                _lblSaveNote.Text = "Saved changes for " + _selected.Model;
                _list.Invalidate();
                return true;
            }
            catch (Exception ex)
            {
                SetStatus("Could not save ped.ini: " + ex.Message, "danger");
                return false;
            }
        }

        private string LastAddFolder
        {
            get
            {
                var saved = LoadSetting("LastAddFolder");
                if (!string.IsNullOrWhiteSpace(saved) && Directory.Exists(saved)) return saved;

                foreach (var candidate in new[]
                {
                    Path.Combine(UserProfile, "Downloads"),
                    Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    _pedsRoot
                })
                {
                    if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate)) return candidate;
                }

                return null;
            }
        }

        private static string UserProfile
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
        }

        private void SaveSetting(string key, string value)
        {
            SaveSettings(new Dictionary<string, string> { [key] = value });
        }

        private const string FolderToken = "add this folder";

        private void AddPed()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title =
                    "Select the ped's .yft (or all of its files), or press Open inside the ped folder";
                dialog.Filter =
                    "Ped files (*.yft;*.ydd;*.ytd;*.ymt;*.yld)|*.yft;*.ydd;*.ytd;*.ymt;*.yld|" +
                    "Ped model only (*.yft)|*.yft|" +
                    "All files (*.*)|*.*";
                dialog.Multiselect = true;
                dialog.ValidateNames = false;
                dialog.CheckFileExists = false;
                dialog.CheckPathExists = true;
                dialog.FileName = FolderToken;

                var start = LastAddFolder;
                if (!string.IsNullOrWhiteSpace(start)) dialog.InitialDirectory = start;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                var picked = dialog.FileNames
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .ToList();

                if (picked.Count == 0) return;

                AddPicked(picked);
            }
        }

        private void AddPicked(IList<string> picked)
        {
            var explicitFolders = new List<string>();
            var inferredFolders = new List<string>();
            var models = new List<string>();
            var modelDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var path in picked)
            {
                if (Directory.Exists(path))
                {
                    explicitFolders.Add(path);
                    continue;
                }

                var name = Path.GetFileName(path);
                if (name.Equals(FolderToken, StringComparison.OrdinalIgnoreCase))
                {
                    var parent = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(parent)) explicitFolders.Add(parent);
                    continue;
                }

                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".yft")
                {
                    models.Add(path);
                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(dir)) modelDirs.Add(Path.GetFullPath(dir));
                }
                else if (extension == ".ydd" || extension == ".ytd" || extension == ".ymt" || extension == ".yld")
                {
                    var parent = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(parent)) inferredFolders.Add(parent);
                }
                else if (File.Exists(path))
                {
                    var parent = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(parent)) inferredFolders.Add(parent);
                }
            }

            var remembered = models.Count > 0
                ? Path.GetDirectoryName(models[0])
                : (explicitFolders.FirstOrDefault() ?? inferredFolders.FirstOrDefault());
            if (!string.IsNullOrWhiteSpace(remembered)) SaveSetting("LastAddFolder", remembered);

            foreach (var model in models) AddPedFromPath(model);

            foreach (var folder in explicitFolders.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                AddPedFromPath(folder);
            }

            var explicitSet = new HashSet<string>(
                explicitFolders.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
            foreach (var folder in inferredFolders.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var full = Path.GetFullPath(folder);
                if (!modelDirs.Contains(full) && !explicitSet.Contains(full))
                {
                    AddPedFromPath(folder);
                }
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var items = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (items != null && items.Any(item => Directory.Exists(item) || IsPedFile(item)))
                {
                    e.Effect = DragDropEffects.Copy;
                    _listCard.HighlightBorder = true;
                    _listCard.Invalidate();
                    return;
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private static bool IsPedFile(string path)
        {
            if (!File.Exists(path)) return false;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".yft" || ext == ".ydd" || ext == ".ytd" || ext == ".ymt" || ext == ".yld";
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            _listCard.HighlightBorder = false;
            _listCard.Invalidate();

            var items = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (items == null) return;

            var valid = items.Where(item => Directory.Exists(item) || IsPedFile(item)).ToList();
            if (valid.Count > 0) AddPicked(valid);
        }

        private void AddPedFromPath(string pickedPath)
        {
            if (string.IsNullOrEmpty(_pedsRoot))
            {
                SetStatus("Choose the game folder first.", "danger");
                return;
            }

            var result = PedAdder.Add(pickedPath, _pedsRoot);

            if (!result.Ok && result.Candidates.Count > 1)
            {
                var pick = AskChoice("This folder contains several ped models. Which one do you want to add?", result.Candidates);
                if (pick == null) return;

                var chosen = PedSource.EnumerateFilesSafe(Path.GetFullPath(pickedPath))
                    .FirstOrDefault(f =>
                        Path.GetExtension(f).Equals(".yft", StringComparison.OrdinalIgnoreCase) &&
                        Path.GetFileNameWithoutExtension(f).Equals(pick, StringComparison.OrdinalIgnoreCase));

                if (chosen == null)
                {
                    MessageBox.Show(this, "Could not find " + pick + ".yft any more.", "PedLoader",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                result = PedAdder.Add(chosen, _pedsRoot);
            }

            if (!result.Ok)
            {
                MessageBox.Show(this, result.Message, "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Log.Warn("Add ped failed: " + (result.Message ?? string.Empty).Replace("\r\n", " "));
                return;
            }

            foreach (var warning in result.Warnings) Log.Warn(warning);
            Log.Info("Added ped " + result.Model + " (" + result.Copied + " file(s), " +
                     (result.Streamed ? "streamed" : "non-streamed") + ").");

            ReloadPeds();

            var index = _list.Items.Cast<PedDefinition>()
                .Select((p, i) => new { p, i })
                .FirstOrDefault(x => string.Equals(x.p.Model, result.Model, StringComparison.OrdinalIgnoreCase))?.i ?? -1;
            if (index >= 0) _list.SelectedIndex = index;

            SetStatus("Added " + result.Model + " (" +
                      (result.Streamed ? "body parts in a folder" : "single model") +
                      "). Set display name and type, then Build.", "success");
        }

        private string AskChoice(string message, IList<string> options)
        {
            using (var dialog = new Form())
            {
                dialog.Text = "Select ped model";
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ClientSize = new Size(420, 162);
                dialog.Font = Styling.Body;

                var label = new Label { Text = message, AutoSize = false, Location = new Point(18, 16), Size = new Size(384, 38) };
                var combo = new ThemedComboBox { Location = new Point(18, 60), Width = 384 };
                foreach (var option in options) combo.Items.Add(option);
                combo.SelectedIndex = 0;

                var ok = Styling.Primary("Add");
                ok.DialogResult = DialogResult.OK;
                ok.Location = new Point(236, 108);
                ok.Size = new Size(80, 32);

                var cancel = Styling.Secondary("Cancel");
                cancel.DialogResult = DialogResult.Cancel;
                cancel.Location = new Point(322, 108);
                cancel.Size = new Size(80, 32);

                dialog.Controls.Add(label);
                dialog.Controls.Add(combo);
                dialog.Controls.Add(ok);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;

                dialog.HandleCreated += (s, e) => DwmHelper.ApplyWindowTheme(dialog, Theme.Current);
                Styling.Apply(dialog);

                return dialog.ShowDialog(this) == DialogResult.OK ? combo.SelectedItem as string : null;
            }
        }

        private void RemovePed()
        {
            if (_selected == null) return;

            if (!IsInsidePedsRoot(_selected.FolderPath))
            {
                MessageBox.Show(this, "This ped is outside the PedLoader peds folder, so it will not be deleted.",
                    "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var confirm = MessageBox.Show(this,
                "Delete this ped folder and its files?\r\n\r\n" + _selected.FolderPath +
                "\r\n\r\nThe original mod files you downloaded are not touched.",
                "Remove ped", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes) return;

            try
            {
                var removedModel = _selected.Model;
                ClearReadOnlyAttributes(_selected.FolderPath);
                Directory.Delete(_selected.FolderPath, true);
                DeleteExistingPreviews(removedModel);
                Log.Info("Removed ped folder " + _selected.FolderPath);
                _selected = null;
                ReloadPeds();
                SetStatus("Ped removed. Build again to update the pack.", "muted");
            }
            catch (Exception ex)
            {
                SetStatus("Could not delete the folder: " + ex.Message, "danger");
            }
        }

        private static void ClearReadOnlyAttributes(string root)
        {
            foreach (var file in PedSource.EnumerateFilesSafe(root))
            {
                try
                {
                    var attr = File.GetAttributes(file);
                    if ((attr & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(file, attr & ~FileAttributes.ReadOnly);
                    }
                }
                catch { }
            }
        }

        private bool IsInsidePedsRoot(string path)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(_pedsRoot)) return false;

            try
            {
                var root = Path.GetFullPath(_pedsRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(full, root, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void BuildNow()
        {
            if (_building) return;
            if (string.IsNullOrEmpty(_gameDir))
            {
                SetStatus("Choose the game folder first.", "danger");
                return;
            }

            if (_selected != null && _selectedDirty && !SaveSelected())
            {
                return;
            }

            if (BuildPipeline.IsGameRunning())
            {
                MessageBox.Show(this, "GTA V is running. Close the game, then build again.",
                    "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var target = BuildPipeline.ResolveTarget(_gameDir, "auto");
            bool allowBase = false;
            bool noRegister = false;

            if (target == "base" && !_dryRun)
            {
                var answer = MessageBox.Show(this,
                    "No mods\\update\\update.rpf was found.\r\n\r\n" +
                    "PedLoader can patch the base game update.rpf, but that changes original game files.\r\n\r\n" +
                    "Yes  = patch the base game\r\n" +
                    "No   = build the pack but do not register it\r\n" +
                    "Cancel = do nothing",
                    "Where should the pack be installed?",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.Yes) allowBase = true;
                else noRegister = true;
            }

            _building = true;
            _btnBuild.Enabled = false;
            _btnBuild.Text = Strings.Get("Building");
            SetEditingEnabled(false);
            SetStatus("Building...", "warning");
            Log.Info("---------- Build started ----------");

            var request = new BuildRequest
            {
                GameDir = _gameDir,
                PedsRoot = _pedsRoot,
                Target = "auto",
                DryRun = _dryRun,
                NoRegister = noRegister,
                AllowBase = allowBase
            };

            Task.Run(() => BuildPipeline.Run(request))
                .ContinueWith(task => OnBuildFinished(task, request), TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void OnBuildFinished(Task<BuildResult> task, BuildRequest request)
        {
            if (IsDisposed || Disposing) return;

            _building = false;
            _btnBuild.Enabled = true;
            _btnBuild.Text = Strings.Get("Build");
            SetEditingEnabled(true);

            BuildResult result;
            try
            {
                result = task.Result;
            }
            catch (Exception ex)
            {
                var root = ex is AggregateException agg ? agg.GetBaseException() : ex;
                Log.Error("Build failed: " + root.Message);
                SetStatus("Build failed. See the log.", "danger");
                MessageBox.Show(this, "Build failed:\r\n\r\n" + root.Message, "PedLoader",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            ReloadPeds();

            if (result.ExitCode == BuildPipeline.ExitOk)
            {
                var message = request.DryRun
                    ? "Verification passed. No files were changed."
                    : "Pack installed and registered.\r\n\r\nRestart GTA V, then press L in game.";

                SetStatus(request.DryRun ? "Verification passed." : "Build complete — restart the game.", "success");
                MessageBox.Show(this, message + "\r\n\r\nPeds: " + result.Installed.Count +
                    (result.Rejected.Count > 0 ? "\r\nSkipped: " + result.Rejected.Count : ""),
                    "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                var reason = result.ExitCode == BuildPipeline.ExitNoPeds
                    ? "No usable peds were found."
                    : result.ExitCode == BuildPipeline.ExitRegisterFailed
                        ? "The pack was built but could not be registered in dlclist.xml."
                        : "The build did not complete.";

                SetStatus(reason, "danger");
                MessageBox.Show(this, reason + "\r\n\r\nSee the build log below or PedLoader\\PedLoader.install.log.",
                    "PedLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SetEditingEnabled(bool enabled)
        {
            _btnAdd.Enabled = enabled;
            _btnRemove.Enabled = enabled && _selected != null;
            _btnRefresh.Enabled = enabled;
            _btnSave.Enabled = enabled && _selected != null;
            _btnCheck.Enabled = enabled;
            _chkDryRun.Enabled = enabled;
            _list.Enabled = enabled;
            _displayFrame.Enabled = enabled && _selected != null;
            _segKind.Enabled = enabled && _selected != null;
            _cboLayout.Enabled = enabled && _selected != null;
            _btnSetPreview.Enabled = enabled && _selected != null;
            _btnClearPreview.Enabled = enabled && _selected != null && _picPreview.Image != null;
        }

        private void SetStatus(string text, string kind)
        {
            _lblStatus.Text = text;
            _statusKind = kind ?? "muted";
            UpdateStatusAppearance();
        }

        private void UpdateStatusAppearance()
        {
            var p = Theme.Current;
            _lblStatus.ForeColor = _statusKind == "danger" ? p.Danger
                : _statusKind == "warning" ? p.Warning
                : _statusKind == "success" ? p.Success
                : p.TextMuted;
            _statusDot.Invalidate();
        }

        private void OpenFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            try { Process.Start("explorer.exe", "\"" + path + "\""); } catch { }
        }

        private string PreviewsDir
        {
            get { return string.IsNullOrEmpty(_gameDir) ? null : Path.Combine(_gameDir, "PedLoader", "previews"); }
        }

        private string FindPreviewPath(string model)
        {
            if (string.IsNullOrEmpty(PreviewsDir) || string.IsNullOrEmpty(model)) return null;
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
            {
                var path = Path.Combine(PreviewsDir, model + ext);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private void SetPreviewDisplay(Image img)
        {
            var old = _picPreview.Image;
            _picPreview.Image = img;
            old?.Dispose();
            _lblNoPreview.Visible = img == null;
            _btnClearPreview.Enabled = img != null && !_building;
        }

        private void LoadPreviewFor(string model)
        {
            var path = FindPreviewPath(model);
            if (path == null)
            {
                SetPreviewDisplay(null);
                return;
            }

            try
            {
                bool unusedAlpha;
                SetPreviewDisplay(WicImageLoader.Load(path, out unusedAlpha));
            }
            catch
            {
                SetPreviewDisplay(null);
            }
        }

        private void DeleteExistingPreviews(string model)
        {
            if (string.IsNullOrEmpty(PreviewsDir) || string.IsNullOrEmpty(model)) return;
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
            {
                var path = Path.Combine(PreviewsDir, model + ext);
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        private void ChoosePreviewImage()
        {
            if (_selected == null || string.IsNullOrEmpty(PreviewsDir)) return;

            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Select a preview image for " + _selected.DisplayName;
                dialog.Filter = "Image files (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Directory.CreateDirectory(PreviewsDir);
                    bool keepAlpha;
                    using (var source = WicImageLoader.Load(dialog.FileName, out keepAlpha, MaxPreviewSize))
                    {
                        var saveAsPng = keepAlpha;
                        int srcW = source.Width;
                        int srcH = source.Height;
                        int dstW = srcW;
                        int dstH = srcH;
                        int maxSide = Math.Max(srcW, srcH);

                        if (maxSide > MaxPreviewSize)
                        {
                            float scale = (float)MaxPreviewSize / maxSide;
                            dstW = Math.Max(1, (int)Math.Round(srcW * scale));
                            dstH = Math.Max(1, (int)Math.Round(srcH * scale));
                        }

                        var format = saveAsPng ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb;
                        var target = Path.Combine(PreviewsDir, _selected.Model + (saveAsPng ? ".png" : ".jpg"));
                        var tempTarget = target + ".tmp";
                        try
                        {
                            using (var resized = new Bitmap(dstW, dstH, format))
                            using (var g = Graphics.FromImage(resized))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.SmoothingMode = SmoothingMode.HighQuality;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.CompositingQuality = CompositingQuality.HighQuality;
                                if (!saveAsPng) g.Clear(Color.Black);
                                g.DrawImage(source, 0, 0, dstW, dstH);

                                if (saveAsPng)
                                {
                                    resized.Save(tempTarget, ImageFormat.Png);
                                }
                                else
                                {
                                    var encoder = ImageCodecInfo.GetImageEncoders()
                                        .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                                    if (encoder != null)
                                    {
                                        using (var ep = new EncoderParameters(1))
                                        {
                                            ep.Param[0] = new EncoderParameter(Encoder.Quality, 88L);
                                            resized.Save(tempTarget, encoder, ep);
                                        }
                                    }
                                    else
                                    {
                                        resized.Save(tempTarget, ImageFormat.Jpeg);
                                    }
                                }
                            }

                            DeleteExistingPreviews(_selected.Model);
                            File.Move(tempTarget, target);
                        }
                        catch
                        {
                            try { if (File.Exists(tempTarget)) File.Delete(tempTarget); } catch { }
                            throw;
                        }
                    }

                    LoadPreviewFor(_selected.Model);
                    SetStatus("Saved preview image for " + _selected.Model + " (max " + MaxPreviewSize + "px).", "success");
                }
                catch (Exception ex)
                {
                    SetStatus("Could not save preview image: " + ex.Message, "danger");
                }
            }
        }

        private void ClearPreviewImage()
        {
            if (_selected == null) return;
            DeleteExistingPreviews(_selected.Model);
            SetPreviewDisplay(null);
            SetStatus("Removed preview image for " + _selected.Model + ".", "muted");
        }
    }
}
