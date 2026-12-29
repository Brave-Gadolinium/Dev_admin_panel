using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Pult
{
    internal sealed class ProgramCard : Panel
    {
        public const int CardHeight = 318;
        private const int MarginX = 22;
        private const int ButtonTop = 246;
        private const int ButtonHeight = 42;
        private const int NetworkTop = 126;
        private const int NetworkHeight = 100;

        private readonly ToolTip _tips;
        private readonly ContextMenuStrip _menu;
        private readonly RoundedButton _startButton;
        private readonly RoundedButton _stopButton;
        private readonly RoundedButton _webButton;
        private readonly RoundedButton _menuButton;
        private readonly RoundedButton _gitButton;
        private readonly RoundedButton _networkButton;
        private readonly PillLabel _runPill;
        private readonly PillLabel _gitPill;

        private ProgramProfile _profile;
        private Color _accent = Theme.Accent;
        private RuntimeInfo _runtime = RuntimeInfo.Stopped();
        private GitInfo _git = new GitInfo();
        private ProgramNetworkInfo _network = new ProgramNetworkInfo();
        private bool _networkHover;
        private bool _busy;
        private string _busyText = "";
        private string _webTarget = "";

        public event EventHandler StartClicked;
        public event EventHandler StopClicked;
        public event EventHandler WebClicked;
        public event EventHandler EditClicked;
        public event EventHandler LogClicked;
        public event EventHandler OpenFolderClicked;
        public event EventHandler DeleteClicked;
        public event EventHandler GitCheckClicked;
        public event EventHandler NetworkClicked;

        public ProgramCard(ProgramProfile profile, ToolTip tips)
        {
            _profile = profile;
            _tips = tips;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.White;
            Height = CardHeight;
            Margin = new Padding(0);

            _runPill = new PillLabel();
            _runPill.SetPill("Остановлена", Theme.WarnSoft, Theme.Muted, Theme.Subtle, Color.Empty);
            Controls.Add(_runPill);

            _gitPill = new PillLabel();
            _gitPill.SetPill("Проверка Git…", Theme.WarnSoft, Theme.Muted, Theme.Subtle, Color.Empty);
            Controls.Add(_gitPill);

            _gitButton = MakeSmallButton("Проверить Git", IconKind.Refresh);
            _gitButton.Click += delegate { Raise(GitCheckClicked); };
            _tips.SetToolTip(_gitButton, "Проверить наличие Git в папке проекта");
            Controls.Add(_gitButton);

            _networkButton = new RoundedButton();
            _networkButton.Text = "Подробнее";
            _networkButton.Font = Theme.Semi(8.2f);
            _networkButton.ForeColor = Theme.Text;
            _networkButton.FillColor = Color.White;
            _networkButton.HoverColor = Color.FromArgb(238, 242, 250);
            _networkButton.PressedColor = Color.FromArgb(226, 232, 244);
            _networkButton.BorderColor = Theme.Border;
            _networkButton.CornerRadius = 8;
            _networkButton.Click += delegate { Raise(NetworkClicked); };
            _networkButton.TabIndex = 4;
            _tips.SetToolTip(_networkButton, "Открыть порты, слушателей и все сетевые подключения программы");
            Controls.Add(_networkButton);

            _startButton = new RoundedButton();
            _startButton.Text = "Запустить";
            _startButton.Icon = IconKind.Play;
            _startButton.Height = ButtonHeight;
            _startButton.CornerRadius = 10;
            _startButton.ForeColor = Color.White;
            _startButton.FillColor = _accent;
            _startButton.HoverColor = Theme.Darken(_accent, 0.09f);
            _startButton.PressedColor = Theme.Darken(_accent, 0.17f);
            _startButton.BorderColor = Color.Empty;
            _startButton.DisabledFillColor = Theme.DisabledFill;
            _startButton.DisabledTextColor = Theme.DisabledText;
            _startButton.DisabledBorderColor = Theme.DisabledBorder;
            _startButton.Click += delegate { Raise(StartClicked); };
            Controls.Add(_startButton);

            _stopButton = new RoundedButton();
            _stopButton.Text = "Остановить";
            _stopButton.Icon = IconKind.Stop;
            _stopButton.Height = ButtonHeight;
            _stopButton.CornerRadius = 10;
            _stopButton.ForeColor = Theme.DangerText;
            _stopButton.FillColor = Color.FromArgb(255, 245, 243);
            _stopButton.HoverColor = Color.FromArgb(253, 232, 229);
            _stopButton.PressedColor = Color.FromArgb(250, 218, 214);
            _stopButton.BorderColor = Color.FromArgb(242, 211, 207);
            _stopButton.DisabledFillColor = Color.FromArgb(247, 248, 251);
            _stopButton.DisabledTextColor = Theme.DisabledText;
            _stopButton.DisabledBorderColor = Theme.DisabledBorder;
            _stopButton.Click += delegate { Raise(StopClicked); };
            Controls.Add(_stopButton);

            _webButton = new RoundedButton();
            _webButton.Text = "Веб-интерфейс";
            _webButton.Icon = IconKind.Globe;
            _webButton.Height = ButtonHeight;
            _webButton.CornerRadius = 10;
            _webButton.ForeColor = Theme.Text;
            _webButton.FillColor = Color.White;
            _webButton.HoverColor = Color.FromArgb(244, 246, 250);
            _webButton.PressedColor = Color.FromArgb(236, 239, 245);
            _webButton.BorderColor = Theme.Border;
            _webButton.DisabledFillColor = Color.FromArgb(248, 249, 252);
            _webButton.DisabledTextColor = Theme.DisabledText;
            _webButton.DisabledBorderColor = Color.FromArgb(235, 238, 244);
            _webButton.Click += delegate { Raise(WebClicked); };
            Controls.Add(_webButton);

            _menuButton = new RoundedButton();
            _menuButton.Text = "";
            _menuButton.Icon = IconKind.Dots;
            _menuButton.IconSize = 18f;
            _menuButton.Height = ButtonHeight;
            _menuButton.Width = 42;
            _menuButton.CornerRadius = 10;
            _menuButton.ForeColor = Theme.Muted;
            _menuButton.FillColor = Color.White;
            _menuButton.HoverColor = Color.FromArgb(243, 245, 249);
            _menuButton.PressedColor = Color.FromArgb(233, 237, 244);
            _menuButton.BorderColor = Theme.Border;
            _menuButton.Click += delegate { ShowMenu(_menuButton, new Point(0, _menuButton.Height + 3)); };
            _tips.SetToolTip(_menuButton, "Изменить, журнал, показать в папке, удалить");
            Controls.Add(_menuButton);

            _menu = new ContextMenuStrip();
            _menu.Font = Theme.Regular(9.5f);
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = false;
            _menu.BackColor = Color.White;
            _menu.Renderer = new CleanMenuRenderer();
            _menu.Items.Add("Изменить…", null, delegate { Raise(EditClicked); });
            _menu.Items.Add("Журнал программы", null, delegate { Raise(LogClicked); });
            _menu.Items.Add("Показать в папке", null, delegate { Raise(OpenFolderClicked); });
            _menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem deleteItem = new ToolStripMenuItem("Удалить…");
            deleteItem.ForeColor = Theme.DangerText;
            deleteItem.Click += delegate { Raise(DeleteClicked); };
            _menu.Items.Add(deleteItem);
            ContextMenuStrip = _menu;

            ApplyProfile();
        }

        public ProgramProfile Profile
        {
            get { return _profile; }
        }

        public bool IsBusy
        {
            get { return _busy; }
        }

        private static RoundedButton MakeSmallButton(string text, IconKind icon)
        {
            RoundedButton button = new RoundedButton();
            button.Text = text;
            button.Icon = icon;
            button.IconSize = 12.5f;
            button.IconGap = 5f;
            button.Font = Theme.Regular(8.5f);
            button.Height = 28;
            button.CornerRadius = 8;
            button.ForeColor = Theme.Muted;
            button.FillColor = Color.White;
            button.HoverColor = Color.FromArgb(245, 247, 251);
            button.PressedColor = Color.FromArgb(236, 239, 245);
            button.BorderColor = Color.Empty;
            button.DisabledFillColor = Color.Empty;
            button.DisabledTextColor = Theme.Subtle;
            button.DisabledBorderColor = Color.Empty;
            return button;
        }

        public void SetRuntime(RuntimeInfo info)
        {
            _runtime = info ?? RuntimeInfo.Stopped();
            UpdateRuntimeVisual();
        }

        public void SetGit(GitInfo info)
        {
            _git = info ?? new GitInfo();
            UpdateGitVisual();
        }

        public void SetNetwork(ProgramNetworkInfo info)
        {
            _network = info ?? new ProgramNetworkInfo();
            UpdateCardTooltip();
            if (Width > 0)
            {
                Invalidate(new Rectangle(MarginX, NetworkTop, Math.Max(0, Width - MarginX * 2), NetworkHeight + 2));
            }
        }

        public void SetBusy(bool busy, string text)
        {
            _busy = busy;
            _busyText = text ?? "";
            UpdateRuntimeVisual();
            UpdateGitVisual();
            UpdateWebVisual();
        }

        public void ApplyProfile()
        {
            _accent = Theme.Hex(_profile.Accent);
            _startButton.FillColor = _accent;
            _startButton.HoverColor = Theme.Darken(_accent, 0.09f);
            _startButton.PressedColor = Theme.Darken(_accent, 0.17f);
            _webTarget = UrlHelper.NormalizeWebUrl(_profile.WebUrl);
            AccessibleName = "Программа " + _profile.Name;
            AccessibleDescription = "Папка: " + _profile.Folder;
            UpdateCardTooltip();
            UpdateRuntimeVisual();
            UpdateGitVisual();
            UpdateWebVisual();
            Invalidate();
        }

        private void UpdateRuntimeVisual()
        {
            if (_busy)
            {
                string text = string.IsNullOrEmpty(_busyText) ? "Выполняется…" : _busyText;
                _runPill.SetPill(text, Theme.AccentSoft, Theme.Accent, Theme.Accent, Color.Empty);
            }
            else if (_runtime.State == RunState.Running)
            {
                _runPill.SetPill("Работает", Theme.SuccessSoft, Theme.SuccessText, Theme.Success, Color.Empty);
            }
            else if (_runtime.State == RunState.Error)
            {
                _runPill.SetPill("Ошибка запуска", Theme.DangerSoft, Theme.DangerText, Theme.Danger, Color.Empty);
            }
            else
            {
                _runPill.SetPill("Остановлена", Theme.WarnSoft, Theme.Muted, Theme.Subtle, Color.Empty);
            }
            _runPill.Location = new Point(Width - MarginX - _runPill.Width, 22);
            _startButton.Enabled = !_busy && _runtime.State != RunState.Running;
            _stopButton.Enabled = !_busy && _runtime.State == RunState.Running;
            _menuButton.Enabled = !_busy;
            ContextMenuStrip = _busy ? null : _menu;
            _tips.SetToolTip(_startButton, _startButton.Enabled
                ? "Запустить программу"
                : (_busy ? "Дождитесь завершения операции" : "Программа уже запущена"));
            _tips.SetToolTip(_stopButton, _stopButton.Enabled
                ? "Остановить программу и все её дочерние процессы"
                : (_busy ? "Дождитесь завершения операции" : "Сейчас программу останавливать не нужно"));
            if (!_busy && _runtime.State == RunState.Error && !string.IsNullOrEmpty(_runtime.Error))
            {
                _tips.SetToolTip(_runPill, _runtime.Error);
            }
            else
            {
                _tips.SetToolTip(_runPill, _runPill.Text);
            }
        }

        private void UpdateGitVisual()
        {
            _gitButton.Enabled = !_busy && _git.Presence != GitPresence.Checking;
            if (_git.Presence == GitPresence.Repository)
            {
                string label = "Git найден";
                if (!string.IsNullOrEmpty(_git.Branch))
                {
                    string branch = _git.Branch.Length > 24 ? _git.Branch.Substring(0, 23) + "…" : _git.Branch;
                    label = "Git · " + branch;
                }
                _gitPill.SetPill(label, Theme.SuccessSoft, Theme.SuccessText, Theme.Success, Color.Empty);
                string detail = string.IsNullOrEmpty(_git.Detail) ? "Репозиторий Git найден." : _git.Detail;
                if (!string.IsNullOrEmpty(_git.Branch))
                {
                    detail += "\r\nВетка: " + _git.Branch;
                }
                _tips.SetToolTip(_gitPill, detail);
            }
            else if (_git.Presence == GitPresence.NotRepository)
            {
                _gitPill.SetPill("Git не найден", Theme.WarnSoft, Theme.Muted, Theme.Subtle, Color.Empty);
                _tips.SetToolTip(_gitPill, "В папке проекта нет .git. Это не мешает запуску программы.");
            }
            else if (_git.Presence == GitPresence.MissingFolder)
            {
                _gitPill.SetPill("Git: папка не найдена", Color.FromArgb(255, 244, 229), Color.FromArgb(147, 82, 17), Color.FromArgb(224, 144, 33), Color.Empty);
                _tips.SetToolTip(_gitPill, string.IsNullOrEmpty(_git.Detail) ? "Папка проекта не найдена." : _git.Detail);
            }
            else if (_git.Presence == GitPresence.CheckFailed)
            {
                _gitPill.SetPill("Git: ошибка проверки", Color.FromArgb(255, 244, 229), Color.FromArgb(147, 82, 17), Color.FromArgb(224, 144, 33), Color.Empty);
                _tips.SetToolTip(_gitPill, string.IsNullOrEmpty(_git.Detail) ? "Не удалось проверить наличие Git." : _git.Detail);
            }
            else
            {
                _gitPill.SetPill("Проверка Git…", Theme.WarnSoft, Theme.Muted, Theme.Subtle, Color.Empty);
                _tips.SetToolTip(_gitPill, "Проверяем наличие .git в папке проекта.");
            }
            _gitPill.Location = new Point(MarginX, 88);
            _gitButton.Location = new Point(Width - MarginX - 126, 87);
            _gitButton.Width = 126;
        }

        private void UpdateWebVisual()
        {
            bool valid = !string.IsNullOrEmpty(_webTarget);
            _webButton.Enabled = valid;
            _tips.SetToolTip(_webButton, valid
                ? "Открыть в браузере: " + _webTarget
                : "Веб-адрес не задан. Укажите его в настройках программы.");
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutChildren();
            Invalidate();
        }

        private void LayoutChildren()
        {
            if (_startButton == null)
            {
                return;
            }
            int w = Width;
            bool compact = w < 566;
            int startW = compact ? 120 : 132;
            int stopW = compact ? 126 : 138;
            int webW = compact ? 142 : 154;
            int menuW = 42;
            int right = w - MarginX;
            _menuButton.SetBounds(right - menuW, ButtonTop, menuW, ButtonHeight);
            _webButton.SetBounds(_menuButton.Left - 10 - webW, ButtonTop, webW, ButtonHeight);
            _stopButton.SetBounds(_webButton.Left - 10 - stopW, ButtonTop, stopW, ButtonHeight);
            _startButton.SetBounds(MarginX, ButtonTop, startW, ButtonHeight);
            _runPill.Location = new Point(right - _runPill.Width, 22);
            _gitButton.SetBounds(right - 126, 87, 126, 28);
            _gitPill.Location = new Point(MarginX, 88);
            _networkButton.SetBounds(Math.Max(MarginX, w - MarginX - 12 - 96), NetworkTop + 9, 96, 26);
        }

        private void UpdateCardTooltip()
        {
            if (_profile == null) return;
            string text = "Папка проекта: " + _profile.Folder + "\r\nКоманда запуска: " + _profile.Command;
            if (_network != null && _network.Ports != null && _network.Ports.Count > 0)
            {
                text += "\r\nПорты: " + FormatPortList(_network.Ports);
            }
            _tips.SetToolTip(this, text);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color canvas = Parent != null ? Parent.BackColor : Theme.Canvas;
            g.Clear(canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float cardHeight = Height - 6f;
            // Мягкая тень вместо стандартной рамки окна.
            RectangleF shadow = new RectangleF(3f, 4f, Width - 6f, cardHeight - 1f);
            Theme.FillRoundRect(g, Theme.WithAlpha(Theme.Ink, 13), shadow, 18f);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, cardHeight);
            using (GraphicsPath path = Theme.RoundRect(rect, 18f))
            using (SolidBrush brush = new SolidBrush(Color.White))
            using (Pen pen = new Pen(Theme.Border, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF iconRect = new RectangleF(MarginX, 22f, 44f, 44f);
            Theme.FillRoundRect(g, Theme.Lighten(_accent, 0.89f), iconRect, 13f);
            string name = string.IsNullOrEmpty(_profile.Name) ? "?" : _profile.Name;
            string letter = StringInfo.GetNextTextElement(name, 0).ToUpperInvariant();
            using (Font iconFont = Theme.Semi(16.5f))
            {
                Rectangle r = Rectangle.Round(iconRect);
                TextRenderer.DrawText(g, letter, iconFont, r, _accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            int textX = 81;
            int statusReserve = _runPill.Width + 14;
            int titleWidth = Math.Max(40, Width - textX - MarginX - statusReserve);
            using (Font titleFont = Theme.Semi(12.5f))
            {
                Rectangle titleRect = new Rectangle(textX, 16, titleWidth, 28);
                TextRenderer.DrawText(g, name, titleFont, titleRect, Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Font pathFont = Theme.Regular(8.75f))
            {
                Rectangle pathRect = new Rectangle(textX, 44, Math.Max(40, Width - textX - MarginX), 20);
                TextRenderer.DrawText(g, _profile.Folder ?? "", pathFont, pathRect, Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.PathEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Pen divider = new Pen(Theme.BorderSoft, 1f))
            {
                g.DrawLine(divider, MarginX, 121.5f, Width - MarginX, 121.5f);
            }
            DrawNetworkBand(g);
        }

        private static string FormatPortList(List<NetworkPortInfo> ports)
        {
            string[] parts = new string[ports.Count];
            for (int i = 0; i < ports.Count; i++) parts[i] = ports[i].Port.ToString(CultureInfo.InvariantCulture);
            return string.Join(", ", parts);
        }

        private static int MeasureText(Graphics g, string text, Font font)
        {
            return TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        }

        private void DrawNetworkBand(Graphics g)
        {
            int width = Width - MarginX * 2;
            if (width <= 0) return;
            RectangleF band = new RectangleF(MarginX, NetworkTop, width, NetworkHeight);
            Color fill = _networkHover ? Color.FromArgb(235, 240, 250) : Color.FromArgb(245, 247, 251);
            Theme.FillRoundRect(g, fill, band, 12f);

            float left = MarginX + 14f;
            float right = Width - MarginX - 14f;
            // Маленький значок сети: две связанные точки в акцентном цвете.
            float gx = left;
            float gy = NetworkTop + 14f;
            using (Pen link = new Pen(Color.FromArgb(150, _accent), 1.6f))
            using (SolidBrush dotBrush = new SolidBrush(_accent))
            using (SolidBrush softBrush = new SolidBrush(Theme.Lighten(_accent, 0.52f)))
            {
                link.StartCap = LineCap.Round;
                link.EndCap = LineCap.Round;
                g.DrawLine(link, gx + 3.5f, gy + 9f, gx + 10.5f, gy + 3.5f);
                g.DrawLine(link, gx + 3.5f, gy + 9f, gx + 10.5f, gy + 8.5f);
                g.FillEllipse(dotBrush, gx, gy + 5.5f, 7f, 7f);
                g.FillEllipse(softBrush, gx + 7f, gy, 7f, 7f);
                g.FillEllipse(dotBrush, gx + 7.5f, gy + 5.5f, 6f, 6f);
            }
            using (Font headFont = Theme.Semi(7.5f))
            {
                Rectangle headRect = new Rectangle((int)left + 21, NetworkTop + 9, Math.Max(30, (int)(right - left) - 118), 26);
                TextRenderer.DrawText(g, "СЕТЬ И ПОРТЫ", headFont, headRect, Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            List<NetworkPortInfo> chips = CollectPortChips();
            using (Font chipFont = Theme.Semi(8.4f))
            using (Font hintFont = Theme.Regular(8.2f))
            {
                float x = left;
                float y = NetworkTop + 39f;
                bool fitsAny = false;
                if (chips.Count == 0)
                {
                    Rectangle hintRect = new Rectangle((int)left, (int)y, (int)(right - left), 24);
                    TextRenderer.DrawText(g, "Порты не указаны — добавьте их в настройках", hintFont, hintRect, Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
                for (int i = 0; i < chips.Count; i++)
                {
                    string text = chips[i].Port.ToString(CultureInfo.InvariantCulture);
                    int chipWidth = 12 + 6 + 6 + MeasureText(g, text, chipFont) + 12;
                    if (x + chipWidth > right)
                    {
                        string more = "+" + (chips.Count - i).ToString(CultureInfo.InvariantCulture);
                        int moreWidth = MeasureText(g, more, chipFont) + 16;
                        if (x + moreWidth <= right)
                        {
                            Rectangle mr = new Rectangle((int)Math.Round(x), (int)y, moreWidth, 24);
                            using (SolidBrush sb = new SolidBrush(Theme.Muted))
                                TextRenderer.DrawText(g, more, chipFont, mr, Theme.Muted,
                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        }
                        break;
                    }
                    DrawPortChip(g, x, y, chipWidth, 24, text, chips[i].State, chipFont);
                    fitsAny = true;
                    x += chipWidth + 6;
                }
                if (chips.Count > 0 && !fitsAny)
                {
                    Rectangle hintRect = new Rectangle((int)left, (int)y, (int)(right - left), 24);
                    TextRenderer.DrawText(g, "Портов: " + chips.Count, hintFont, hintRect, Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }

            Color summaryColor;
            string summary = BuildNetworkSummary(out summaryColor);
            if (!string.IsNullOrEmpty(summary))
            {
                using (Font summaryFont = Theme.Regular(8.2f))
                {
                    summary = TruncateText(g, summary, summaryFont, (int)(right - left));
                    Rectangle summaryRect = new Rectangle((int)left, NetworkTop + 67, Math.Max(10, (int)(right - left)), 21);
                    TextRenderer.DrawText(g, summary, summaryFont, summaryRect, summaryColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            }
        }

        private void DrawPortChip(Graphics g, float x, float y, int width, int height, string text, PortUsageState state, Font font)
        {
            Color back;
            Color fore;
            Color border;
            Color dot;
            bool running = !_busy && _runtime != null && _runtime.State == RunState.Running;
            if (state == PortUsageState.Own)
            {
                back = Theme.SuccessSoft;
                fore = Theme.SuccessText;
                border = Color.FromArgb(178, 231, 216);
                dot = Theme.Success;
            }
            else if (state == PortUsageState.Foreign || state == PortUsageState.OtherProgram)
            {
                back = Theme.DangerSoft;
                fore = Theme.DangerText;
                border = Color.FromArgb(248, 201, 205);
                dot = Theme.Danger;
            }
            else if (state == PortUsageState.Free)
            {
                if (running)
                {
                    back = Color.FromArgb(255, 247, 232);
                    fore = Color.FromArgb(146, 86, 15);
                    border = Color.FromArgb(249, 218, 168);
                    dot = Color.FromArgb(217, 119, 6);
                }
                else
                {
                    back = Color.White;
                    fore = Theme.Muted;
                    border = Theme.Border;
                    dot = Color.FromArgb(178, 186, 201);
                }
            }
            else
            {
                back = Theme.WarnSoft;
                fore = Theme.Muted;
                border = Theme.Border;
                dot = Theme.Subtle;
            }
            RectangleF rect = new RectangleF(x, y, width, height);
            using (GraphicsPath path = Theme.RoundRect(rect, 8f))
            using (SolidBrush brush = new SolidBrush(back))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            using (SolidBrush dotBrush = new SolidBrush(dot))
            {
                g.FillEllipse(dotBrush, x + 12f, y + (height - 6f) / 2f, 6f, 6f);
            }
            Rectangle textRect = new Rectangle((int)x + 24, (int)y + 1, width - 30, height - 2);
            TextRenderer.DrawText(g, text, font, textRect, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        private List<NetworkPortInfo> CollectPortChips()
        {
            List<NetworkPortInfo> chips = new List<NetworkPortInfo>();
            HashSet<int> seen = new HashSet<int>();
            if (_network != null && _network.Ports != null)
            {
                foreach (NetworkPortInfo port in _network.Ports)
                {
                    if (port == null || !seen.Add(port.Port)) continue;
                    chips.Add(port);
                }
            }
            if (_network != null)
            {
                foreach (NetworkSocketInfo socket in _network.GetListeners())
                {
                    if (!seen.Add(socket.LocalPort)) continue;
                    NetworkPortInfo discovered = new NetworkPortInfo();
                    discovered.Port = socket.LocalPort;
                    discovered.State = PortUsageState.Own;
                    chips.Add(discovered);
                }
            }
            return chips;
        }

        private static string TruncateText(Graphics g, string text, Font font, int maxWidth)
        {
            if (maxWidth <= 0) return "";
            if (MeasureText(g, text, font) <= maxWidth) return text;
            string value = text ?? "";
            int low = 0;
            int high = value.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (MeasureText(g, value.Substring(0, mid).TrimEnd() + "…", font) <= maxWidth)
                    low = mid;
                else
                    high = mid - 1;
            }
            if (low <= 0) return "…";
            return value.Substring(0, low).TrimEnd() + "…";
        }

        private string BuildNetworkSummary(out Color color)
        {
            color = Theme.Muted;
            ProgramNetworkInfo info = _network;
            if (info == null) return "";
            if (info.HasError)
            {
                color = Theme.DangerText;
                return "Сеть недоступна: " + info.Error;
            }
            NetworkPortInfo conflict = null;
            int conflicts = 0;
            foreach (NetworkPortInfo port in info.Ports)
            {
                if (port.State == PortUsageState.Foreign || port.State == PortUsageState.OtherProgram)
                {
                    if (conflict == null) conflict = port;
                    conflicts++;
                }
            }
            if (conflict != null)
            {
                color = Theme.DangerText;
                string text = conflict.Port.ToString(CultureInfo.InvariantCulture) + " занят: " + DescribePortOwner(conflict);
                if (conflicts > 1) text += " · ещё " + conflicts.ToString(CultureInfo.InvariantCulture);
                return text;
            }

            bool running = _runtime != null && _runtime.State == RunState.Running;
            if (!running)
            {
                if (info.Ports == null || info.Ports.Count == 0) return "Порты не указаны — добавьте их в настройках";
                return "Порты свободны · программа остановлена";
            }

            List<NetworkSocketInfo> active = info.GetActiveConnections();
            if (active.Count == 0)
            {
                if (info.Ports == null || info.Ports.Count == 0)
                    return "Процесс работает · сетевых подключений нет";
                if (info.CountOwnListeningPorts() > 0) return "Ожидает входящих подключений · исходящих нет";
                color = Color.FromArgb(146, 86, 15);
                return "Процесс работает · порты ещё не открыты";
            }
            List<NetworkSocketInfo> inbound = new List<NetworkSocketInfo>();
            List<NetworkSocketInfo> outbound = new List<NetworkSocketInfo>();
            foreach (NetworkSocketInfo socket in active)
            {
                if (socket.Inbound) inbound.Add(socket); else outbound.Add(socket);
            }
            // В короткой подписи показываем самое информативное соединение:
            // внешний адрес или службу, а не локальный обмен через эфемерный порт.
            inbound.Sort(NetworkSocketInfo.CompareForDisplay);
            outbound.Sort(NetworkSocketInfo.CompareForDisplay);
            List<string> parts = new List<string>();
            if (inbound.Count > 0)
            {
                string incoming = "Входящих: " + inbound.Count.ToString(CultureInfo.InvariantCulture);
                if (outbound.Count == 0) incoming += " ← " + inbound[0].RemoteEndpoint;
                parts.Add(incoming);
            }
            if (outbound.Count > 0)
            {
                string outgoing = "Исходящих: " + outbound.Count.ToString(CultureInfo.InvariantCulture) + " → " + outbound[0].RemoteEndpoint;
                int distinct = 0;
                List<string> seen = new List<string>();
                foreach (NetworkSocketInfo socket in outbound)
                {
                    string ep = socket.RemoteEndpoint;
                    if (seen.Contains(ep)) continue;
                    seen.Add(ep);
                }
                distinct = seen.Count;
                if (distinct > 1) outgoing += " · ещё адресов: " + (distinct - 1).ToString(CultureInfo.InvariantCulture);
                parts.Add(outgoing);
            }
            return string.Join(" · ", parts.ToArray());
        }

        private static string DescribePortOwner(NetworkPortInfo port)
        {
            if (port.State == PortUsageState.OtherProgram && !string.IsNullOrEmpty(port.OtherProgramName))
            {
                return "карточка «" + port.OtherProgramName + "»";
            }
            if (port.Listeners != null && port.Listeners.Count > 0)
            {
                return NetworkText.DescribeProcess(port.Listeners[0]);
            }
            return "другая программа";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool inside = IsNetworkBandPoint(e.Location);
            if (inside != _networkHover)
            {
                _networkHover = inside;
                Cursor = inside ? Cursors.Hand : Cursors.Default;
                if (Width > 0)
                    Invalidate(new Rectangle(MarginX, NetworkTop, Math.Max(0, Width - MarginX * 2), NetworkHeight + 2));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_networkHover)
            {
                _networkHover = false;
                Cursor = Cursors.Default;
                if (Width > 0)
                    Invalidate(new Rectangle(MarginX, NetworkTop, Math.Max(0, Width - MarginX * 2), NetworkHeight + 2));
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && IsNetworkBandPoint(e.Location) && !_networkButton.Bounds.Contains(e.Location))
            {
                Raise(NetworkClicked);
            }
        }

        private bool IsNetworkBandPoint(Point point)
        {
            return point.X >= MarginX && point.X <= Width - MarginX &&
                point.Y >= NetworkTop && point.Y <= NetworkTop + NetworkHeight;
        }

        private void ShowMenu(Control source, Point location)
        {
            _menu.Show(source, location);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Простой светлый рендерер контекстного меню без разноцветного поля значков.
    /// </summary>
    internal sealed class CleanMenuRenderer : ToolStripProfessionalRenderer
    {
        public CleanMenuRenderer() : base(new CleanColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen pen = new Pen(Theme.Border, 1f))
            {
                Rectangle rect = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
                e.Graphics.DrawRectangle(pen, rect);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
            {
                Rectangle rect = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
                using (GraphicsPath path = Theme.RoundRect(rect, 6f))
                using (SolidBrush brush = new SolidBrush(Theme.WarnSoft))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }
            else
            {
                base.OnRenderMenuItemBackground(e);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(Theme.BorderSoft, 1f))
            {
                e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
            }
        }

        private sealed class CleanColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Color.White; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Theme.WarnSoft; } }
            public override Color ImageMarginGradientBegin { get { return Color.White; } }
            public override Color ImageMarginGradientMiddle { get { return Color.White; } }
            public override Color ImageMarginGradientEnd { get { return Color.White; } }
            public override Color SeparatorDark { get { return Theme.BorderSoft; } }
            public override Color SeparatorLight { get { return Color.White; } }
        }
    }
}
