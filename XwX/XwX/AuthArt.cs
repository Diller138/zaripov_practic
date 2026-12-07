using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>
    /// Случайные обложки игр из БД для левой карточки входа/регистрации.
    /// Загружаются один раз за сеанс (вход и регистрация используют один и тот же набор).
    /// Нет сети / нет БД / пустой результат — возвращается пустой список (панель покажет заглушки).
    /// </summary>
    internal static class AuthCovers
    {
        private const int MaxSide = 640;     // обложки хранятся в исходных пропорциях, не длиннее 640 px
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private static Task<List<Bitmap>> _task;

        static AuthCovers()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        public static Task<List<Bitmap>> GetAsync()
        {
            // если прошлая попытка закончилась ничем (например, не было интернета) — пробуем снова
            if (_task == null || (_task.IsCompleted && _task.Result.Count == 0))
                _task = LoadAsync();
            return _task;
        }

        private static async Task<List<Bitmap>> LoadAsync()
        {
            var result = new List<Bitmap>();
            try
            {
                // SELECT cover_url FROM game WHERE cover_url IS NOT NULL AND cover_url != '' ORDER BY random() LIMIT 6
                List<string> urls = await Task.Run(() => DatabaseHelper.GetRandomCoverUrls(6));
                Bitmap[] images = await Task.WhenAll(urls.Select(DownloadAsync));
                foreach (Bitmap b in images)
                    if (b != null) result.Add(b);
            }
            catch { }
            return result;
        }

        private static async Task<Bitmap> DownloadAsync(string url)
        {
            try
            {
                Uri uri;
                if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    return null;

                byte[] data = await Http.GetByteArrayAsync(uri);
                using (var ms = new MemoryStream(data))
                using (var src = Image.FromStream(ms))
                {
                    // ничего не обрезаем: сохраняем исходные пропорции, только уменьшаем до MaxSide
                    float k = Math.Min(1f, (float)MaxSide / Math.Max(src.Width, src.Height));
                    int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
                    var bmp = new Bitmap(w, h);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, new Rectangle(0, 0, w, h));
                    }
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Левая «арт»-карточка экранов входа/регистрации. Если из БД удалось получить обложки игр —
    /// рисует их в виде наклонных карточек с тенью; иначе — абстрактные заглушки с геймпадами.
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

        // заглушки: центр (доли ширины/высоты), угол, индекс палитры
        private static readonly float[][] Cards =
        {
            new[] { 0.20f, 0.17f, -10f, 0 },
            new[] { 0.50f, 0.13f,   6f, 1 },
            new[] { 0.80f, 0.19f,  12f, 2 },
            new[] { 0.35f, 0.40f,   8f, 3 },
            new[] { 0.68f, 0.42f,  -7f, 4 },
        };

        public string Headline = "Играй больше.\nПлати меньше.";
        public string Tagline = "Тысячи игровых аккаунтов в аренду — быстро и безопасно.";

        private List<Bitmap> _covers;      // общие для всех панелей, не освобождаем

        public AuthArtPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Tag = Skin.Accent;   // чтобы тема не перекрашивала
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!DesignMode) LoadCovers();
        }

        private async void LoadCovers()
        {
            try
            {
                List<Bitmap> list = await AuthCovers.GetAsync();   // асинхронно: форма открывается без задержки
                if (IsDisposed || list == null || list.Count == 0) return;
                _covers = list;
                Invalidate();
            }
            catch { /* остаются заглушки */ }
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

            List<Bitmap> covers = _covers;
            if (covers != null && covers.Count > 0) DrawCovers(g, covers);
            else DrawPlaceholders(g);

            int top = (int)(Height * 0.66f);
            using (var f = new Font("Segoe UI", 24f, FontStyle.Bold))
                TextRenderer.DrawText(g, Headline, f, new Rectangle(36, top, Width - 72, 90), Color.White,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            using (var f = new Font("Segoe UI", 10.5f))
                TextRenderer.DrawText(g, Tagline, f, new Rectangle(36, top + 96, Width - 72, 60),
                    Color.FromArgb(205, 255, 255, 255), TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }

        private static readonly float[] CoverAngles = { -6f, 5f, -4f, 7f, 4f, -7f };

        /// <summary>
        /// Настоящие обложки: до шести небольших карточек в две колонки «в шахматном порядке».
        /// Каждая карточка принимает пропорции своей картинки — ничего не обрезается.
        /// Блок центрируется в верхней части панели над заголовком и не выходит за края.
        /// </summary>
        private void DrawCovers(Graphics g, List<Bitmap> covers)
        {
            int n = Math.Min(covers.Count, 6);
            float avail = Height * 0.63f;                         // высота области над заголовком

            float maxW = Width * (n == 1 ? 0.72f : 0.43f);        // максимальная ширина карточки
            float ch = Math.Min(maxW * 9f / 16f, avail / 4.1f);   // базовая высота: три ряда + запас на наклон и тень
            if (n == 1) ch = Math.Min(ch, avail * 0.7f);

            float step = ch * 1.1f;
            int rows = (n + 1) / 2;
            float blockH = (rows - 1) * step + (n > 1 ? step / 2f : 0f) + ch;
            float margin = ch / 2f + maxW * 0.07f + 8f;           // половина высоты + вылет при повороте + тень
            float y0 = Math.Max(margin, (avail - blockH) / 2f + ch / 2f);

            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            for (int i = 0; i < n; i++)
            {
                Bitmap bmp = covers[i];
                float aspect = (float)bmp.Width / bmp.Height;
                float cw = ch * aspect, h = ch;
                if (cw > maxW) { cw = maxW; h = cw / aspect; }    // слишком широкая — уменьшаем, пропорции те же

                int col = i % 2, row = i / 2;
                float x = n == 1 ? Width * 0.5f : (col == 0 ? Width * 0.27f : Width * 0.73f);
                float y = y0 + row * step + (n > 1 && col == 1 ? step / 2f : 0f);

                g.TranslateTransform(x, y);
                g.RotateTransform(CoverAngles[i]);

                using (var sh = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
                using (var p = Theme.RoundRect(-cw / 2 + 2, -h / 2 + 7, cw, h, 12f))
                    g.FillPath(sh, p);

                var r = new RectangleF(-cw / 2, -h / 2, cw, h);
                var state = g.Save();
                using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 12f))
                    g.SetClip(p, CombineMode.Intersect);
                g.DrawImage(bmp, r);
                g.Restore(state);

                using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 12f))
                using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1.5f))
                    g.DrawPath(pen, p);

                g.ResetTransform();
            }
        }

        /// <summary>Запасной вариант (нет БД/интернета): абстрактные карточки с геймпадами.</summary>
        private void DrawPlaceholders(Graphics g)
        {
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
        }
    }
}
