using System;
using System.Drawing;
using System.Windows.Forms;
using Npgsql;

namespace GameAccountRental
{
    public class FormRegister : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private ModernTextBox txtLogin, txtEmail, txtPassword, txtConfirm;
        private Button btnRegister;

        public FormRegister()
        {
            this.Font = new Font("Segoe UI", 10f);
            this.Text = "Регистрация";
            this.ClientSize = new Size(920, 640);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            // Fill -> Left
            var right = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            this.Controls.Add(right);
            this.Controls.Add(new AuthArtPanel
            {
                Dock = DockStyle.Left,
                Width = 420,
                Headline = "Присоединяйся\nк игре.",
                Tagline = "Создай аккаунт за минуту и арендуй любимые игры."
            });

            right.Controls.Add(new ThemeToggle
            {
                Size = new Size(54, 40),
                Left = 500 - 54 - 20,
                Top = 14,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            });

            var col = new Panel { Width = 340, Height = 470, Tag = Skin.Surface };
            right.Controls.Add(col);
            Theme.CenterIn(right, col);

            col.Controls.Add(new Label
            {
                Text = "Создание аккаунта",
                Font = new Font("Segoe UI", 19f, FontStyle.Bold),
                Left = 0,
                Top = 0,
                Width = 340,
                Height = 42
            });
            col.Controls.Add(Theme.Mark(new Label
            {
                Text = "Заполните данные, чтобы начать арендовать аккаунты",
                Left = 2,
                Top = 44,
                Width = 336,
                Height = 44
            }, Skin.Muted));

            txtLogin = new ModernTextBox { Icon = FieldIcon.User };
            txtEmail = new ModernTextBox { Icon = FieldIcon.Mail };
            txtPassword = new ModernTextBox { Icon = FieldIcon.Lock, UseSystemPasswordChar = true };
            txtConfirm = new ModernTextBox { Icon = FieldIcon.Lock, UseSystemPasswordChar = true };

            Theme.SetPlaceholder(txtLogin, "Придумайте логин");
            Theme.SetPlaceholder(txtEmail, "name@example.com");
            Theme.SetPlaceholder(txtPassword, "Не короче 6 символов");
            Theme.SetPlaceholder(txtConfirm, "Повторите пароль");

            string[] captions = { "Логин", "Email", "Пароль", "Повтор пароля" };
            ModernTextBox[] fields = { txtLogin, txtEmail, txtPassword, txtConfirm };
            for (int i = 0; i < fields.Length; i++)
            {
                int y = 104 + i * 76;
                col.Controls.Add(Theme.Mark(new Label { Text = captions[i], Left = 2, Top = y, Width = 336, Height = 22 }, Skin.Muted));
                fields[i].SetBounds(0, y + 24, 340, 42);
                col.Controls.Add(fields[i]);
            }

            btnRegister = Theme.MakeButton("Зарегистрироваться", BtnKind.Primary);
            btnRegister.SetBounds(0, 424, 340, 46);
            btnRegister.Click += BtnRegister_Click;
            col.Controls.Add(btnRegister);

            this.AcceptButton = btnRegister;
            Theme.Apply(this);
            FormFx.FadeIn(this);   // плавное появление
        }

        private void BtnRegister_Click(object sender, EventArgs e)
        {
            string login = txtLogin.Text.Trim();
            string email = txtEmail.Text.Trim();
            string password = txtPassword.Text;

            if (login.Length == 0 || email.Length == 0)
            {
                Theme.Warn("Заполните логин и email.");
                return;
            }
            if (password != txtConfirm.Text)
            {
                Theme.Warn("Пароли не совпадают.");
                return;
            }
            if (password.Length <= 5)
            {
                Theme.Warn("Пароль должен быть длиннее 5 символов.");
                return;
            }

            try
            {
                string hash = BCrypt.Net.BCrypt.HashPassword(password);

                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();
                    using (var cmd = new NpgsqlCommand(
                        "INSERT INTO users (login, password_hash, email, role_id, is_active) " +
                        "VALUES (@login, @hash, @email, 3, true)", conn))
                    {
                        cmd.Parameters.Add(new NpgsqlParameter("@login", login));
                        cmd.Parameters.Add(new NpgsqlParameter("@hash", hash));
                        cmd.Parameters.Add(new NpgsqlParameter("@email", email));
                        cmd.ExecuteNonQuery();
                    }
                }

                Theme.Info("Регистрация прошла успешно!");
                this.Close();
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                Theme.Warn("Этот логин уже существует");
            }
            catch (PostgresException ex) when (ex.SqlState == "23514")
            {
                Theme.Warn("Введите корректный email (например, name@example.com).");
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }
    }
}