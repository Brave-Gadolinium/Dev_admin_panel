using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Pult
{
    /// <summary>
    /// Живая карточка сети: объявленные порты, их владельцы и активные TCP-сессии
    /// процессов выбранной программы. Окно только читает системную таблицу TCP.
    /// </summary>
    internal sealed class NetworkDetailsForm : Form
    {
        private readonly ProcessManager _manager;
        private readonly ProgramProfile _profile;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly NetworkHeaderView _header;
        private readonly NetworkBodyView _body;
        private readonly Panel _footer;
        private readonly RoundedButton _closeButton;

        public NetworkDetailsForm(ProcessManager manager, ProgramProfile profile,
            ProgramNetworkInfo initial, RuntimeInfo runtime)
        {
            _manager = manager;
            _profile = profile.Clone();
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Canvas;
            ClientSize = new Size(980, 750);
            MinimumSize = new Size(880, 620);
            StartPosition = FormStartPosition.CenterParent;
            Text = "Сеть и подключения — " + _profile.Name;
            ShowIcon = false;
            ShowInTaskbar = false;
            MinimizeBox = false;
            KeyPreview = true;
            DoubleBuffered = true;

            _body = new NetworkBodyView();
            _body.Dock = DockStyle.Fill;
            _body.SetData(profile, initial, runtime);

            _header = new NetworkHeaderView(profile, initial, runtime);
            _header.Dock = DockStyle.Top;
            _header.Height = 148;

            _footer = new Panel();
            _footer.Dock = DockStyle.Bottom;
            _footer.Height = 66;
            _footer.BackColor = Color.White;
            _footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.BorderSoft, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, 1, _footer.Width, 1);
                }
            };
            _footer.Resize += delegate { LayoutFooter(); };

            _closeButton = new RoundedButton();
            _closeButton.Text = "Закрыть";
            _closeButton.Font = Theme.Semi(9.5f);
            _closeButton.FillColor = Color.White;
            _closeButton.HoverColor = Color.FromArgb(245, 247, 251);
            _closeButton.PressedColor = Color.FromArgb(235, 239, 246);
            _closeButton.BorderColor = Theme.Border;
            _closeButton.ForeColor = Theme.Text;
            _closeButton.CornerRadius = 10;
            _closeButton.SetBounds(840, 12, 110, 42);
            _closeButton.Click += delegate { Close(); };
            _footer.Controls.Add(_closeButton);

            Controls.Add(_body);
            Controls.Add(_header);
            Controls.Add(_footer);
            LayoutFooter();
            ResumeLayout(false);

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 1000;
            _timer.Tick += delegate { RefreshLive(); };
            Shown += delegate
            {
                _timer.Start();
                _body.Focus();
            };
            FormClosing += delegate
            {
                _timer.Stop();
                _timer.Dispose();
            };
        }

        private void LayoutFooter()
        {
            if (_closeButton == null) return;
            _closeButton.Location = new Point(Math.Max(12, _footer.ClientSize.Width - 32 - 110), 12);
        }

        private void RefreshLive()
        {
            try
            {
                List<ProgramProfile> profiles = new List<ProgramProfile>();
                profiles.Add(_profile);
                Dictionary<string, ProgramNetworkInfo> map = _manager.InspectNetworks(profiles);
                ProgramNetworkInfo info;
                if (!map.TryGetValue(_profile.Id, out info)) info = new ProgramNetworkInfo();
                RuntimeInfo runtime = _manager.GetStatus(_profile.Id);
                _header.SetData(info, runtime);
                _body.SetData(_profile, info, runtime);
            }
            catch
            {
                // Следующая попытка через секунду; окно не должно падать из-за снимка сети.
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }
    }

    internal sealed class NetworkHeaderView : Control
    {
        private ProgramProfile _profile;
        private ProgramNetworkInfo _info = new ProgramNetworkInfo();
        private RuntimeInfo _runtime = RuntimeInfo.Stopped();
        private Color _accent = Theme.Accent;

        public NetworkHeaderView(ProgramProfile profile, ProgramNetworkInfo info, RuntimeInfo runtime)
        {
            _profile = profile ?? new ProgramProfile();
            _accent = Theme.Hex(_profile.Accent);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.White;
            SetData(info, runtime);
        }

        public void SetData(ProgramNetworkInfo info, RuntimeInfo runtime)
        {
            _info = info ?? new ProgramNetworkInfo();
            _runtime = runtime ?? RuntimeInfo.Stopped();
            AccessibleName = "Сеть программы " + _profile.Name;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);

            RectangleF tile = new RectangleF(32f, 28f, 56f, 56f);
            Theme.FillRoundRect(g, Theme.Lighten(_accent, 0.88f), tile, 16f);
            NetworkPaint.DrawHubGlyph(g, 60f, 56f, 21f, _accent, Color.White);

            int right = Width - 32;
            int textLeft = 108;
            int titleWidth = Math.Max(120, right - textLeft - 250);
            using (Font titleFont = Theme.Semi(18f))
            {
                Rectangle titleRect = new Rectangle(textLeft, 22, titleWidth, 34);
                TextRenderer.DrawText(g, _profile.Name ?? "Программа", titleFont, titleRect, Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Font pathFont = Theme.Regular(9f))
            {
                Rectangle pathRect = new Rectangle(textLeft + 1, 56, Math.Max(120, right - textLeft - 1), 20);
                TextRenderer.DrawText(g, _profile.Folder ?? "", pathFont, pathRect, Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.PathEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            using (Font pillFont = Theme.Semi(8.6f))
            {
                string status;
                Color fill;
                Color fore;
                Color dot;
                if (_runtime.State == RunState.Running)
                {
                    status = "Работает";
                    fill = Theme.SuccessSoft;
                    fore = Theme.SuccessText;
                    dot = Theme.Success;
                }
                else if (_runtime.State == RunState.Error)
                {
                    status = "Ошибка запуска";
                    fill = Theme.DangerSoft;
                    fore = Theme.DangerText;
                    dot = Theme.Danger;
                }
                else
                {
                    status = "Остановлена";
                    fill = Theme.WarnSoft;
                    fore = Theme.Muted;
                    dot = Theme.Subtle;
                }
                float pillX = textLeft;
                float pillY = 87f;
                float pillW = NetworkPaint.Measure(g, status, pillFont) + 40f;
                RectangleF pillRect = new RectangleF(pillX, pillY, pillW, 25f);
                Theme.FillRoundRect(g, fill, pillRect, 12.5f);
                using (SolidBrush dotBrush = new SolidBrush(dot))
                {
                    g.FillEllipse(dotBrush, pillX + 13f, pillY + 9f, 7f, 7f);
                }
                Rectangle pillTextRect = new Rectangle((int)pillX + 25, (int)pillY, (int)pillW - 30, 25);
                TextRenderer.DrawText(g, status, pillFont, pillTextRect, fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                if (_runtime.State == RunState.Error && !string.IsNullOrEmpty(_runtime.Error))
                {
                    using (Font errorFont = Theme.Regular(8.6f))
                    {
                        string error = NetworkPaint.Truncate(g, _runtime.Error, errorFont,
                            Math.Max(30, right - textLeft - (int)pillW - 40));
                        Rectangle errorRect = new Rectangle((int)(pillX + pillW + 12), (int)pillY, Math.Max(30, right - textLeft - (int)pillW - 16), 25);
                        TextRenderer.DrawText(g, error, errorFont, errorRect, Theme.DangerText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }
                }
            }

            using (Font liveFont = Theme.Semi(8.4f))
            using (Font liveSubFont = Theme.Regular(8.3f))
            {
                string live = "LIVE · обновляется каждую секунду";
                int liveW = NetworkPaint.Measure(g, live, liveFont);
                int lx = right - liveW - 14;
                Rectangle liveRect = new Rectangle(lx, 34, liveW + 2, 20);
                using (SolidBrush liveDot = new SolidBrush(Theme.Success))
                {
                    g.FillEllipse(liveDot, lx - 12f, 42f, 7f, 7f);
                }
                TextRenderer.DrawText(g, live, liveFont, liveRect, Theme.SuccessText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                string sub = "данные системной таблицы TCP Windows";
                int subW = NetworkPaint.Measure(g, sub, liveSubFont);
                Rectangle subRect = new Rectangle(right - subW, 55, subW + 2, 18);
                TextRenderer.DrawText(g, sub, liveSubFont, subRect, Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            using (Pen border = new Pen(Theme.BorderSoft, 1f))
            {
                g.DrawLine(border, 0, Height - 1, Width, Height - 1);
            }
        }
    }

    internal sealed class NetworkBodyView : Panel
    {
        private const int Pad = 32;
        private const int TileHeight = 94;
        private const int PortRowHeight = 54;
        private const int ConnectionRowHeight = 58;

        private ProgramProfile _profile = new ProgramProfile();
        private ProgramNetworkInfo _info = new ProgramNetworkInfo();
        private RuntimeInfo _runtime = RuntimeInfo.Stopped();
        private int _contentHeight = 600;
        private List<NetworkPortInfo> _ports = new List<NetworkPortInfo>();
        private List<NetworkSocketInfo> _active = new List<NetworkSocketInfo>();
        private bool _recalculating;

        public NetworkBodyView()
        {
            AutoScroll = true;
            BackColor = Theme.Canvas;
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
        }

        public void SetData(ProgramProfile profile, ProgramNetworkInfo info, RuntimeInfo runtime)
        {
            _profile = profile ?? new ProgramProfile();
            _info = info ?? new ProgramNetworkInfo();
            _runtime = runtime ?? RuntimeInfo.Stopped();
            _ports = CollectPorts(_info);
            _active = _info.GetActiveConnections();
            _active.Sort(NetworkSocketInfo.CompareForDisplay);
            Recalculate();
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            Recalculate();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        private void Recalculate()
        {
            if (_recalculating) return;
            _recalculating = true;
            try
            {
                int height = ComputeContentHeight();
                _contentHeight = height;
                Size wanted = new Size(0, height);
                if (AutoScrollMinSize != wanted) AutoScrollMinSize = wanted;
            }
            finally
            {
                _recalculating = false;
            }
        }

        private int ComputeContentHeight()
        {
            int y = 22;
            y += TileHeight + 26; // плитки и отступ до секции портов
            y += 34; // заголовок секции портов
            int portRows = Math.Max(1, _ports.Count);
            y += portRows * PortRowHeight + 16;
            y += 26;
            y += 34; // заголовок секции подключений
            int connectionRows = _active.Count > 0 ? _active.Count : 0;
            y += connectionRows > 0 ? connectionRows * ConnectionRowHeight + 14 : 112;
            y += 22; // примечание
            y += 38;
            y += 22;
            return y;
        }

        private static List<NetworkPortInfo> CollectPorts(ProgramNetworkInfo info)
        {
            List<NetworkPortInfo> ports = new List<NetworkPortInfo>();
            HashSet<int> seen = new HashSet<int>();
            foreach (NetworkPortInfo port in info.Ports)
            {
                if (port == null || !seen.Add(port.Port)) continue;
                ports.Add(port);
            }
            foreach (NetworkSocketInfo socket in info.GetListeners())
            {
                if (!seen.Add(socket.LocalPort)) continue;
                NetworkPortInfo discovered = new NetworkPortInfo();
                discovered.Port = socket.LocalPort;
                discovered.State = PortUsageState.Own;
                discovered.Listeners = new List<NetworkSocketInfo>();
                discovered.Listeners.Add(socket);
                ports.Add(discovered);
            }
            return ports;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Canvas);
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);

            int width = ClientSize.Width - Pad * 2;
            if (width < 100) return;
            Color accent = Theme.Hex(_profile.Accent);

            int inbound = 0;
            int outbound = 0;
            foreach (NetworkSocketInfo socket in _active)
            {
                if (socket.Inbound) inbound++; else outbound++;
            }
            int listening = CountOwnListeningPorts();
            int conflicts = 0;
            foreach (NetworkPortInfo port in _info.Ports)
            {
                if (port.State == PortUsageState.Foreign || port.State == PortUsageState.OtherProgram) conflicts++;
            }

            int y = 22;
            int gap = 14;
            int tileW = (width - gap * 2) / 3;
            int tile2X = Pad + tileW + gap;
            int tile3X = Pad + tileW * 2 + gap * 2;
            int tile3W = width - tileW * 2 - gap * 2;
            DrawStatTile(g, new Rectangle(Pad, y, tileW, TileHeight), "СЛУШАЮТ ПОРТЫ",
                listening.ToString(CultureInfo.InvariantCulture),
                listening > 0 ? "портов открыто для подключений" : "нет открытых портов",
                listening > 0 ? Theme.Success : accent, 0);
            DrawStatTile(g, new Rectangle(tile2X, y, tileW, TileHeight), "АКТИВНЫЕ ПОДКЛЮЧЕНИЯ",
                _active.Count.ToString(CultureInfo.InvariantCulture),
                _active.Count > 0
                    ? "входящих: " + inbound + " · исходящих: " + outbound
                    : "сейчас нет открытых TCP-сессий",
                accent, 1);
            Color tile3Color = _info.HasError || conflicts > 0 ? Theme.Danger : Theme.Success;
            DrawStatTile(g, new Rectangle(tile3X, y, tile3W, TileHeight), "КОНФЛИКТЫ ПОРТОВ",
                conflicts.ToString(CultureInfo.InvariantCulture),
                _info.HasError ? "не удалось проверить порты"
                    : (conflicts > 0 ? "портов занято другими программами" : "все указанные порты свободны или ваши"),
                tile3Color, _info.HasError || conflicts > 0 ? 3 : 2);
            y += TileHeight + 26;

            if (_info.HasError)
            {
                int bannerH = 42;
                RectangleF banner = new RectangleF(Pad, y, width, bannerH);
                Theme.FillRoundRect(g, Theme.DangerSoft, banner, 10f);
                using (Font bannerFont = Theme.Regular(8.8f))
                {
                    Rectangle br = new Rectangle(Pad + 16, y + 1, width - 32, bannerH - 2);
                    TextRenderer.DrawText(g, "Системная таблица TCP недоступна: " + _info.Error, bannerFont, br,
                        Theme.DangerText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
                y += bannerH + 16;
            }

            // Секция портов.
            using (Font sectionFont = Theme.Semi(12.5f))
            using (Font sectionHintFont = Theme.Regular(8.8f))
            {
                TextRenderer.DrawText(g, "Порты программы", sectionFont, new Rectangle(Pad, y, width / 2, 26), Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                string hint = _ports.Count == 0 ? "не указаны" : "указано: " + _info.Ports.Count + " · показано: " + _ports.Count;
                TextRenderer.DrawText(g, hint, sectionHintFont, new Rectangle(Pad + width / 2, y + 2, width - width / 2, 24), Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            y += 34;
            int portRows = Math.Max(1, _ports.Count);
            int portCardH = portRows * PortRowHeight + 16;
            DrawWhiteCard(g, new RectangleF(Pad, y, width, portCardH));
            if (_ports.Count == 0)
            {
                using (Font emptyFont = Theme.Regular(9f))
                {
                    TextRenderer.DrawText(g, "Порты не указаны. Добавьте их через «Изменить…» в меню программы — здесь появится статус каждого порта.",
                        emptyFont, new Rectangle(Pad + 24, y + 16, width - 48, PortRowHeight), Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
            else
            {
                using (Font portFont = Theme.Semi(11.8f))
                using (Font badgeFont = Theme.Semi(8.1f))
                using (Font ownerFont = Theme.Regular(8.8f))
                using (Font detailFont = Theme.Regular(8.4f))
                {
                    for (int i = 0; i < _ports.Count; i++)
                    {
                        NetworkPortInfo port = _ports[i];
                        int ry = y + 8 + i * PortRowHeight;
                        if (i > 0)
                        {
                            using (Pen sep = new Pen(Theme.BorderSoft, 1f))
                                g.DrawLine(sep, Pad + 22, ry - 2, Pad + width - 22, ry - 2);
                        }
                        Color stateColor;
                        Color badgeFill;
                        Color badgeFore;
                        string badge;
                        NetworkPaint.GetPortColors(port.State, out stateColor, out badgeFill, out badgeFore, out badge);
                        using (SolidBrush dotBrush = new SolidBrush(stateColor))
                        {
                            g.FillEllipse(dotBrush, Pad + 24f, ry + 12f, 8f, 8f);
                        }
                        TextRenderer.DrawText(g, port.Port.ToString(CultureInfo.InvariantCulture), portFont,
                            new Rectangle(Pad + 42, ry + 4, 82, 26), Theme.Ink,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        float badgeX = Pad + 128f;
                        float badgeW = NetworkPaint.DrawBadge(g, badge, badgeFont, badgeX, ry + 6f, badgeFill, badgeFore, 22f);
                        string owner = PortOwnerText(port);
                        int ownerX = (int)(badgeX + badgeW + 10f);
                        int ownerW = Pad + width - 22 - ownerX;
                        if (ownerW > 30 && !string.IsNullOrEmpty(owner))
                        {
                            string fitted = NetworkPaint.Truncate(g, owner, ownerFont, ownerW);
                            Color ownerColor = port.State == PortUsageState.Foreign || port.State == PortUsageState.OtherProgram
                                ? Theme.DangerText : Theme.Muted;
                            TextRenderer.DrawText(g, fitted, ownerFont,
                                new Rectangle(ownerX, ry + 7, ownerW, 22), ownerColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        }
                        string detail = PortDetailText(port);
                        Rectangle detailRect = new Rectangle(Pad + 42, ry + 28, width - 64, 19);
                        TextRenderer.DrawText(g, detail, detailFont, detailRect, Theme.Subtle,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                            TextFormatFlags.PathEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    }
                }
            }
            y += portCardH + 26;

            // Секция активных подключений.
            using (Font sectionFont = Theme.Semi(12.5f))
            using (Font sectionHintFont = Theme.Regular(8.8f))
            {
                TextRenderer.DrawText(g, "Активные подключения", sectionFont, new Rectangle(Pad, y, width / 2, 26), Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                string hint = _active.Count > 0 ? "входящих: " + inbound + " · исходящих: " + outbound : "сейчас нет";
                TextRenderer.DrawText(g, hint, sectionHintFont, new Rectangle(Pad + width / 2, y + 2, width - width / 2, 24), Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            y += 34;
            if (_active.Count == 0)
            {
                int emptyH = 112;
                DrawWhiteCard(g, new RectangleF(Pad, y, width, emptyH));
                NetworkPaint.DrawEmptyConnectionsGlyph(g, Pad + width / 2f, y + 37f, Theme.Subtle);
                using (Font titleFont = Theme.Semi(10.2f))
                using (Font subFont = Theme.Regular(8.7f))
                {
                    string headline = _info.HasError ? "Сетевые данные недоступны" : "Активных подключений сейчас нет";
                    string sub;
                    if (_info.HasError) sub = "Не удалось прочитать системную таблицу TCP. Подробности выше.";
                    else if (_runtime.State == RunState.Running) sub = _active.Count == 0 && _ports.Count > 0 && listening == 0
                        ? "Процесс работает, но пока не открыл порты и не установил соединений."
                        : "Программа работает. Здесь появятся её входящие и исходящие TCP-сессии.";
                    else if (_runtime.State == RunState.Error) sub = "Программа не запущена из-за ошибки. Исправьте её и запустите снова.";
                    else sub = "Программа остановлена. Запустите её, чтобы увидеть подключения.";
                    TextRenderer.DrawText(g, headline, titleFont, new Rectangle(Pad, y + 52, width, 22), Theme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, sub, subFont, new Rectangle(Pad + 20, y + 75, width - 40, 20), Theme.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
                y += emptyH;
            }
            else
            {
                int listCardH = _active.Count * ConnectionRowHeight + 14;
                DrawWhiteCard(g, new RectangleF(Pad, y, width, listCardH));
                using (Font badgeFont = Theme.Semi(7.5f))
                using (Font flowFont = Theme.Semi(9.5f))
                using (Font subFont = Theme.Regular(8.5f))
                {
                    for (int i = 0; i < _active.Count; i++)
                    {
                        NetworkSocketInfo socket = _active[i];
                        int ry = y + 7 + i * ConnectionRowHeight;
                        if (i > 0)
                        {
                            using (Pen sep = new Pen(Theme.BorderSoft, 1f))
                                g.DrawLine(sep, Pad + 22, ry - 2, Pad + width - 22, ry - 2);
                        }
                        Color badgeFill = socket.Inbound ? Theme.SuccessSoft : Theme.AccentSoft;
                        Color badgeFore = socket.Inbound ? Theme.SuccessText : Theme.Accent;
                        string badge = socket.Inbound ? "ВХОДЯЩЕЕ" : "ИСХОДЯЩЕЕ";
                        float badgeX = Pad + 20f;
                        float badgeW = NetworkPaint.DrawBadge(g, badge, badgeFont, badgeX, ry + 16f, badgeFill, badgeFore, 24f);
                        float flowX = badgeX + 112f;
                        int flowW = Pad + width - 22 - (int)flowX;
                        string flow = socket.Inbound
                            ? socket.RemoteEndpoint + "   →   " + socket.LocalEndpoint
                            : socket.LocalEndpoint + "   →   " + socket.RemoteEndpoint;
                        flow = NetworkPaint.Truncate(g, flow, flowFont, flowW);
                        TextRenderer.DrawText(g, flow, flowFont, new Rectangle((int)flowX, ry + 8, flowW, 24), Theme.Ink,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        string sub = NetworkText.DescribeProcess(socket) + "   ·   TCP " +
                            (socket.IsIPv6 ? "IPv6" : "IPv4") + "   ·   " + NetworkSocketInfo.GetStateTitle(socket.State);
                        sub = NetworkPaint.Truncate(g, sub, subFont, flowW);
                        TextRenderer.DrawText(g, sub, subFont, new Rectangle((int)flowX, ry + 30, flowW, 20), Theme.Muted,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    }
                }
                y += listCardH;
            }
            y += 22;

            using (Font noteFont = Theme.Regular(8.3f))
            {
                string note = "Показаны активные TCP-сессии процессов этой программы: входящие и исходящие. Слушающие порты отмечены выше. Данные только читаются.";
                string fittedNote = NetworkPaint.Truncate(g, note, noteFont, width);
                TextRenderer.DrawText(g, fittedNote, noteFont, new Rectangle(Pad, y, width, 20), Theme.Subtle,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private int CountOwnListeningPorts()
        {
            List<int> own = new List<int>();
            foreach (NetworkSocketInfo socket in _info.GetListeners())
            {
                if (!own.Contains(socket.LocalPort)) own.Add(socket.LocalPort);
            }
            return own.Count;
        }

        private string PortOwnerText(NetworkPortInfo port)
        {
            if (port.State == PortUsageState.OtherProgram && !string.IsNullOrEmpty(port.OtherProgramName))
            {
                string card = "карточка «" + port.OtherProgramName + "»";
                string process = FirstListenerProcess(port);
                if (!string.IsNullOrEmpty(process)) card += " · " + process;
                return card;
            }
            if (port.State == PortUsageState.Own || port.State == PortUsageState.Foreign)
            {
                return ListenersProcessText(port);
            }
            if (port.State == PortUsageState.Free)
            {
                return _runtime.State == RunState.Running ? "программа пока не слушает этот порт" : "никто не прослушивает";
            }
            return _info.HasError ? "нет данных о владельце" : "";
        }

        private string PortDetailText(NetworkPortInfo port)
        {
            List<string> addresses = new List<string>();
            foreach (NetworkSocketInfo socket in port.Listeners)
            {
                if (!addresses.Contains(socket.LocalEndpoint)) addresses.Add(socket.LocalEndpoint);
            }
            if (addresses.Count > 0)
            {
                return "TCP · " + string.Join(" · ", addresses.ToArray());
            }
            if (port.State == PortUsageState.Free) return "TCP · порт свободен и сейчас не прослушивается";
            return "TCP · локальные адреса недоступны";
        }

        private static string FirstListenerProcess(NetworkPortInfo port)
        {
            if (port.Listeners == null || port.Listeners.Count == 0) return "";
            return NetworkText.DescribeProcess(port.Listeners[0]);
        }

        private static string ListenersProcessText(NetworkPortInfo port)
        {
            if (port.Listeners == null || port.Listeners.Count == 0) return "";
            List<int> seen = new List<int>();
            List<string> names = new List<string>();
            foreach (NetworkSocketInfo socket in port.Listeners)
            {
                if (seen.Contains(socket.Pid)) continue;
                seen.Add(socket.Pid);
                names.Add(NetworkText.DescribeProcess(socket));
            }
            if (names.Count == 0) return "";
            string first = names[0];
            if (names.Count > 1) first += " · ещё процессов: " + (names.Count - 1).ToString(CultureInfo.InvariantCulture);
            return first;
        }

        private static void DrawWhiteCard(Graphics g, RectangleF rect)
        {
            RectangleF shadow = new RectangleF(rect.X + 1f, rect.Y + 3f, rect.Width - 2f, rect.Height);
            Theme.FillRoundRect(g, Color.FromArgb(12, 23, 32, 51), shadow, 14f);
            Theme.FillRoundRect(g, Color.White, rect, 14f);
            using (GraphicsPath path = Theme.RoundRect(rect, 14f))
            using (Pen border = new Pen(Theme.Border, 1f))
            {
                g.DrawPath(border, path);
            }
        }

        private static void DrawStatTile(Graphics g, Rectangle rect, string caption, string value, string note, Color accent, int kind)
        {
            RectangleF r = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
            RectangleF shadow = new RectangleF(rect.X + 1f, rect.Y + 3f, rect.Width - 2f, rect.Height);
            Theme.FillRoundRect(g, Color.FromArgb(12, 23, 32, 51), shadow, 14f);
            Theme.FillRoundRect(g, Color.White, r, 14f);
            using (GraphicsPath path = Theme.RoundRect(r, 14f))
            using (Pen border = new Pen(Theme.Border, 1f))
            {
                g.DrawPath(border, path);
            }
            // Мягкий цветной акцент слева.
            Theme.FillRoundRect(g, accent, new RectangleF(rect.X, rect.Y + 18f, 3f, rect.Height - 36f), 1.5f);

            int iconSize = 38;
            RectangleF iconRect = new RectangleF(rect.Right - iconSize - 18f, rect.Y + 17f, iconSize, iconSize);
            Theme.FillRoundRect(g, Color.FromArgb(26, accent), iconRect, 11f);
            NetworkPaint.DrawTileGlyph(g, kind, rect.Right - 18f - iconSize / 2f, rect.Y + 17f + iconSize / 2f, accent);

            using (Font captionFont = Theme.Semi(7.5f))
            {
                TextRenderer.DrawText(g, caption, captionFont,
                    new Rectangle(rect.X + 18, rect.Y + 13, rect.Width - 68, 16), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Font valueFont = Theme.Semi(20.5f))
            {
                TextRenderer.DrawText(g, value, valueFont,
                    new Rectangle(rect.X + 17, rect.Y + 29, 110, 38), accent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Font noteFont = Theme.Regular(8.4f))
            {
                TextRenderer.DrawText(g, note, noteFont,
                    new Rectangle(rect.X + 18, rect.Y + 67, rect.Width - 36, 18), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }

    internal static class NetworkPaint
    {
        public static int Measure(Graphics g, string text, Font font)
        {
            return TextRenderer.MeasureText(g, text ?? "", font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        }

        public static string Truncate(Graphics g, string text, Font font, int maxWidth)
        {
            string value = text ?? "";
            if (maxWidth <= 0) return "";
            if (Measure(g, value, font) <= maxWidth) return value;
            int low = 0;
            int high = value.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (Measure(g, value.Substring(0, mid).TrimEnd() + "…", font) <= maxWidth)
                    low = mid;
                else
                    high = mid - 1;
            }
            if (low <= 0) return "…";
            return value.Substring(0, low).TrimEnd() + "…";
        }

        public static float DrawBadge(Graphics g, string text, Font font, float x, float y, Color fill, Color fore, float height)
        {
            float width = Measure(g, text, font) + 20f;
            RectangleF rect = new RectangleF(x, y, width, height);
            Theme.FillRoundRect(g, fill, rect, height / 2f);
            Rectangle textRect = new Rectangle((int)x + 10, (int)y + 1, (int)width - 16, (int)height - 2);
            TextRenderer.DrawText(g, text, font, textRect, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return width;
        }

        public static void GetPortColors(PortUsageState state, out Color dot, out Color fill, out Color fore, out string badge)
        {
            if (state == PortUsageState.Own)
            {
                dot = Theme.Success;
                fill = Theme.SuccessSoft;
                fore = Theme.SuccessText;
                badge = "Слушает программа";
            }
            else if (state == PortUsageState.Foreign)
            {
                dot = Theme.Danger;
                fill = Theme.DangerSoft;
                fore = Theme.DangerText;
                badge = "Занят другим процессом";
            }
            else if (state == PortUsageState.OtherProgram)
            {
                dot = Theme.Danger;
                fill = Theme.DangerSoft;
                fore = Theme.DangerText;
                badge = "Занят другой карточкой";
            }
            else if (state == PortUsageState.Free)
            {
                dot = Theme.Subtle;
                fill = Theme.WarnSoft;
                fore = Theme.Muted;
                badge = "Свободен";
            }
            else
            {
                dot = Theme.Subtle;
                fill = Theme.WarnSoft;
                fore = Theme.Muted;
                badge = "Нет данных";
            }
        }

        public static void DrawHubGlyph(Graphics g, float cx, float cy, float radius, Color accent, Color background)
        {
            PointF center = new PointF(cx, cy);
            PointF[] nodes = new PointF[]
            {
                new PointF(cx - radius * 0.68f, cy - radius * 0.48f),
                new PointF(cx + radius * 0.68f, cy - radius * 0.48f),
                new PointF(cx - radius * 0.68f, cy + radius * 0.48f),
                new PointF(cx + radius * 0.68f, cy + radius * 0.48f)
            };
            using (Pen link = new Pen(Color.FromArgb(185, accent), 2.2f))
            {
                link.StartCap = LineCap.Round;
                link.EndCap = LineCap.Round;
                foreach (PointF node in nodes) g.DrawLine(link, center, node);
            }
            using (SolidBrush outer = new SolidBrush(Color.FromArgb(230, accent)))
            using (SolidBrush inner = new SolidBrush(background))
            using (SolidBrush hub = new SolidBrush(accent))
            {
                foreach (PointF node in nodes)
                {
                    g.FillEllipse(outer, node.X - 5f, node.Y - 5f, 10f, 10f);
                    g.FillEllipse(inner, node.X - 2.1f, node.Y - 2.1f, 4.2f, 4.2f);
                }
                g.FillEllipse(outer, cx - 8f, cy - 8f, 16f, 16f);
                g.FillEllipse(hub, cx - 5.4f, cy - 5.4f, 10.8f, 10.8f);
                g.FillEllipse(inner, cx - 1.8f, cy - 1.8f, 3.6f, 3.6f);
            }
        }

        public static void DrawTileGlyph(Graphics g, int kind, float cx, float cy, Color accent)
        {
            using (Pen pen = new Pen(accent, 2f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (kind == 0)
                {
                    using (SolidBrush b = new SolidBrush(accent))
                        g.FillEllipse(b, cx - 2.5f, cy + 4.5f, 5f, 5f);
                    g.DrawArc(pen, cx - 8f, cy - 3f, 16f, 16f, 220f, 100f);
                    g.DrawArc(pen, cx - 13f, cy - 8f, 26f, 26f, 220f, 100f);
                }
                else if (kind == 1)
                {
                    g.DrawLine(pen, cx - 9f, cy - 3.5f, cx + 8f, cy - 3.5f);
                    g.DrawLines(pen, new PointF[] { new PointF(cx + 4f, cy - 7.5f), new PointF(cx + 8.5f, cy - 3.5f), new PointF(cx + 4f, cy + 0.5f) });
                    g.DrawLine(pen, cx + 9f, cy + 4f, cx - 8f, cy + 4f);
                    g.DrawLines(pen, new PointF[] { new PointF(cx - 4f, cy), new PointF(cx - 8.5f, cy + 4f), new PointF(cx - 4f, cy + 8f) });
                }
                else if (kind == 2)
                {
                    g.DrawEllipse(pen, cx - 6.5f, cy - 6.5f, 13f, 13f);
                    // Маленькая галочка: конфликтов нет.
                    g.DrawLines(pen, new PointF[] { new PointF(cx - 3.5f, cy), new PointF(cx - 1f, cy + 2.6f), new PointF(cx + 3.8f, cy - 2.8f) });
                }
                else
                {
                    g.DrawEllipse(pen, cx - 7f, cy - 7f, 14f, 14f);
                    g.DrawLine(pen, cx, cy - 3.8f, cx, cy + 0.8f);
                    using (SolidBrush b = new SolidBrush(accent))
                        g.FillEllipse(b, cx - 1.25f, cy + 3.3f, 2.5f, 2.5f);
                }
            }
        }

        public static void DrawEmptyConnectionsGlyph(Graphics g, float cx, float cy, Color color)
        {
            float r = 19f;
            RectangleF circle = new RectangleF(cx - r, cy - r, r * 2, r * 2);
            using (SolidBrush fill = new SolidBrush(Theme.WarnSoft))
            using (Pen pen = new Pen(color, 1.6f))
            {
                g.FillEllipse(fill, circle);
                g.DrawLine(pen, cx - 7f, cy, cx + 7f, cy);
            }
        }
    }
}
