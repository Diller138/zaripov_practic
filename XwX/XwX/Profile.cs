using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Npgsql;

namespace GameAccountRental
{
    /// <summary>Хранение аватарок: файлы лежат в папке Avatars рядом с программой, в БД — относительный путь.</summary>
    public static class AvatarStore
    {
        private static readonly Color[] Palette =
        {
            Color.FromArgb(0, 122, 204), Color.FromArgb(138, 92, 246), Color.FromArgb(39, 142, 76),
            Color.FromArgb(214, 120, 40), Color.FromArgb(200, 60, 110)
        };

        public static Color ColorFor(string login)
        {
            int h = 0;
            foreach (char ch in login ?? "") h = h * 31 + ch;
            return Palette[(int)((uint)h % (uint)Palette.Length)];
        }

        public static string Dir { get { return Path.Combine(Application.StartupPath, "Avatars"); } }

        public static string FullPath(string rel)
        {
            return Path.Combine(Application.StartupPath, rel.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>Загружает аватарку (копия в памяти, файл не блокируется). Нет файла — null.</summary>
        public static Bitmap Load(string rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return null;
            try
            {
                string full = FullPath(rel);
                if (!File.Exists(full)) return null;
                using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs))
                    return new Bitmap(img);
            }
            catch { return null; }
        }

        /// <summary>Берёт выбранный файл, обрезает до квадрата по центру и сжимает до 256×256.</summary>
        public static Bitmap Prepare(string sourceFile)
        {
            using (var fs = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var img = Image.FromStream(fs))
            {
                int side = Math.Min(img.Width, img.Height);
                var bmp = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(img, new Rectangle(0, 0, 256, 256),
                        (img.Width - side) / 2, (img.Height - side) / 2, side, side, GraphicsUnit.Pixel);
                }
                return bmp;
            }
        }

        /// <summary>Сохраняет подготовленную аватарку, возвращает относительный путь для БД.</summary>
        public static string Save(int userId, Bitmap prepared)
        {
            Directory.CreateDirectory(Dir);
            string name = "user_" + userId + ".png";
            prepared.Save(Path.Combine(Dir, name), ImageFormat.Png);
            return "Avatars/" + name;
        }

        public static void Delete(string rel)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rel)) return;
                string full = FullPath(rel);
                if (File.Exists(full)) File.Delete(full);
            }
            catch { }
        }
    }

    /// <summary>Большой круг-аватар: по клику выбирается новое фото.</summary>
    public class AvatarPicker : Control
    {
        private bool _hover;
        private Image _photo;
        private readonly ToolTip _tip = new ToolTip();

        public string Login { get; set; }

        public Image Photo
        {
            get { return _photo; }
            set { _photo = value; Invalidate(); }
        }

        public AvatarPicker()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(128, 128);
            Cursor = Cursors.Hand;
            _tip.SetToolTip(this, "Нажмите, чтобы выбрать фото");
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var c = new Rectangle(3, 3, Width - 7, Height - 7);

            if (_photo != null)
            {
                var state = g.Save();
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(c);
                    g.SetClip(clip);
                }
                g.DrawImage(_photo, c);
                g.Restore(state);
            }
            else
            {
                using (var br = new SolidBrush(AvatarStore.ColorFor(Login)))
                    g.FillEllipse(br, c);
                string letter = string.IsNullOrEmpty(Login) ? "?" : Login.Substring(0, 1).ToUpper();
                using (var f = new Font("Segoe UI", Height * 0.34f, FontStyle.Bold, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g, letter, f, c, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            if (_hover)
            {
                using (var br = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                    g.FillEllipse(br, c);
                using (var f = new Font("Segoe UI", 10f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "Изменить", f, c, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            using (var pen = new Pen(_hover ? Theme.Accent : Theme.Border, 2f))
                g.DrawEllipse(pen, c);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _tip.Dispose(); if (_photo != null) _photo.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Вкладка «Настройки» личного кабинета: смена аватарки и email.</summary>
    public class ProfileSettingsPanel : Panel
    {
        private static readonly Regex EmailRx = new Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$", RegexOptions.Compiled);

        private readonly AvatarPicker _picker;
        private readonly ModernTextBox _txtLogin, _txtEmail;
        private Bitmap _pending;       // новая, ещё не сохранённая аватарка
        private bool _remove;          // пользователь нажал «Убрать фото»

        public ProfileSettingsPanel()
        {
            Dock = DockStyle.Fill;
            UserInfo u = Session.CurrentUser;

            var card = new Panel { Width = 520, Height = 500, Tag = Skin.Surface };
            Controls.Add(card);
            Theme.CenterIn(this, card);

            _picker = new AvatarPicker { Left = (520 - 128) / 2, Top = 32, Login = u.Login };
            _picker.Photo = AvatarStore.Load(u.AvatarPath);
            _picker.Click += PickFile;
            card.Controls.Add(_picker);

            card.Controls.Add(Theme.Mark(new Label
            {
                Text = "Нажмите на фото, чтобы выбрать новое",
                TextAlign = ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 168,
                Width = 520,
                Height = 22
            }, Skin.Muted));

            var btnRemove = Theme.MakeButton("Убрать фото", BtnKind.Secondary);
            btnRemove.SetBounds((520 - 140) / 2, 198, 140, 32);
            btnRemove.Click += (s, e) =>
            {
                _remove = true;
                DisposePending();
                _picker.Photo = null;
            };
            card.Controls.Add(btnRemove);

            card.Controls.Add(Theme.Mark(new Label { Text = "Логин", Left = 62, Top = 248, Width = 400, Height = 22 }, Skin.Muted));
            _txtLogin = new ModernTextBox { Icon = FieldIcon.User, ReadOnly = true, Text = u.Login };
            _txtLogin.SetBounds(60, 272, 400, 42);
            card.Controls.Add(_txtLogin);

            card.Controls.Add(Theme.Mark(new Label { Text = "Email", Left = 62, Top = 330, Width = 400, Height = 22 }, Skin.Muted));
            _txtEmail = new ModernTextBox { Icon = FieldIcon.Mail, Text = u.Email ?? "" };
            Theme.SetPlaceholder(_txtEmail, "name@example.com");
            _txtEmail.SetBounds(60, 354, 400, 42);
            card.Controls.Add(_txtEmail);

            var btnSave = Theme.MakeButton("Сохранить", BtnKind.Primary);
            btnSave.SetBounds(60, 424, 400, 46);
            btnSave.Click += Save;
            card.Controls.Add(btnSave);
        }

        private void DisposePending()
        {
            // _pending всегда показывается в _picker; освобождаем только если он уже заменён
            _pending = null;
        }

        private void PickFile(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Выберите аватарку",
                Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Все файлы|*.*"
            })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;   // системный диалог — обычный ShowDialog
                try
                {
                    Bitmap bmp = AvatarStore.Prepare(dlg.FileName);
                    Image old = _picker.Photo;
                    _picker.Photo = bmp;
                    if (old != null) old.Dispose();
                    _pending = bmp;
                    _remove = false;
                }
                catch
                {
                    Theme.Warn("Не удалось открыть изображение. Выберите другой файл.");
                }
            }
        }

        private void Save(object sender, EventArgs e)
        {
            string email = _txtEmail.Text.Trim();
            if (email.Length == 0)
            {
                Theme.Warn("Введите email.");
                return;
            }
            if (email.Length > 254 || !EmailRx.IsMatch(email))
            {
                Theme.Warn("Введите корректный email, например name@example.com.");
                return;
            }

            UserInfo u = Session.CurrentUser;
            try
            {
                string avatar = u.AvatarPath;
                if (_remove) { AvatarStore.Delete(avatar); avatar = null; }
                else if (_pending != null) avatar = AvatarStore.Save(u.Id, _pending);

                bool avatarSaved = DatabaseHelper.UpdateUserProfile(u.Id, email, avatar);

                u.Email = email;
                if (avatarSaved) u.AvatarPath = avatar;
                _pending = null;
                _remove = false;

                Session.RaiseUserChanged();   // шапка всех открытых окон обновится сразу

                if (avatarSaved) Theme.Info("Профиль сохранён.");
                else Theme.Warn("Email сохранён, но в таблице users нет колонки avatar_path — аватарка не сохранена.\n" +
                                "Выполните: ALTER TABLE users ADD COLUMN avatar_path text;");
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                Theme.Warn("Этот email уже используется другим пользователем.");
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }
    }
}
