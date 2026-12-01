using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>
    /// Левая «арт»-карточка экранов входа/регистрации: коллаж из абстрактных игровых «обложек».
    /// TODO (картинка): вместо программной отрисовки можно подставить свой арт —
    ///   g.DrawImage(Properties.Resources.LoginArt, ClientRectangle);
    /// </summary>
    public class AuthArtPanel : Panel
    {
        private static readonly Color[][] Pal =
        {
            new[] { Color.FromArgb(255, 112, 67),  Color.FromArgb(214, 48, 109) },
            new[] { Color.FromArgb(38, 198, 218),  Color.FromArgb(0, 122, 204) },
            new[] { Color.FromArgb(129, 199, 132), Color.FromArgb(27, 140, 90) },
            new[] { Color.FromArgb(255, 213, 79),  Color.FromArgb(245, 124, 0) },
            new[] { Color.FromArgb(179, 136, 255), Color.FromArgb(98, 60, 200) },
        };

        // центр (доли ширины/высоты), угол, индекс палитры
        private static readonly float[][] Cards =
        {
            new[] { 0.20f, 0.17f, -10f, 0 },
            new[] { 0.50f, 0.13f,   6f, 1 },
            new[] { 0.80f, 0.19f,  12f, 2 },
            new[] { 0.35f, 0.40f,   8f, 3 },
            new[] { 0.68f, 0.42f,  -7f, 4 },
        };

        public string Headline = "Играй больше.\nПлати меньше.";
        public string Tagline = "сотни игровых аккаунтов в аренду — быстро и безопасно.";

        public AuthArtPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Tag = Skin.Accent;   // чтобы тема не перекрашивала
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rc = ClientRectangle;
            if (rc.Width < 2 || rc.Height < 2) return;

            using (var lg = new LinearGradientBrush(rc, Color.FromArgb(20, 28, 66), Color.FromArgb(96, 50, 168), 55f))
                g.FillRectangle(lg, rc);

            // мягкие «пятна света»
            using (var br = new SolidBrush(Color.FromArgb(28, 255, 255, 255)))
            {
                g.FillEllipse(br, -Width * 0.3f, Height * 0.55f, Width * 0.9f, Width * 0.9f);
                g.FillEllipse(br, Width * 0.55f, -Width * 0.2f, Width * 0.7f, Width * 0.7f);
            }

            float cw = Width * 0.26f, ch = cw * 1.35f;
            foreach (var c in Cards)
            {
                var pal = Pal[(int)c[3]];
                g.TranslateTransform(Width * c[0], Height * c[1]);
                g.RotateTransform(c[2]);

                using (var sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                using (var p = Theme.RoundRect(-cw / 2 + 2, -ch / 2 + 8, cw, ch, 14f))
                    g.FillPath(sh, p);

                var r = new RectangleF(-cw / 2, -ch / 2, cw, ch);
                using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 14f))
                using (var lg = new LinearGradientBrush(r, pal[0], pal[1], 60f))
                    g.FillPath(lg, p);

                float s = cw * 0.62f;
                Theme.DrawGamepad(g, -s / 2, -s / 2, s, Color.FromArgb(120, 255, 255, 255), pal[1]);
                g.ResetTransform();
            }

            int top = (int)(Height * 0.66f);
            using (var f = new Font("Segoe UI", 24f, FontStyle.Bold))
                TextRenderer.DrawText(g, Headline, f, new Rectangle(36, top, Width - 72, 90), Color.White,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            using (var f = new Font("Segoe UI", 10.5f))
                TextRenderer.DrawText(g, Tagline, f, new Rectangle(36, top + 96, Width - 72, 60),
                    Color.FromArgb(205, 255, 255, 255), TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }
    }
}
2ёйц    1-