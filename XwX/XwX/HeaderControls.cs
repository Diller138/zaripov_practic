using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Маленькая иконка-кнопка (дверь со стрелкой) с подсветкой при наведении.</summary>
    public class IconButton : Control
    {
        private bool _hover, _down;
        private readonly ToolTip _tip = new ToolTip();

        public IconButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(40, 40);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public string Hint { set { _tip.SetToolTip(this, value); } }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color danger = Color.FromArgb(220, 76, 60);

            if (_hover)
                using (var br = new SolidBrush(Color.FromArgb(_down ? 64 : 38, danger)))
                using (var p = Theme.RoundRect(1f, 1f, Width - 2f, Height - 2f, 10f))
                    g.FillPath(br, p);

            using (var pen = new Pen(_hover ? danger : Theme.Muted, 1.9f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.TranslateTransform((Width - 24) / 2f, (Height - 24) / 2f);
                // «дверь»
                g.DrawLines(pen, new[] { new PointF(10, 4), new PointF(5, 4), new PointF(5, 20), new PointF(10, 20) });
                // стрелка наружу
                g.DrawLine(pen, 9, 12, 20, 12);
                g.DrawLines(pen, new[] { new PointF(16, 8), new PointF(20, 12), new PointF(16, 16) });
                g.ResetTransform();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Шапка окна: акцентная градиентная полоса, иконка-геймпад, заголовок,
    /// справа — аватарка + имя/роль, тумблер темы (солнце/луна) и иконка «Выйти».
    /// </summary>
    public class HeaderBar : Panel
    {
        private readonly string _title;
        private readonly bool _showUser;
        private readonly ThemeToggle _toggle = new ThemeToggle();
        private readonly IconButton _logout;
        private Rectangle _userRect = Rectangle.Empty;
        private Image _photo;
        private int _titleRight;
        private static readonly Font TitleFont = new Font("Segoe UI", 14.5f, FontStyle.Bold);
        private static readonly Font NameFont = new Font("Segoe UI", 10f, FontStyle.Bold);
        private static readonly Font RoleFont = new Font("Segoe UI", 8.5f);

        public HeaderBar(string title, bool showUser, Action onLogout)
        {
            _title = title;
            _showUser = showUser && Session.CurrentUser != null;
            Dock = DockStyle.Top;
            Height = 64;
            Tag = Skin.Surface;
            BackColor = Theme.Surface;
            DoubleBuffered = true;
            ResizeRedraw = true;

            Controls.Add(_toggle);

            if (_showUser)
            {
                _photo = AvatarStore.Load(Session.CurrentUser.AvatarPath);
                Session.UserChanged += OnUserChanged;
            }

            if (onLogout != null)
            {
                _logout = new IconButton { Hint = "Выйти из аккаунта" };
                _logout.Click += (s, e) => onLogout();
                Controls.Add(_logout);
            }
            DoLayout();
        }

        private void OnUserChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Session.CurrentUser == null) return;
            if (_photo != null) _photo.Dispose();
            _photo = AvatarStore.Load(Session.CurrentUser.AvatarPath);
            DoLayout();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Session.UserChanged -= OnUserChanged;
                if (_photo != null) _photo.Dispose();
            }
            base.Dispose(disposing);
        }

        private static string RoleTitle(string role)
        {
            switch ((role ?? "").ToLowerInvariant())
            {
                case "admin": return "Администратор";
                case "manager": return "Менеджер";
                case "user": return "Клиент";
                default: return role;
            }
        }

        private void DoLayout()
        {
            if (_toggle == null) return;
            int right = Width - 16;

            if (_logout != null)
            {
                _logout.SetBounds(right - 40, (Height - 40) / 2, 40, 40);
                right -= 40 + 8;
            }

            _toggle.SetBounds(right - 54, 0, 54, Height);
            right -= 54 + 20;

            if (_showUser)
            {
                string name = Session.CurrentUser.Login;
                string role = RoleTitle(Session.CurrentUser.RoleName);
                int textW = Math.Max(
                    TextRenderer.MeasureText(name, NameFont).Width,
                    TextRenderer.MeasureText(role ?? "", RoleFont).Width);
                int w = 38 + 10 + textW;
                _userRect = new Rectangle(right - w, (Height - 38) / 2, w, 38);
                right = _userRect.Left - 16;
            }
            _titleRight = right;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // нижняя граница
            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);

            // акцентная вертикальная полоса-градиент слева
            using (var lg = new LinearGradientBrush(new Rectangle(0, 0, 5, Height),
                        Theme.Accent, Color.FromArgb(138, 92, 246), 90f))
                g.FillRectangle(lg, 0, 0, 5, Height);

            // иконка приложения (геймпад на градиентной плитке)
            var tile = new RectangleF(20, 14, 36, 36);
            using (var path = Theme.RoundRect(tile.X, tile.Y, tile.Width, tile.Height, 9f))
            using (var lg = new LinearGradientBrush(tile, Theme.Accent, Color.FromArgb(138, 92, 246), 45f))
                g.FillPath(lg, path);
            // TODO: можно заменить на свою картинку: g.DrawImage(Properties.Resources.AppLogo, tile);
            Theme.DrawGamepad(g, tile.X + 2, tile.Y + 2, 32, Color.White, Theme.Accent);

            // заголовок
            int titleLeft = 68;
            TextRenderer.DrawText(g, _title, TitleFont,
                new Rectangle(titleLeft, 0, Math.Max(10, _titleRight - titleLeft), Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // аватар + имя + роль
            if (_showUser && !_userRect.IsEmpty)
            {
                string login = Session.CurrentUser.Login ?? "?";
                var circle = new Rectangle(_userRect.Left, _userRect.Top, 38, 38);
                if (_photo != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var state = g.Save();
                    using (var clip = new GraphicsPath())
                    {
                        clip.AddEllipse(circle);
                        g.SetClip(clip);
                    }
                    g.DrawImage(_photo, circle);
                    g.Restore(state);
                }
                else
                {
                    using (var br = new SolidBrush(AvatarStore.ColorFor(login)))
                        g.FillEllipse(br, circle);
                    string letter = login.Length > 0 ? login.Substring(0, 1).ToUpper() : "?";
                    using (var f = new Font("Segoe UI", 13f, FontStyle.Bold))
                        TextRenderer.DrawText(g, letter, f, circle, Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }

                int tx = circle.Right + 10;
                TextRenderer.DrawText(g, login, NameFont, new Point(tx, _userRect.Top - 1), Theme.Text,
                    TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, RoleTitle(Session.CurrentUser.RoleName) ?? "", RoleFont,
                    new Point(tx, _userRect.Top + 20), Theme.Muted, TextFormatFlags.NoPadding);
            }
        }
    }
}
