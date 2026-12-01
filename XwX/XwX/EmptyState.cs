using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    public enum EmptyIcon { Tray, Document, Gamepad, Users }

    /// <summary>Пустое состояние: большая иконка-заглушка и текст по центру.</summary>
    public class EmptyStatePanel : Control
    {
        private readonly Func<string> _text;
        private readonly EmptyIcon _icon;

        public EmptyStatePanel(Func<string> text, EmptyIcon icon)
        {
            _text = text;
            _icon = icon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            TabStop = false;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var dgv = Parent as DataGridView;
            if (dgv != null) e.Graphics.Clear(dgv.BackgroundColor);   // поверх таблицы — цвет её фона
            else base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int cx = Width / 2;
            int cy = Math.Max(64, Height / 2 - 28);
            var circle = new Rectangle(cx - 48, cy - 48, 96, 96);

            using (var br = new SolidBrush(Color.FromArgb(Theme.IsDarkMode ? 40 : 30, Theme.Muted)))
                g.FillEllipse(br, circle);

            DrawGlyph(g, _icon, cx - 24, cy - 24, 48f);

            string text = _text != null ? _text() : "";
            using (var f = new Font("Segoe UI Semibold", 13f))
                TextRenderer.DrawText(g, text, f, new Rectangle(20, circle.Bottom + 14, Math.Max(10, Width - 40), 56),
                    Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }

        private static void DrawGlyph(Graphics g, EmptyIcon kind, float x, float y, float size)
        {
            Color c = Color.FromArgb(Theme.IsDarkMode ? 190 : 170, Theme.Muted);
            float s = size / 48f;
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(s, s);
            using (var pen = new Pen(c, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (kind)
                {
                    case EmptyIcon.Tray:
                        g.DrawLines(pen, new[] {
                            new PointF(6, 28), new PointF(13, 28), new PointF(16, 34), new PointF(32, 34),
                            new PointF(35, 28), new PointF(42, 28) });
                        g.DrawLines(pen, new[] { new PointF(6, 28), new PointF(11, 12), new PointF(37, 12), new PointF(42, 28) });
                        g.DrawLines(pen, new[] { new PointF(6, 28), new PointF(6, 39), new PointF(42, 39), new PointF(42, 28) });
                        break;
                    case EmptyIcon.Document:
                        using (var p = Theme.RoundRect(12, 6, 24, 36, 4))
                            g.DrawPath(pen, p);
                        g.DrawLine(pen, 18, 17, 30, 17);
                        g.DrawLine(pen, 18, 24, 30, 24);
                        g.DrawLine(pen, 18, 31, 25, 31);
                        break;
                    case EmptyIcon.Users:
                        g.DrawEllipse(pen, 17, 7, 14, 14);
                        g.DrawArc(pen, 9, 26, 30, 26, 180, 180);
                        break;
                    case EmptyIcon.Gamepad:
                        Theme.DrawGamepad(g, 0, 0, 48f, c, Theme.Lerp(Theme.Bg, Theme.Muted, 0.12f));
                        break;
                }
            }
            g.Restore(state);
        }
    }

    public static class EmptyState
    {
        public static EmptyStatePanel Attach(DataGridView dgv, string text, EmptyIcon icon)
        {
            return Attach(dgv, () => text, icon);
        }

        /// <summary>Если в таблице нет строк — поверх её тела показывается иконка и текст.</summary>
        public static EmptyStatePanel Attach(DataGridView dgv, Func<string> text, EmptyIcon icon)
        {
            var p = new EmptyStatePanel(text, icon);
            dgv.Controls.Add(p);

            Action update = () =>
            {
                int top = dgv.ColumnHeadersVisible ? dgv.ColumnHeadersHeight : 0;
                p.SetBounds(0, top, dgv.ClientSize.Width, Math.Max(0, dgv.ClientSize.Height - top));
                bool empty = dgv.RowCount == 0;
                p.Visible = empty;
                if (empty) { p.BringToFront(); p.Invalidate(); }
            };

            dgv.DataBindingComplete += (s, e) => update();
            dgv.RowsAdded += (s, e) => update();
            dgv.RowsRemoved += (s, e) => update();
            dgv.SizeChanged += (s, e) => update();
            dgv.ColumnHeadersHeightChanged += (s, e) => update();
            update();
            return p;
        }
    }

    /// <summary>Карточка с мягкой тенью (рисуется сама, фон прозрачный).</summary>
    public class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        // Внутренняя область карточки: отступ 10 по бокам, 7 сверху, 17 снизу — место под тень.
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(10, 7, Width - 20, Height - 24);
            if (r.Width < 4 || r.Height < 4) return;

            int a = Theme.IsDarkMode ? 9 : 6;
            for (int i = 7; i >= 1; i--)
                using (var p = Theme.RoundRect(r.X - i, r.Y - i + 3, r.Width + 2 * i, r.Height + 2 * i, 12 + i))
                using (var br = new SolidBrush(Color.FromArgb(a, 0, 0, 0)))
                    g.FillPath(br, p);

            using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 12))
            {
                using (var br = new SolidBrush(Theme.Surface)) g.FillPath(br, p);
                using (var pen = new Pen(Color.FromArgb(Theme.IsDarkMode ? 90 : 120, Theme.Border))) g.DrawPath(pen, p);
            }
        }
    }
}
