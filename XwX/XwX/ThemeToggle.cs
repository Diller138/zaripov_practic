using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>
    /// Переключатель светлой/тёмной темы (Toggle Switch) с анимацией.
    /// Сам синхронизируется с Theme.IsDarkMode через событие Theme.ThemeChanged,
    /// поэтому все тумблеры на открытых формах переключаются одновременно.
    /// </summary>
    public class ThemeToggle : Control
    {
        private const int TrackW = 52;
        private const int TrackH = 26;
        private const int RightGap = 2;        // небольшой запас справа

        private readonly Timer _timer = new Timer { Interval = 15 };
        private float _pos;                    // 0 = светлая, 1 = тёмная
        private bool _target;

        public ThemeToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(TrackW + RightGap, 64);
            Cursor = Cursors.Hand;
            TabStop = false;

            _target = Theme.IsDarkMode;
            _pos = _target ? 1f : 0f;

            _timer.Tick += (s, e) => Step();
            Theme.ThemeChanged += OnThemeChanged;
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            _target = Theme.IsDarkMode;
            _timer.Start();
        }

        private void Step()
        {
            float goal = _target ? 1f : 0f;
            float d = goal - _pos;
            if (Math.Abs(d) < 0.05f)
            {
                _pos = goal;
                _timer.Stop();
            }
            else
            {
                _pos += d * 0.35f;
            }
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Theme.SetDark(!Theme.IsDarkMode);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float top = (Height - TrackH) / 2f;
            var track = new RectangleF(0.5f, top, TrackW - 1f, TrackH);

            Color off = Theme.IsDarkMode ? Color.FromArgb(90, 90, 96) : Color.FromArgb(176, 182, 192);
            Color fill = Lerp(off, Theme.Accent, _pos);

            using (var path = Pill(track))
            using (var br = new SolidBrush(fill))
                g.FillPath(br, path);

            const int knob = TrackH - 6;
            float travel = TrackW - 6 - knob;
            float x = 3 + _pos * travel;

            using (var br = new SolidBrush(Color.White))
                g.FillEllipse(br, x, top + 3, knob, knob);

            // иконка на бегунке: солнце (светлая) / луна (тёмная)
            float cx = x + knob / 2f, cy = top + 3 + knob / 2f;
            if (_pos < 0.5f)
            {
                using (var br = new SolidBrush(Color.FromArgb(245, 166, 35)))
                    g.FillEllipse(br, cx - 3.5f, cy - 3.5f, 7f, 7f);
                using (var pen = new Pen(Color.FromArgb(245, 166, 35), 1.2f))
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        g.DrawLine(pen,
                            cx + (float)Math.Cos(a) * 5.4f, cy + (float)Math.Sin(a) * 5.4f,
                            cx + (float)Math.Cos(a) * 7.4f, cy + (float)Math.Sin(a) * 7.4f);
                    }
            }
            else
            {
                using (var moon = new GraphicsPath())
                using (var cut = new GraphicsPath())
                {
                    moon.AddEllipse(cx - 5.5f, cy - 5.5f, 11f, 11f);
                    cut.AddEllipse(cx - 1.5f, cy - 7.5f, 10f, 10f);
                    using (var rg = new Region(moon))
                    {
                        rg.Exclude(cut);
                        using (var br = new SolidBrush(Color.FromArgb(70, 88, 150)))
                            g.FillRegion(br, rg);
                    }
                }
            }
        }

        private static GraphicsPath Pill(RectangleF r)
        {
            float d = r.Height;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }

        private static Color Lerp(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Theme.ThemeChanged -= OnThemeChanged;
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
