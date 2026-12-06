using Npgsql;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Панель с общей прокруткой (колесо мыши работает при наведении).</summary>
    internal class ScrollPanel : Panel
    {
        public ScrollPanel()
        {
            SetStyle(ControlStyles.Selectable, true);
            AutoScroll = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
    }

    /// <summary>Всплывающее окно с подробной информацией об игре. Прокручивается страница целиком.</summary>
    public class FormGameDetails : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";
        private const int Pad = 24;

        private ScrollPanel scroller;
        private FlowLayoutPanel flow;
        private PictureBox pbCover;
        private Label lblTitle, lblMeta, lblCaption, lblDesc;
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

            // Карточка с ОДНОЙ общей полосой прокрутки: внутри — вертикальный стек блоков, у описания своего ползунка нет
            scroller = new ScrollPanel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            host.Controls.Add(scroller);

            flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(0, 0),
                Padding = new Padding(Pad),
                Tag = Skin.Surface
            };
            scroller.Controls.Add(flow);

            pbCover = new PictureBox { Height = 260, SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 0, 12) };
            lblTitle = new Label
            {
                Height = 44,
                Font = new Font("Segoe UI", 18f, FontStyle.Bold),
                AutoEllipsis = true,
                UseMnemonic = false,
                TextAlign = ContentAlignment.BottomLeft,
                Margin = new Padding(0)
            };
            lblMeta = Theme.Mark(new Label
            {
                Height = 30,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 0, 8)
            }, Skin.Muted);
            lblCaption = new Label
            {
                Text = "Описание",
                Height = 34,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
                Margin = new Padding(0, 0, 0, 4)
            };
            lblDesc = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 10.5f),
                Margin = new Padding(0)
            };

            flow.Controls.Add(pbCover);
            flow.Controls.Add(lblTitle);
            flow.Controls.Add(lblMeta);
            flow.Controls.Add(lblCaption);
            flow.Controls.Add(lblDesc);

            scroller.Resize += (s, e) => LayoutWidths();

            Theme.Apply(this);

            ImageCache.Loaded += OnCoverLoaded;
            this.FormClosed += (s, e) => ImageCache.Loaded -= OnCoverLoaded;
            LoadGame(gameId);
            LayoutWidths();
        }

        /// <summary>Ширина блоков = ширине окна; высота описания считается по тексту (переносы строк).</summary>
        private void LayoutWidths()
        {
            if (flow == null) return;
            int w = Math.Max(300, scroller.ClientSize.Width - 2 * Pad);
            flow.SuspendLayout();
            pbCover.Width = lblTitle.Width = lblMeta.Width = lblCaption.Width = lblDesc.Width = w;

            Size sz = TextRenderer.MeasureText(lblDesc.Text ?? "", lblDesc.Font, new Size(w, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            lblDesc.Height = Math.Max(24, sz.Height + 16);
            flow.ResumeLayout(true);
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
                        if (desc.Length > 0)
                        {
                            lblDesc.Text = desc.Replace("\r\n", "\n").Replace("\n", "\r\n");
                        }
                        else
                        {
                            lblDesc.Text = "Описание пока не добавлено";
                            lblDesc.ForeColor = Theme.Muted;
                        }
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
