using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>
    /// Экран загрузки: без рамки, по центру, логотип + название + вращающийся спиннер.
    /// Плавно появляется, висит ~2 секунды, плавно исчезает и закрывается сам.
    /// Использование: using (var s = new FormSplash()) s.ShowDialog();
    /// </summary>
    public class FormSplash : Form
    {
        private const int FadeInMs = 300;
        private const int TotalMs = 2000;     // общее время показа (1.5–2 c)
        private const int FadeOutMs = 350;

        private readonly Timer _timer = new Timer { Interval = 16 };
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private float _angle;

        public FormSplash()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            ClientSize = new Size(520, 340);
            BackColor = Color.FromArgb(18, 18, 18);
            Opacity = 0;
            Text = "Аренда игровых аккаунтов";
            Icon = Theme.AppIcon;

            using (var p = Theme.RoundRect(0, 0, Width, Height, 18f))
                Region = new Region(p);

            _timer.Tick += OnTick;
            Shown += (s, e) => { _sw.Restart(); _timer.Start(); };
        }

        private void OnTick(object sender, EventArgs e)
        {
            _angle = (_angle + 8f) % 360f;
            long t = _sw.ElapsedMilliseconds;

            if (t < FadeInMs) Opacity = t / (double)FadeInMs;
            else if (t < TotalMs - FadeOutMs) Opacity = 1;
            else if (t < TotalMs) Opacity = (TotalMs - t) / (double)FadeOutMs;
            else { _timer.Stop(); Close(); return; }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // фон: тёмный градиент
            using (var lg = new LinearGradientBrush(ClientRectangle,
                    Color.FromArgb(16, 18, 30), Color.FromArgb(22, 44, 84), 60f))
                g.FillRectangle(lg, ClientRectangle);

            // логотип
            int cx = Width / 2;
            var tile = new RectangleF(cx - 48, 52, 96, 96);
            using (var path = Theme.RoundRect(tile.X, tile.Y, tile.Width, tile.Height, 24f))
            using (var lg = new LinearGradientBrush(tile, Color.FromArgb(0, 122, 204), Color.FromArgb(138, 92, 246), 45f))
                g.FillPath(lg, path);
            // TODO: свой логотип: g.DrawImage(Properties.Resources.SplashLogo, tile);
            Theme.DrawGamepad(g, tile.X + 8, tile.Y + 8, 80, Color.White, Color.FromArgb(0, 122, 204));

            // название
            using (var f = new Font("Segoe UI Semibold", 21f))
                TextRenderer.DrawText(g, "Аренда игровых аккаунтов", f,
                    new Rectangle(0, 170, Width, 40), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using (var f = new Font("Segoe UI", 10f))
                TextRenderer.DrawText(g, "Загрузка…", f,
                    new Rectangle(0, 210, Width, 24), Color.FromArgb(160, 170, 190),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // спиннер: бледное кольцо + вращающаяся дуга
            var ring = new RectangleF(cx - 16, 256, 32, 32);
            using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255), 3f))
                g.DrawEllipse(pen, ring);
            using (var pen = new Pen(Color.FromArgb(0, 160, 255), 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, ring, _angle, 100f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
