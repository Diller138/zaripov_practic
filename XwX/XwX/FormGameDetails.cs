using Npgsql;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Всплывающее окно с подробной информацией об игре (обложка, жанр, платформа, описание).</summary>
    public class FormGameDetails : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private PictureBox pbCover;
        private Label lblTitle, lblMeta;
        private ModernTextBox txtDescription;
        private string _coverUrl = "";

        public FormGameDetails(int gameId)
        {
            this.Font = new Font("Segoe UI", 10f);
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(760, 720);
            this.MinimumSize = new Size(640, 560);
            this.Text = "";   // заголовок показывает кастомная шапка

            // Fill -> Bottom -> Top
            var host = new Panel { Dock = DockStyle.Fill, Tag = Skin.Bg, Padding = new Padding(24, 20, 24, 8) };
            this.Controls.Add(host);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(24, 10, 24, 14) };
            var btnClose = Theme.MakeButton("Закрыть", BtnKind.Secondary);
            btnClose.Dock = DockStyle.Right;
            btnClose.Width = 140;
            btnClose.Click += (s, e) => this.Close();
            var lblSource = Theme.Mark(new Label
            {
                Text = "Данные об играх: RAWG.io",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5f)
            }, Skin.Muted);
            bottom.Controls.Add(lblSource);
            bottom.Controls.Add(btnClose);
            this.Controls.Add(bottom);

            this.Controls.Add(Theme.MakeHeader("Информация об игре", false));

            // карточка
            var card = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface, Padding = new Padding(24) };
            card.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            host.Controls.Add(card);

            // порядок: Fill -> Top (последний Top окажется выше всех)
            txtDescription = new ModernTextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ReadOnlyKeepsStyle = true,       // читаемый текст, а не «серое неактивное поле»
                Margin = new Padding(0)
            };
            txtDescription.MouseEnter += (s, e) => txtDescription.Focus();   // колесо мыши прокручивает описание
            card.Controls.Add(txtDescription);

            card.Controls.Add(new Label
            {
                Text = "Описание",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft
            });

            var info = new Panel { Dock = DockStyle.Top, Height = 78, Tag = Skin.Surface };
            lblTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 44,
                Font = new Font("Segoe UI", 18f, FontStyle.Bold),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.BottomLeft
            };
            lblMeta = Theme.Mark(new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                Padding = new Padding(0, 6, 0, 0)
            }, Skin.Muted);
            info.Controls.Add(lblMeta);
            info.Controls.Add(lblTitle);
            card.Controls.Add(info);

            pbCover = new PictureBox
            {
                Dock = DockStyle.Top,
                Height = 260,
                SizeMode = PictureBoxSizeMode.Zoom
            };
            card.Controls.Add(pbCover);

            Theme.Apply(this);

            ImageCache.Loaded += OnCoverLoaded;
            this.FormClosed += (s, e) => ImageCache.Loaded -= OnCoverLoaded;
            LoadGame(gameId);
        }

        private void OnCoverLoaded()
        {
            if (!IsDisposed) pbCover.Image = ImageCache.Get(_coverUrl, new Size(720, 260));
        }

        private void LoadGame(int id)
        {
            try
            {
                bool hasDescription = DatabaseHelper.EnsureGameSchema();
                using (var conn = new NpgsqlConnection(ConnStr))
                using (var cmd = new NpgsqlCommand(
                    "SELECT g.title, g.genre, g.cover_url, p.name AS platform" +
                    (hasDescription ? ", g.description" : ", NULL::text AS description") + " " +
                    "FROM game g JOIN platform p ON p.id = g.platform_id WHERE g.id = @id", conn))
                {
                    cmd.Parameters.Add(new NpgsqlParameter("@id", id));
                    conn.Open();
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read())
                        {
                            Theme.Warn("Игра не найдена.");
                            return;
                        }

                        lblTitle.Text = Convert.ToString(r["title"]);
                        string genre = r["genre"] == DBNull.Value ? "" : Convert.ToString(r["genre"]);
                        string platform = Convert.ToString(r["platform"]);
                        lblMeta.Text = (genre.Length > 0 ? "Жанр: " + genre + "     " : "") + "Платформа: " + platform;

                        _coverUrl = r["cover_url"] == DBNull.Value ? "" : Convert.ToString(r["cover_url"]);
                        pbCover.Image = ImageCache.Get(_coverUrl, new Size(720, 260));

                        string desc = r["description"] == DBNull.Value ? "" : Convert.ToString(r["description"]).Trim();
                        txtDescription.Text = desc.Length > 0 ? desc : "Описание пока не добавлено";
                    }
                }
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }
    }
}
