using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Pult
{
    internal enum IconKind
    {
        None,
        Play,
        Stop,
        Globe,
        Plus,
        Refresh,
        Dots,
        Folder,
        Pencil,
        Log,
        Trash
    }

    internal static class Theme
    {
        public static readonly Color Canvas = Hex("#F5F6FA");
        public static readonly Color White = Color.White;
        public static readonly Color Ink = Hex("#172033");
        public static readonly Color Text = Hex("#222B3D");
        public static readonly Color Muted = Hex("#6B7488");
        public static readonly Color Subtle = Hex("#8D96A8");
        public static readonly Color Border = Hex("#E1E6EF");
        public static readonly Color BorderSoft = Hex("#EDF0F5");
        public static readonly Color Accent = Hex("#4F46E5");
        public static readonly Color AccentDark = Hex("#3F37C9");
        public static readonly Color AccentSoft = Hex("#EEF0FF");
        public static readonly Color Success = Hex("#0E9F76");
        public static readonly Color SuccessSoft = Hex("#E7F7F1");
        public static readonly Color SuccessText = Hex("#087A5D");
        public static readonly Color Danger = Hex("#D43C4B");
        public static readonly Color DangerSoft = Hex("#FDECEC");
        public static readonly Color DangerText = Hex("#B42318");
        public static readonly Color WarnSoft = Hex("#F3F5F9");
        public static readonly Color DisabledFill = Hex("#EEF1F6");
        public static readonly Color DisabledText = Hex("#A2ABBA");
        public static readonly Color DisabledBorder = Hex("#E7EAF0");
        public static readonly Color Selection = Hex("#E9EBFF");
        public static readonly string FontFamily = "Segoe UI";
        public static readonly string SemiFamily = "Segoe UI Semibold";

        public static Color Hex(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return Accent;
            }
            value = value.TrimStart('#');
            if (value.Length != 6)
            {
                return Accent;
            }
            int r, g, b;
            if (!int.TryParse(value.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out r) ||
                !int.TryParse(value.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out g) ||
                !int.TryParse(value.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out b))
            {
                return Accent;
            }
            return Color.FromArgb(r, g, b);
        }

        public static Font F(float size, FontStyle style)
        {
            return new Font(FontFamily, size, style, GraphicsUnit.Point);
        }

        public static Font Regular(float size)
        {
            return new Font(FontFamily, size, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font Semi(float size)
        {
            Font font = null;
            try
            {
                font = new Font(SemiFamily, size, FontStyle.Regular, GraphicsUnit.Point);
                if (string.Equals(font.Name, SemiFamily, StringComparison.OrdinalIgnoreCase))
                {
                    return font;
                }
                font.Dispose();
            }
            catch
            {
                if (font != null) font.Dispose();
            }
            return new Font(FontFamily, size, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static Color Mix(Color from, Color to, float amount)
        {
            if (amount < 0) amount = 0;
            if (amount > 1) amount = 1;
            return Color.FromArgb(
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        public static Color Lighten(Color color, float amount)
        {
            return Mix(color, Color.White, amount);
        }

        public static Color Darken(Color color, float amount)
        {
            return Mix(color, Color.Black, amount);
        }

        public static Color WithAlpha(Color color, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), color.R, color.G, color.B);
        }

        public static GraphicsPath RoundRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float limit = Math.Min(rect.Width, rect.Height) / 2f;
            if (radius > limit) radius = limit;
            if (radius <= 0.01f)
            {
                path.AddRectangle(rect);
                path.CloseFigure();
                return path;
            }
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundRect(Graphics g, Color color, RectangleF rect, float radius)
        {
            using (GraphicsPath path = RoundRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRoundRect(Graphics g, Color color, RectangleF rect, float radius, float width)
        {
            using (GraphicsPath path = RoundRect(rect, radius))
            using (Pen pen = new Pen(color, width))
            {
                pen.Alignment = PenAlignment.Center;
                g.DrawPath(pen, path);
            }
        }

        public static void DrawIcon(Graphics g, IconKind icon, RectangleF bounds, Color color, float stroke)
        {
            if (icon == IconKind.None)
            {
                return;
            }
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float x = bounds.X;
            float y = bounds.Y;
            float w = bounds.Width;
            float h = bounds.Height;
            using (Pen pen = new Pen(color, stroke))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (icon)
                {
                    case IconKind.Play:
                    {
                        PointF[] pts = new PointF[]
                        {
                            new PointF(x + w * 0.28f, y + h * 0.16f),
                            new PointF(x + w * 0.82f, y + h * 0.50f),
                            new PointF(x + w * 0.28f, y + h * 0.84f)
                        };
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddPolygon(pts);
                            g.FillPath(brush, path);
                            g.DrawPath(pen, path);
                        }
                        break;
                    }
                    case IconKind.Stop:
                    {
                        RectangleF r = new RectangleF(x + w * 0.23f, y + h * 0.23f, w * 0.54f, h * 0.54f);
                        using (GraphicsPath path = RoundRect(r, w * 0.08f))
                        {
                            g.FillPath(brush, path);
                        }
                        break;
                    }
                    case IconKind.Globe:
                    {
                        RectangleF r = new RectangleF(x + w * 0.10f, y + h * 0.10f, w * 0.80f, h * 0.80f);
                        g.DrawEllipse(pen, r);
                        g.DrawEllipse(pen, x + w * 0.32f, y + h * 0.10f, w * 0.36f, h * 0.80f);
                        g.DrawLine(pen, x + w * 0.10f, y + h * 0.50f, x + w * 0.90f, y + h * 0.50f);
                        break;
                    }
                    case IconKind.Plus:
                    {
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.18f, x + w * 0.50f, y + h * 0.82f);
                        g.DrawLine(pen, x + w * 0.18f, y + h * 0.50f, x + w * 0.82f, y + h * 0.50f);
                        break;
                    }
                    case IconKind.Refresh:
                    {
                        RectangleF r = new RectangleF(x + w * 0.13f, y + h * 0.13f, w * 0.74f, h * 0.74f);
                        g.DrawArc(pen, r, -55f, 285f);
                        double angle = 230.0 * Math.PI / 180.0;
                        float cx = r.X + r.Width / 2f;
                        float cy = r.Y + r.Height / 2f;
                        float rx = r.Width / 2f;
                        float ry = r.Height / 2f;
                        PointF tip = new PointF(cx + rx * (float)Math.Cos(angle), cy + ry * (float)Math.Sin(angle));
                        PointF back1 = new PointF(tip.X + w * 0.23f, tip.Y + h * 0.02f);
                        PointF back2 = new PointF(tip.X + w * 0.03f, tip.Y + h * 0.25f);
                        g.DrawLine(pen, tip, back1);
                        g.DrawLine(pen, tip, back2);
                        break;
                    }
                    case IconKind.Dots:
                    {
                        float r = Math.Max(1.35f, w * 0.095f);
                        g.FillEllipse(brush, x + w * 0.18f - r, y + h * 0.5f - r, r * 2, r * 2);
                        g.FillEllipse(brush, x + w * 0.50f - r, y + h * 0.5f - r, r * 2, r * 2);
                        g.FillEllipse(brush, x + w * 0.82f - r, y + h * 0.5f - r, r * 2, r * 2);
                        break;
                    }
                    case IconKind.Folder:
                    {
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLines(new PointF[]
                            {
                                new PointF(x + w * 0.08f, y + h * 0.30f),
                                new PointF(x + w * 0.38f, y + h * 0.30f),
                                new PointF(x + w * 0.49f, y + h * 0.42f),
                                new PointF(x + w * 0.92f, y + h * 0.42f),
                                new PointF(x + w * 0.92f, y + h * 0.84f),
                                new PointF(x + w * 0.08f, y + h * 0.84f)
                            });
                            path.CloseFigure();
                            g.DrawPath(pen, path);
                        }
                        break;
                    }
                    case IconKind.Pencil:
                    {
                        g.DrawLine(pen, x + w * 0.22f, y + h * 0.78f, x + w * 0.78f, y + h * 0.22f);
                        g.DrawLine(pen, x + w * 0.14f, y + h * 0.86f, x + w * 0.22f, y + h * 0.78f);
                        g.DrawLine(pen, x + w * 0.70f, y + h * 0.18f, x + w * 0.82f, y + h * 0.30f);
                        break;
                    }
                    case IconKind.Log:
                    {
                        g.DrawLine(pen, x + w * 0.18f, y + h * 0.28f, x + w * 0.82f, y + h * 0.28f);
                        g.DrawLine(pen, x + w * 0.18f, y + h * 0.50f, x + w * 0.82f, y + h * 0.50f);
                        g.DrawLine(pen, x + w * 0.18f, y + h * 0.72f, x + w * 0.62f, y + h * 0.72f);
                        break;
                    }
                    case IconKind.Trash:
                    {
                        g.DrawLine(pen, x + w * 0.18f, y + h * 0.28f, x + w * 0.82f, y + h * 0.28f);
                        g.DrawLine(pen, x + w * 0.38f, y + h * 0.16f, x + w * 0.62f, y + h * 0.16f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.28f, y + h * 0.28f),
                            new PointF(x + w * 0.33f, y + h * 0.84f),
                            new PointF(x + w * 0.67f, y + h * 0.84f),
                            new PointF(x + w * 0.72f, y + h * 0.28f)
                        });
                        g.DrawLine(pen, x + w * 0.44f, y + h * 0.42f, x + w * 0.46f, y + h * 0.70f);
                        g.DrawLine(pen, x + w * 0.56f, y + h * 0.42f, x + w * 0.54f, y + h * 0.70f);
                        break;
                    }
                }
            }
            g.Restore(state);
        }
    }
}
