using Npgsql;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Подробная информация об аккаунте: логин, платформа, цена, статус, игры с обложками и кнопка «Арендовать».</summary>
    public class FormAccountDetails : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private readonly int _accountId;
        private Label lblLogin, lblPlatform, lblPrice, lblStatus;
        private FlowLayoutPanel flowGames;
        private Label lblGamesCaption;
        private EmptyStatePanel emptyGames;
        private Button btnRent, btnClose;

        public FormAccountDetails(int accountId)
        {
            _accountId = accountId;

            this.Font = new Font("Segoe UI", 10f);
            this.StartPosition = FormStartPosition.CenterParent;
            this.WindowState = FormWindowState.Maximized;
            this.MinimumSize = new Size(800, 600);
            this.Text = "";   // заголовок показывает кастомная шапка

            // Fill -> Bottom -> Top (в порядке «снизу вверх»)
            flowGames = new BufferedFlowPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                WrapContents = true,
                Padding = new Padding(12, 0, 12, 0),
                Tag = Skin.Bg
            };
            emptyGames = new EmptyStatePanel(() => "К этому аккаунту пока не привязано ни одной игры", EmptyIcon.Gamepad)
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            var gamesHost = new Panel { Dock = DockStyle.Fill, Tag = Skin.Bg };
            gamesHost.Controls.Add(flowGames);
            gamesHost.Controls.Add(emptyGames);
            this.Controls.Add(gamesHost);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70, Padding = new Padding(16, 10, 16, 16) };

            btnRent = Theme.MakeButton("Арендовать", BtnKind.Primary);
            btnRent.Size = new Size(220, 44);
            ((ModernButton)btnRent).Icon = ButtonIcon.Key;
            btnRent.Click += BtnRent_Click;

            btnClose = Theme.MakeButton("Закрыть", BtnKind.Secondary);
            btnClose.Dock = DockStyle.Right;
            btnClose.Width = 160;
            btnClose.Click += (s, e) => this.Close();

            // Порядок: Fill -> разделитель -> Right (последний докуется первым)
            bottom.Controls.Add(btnRent);
            bottom.Controls.Add(btnClose);
            Action placeRent = () => btnRent.Location = new Point(
                (bottom.ClientSize.Width - btnRent.Width) / 2, (bottom.ClientSize.Height - btnRent.Height) / 2);
            bottom.Resize += (s, e) => placeRent();
            placeRent();
            this.Controls.Add(bottom);

            lblGamesCaption = new Label
            {
                Text = "Игры на аккаунте",
                Dock = DockStyle.Top,
                Height = 44,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(16, 6, 0, 0)
            };
            this.Controls.Add(lblGamesCaption);

            // Карточка с основными данными
            var infoHost = new Panel { Dock = DockStyle.Top, Height = 118, Padding = new Padding(16, 16, 16, 0) };
            var infoCard = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 10), Tag = Skin.Surface };
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
            for (int i = 0; i < 4; i++) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            string[] captions = { "Логин аккаунта", "Платформа", "Цена за сутки", "Статус" };
            for (int i = 0; i < 4; i++)
                table.Controls.Add(new Label
                {
                    Text = captions[i],
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.BottomLeft,
                    Tag = Skin.Muted
                }, i, 0);

            lblLogin = MakeValue();
            lblPlatform = MakeValue();
            lblPrice = MakeValue();
            lblStatus = MakeValue();
            table.Controls.Add(lblLogin, 0, 1);
            table.Controls.Add(lblPlatform, 1, 1);
            table.Controls.Add(lblPrice, 2, 1);
            table.Controls.Add(lblStatus, 3, 1);

            infoCard.Controls.Add(table);
            infoHost.Controls.Add(infoCard);
            this.Controls.Add(infoHost);

            this.Controls.Add(Theme.MakeHeader("Информация об аккаунте", false));

            Theme.EnableBackdrop(this);
            Theme.Apply(this);
            this.Load += (s, e) => this.WindowState = FormWindowState.Maximized;
            this.Load += (s, e) => LoadAccount(true);

            ImageCache.Loaded += OnCoversLoaded;                       // картинка догрузилась — подставить в карточку
            this.FormClosed += (s, e) => ImageCache.Loaded -= OnCoversLoaded;
        }

        private void OnCoversLoaded()
        {
            if (IsDisposed) return;
            foreach (Control card in flowGames.Controls)
                foreach (Control c in card.Controls)
                {
                    var pb = c as PictureBox;
                    if (pb != null && pb.Tag is string) pb.Image = ImageCache.Get((string)pb.Tag, pb.Size);
                }
        }

        private static Label MakeValue()
        {
            return new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
        }

        // ---------- аренда ----------

        private void BtnRent_Click(object sender, EventArgs e)
        {
            // Та же логика, что и кнопка «Арендовать» в FormMain
            if (RentService.TryRent(this, _accountId))
            {
                this.DialogResult = DialogResult.OK;   // FormMain обновит каталог
                this.Close();
            }
            else
            {
                LoadAccount(false);   // статус мог измениться — обновляем только данные аккаунта
            }
        }

        // ---------- загрузка ----------

        /// <param name="reloadGames">false — обновить только верхнюю карточку (игры и обложки не трогаем).</param>
        private void LoadAccount(bool reloadGames)
        {
            try
            {
                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();

                    using (var cmd = new NpgsqlCommand(
                        "SELECT a.login, a.price_per_day, p.name AS platform, s.name AS status " +
                        "FROM account a " +
                        "JOIN platform p       ON p.id = a.platform_id " +
                        "JOIN account_status s ON s.id = a.status_id " +
                        "WHERE a.id = @id", conn))
                    {
                        cmd.Parameters.Add(new NpgsqlParameter("@id", _accountId));
                        using (var r = cmd.ExecuteReader())
                        {
                            if (!r.Read())
                            {
                                Theme.Warn("Аккаунт не найден.");
                                this.Close();
                                return;
                            }

                            lblLogin.Text = Convert.ToString(r["login"]);
                            lblPlatform.Text = Convert.ToString(r["platform"]);
                            lblPrice.Text = Convert.ToDecimal(r["price_per_day"]).ToString("N2");

                            string status = Convert.ToString(r["status"]);
                            lblStatus.Text = status;
                            Color? c = Theme.StatusColor(status);
                            lblStatus.ForeColor = c.HasValue ? c.Value : Theme.Text;

                            // Арендовать можно только свободный аккаунт
                            btnRent.Enabled = string.Equals(status, RentService.FreeStatus, StringComparison.OrdinalIgnoreCase);
                        }
                    }

                    if (!reloadGames) return;

                    flowGames.SuspendLayout();
                    flowGames.Controls.Clear();

                    int count = 0;
                    using (var cmd = new NpgsqlCommand(
                        "SELECT g.id, g.title, g.genre, g.cover_url " +
                        "FROM game g JOIN account_game ag ON ag.game_id = g.id " +
                        "WHERE ag.account_id = @id ORDER BY g.title", conn))
                    {
                        cmd.Parameters.Add(new NpgsqlParameter("@id", _accountId));
                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                flowGames.Controls.Add(MakeGameCard(
                                    Convert.ToInt32(r["id"]),
                                    Convert.ToString(r["title"]),
                                    r["genre"] == DBNull.Value ? "" : Convert.ToString(r["genre"]),
                                    r["cover_url"] == DBNull.Value ? "" : Convert.ToString(r["cover_url"])));
                                count++;
                            }
                        }
                    }

                    flowGames.Visible = count > 0;
                    emptyGames.Visible = count == 0;

                    flowGames.ResumeLayout(true);
                    Theme.ApplyTheme(flowGames);   // перекрасить созданные карточки
                }
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }

        private void OpenGameInfo(int gameId)
        {
            try
            {
                using (var f = new FormGameDetails(gameId))
                    Dialogs.ShowDimmed(f, this);
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }

        private Control MakeGameCard(int gameId, string title, string genre, string coverUrl)
        {
            // карточка с мягкой тенью (внутренняя область 220×206 + поля под тень)
            var card = new CardPanel
            {
                Width = 240,
                Height = 230,
                Margin = new Padding(2)
            };

            var pb = new PictureBox
            {
                Left = 20,
                Top = 17,
                Width = 200,
                Height = 112,
                SizeMode = PictureBoxSizeMode.Zoom,
                Tag = coverUrl ?? ""
            };
            pb.Image = ImageCache.Get(coverUrl, pb.Size);   // из кэша мгновенно — без «белых квадратов» при прокрутке

            var lblTitle = new Label
            {
                Left = 20,
                Top = 137,
                Width = 200,
                Height = 26,
                Text = title,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                AutoEllipsis = true
            };
            var lblGenre = new Label
            {
                Left = 20,
                Top = 165,
                Width = 200,
                Height = 22,
                Text = genre,
                Tag = Skin.Muted,
                AutoEllipsis = true
            };

            card.Controls.Add(pb);
            card.Controls.Add(lblTitle);
            card.Controls.Add(lblGenre);

            // клик по карточке — окно с подробной информацией об игре
            EventHandler open = (sender, args) => OpenGameInfo(gameId);
            foreach (Control c in new Control[] { card, pb, lblTitle, lblGenre })
            {
                c.Cursor = Cursors.Hand;
                c.Click += open;
            }
            return card;
        }
    }
}
