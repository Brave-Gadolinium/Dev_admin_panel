using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Pult
{
    internal sealed class RoundedButton : Button
    {
        private bool _hover;
        private bool _pressed;
        private int _cornerRadius = 10;
        private IconKind _icon = IconKind.None;
        private float _iconSize = 15f;
        private float _iconGap = 7f;
        private Color _fillColor = Theme.Accent;
        private Color _hoverColor = Color.Empty;
        private Color _pressedColor = Color.Empty;
        private Color _borderColor = Color.Empty;
        private Color _disabledFillColor = Theme.DisabledFill;
        private Color _disabledTextColor = Theme.DisabledText;
        private Color _disabledBorderColor = Theme.DisabledBorder;
        private Color _surroundColor = Color.Empty;

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            ForeColor = Color.White;
            Font = Theme.Semi(9.5f);
            Cursor = Cursors.Hand;
            TabStop = true;
            Height = 40;
        }

        public Color FillColor
        {
            get { return _fillColor; }
            set { _fillColor = value; Invalidate(); }
        }

        public Color HoverColor
        {
            get { return _hoverColor; }
            set { _hoverColor = value; Invalidate(); }
        }

        public Color PressedColor
        {
            get { return _pressedColor; }
            set { _pressedColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public Color DisabledFillColor
        {
            get { return _disabledFillColor; }
            set { _disabledFillColor = value; Invalidate(); }
        }

        public Color DisabledTextColor
        {
            get { return _disabledTextColor; }
            set { _disabledTextColor = value; Invalidate(); }
        }

        public Color DisabledBorderColor
        {
            get { return _disabledBorderColor; }
            set { _disabledBorderColor = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = value; Invalidate(); }
        }

        public IconKind Icon
        {
            get { return _icon; }
            set { _icon = value; Invalidate(); }
        }

        public float IconSize
        {
            get { return _iconSize; }
            set { _iconSize = value; Invalidate(); }
        }

        public float IconGap
        {
            get { return _iconGap; }
            set { _iconGap = value; Invalidate(); }
        }

        /// <summary>
        /// Цвет поверхности под скруглёнными углами кнопки. Нужен, чтобы при каждой
        /// перерисовке полностью очищать буфер и не оставлять следов старого состояния.
        /// </summary>
        public Color SurroundColor
        {
            get { return _surroundColor; }
            set { _surroundColor = value; Invalidate(); }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _hover = false;
            _pressed = false;
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnKeyDown(KeyEventArgs kevent)
        {
            if (kevent.KeyCode == Keys.Space || kevent.KeyCode == Keys.Enter)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnKeyDown(kevent);
        }

        protected override void OnKeyUp(KeyEventArgs kevent)
        {
            _pressed = false;
            Invalidate();
            base.OnKeyUp(kevent);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _pressed = false;
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            Color surround = _surroundColor.IsEmpty
                ? (Parent != null ? Parent.BackColor : Color.White)
                : _surroundColor;
            g.Clear(surround);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color fill;
            Color text;
            Color border;
            if (Enabled)
            {
                fill = _pressed
                    ? (_pressedColor.IsEmpty ? Theme.Darken(_hoverColor.IsEmpty ? _fillColor : _hoverColor, 0.08f) : _pressedColor)
                    : (_hover ? (_hoverColor.IsEmpty ? Theme.Darken(_fillColor, 0.08f) : _hoverColor) : _fillColor);
                text = ForeColor;
                border = _borderColor;
            }
            else
            {
                fill = _disabledFillColor;
                text = _disabledTextColor;
                border = _disabledBorderColor;
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (GraphicsPath path = Theme.RoundRect(rect, _cornerRadius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (!border.IsEmpty)
                {
                    using (Pen pen = new Pen(border, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            string caption = Text ?? "";
            Font font = Font;
            Size textSize = TextRenderer.MeasureText(g, caption, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            float totalWidth = textSize.Width;
            float iconSize = _icon == IconKind.None ? 0f : _iconSize;
            float gap = _icon == IconKind.None ? 0f : _iconGap;
            totalWidth += iconSize + gap;
            float startX = (Width - totalWidth) / 2f;
            if (_icon != IconKind.None)
            {
                RectangleF iconRect = new RectangleF(startX, (Height - iconSize) / 2f, iconSize, iconSize);
                Theme.DrawIcon(g, _icon, iconRect, text, 1.7f);
                startX += iconSize + gap;
            }
            Rectangle textRect = new Rectangle((int)Math.Floor(startX), 0, Math.Max(1, Width - (int)Math.Floor(startX)), Height);
            TextRenderer.DrawText(g, caption, font, textRect, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (Focused && ShowFocusCues && Enabled)
            {
                RectangleF focusRect = new RectangleF(3.5f, 3.5f, Math.Max(1f, Width - 7f), Math.Max(1f, Height - 7f));
                using (GraphicsPath path = Theme.RoundRect(focusRect, Math.Max(2f, _cornerRadius - 3f)))
                using (Pen pen = new Pen(Theme.WithAlpha(text, 110), 1.2f))
                {
                    pen.DashStyle = DashStyle.Dot;
                    g.DrawPath(pen, path);
                }
            }
        }
    }

    internal sealed class PillLabel : Control
    {
        private Color _fillColor = Theme.WarnSoft;
        private Color _dotColor = Color.Empty;
        private Color _borderColor = Color.Empty;
        private int _padX = 10;

        public PillLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
            Height = 28;
            Font = Theme.Semi(8.5f);
            ForeColor = Theme.Muted;
        }

        public Color FillColor
        {
            get { return _fillColor; }
            set { _fillColor = value; Invalidate(); }
        }

        public Color DotColor
        {
            get { return _dotColor; }
            set { _dotColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public void SetPill(string text, Color fill, Color fore, Color dot, Color border)
        {
            Text = text ?? "";
            _fillColor = fill;
            ForeColor = fore;
            _dotColor = dot;
            _borderColor = border;
            AutoSizePill();
            Invalidate();
        }

        public void AutoSizePill()
        {
            Size measured = TextRenderer.MeasureText(Text ?? "", Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int dots = _dotColor.IsEmpty ? 0 : 14;
            Width = _padX * 2 + dots + measured.Width;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            AutoSizePill();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AutoSizePill();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (GraphicsPath path = Theme.RoundRect(rect, Height / 2f))
            using (SolidBrush brush = new SolidBrush(_fillColor))
            {
                g.FillPath(brush, path);
                if (!_borderColor.IsEmpty)
                {
                    using (Pen pen = new Pen(_borderColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
            int textX = _padX;
            if (!_dotColor.IsEmpty)
            {
                float d = 7f;
                using (SolidBrush dot = new SolidBrush(_dotColor))
                {
                    g.FillEllipse(dot, _padX, (Height - d) / 2f, d, d);
                }
                textX += 14;
            }
            Rectangle textRect = new Rectangle(textX, 0, Math.Max(1, Width - textX - 4), Height);
            TextRenderer.DrawText(g, Text ?? "", Font, textRect, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class ColorDotButton : Button
    {
        private Color _accent = Theme.Accent;
        private bool _selected;
        private bool _hover;

        public ColorDotButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(32, 32);
        }

        public Color Accent
        {
            get { return _accent; }
            set { _accent = value; Invalidate(); }
        }

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = Width / 2f;
            float cy = Height / 2f;
            float r = Math.Min(Width, Height) / 2f - 3f;
            using (SolidBrush brush = new SolidBrush(_accent))
            {
                g.FillEllipse(brush, cx - r * 0.72f, cy - r * 0.72f, r * 1.44f, r * 1.44f);
            }
            if (_selected)
            {
                using (Pen pen = new Pen(_accent, 2f))
                {
                    g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
                }
                using (Pen pen = new Pen(Color.White, 2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(cx - r * 0.32f, cy + r * 0.01f),
                        new PointF(cx - r * 0.08f, cy + r * 0.25f),
                        new PointF(cx + r * 0.36f, cy - r * 0.22f)
                    });
                }
            }
            else if (_hover || Focused)
            {
                using (Pen pen = new Pen(Theme.WithAlpha(_accent, 85), 1.5f))
                {
                    g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
                }
            }
        }
    }

    internal sealed class RoundedTextBox : Panel
    {
        private readonly TextBox _box;
        private bool _focused;
        private string _cue = "";

        public RoundedTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = 40;
            TabStop = false;
            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.Font = Theme.Regular(10.5f);
            _box.ForeColor = Theme.Ink;
            _box.BackColor = Color.White;
            _box.AutoSize = false;
            _box.Enter += delegate { _focused = true; Invalidate(); };
            _box.Leave += delegate { _focused = false; Invalidate(); };
            _box.HandleCreated += delegate { NativeUi.SetCue(_box, _cue); };
            Controls.Add(_box);
            Click += delegate { _box.Focus(); };
        }

        public TextBox Inner
        {
            get { return _box; }
        }

        public string Value
        {
            get { return _box.Text; }
            set { _box.Text = value ?? ""; }
        }

        public string Cue
        {
            get { return _cue; }
            set
            {
                _cue = value ?? "";
                NativeUi.SetCue(_box, _cue);
            }
        }

        public void FocusInput()
        {
            _box.Focus();
            _box.SelectAll();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_box != null)
            {
                int h = _box.PreferredHeight;
                _box.SetBounds(12, Math.Max(2, (Height - h) / 2), Math.Max(10, Width - 24), h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 1.5f);
            Color border = _focused ? Theme.Accent : Theme.Border;
            using (GraphicsPath path = Theme.RoundRect(rect, 10f))
            using (Pen pen = new Pen(border, _focused ? 1.6f : 1f))
            {
                g.DrawPath(pen, path);
            }
        }
    }

    internal static class UILabel
    {
        public static Label Make(string text, Font font, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.AutoSize = true;
            label.BackColor = Color.Transparent;
            label.UseMnemonic = false;
            return label;
        }
    }
}
