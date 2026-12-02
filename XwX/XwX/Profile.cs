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

    /// <summary>Вкладка «Настройки» (для всех ролей): аватарка, логин, email и смена пароля.</summary>
    public class ProfileSettingsPanel : Panel
    {
        private static readonly Regex EmailRx = new Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$", RegexOptions.Compiled);

        private readonly AvatarPicker _picker;
        private readonly ModernTextBox _txtLogin, _txtEmail, _txtOld, _txtNew, _txtConfirm;
        private Bitmap _pending;       // новая, ещё не сохранённая аватарка
        private bool _remove;          // пользователь нажал «Убрать фото»

        public ProfileSettingsPanel()
        {
            Dock = DockStyle.Fill;
            UserInfo u = Session.CurrentUser;

            // две карточки рядом: «Профиль» и «Смена пароля»
            var wrap = new Panel { Width = 824, Height = 500, Tag = Skin.Bg };
            Controls.Add(wrap);
            Theme.CenterIn(this, wrap);

            // ---------- карточка «Профиль» ----------
            var left = new Panel { Left = 0, Top = 0, Width = 400, Height = 500, Tag = Skin.Surface };
            wrap.Controls.Add(left);

            _picker = new AvatarPicker { Left = (400 - 128) / 2, Top = 24, Login = u.Login };
            _picker.Photo = AvatarStore.Load(u.AvatarPath);
            _picker.Click += PickFile;
            left.Controls.Add(_picker);

            left.Controls.Add(Theme.Mark(new Label
            {
                Text = "Нажмите на фото, чтобы выбрать новое",
                TextAlign = ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 160,
                Width = 400,
                Height = 22
            }, Skin.Muted));

            var btnRemove = Theme.MakeButton("Убрать фото", BtnKind.Secondary);
            btnRemove.SetBounds((400 - 130) / 2, 186, 130, 30);
            btnRemove.Click += (s, e) =>
            {
                _remove = true;
                _pending = null;
                _picker.Photo = null;
            };
            left.Controls.Add(btnRemove);

            AddField(left, "Логин", 236, out _txtLogin, FieldIcon.User, false);
            _txtLogin.Text = u.Login;
            AddField(left, "Email", 312, out _txtEmail, FieldIcon.Mail, false);
            _txtEmail.Text = u.Email ?? "";
            Theme.SetPlaceholder(_txtEmail, "name@example.com");

            var btnSave = Theme.MakeButton("Сохранить профиль", BtnKind.Primary);
            btnSave.SetBounds(40, 412, 320, 46);
            btnSave.Click += SaveProfile;
            left.Controls.Add(btnSave);

            // ---------- карточка «Смена пароля» ----------
            var right = new Panel { Left = 424, Top = 0, Width = 400, Height = 500, Tag = Skin.Surface };
            wrap.Controls.Add(right);

            right.Controls.Add(new Label
            {
                Text = "Смена пароля",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                Left = 40,
                Top = 28,
                Width = 320,
                Height = 30
            });
            right.Controls.Add(Theme.Mark(new Label
            {
                Text = "Для смены пароля нужно ввести текущий пароль.",
                Left = 40,
                Top = 60,
                Width = 320,
                Height = 40
            }, Skin.Muted));

            AddField(right, "Текущий пароль", 112, out _txtOld, FieldIcon.Lock, true);
            AddField(right, "Новый пароль", 188, out _txtNew, FieldIcon.Lock, true);
            AddField(right, "Повторите новый пароль", 264, out _txtConfirm, FieldIcon.Lock, true);
            Theme.SetPlaceholder(_txtNew, "Не короче 6 символов");

            var btnPass = Theme.MakeButton("Сменить пароль", BtnKind.Primary);
            btnPass.SetBounds(40, 356, 320, 46);
            btnPass.Click += ChangePassword;
            right.Controls.Add(btnPass);
        }

        private static void AddField(Panel host, string caption, int top, out ModernTextBox box, FieldIcon icon, bool password)
        {
            host.Controls.Add(Theme.Mark(new Label { Text = caption, Left = 42, Top = top, Width = 320, Height = 22 }, Skin.Muted));
            box = new ModernTextBox { Icon = icon, UseSystemPasswordChar = password };
            box.SetBounds(40, top + 24, 320, 42);
            host.Controls.Add(box);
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

        private void SaveProfile(object sender, EventArgs e)
        {
            string login = _txtLogin.Text.Trim();
            string email = _txtEmail.Text.Trim();

            if (login.Length == 0)
            {
                Theme.Warn("Введите логин.");
                return;
            }
            if (login.Length > 50)
            {
                Theme.Warn("Логин не должен быть длиннее 50 символов.");
                return;
            }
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
                if (!string.Equals(login, u.Login, StringComparison.OrdinalIgnoreCase) &&
                    DatabaseHelper.IsLoginTaken(login, u.Id))
                {
                    Theme.Warn("Логин «" + login + "» уже занят. Выберите другой.");
                    return;
                }

                string avatar = u.AvatarPath;
                if (_remove) { AvatarStore.Delete(avatar); avatar = null; }
                else if (_pending != null) avatar = AvatarStore.Save(u.Id, _pending);

                bool avatarSaved = DatabaseHelper.UpdateUserProfile(u.Id, login, email, avatar);

                u.Login = login;
                u.Email = email;
                if (avatarSaved) u.AvatarPath = avatar;
                _picker.Login = login;
                _pending = null;
                _remove = false;

                Session.RaiseUserChanged();   // шапки всех открытых окон обновятся сразу

                if (avatarSaved) Theme.Info("Профиль сохранён.");
                else Theme.Warn("Логин и email сохранены, но в таблице users нет колонки avatar_path — аватарка не сохранена.\n" +
                                "Выполните: ALTER TABLE users ADD COLUMN avatar_path text;");
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                Theme.Warn("Такой логин или email уже используется другим пользователем.");
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }

        private void ChangePassword(object sender, EventArgs e)
        {
            string oldPwd = _txtOld.Text, newPwd = _txtNew.Text;

            if (oldPwd.Length == 0)
            {
                Theme.Warn("Введите текущий пароль.");
                return;
            }
            if (newPwd.Length <= 5)
            {
                Theme.Warn("Новый пароль должен быть длиннее 5 символов.");
                return;
            }
            if (newPwd != _txtConfirm.Text)
            {
                Theme.Warn("Новый пароль и подтверждение не совпадают.");
                return;
            }
            if (newPwd == oldPwd)
            {
                Theme.Warn("Новый пароль совпадает с текущим.");
                return;
            }

            try
            {
                string newHash;
                if (!DatabaseHelper.ChangePassword(Session.CurrentUser.Id, oldPwd, newPwd, out newHash))
                {
                    Theme.Warn("Текущий пароль указан неверно.");
                    return;
                }
                Session.CurrentUser.PasswordHash = newHash;
                _txtOld.Clear(); _txtNew.Clear(); _txtConfirm.Clear();
                Theme.Info("Пароль изменён.");
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }
    }
}
