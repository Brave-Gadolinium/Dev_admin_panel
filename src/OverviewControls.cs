using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Pult
{
    internal sealed class HeaderBar : Panel
    {
        private readonly RoundedButton _addButton;
        private readonly RoundedButton _refreshButton;

        public event EventHandler AddClicked;
        public event EventHandler RefreshClicked;

        public HeaderBar(ToolTip tips)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = 78;
            Dock = DockStyle.Top;

            _refreshButton = new RoundedButton();
            _refreshButton.Text = "Обновить";
            _refreshButton.Icon = IconKind.Refresh;
            _refreshButton.IconSize = 14f;
            _refreshButton.IconGap = 6f;
            _refreshButton.Font = Theme.Semi(9f);
            _refreshButton.ForeColor = Theme.Text;
            _refreshButton.FillColor = Color.White;
            _refreshButton.HoverColor = Color.FromArgb(245, 247, 251);
            _refreshButton.PressedColor = Color.FromArgb(235, 239, 246);
            _refreshButton.BorderColor = Theme.Border;
            _refreshButton.CornerRadius = 11;
            _refreshButton.Click += delegate { Raise(RefreshClicked); };
            if (tips != null)
            {
                tips.SetToolTip(_refreshButton, "Перечитать настройки и обновить состояние");
            }
            Controls.Add(_refreshButton);

            _addButton = new RoundedButton();
            _addButton.Text = "Добавить программу";
            _addButton.Icon = IconKind.Plus;
            _addButton.IconSize = 14f;
            _addButton.IconGap = 6f;
            _addButton.Font = Theme.Semi(9.5f);
            _addButton.ForeColor = Color.White;
            _addButton.FillColor = Theme.Accent;
            _addButton.HoverColor = Theme.Darken(Theme.Accent, 0.09f);
            _addButton.PressedColor = Theme.Darken(Theme.Accent, 0.17f);
            _addButton.BorderColor = Color.Empty;
            _addButton.CornerRadius = 11;
            _addButton.Click += delegate { Raise(AddClicked); };
            if (tips != null)
            {
                tips.SetToolTip(_addButton, "Добавить программу в панель (Ctrl+N)");
            }
            Controls.Add(_addButton);
            LayoutButtons();
        }

        public RoundedButton AddButton
        {
            get { return _addButton; }
        }

        public RoundedButton RefreshButton
        {
            get { return _refreshButton; }
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutButtons();
        }

        private void LayoutButtons()
        {
            if (_addButton == null) return;
            int right = Width - 32;
            _addButton.SetBounds(right - 222, 19, 222, 40);
            _refreshButton.SetBounds(_addButton.Left - 10 - 124, 19, 124, 40);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Theme.FillRoundRect(g, Theme.Accent, new RectangleF(28f, 18f, 42f, 42f), 13f);
            Theme.DrawIcon(g, IconKind.Play, new RectangleF(40f, 28f, 20f, 20f), Color.White, 2f);
            using (SolidBrush dot = new SolidBrush(Theme.Success))
            using (Pen ring = new Pen(Color.White, 2f))
            {
                float d = 11f;
                float dx = 58f;
                float dy = 46f;
                g.FillEllipse(dot, dx, dy, d, d);
                g.DrawEllipse(ring, dx, dy, d, d);
            }

            using (Font brand = Theme.Semi(17.5f))
            {
                TextRenderer.DrawText(g, "Пульт", brand, new Rectangle(83, 15, 300, 32), Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Font sub = Theme.Regular(8.75f))
            {
                TextRenderer.DrawText(g, "Панель управления программами", sub, new Rectangle(84, 46, 400, 20), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Pen line = new Pen(Theme.Border, 1f))
            {
                g.DrawLine(line, 0, Height - 1, Width, Height - 1);
            }
        }
    }

    internal sealed class SummaryBar : Control
    {
        private int _total;
        private int _running;
        private int _gitFound;

        public SummaryBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Canvas;
            Height = 36;
            TabStop = false;
            AccessibleName = "Сводка";
        }

        public void SetData(int total, int running, int gitFound)
        {
            if (_total == total && _running == running && _gitFound == gitFound)
            {
                return;
            }
            _total = total;
            _running = running;
            _gitFound = gitFound;
            AccessibleDescription = "Программ: " + total + ", работает: " + running + ", Git найден: " + gitFound;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(BackColor);
            string[] labels = new string[]
            {
                "Всего программ: " + _total.ToString(),
                "Работает: " + _running.ToString(),
                "Git найден: " + _gitFound.ToString() + " из " + _total.ToString()
            };
            Color[] dots = new Color[] { Theme.Accent, Theme.Success, Color.FromArgb(124, 58, 237) };
            int x = 0;
            using (Font font = Theme.Semi(9f))
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    Size textSize = TextRenderer.MeasureText(labels[i], font, new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    int width = 14 + 7 + 7 + textSize.Width + 13;
                    RectangleF rect = new RectangleF(x + 0.5f, 1.5f, width - 1f, 31f);
                    using (GraphicsPath path = Theme.RoundRect(rect, 10f))
                    using (SolidBrush fill = new SolidBrush(Color.White))
                    using (Pen border = new Pen(Theme.Border, 1f))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(border, path);
                    }
                    using (SolidBrush dot = new SolidBrush(dots[i]))
                    {
                        g.FillEllipse(dot, x + 14f, 15.5f, 7f, 7f);
                    }
                    TextRenderer.DrawText(g, labels[i], font, new Rectangle(x + 28, 0, textSize.Width + 2, Height), Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    x += width + 8;
                }
            }
        }
    }

    internal sealed class EmptyStatePanel : Control
    {
        private readonly RoundedButton _addButton;

        public event EventHandler AddClicked;

        public EmptyStatePanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Canvas;
            Height = 326;
            AccessibleName = "Пока нет программ";

            _addButton = new RoundedButton();
            _addButton.Text = "Добавить первую программу";
            _addButton.Icon = IconKind.Plus;
            _addButton.IconSize = 14f;
            _addButton.IconGap = 7f;
            _addButton.Font = Theme.Semi(9.5f);
            _addButton.ForeColor = Color.White;
            _addButton.FillColor = Theme.Accent;
            _addButton.HoverColor = Theme.Darken(Theme.Accent, 0.09f);
            _addButton.PressedColor = Theme.Darken(Theme.Accent, 0.17f);
            _addButton.BorderColor = Color.Empty;
            _addButton.CornerRadius = 11;
            _addButton.SurroundColor = Color.White;
            _addButton.Size = new Size(258, 42);
            _addButton.Click += delegate
            {
                if (AddClicked != null) AddClicked(this, EventArgs.Empty);
            };
            Controls.Add(_addButton);
            OnResize(EventArgs.Empty);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_addButton != null)
            {
                _addButton.Location = new Point((Width - _addButton.Width) / 2, 244);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float cardHeight = Height - 6f;
            RectangleF shadow = new RectangleF(3f, 4f, Width - 6f, cardHeight - 1f);
            Theme.FillRoundRect(g, Theme.WithAlpha(Theme.Ink, 13), shadow, 18f);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, cardHeight);
            using (GraphicsPath path = Theme.RoundRect(rect, 18f))
            using (SolidBrush fill = new SolidBrush(Color.White))
            using (Pen border = new Pen(Theme.Border, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            float cx = Width / 2f;
            RectangleF art = new RectangleF(cx - 38f, 42f, 76f, 76f);
            Theme.FillRoundRect(g, Theme.AccentSoft, art, 23f);
            Theme.DrawIcon(g, IconKind.Play, new RectangleF(cx - 14f, 61f, 30f, 30f), Theme.Accent, 1.8f);

            using (Font title = Theme.Semi(15f))
            {
                TextRenderer.DrawText(g, "Пока нет программ", title, new Rectangle(0, 138, Width, 30), Theme.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            using (Font body = Theme.Regular(9.5f))
            {
                TextRenderer.DrawText(g, "Добавьте первую программу — укажите папку проекта и команду запуска.",
                    body, new Rectangle(0, 176, Width, 22), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, "Код программ менять не нужно. Панель можно закрыть в любой момент.",
                    body, new Rectangle(0, 199, Width, 22), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }
}
