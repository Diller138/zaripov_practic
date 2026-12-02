using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    public class FormLogin : Form
    {
        private ModernTextBox txtLogin;
        private ModernTextBox txtPassword;
        private Button btnLogin;
        private Button btnRegister;

        public FormLogin()
        {
            this.Text = "Вход в систему";
            this.Font = new Font("Segoe UI", 10f);
            this.ClientSize = new Size(920, 580);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;

            // Fill -> Left
            var right = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            this.Controls.Add(right);
            this.Controls.Add(new AuthArtPanel { Dock = DockStyle.Left, Width = 420 });

            // тумблер темы (правый верхний угол правой колонки)
            right.Controls.Add(new ThemeToggle
            {
                Size = new Size(54, 40),
                Left = 500 - 54 - 20,
                Top = 14,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            });

            // колонка формы, центрируется в правой части
            var col = new Panel { Width = 340, Height = 440, Tag = Skin.Surface };
            right.Controls.Add(col);
            Theme.CenterIn(right, col);

            col.Controls.Add(new Label
            {
                Text = "Добро пожаловать",
                Font = new Font("Segoe UI", 19f, FontStyle.Bold),
                Left = 0,
                Top = 0,
                Width = 340,
                Height = 42
            });
            col.Controls.Add(Theme.Mark(new Label
            {
                Text = "Войдите, чтобы продолжить",
                Left = 2,
                Top = 44,
                Width = 340,
                Height = 24
            }, Skin.Muted));

            col.Controls.Add(Theme.Mark(new Label { Text = "Логин", Left = 2, Top = 98, Width = 340, Height = 22 }, Skin.Muted));
            txtLogin = new ModernTextBox { Left = 0, Top = 122, Width = 340, Icon = FieldIcon.User };
            Theme.SetPlaceholder(txtLogin, "Введите логин");
            col.Controls.Add(txtLogin);

            col.Controls.Add(Theme.Mark(new Label { Text = "Пароль", Left = 2, Top = 178, Width = 340, Height = 22 }, Skin.Muted));
            txtPassword = new ModernTextBox { Left = 0, Top = 202, Width = 340, Icon = FieldIcon.Lock, UseSystemPasswordChar = true };
            Theme.SetPlaceholder(txtPassword, "Введите пароль");
            col.Controls.Add(txtPassword);

            // «Забыли пароль?» — справа под полем пароля (пока заглушка)
            var lnkForgot = Theme.Mark(new Label
            {
                Text = "Забыли пароль?",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Left = 140,
                Top = 250,
                Width = 200,
                Height = 22,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9.5f)
            }, Skin.Accent);
            var linkFont = lnkForgot.Font;
            var linkFontHover = new Font(linkFont, FontStyle.Underline);
            lnkForgot.MouseEnter += (s, e) => lnkForgot.Font = linkFontHover;
            lnkForgot.MouseLeave += (s, e) => lnkForgot.Font = linkFont;
            lnkForgot.Click += (s, e) => Dialogs.Message(this, "Функция в разработке", "Забыли пароль?",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            col.Controls.Add(lnkForgot);

            btnLogin = Theme.MakeButton("Войти", BtnKind.Primary);
            btnLogin.SetBounds(0, 276, 340, 46);
            btnLogin.Click += BtnLogin_Click;
            col.Controls.Add(btnLogin);

            col.Controls.Add(Theme.Mark(new Label
            {
                Text = "Нет аккаунта?",
                TextAlign = ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 346,
                Width = 340,
                Height = 22
            }, Skin.Muted));

            btnRegister = Theme.MakeButton("Создать аккаунт", BtnKind.Secondary);
            btnRegister.SetBounds(0, 374, 340, 42);
            btnRegister.Click += BtnRegister_Click;
            col.Controls.Add(btnRegister);

            this.AcceptButton = btnLogin;
            Theme.Apply(this);

            FormFx.FadeIn(this);   // плавное появление (Opacity 0 -> 1)
        }

        private void BtnLogin_Click(object sender, EventArgs e)
        {
            string login = txtLogin.Text.Trim();
            string password = txtPassword.Text;

            if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            {
                Theme.Warn("Введите логин и пароль");
                return;
            }

            try
            {
                UserInfo user = DatabaseHelper.GetUserByLogin(login);

                if (user == null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
                {
                    Theme.Error("Неверный логин или пароль");
                    txtPassword.Clear();
                    return;
                }

                // Блокировку проверяем только после верного пароля
                if (!user.IsActive)
                {
                    string reason = string.IsNullOrWhiteSpace(user.BlockReason) ? "не указана" : user.BlockReason.Trim();
                    Theme.Warn("Вы заблокированы. Причина: " + reason);
                    txtPassword.Clear();
                    return;
                }

                Session.CurrentUser = user;

                // Сообщаем Program.cs, что вход успешен
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                Theme.Error("Ошибка БД: " + ex.Message);
            }
        }

        // Регистрация открывается отдельным окном: форма входа скрывается и возвращается после закрытия регистрации.
        private void BtnRegister_Click(object sender, EventArgs e)
        {
            this.Hide();
            try
            {
                using (var regForm = new FormRegister())
                {
                    regForm.StartPosition = FormStartPosition.CenterScreen;
                    regForm.ShowDialog();
                }
            }
            finally
            {
                this.Show();
                this.Activate();
            }
        }
    }
}
