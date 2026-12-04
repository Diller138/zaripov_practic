using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Npgsql;
using NpgsqlTypes;

namespace GameAccountRental
{
    public class FormEditGame : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private static readonly string[] Genres =
        {
            "Shooter", "RPG", "MOBA", "Strategy", "Action", "Adventure", "Simulator", "Sports",
            "Racing", "Horror", "Survival", "Fighting", "Battle Royale", "MMO", "Sandbox", "Puzzle", "Indie"
        };

        private ModernTextBox txtId, txtTitle, txtCoverUrl, txtDescription;
        private ModernComboBox cmbGenre, cmbPlatform;
        private Button btnSave, btnRawg;
        private CheckBox chkAllPlatforms;
        private TableLayoutPanel table;
        private Panel card;

        private readonly bool isNew;
        private readonly bool hasExtraColumns;   // есть ли колонки description / rawg_id
        private RawgGameInfo rawg;               // данные, загруженные из RAWG

        public FormEditGame(int? gameId = null)
        {
            isNew = !gameId.HasValue;
            hasExtraColumns = DatabaseHelper.EnsureGameSchema();   // ALTER TABLE game ADD COLUMN IF NOT EXISTS ...

            this.Font = new Font("Segoe UI", 10f);
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimumSize = new Size(800, 600);
            this.ClientSize = new Size(820, Math.Min(900, Screen.PrimaryScreen.WorkingArea.Height - 80));
            string title = gameId.HasValue ? "Редактирование игры" : "Новая игра";
            this.Text = "";   // заголовок показывает кастомная шапка

            var host = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            this.Controls.Add(host);
            this.Controls.Add(Theme.MakeHeader(title, false));

            card = Theme.MakeCard(520);
            host.Controls.Add(card);

            table = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Location = new Point(32, 32)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 456));
            card.Controls.Add(table);

            txtId = new ModernTextBox { ReadOnly = true };   // ID менять нельзя — серое, неактивное поле
            txtTitle = new ModernTextBox();
            cmbGenre = new ModernComboBox();
            txtCoverUrl = new ModernTextBox();
            cmbPlatform = new ModernComboBox();
            txtDescription = new ModernTextBox { Multiline = true, Height = 140 };

            Theme.StyleInput(txtId);
            Theme.StyleInput(txtTitle);
            Theme.StyleCombo(cmbGenre);
            cmbGenre.DropDownStyle = ComboBoxStyle.DropDown;            // можно выбрать из списка или вписать свой жанр
            cmbGenre.Items.AddRange(Genres);
            Theme.StyleInput(txtCoverUrl);
            Theme.StyleCombo(cmbPlatform);
            Theme.StyleInput(txtDescription);
            Theme.SetPlaceholder(txtTitle, "Например, Counter-Strike 2");
            Theme.SetPlaceholder(txtCoverUrl, "https://…/cover.jpg");
            Theme.SetPlaceholder(txtDescription, "Описание игры (можно загрузить из RAWG)");

            // строка «Название + Загрузить из RAWG»
            btnRawg = Theme.MakeButton("Загрузить из RAWG", BtnKind.Secondary);
            btnRawg.Click += BtnRawg_Click;
            var titleRow = new Panel { Width = 450, Height = 42, Tag = Skin.Surface };
            txtTitle.SetBounds(0, 0, 292, 42);
            txtTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnRawg.SetBounds(300, 3, 150, 36);
            btnRawg.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            titleRow.Controls.Add(txtTitle);
            titleRow.Controls.Add(btnRawg);

            if (!isNew) Theme.AddStacked(table, "ID", txtId);
            Theme.AddStacked(table, "Название", titleRow);
            Theme.AddStacked(table, "Жанр", cmbGenre);
            Theme.AddStacked(table, "Ссылка на обложку", txtCoverUrl);
            Theme.AddStacked(table, "Платформа", cmbPlatform);
            Theme.AddStacked(table, "Описание", txtDescription);

            // чекбокс «для всех найденных платформ» — виден только у новой игры, если RAWG нашёл больше одной платформы
            chkAllPlatforms = new CheckBox
            {
                AutoSize = false,
                Height = 50,
                Checked = true,
                Visible = false,
                Font = new Font("Segoe UI", 9.5f),
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 0, 3, 6)
            };
            int row = table.RowCount;
            table.Controls.Add(chkAllPlatforms, 0, row);
            table.RowCount = row + 1;

            btnSave = Theme.MakeButton("Сохранить", BtnKind.Primary);
            btnSave.Height = 44;
            btnSave.Dock = DockStyle.Fill;
            btnSave.Margin = new Padding(3, 16, 3, 0);
            btnSave.Click += BtnSave_Click;
            int r = table.RowCount;
            table.Controls.Add(btnSave, 0, r);
            table.RowCount = r + 1;

            RecalcCard();
            Theme.CenterIn(host, card);

            LoadPlatforms();
            if (gameId.HasValue) LoadGame(gameId.Value);

            Theme.Apply(this);

            if (!hasExtraColumns)
                Theme.Warn("Не удалось добавить колонки description и rawg_id в таблицу game (нет прав на ALTER TABLE). " +
                           "Описание сохраняться не будет.");
        }

        private void RecalcCard()
        {
            card.Height = table.GetPreferredSize(Size.Empty).Height + 64;
        }

        // ---------- справочники ----------

        private void LoadPlatforms()
        {
            try
            {
                var dt = new DataTable();
                using (var conn = new NpgsqlConnection(ConnStr))
                using (var da = new NpgsqlDataAdapter("SELECT id, name FROM platform ORDER BY name", conn))
                    da.Fill(dt);

                cmbPlatform.DataSource = dt;
                cmbPlatform.DisplayMember = "name";
                cmbPlatform.ValueMember = "id";
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        private int? PlatformIdByName(string name)
        {
            var dt = cmbPlatform.DataSource as DataTable;
            if (dt == null) return null;
            foreach (DataRow row in dt.Rows)
                if (string.Equals(Convert.ToString(row["name"]), name, StringComparison.OrdinalIgnoreCase))
                    return Convert.ToInt32(row["id"]);
            return null;
        }

        private void LoadGame(int id)
        {
            try
            {
                using (var conn = new NpgsqlConnection(ConnStr))
                using (var cmd = new NpgsqlCommand(
                    "SELECT id, title, genre, platform_id, cover_url" +
                    (hasExtraColumns ? ", description" : ", NULL::text AS description") +
                    " FROM game WHERE id = @id", conn))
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
                        txtId.Text = r["id"].ToString();
                        txtTitle.Text = Convert.ToString(r["title"]);
                        cmbGenre.Text = r["genre"] == DBNull.Value ? "" : Convert.ToString(r["genre"]);
                        txtCoverUrl.Text = r["cover_url"] == DBNull.Value ? "" : Convert.ToString(r["cover_url"]);
                        txtDescription.Text = r["description"] == DBNull.Value ? "" : Convert.ToString(r["description"]);
                        cmbPlatform.SelectedValue = Convert.ToInt32(r["platform_id"]);
                    }
                }
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        // ---------- загрузка из RAWG ----------

        private static string MapGenre(string g)
        {
            switch (g)
            {
                case "Simulation": return "Simulator";
                case "Massively Multiplayer": return "MMO";
                case "Role-playing games (RPG)": return "RPG";
                default: return g;
            }
        }

        private async void BtnRawg_Click(object sender, EventArgs e)
        {
            string name = txtTitle.Text.Trim();
            if (name.Length == 0)
            {
                Theme.Warn("Сначала введите название игры — по нему будет выполнен поиск в RAWG.");
                return;
            }

            string oldText = btnRawg.Text;
            btnRawg.Enabled = false;
            btnRawg.Text = "Поиск…";
            try
            {
                RawgGameInfo info = await RawgApiHelper.SearchGameAsync(name);
                if (IsDisposed) return;

                if (info == null)
                {
                    Theme.Info("Игра «" + name + "» не найдена в RAWG.");
                    return;
                }

                rawg = info;
                txtDescription.Text = info.Description ?? "";
                if (!string.IsNullOrEmpty(info.CoverUrl)) txtCoverUrl.Text = info.CoverUrl;

                if (!string.IsNullOrEmpty(info.Genre))
                {
                    string genre = MapGenre(info.Genre);
                    int idx = cmbGenre.FindStringExact(genre);
                    if (idx >= 0) cmbGenre.SelectedIndex = idx; else cmbGenre.Text = genre;
                }

                // при создании выбираем первую найденную платформу; у существующей игры платформу не трогаем
                if (isNew && info.Platforms.Count > 0)
                {
                    int? pid = PlatformIdByName(info.Platforms[0]);
                    if (pid.HasValue) cmbPlatform.SelectedValue = pid.Value;
                }

                bool many = isNew && info.Platforms.Count > 1;
                chkAllPlatforms.Visible = many;
                if (many)
                {
                    chkAllPlatforms.Checked = true;
                    chkAllPlatforms.Text = "Добавить сразу для всех найденных платформ: " + string.Join(", ", info.Platforms);
                }
                RecalcCard();
            }
            catch (Exception ex)
            {
                Theme.Error("Не удалось получить данные из RAWG: " + ex.Message);
            }
            finally
            {
                if (!IsDisposed)
                {
                    btnRawg.Enabled = true;
                    btnRawg.Text = oldText;
                }
            }
        }

        // ---------- сохранение ----------

        private NpgsqlCommand BuildInsert(NpgsqlConnection conn, string title, string genre, int platformId,
                                          string cover, string desc, int? rawgId)
        {
            string sql = hasExtraColumns
                ? "INSERT INTO game (title, genre, platform_id, cover_url, description, rawg_id) VALUES (@title, @genre, @pid, @cover, @desc, @rawg)"
                : "INSERT INTO game (title, genre, platform_id, cover_url) VALUES (@title, @genre, @pid, @cover)";
            var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.Add(new NpgsqlParameter("@title", title));
            cmd.Parameters.Add(new NpgsqlParameter("@genre", genre));
            cmd.Parameters.Add(new NpgsqlParameter("@pid", platformId));
            cmd.Parameters.Add(new NpgsqlParameter("@cover", NpgsqlDbType.Text) { Value = cover.Length == 0 ? (object)DBNull.Value : cover });
            if (hasExtraColumns)
            {
                cmd.Parameters.Add(new NpgsqlParameter("@desc", NpgsqlDbType.Text) { Value = desc.Length == 0 ? (object)DBNull.Value : desc });
                cmd.Parameters.Add(new NpgsqlParameter("@rawg", NpgsqlDbType.Integer) { Value = rawgId.HasValue ? (object)rawgId.Value : DBNull.Value });
            }
            return cmd;
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            string title = txtTitle.Text.Trim();
            string cover = txtCoverUrl.Text.Trim();
            string desc = txtDescription.Text.Trim();
            string genre = cmbGenre.Text.Trim();

            if (title.Length == 0)
            {
                Theme.Warn("Введите название игры.");
                return;
            }
            if (cmbPlatform.SelectedValue == null)
            {
                Theme.Warn("Выберите платформу.");
                return;
            }
            if (cover.Length > 0)
            {
                Uri uri;
                if (!Uri.TryCreate(cover, UriKind.Absolute, out uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    Theme.Warn("Ссылка на обложку должна начинаться с http:// или https://");
                    return;
                }
            }

            int? rawgId = rawg != null ? (int?)rawg.Id : null;

            try
            {
                // новая игра + «для всех найденных платформ»
                if (isNew && rawg != null && chkAllPlatforms.Visible && chkAllPlatforms.Checked)
                {
                    int added = 0, skipped = 0, missing = 0;
                    using (var conn = new NpgsqlConnection(ConnStr))
                    {
                        conn.Open();
                        foreach (string pname in rawg.Platforms)
                        {
                            int? pid = PlatformIdByName(pname);
                            if (!pid.HasValue) { missing++; continue; }

                            // не создаём дубликат: такая игра на этой платформе уже есть
                            using (var chk = new NpgsqlCommand(
                                "SELECT 1 FROM game WHERE LOWER(title) = LOWER(@t) AND platform_id = @p LIMIT 1", conn))
                            {
                                chk.Parameters.Add(new NpgsqlParameter("@t", title));
                                chk.Parameters.Add(new NpgsqlParameter("@p", pid.Value));
                                if (chk.ExecuteScalar() != null) { skipped++; continue; }
                            }

                            using (var ins = BuildInsert(conn, title, genre, pid.Value, cover, desc, rawgId))
                                ins.ExecuteNonQuery();
                            added++;
                        }
                    }

                    string msg = "Добавлено записей: " + added + ".";
                    if (skipped > 0) msg += " Уже были в базе: " + skipped + ".";
                    if (missing > 0) msg += " Платформ нет в справочнике: " + missing + ".";
                    Theme.Info(msg);

                    this.DialogResult = DialogResult.OK;
                    this.Close();
                    return;
                }

                // одна запись с выбранной платформой
                int platformId = Convert.ToInt32(cmbPlatform.SelectedValue);
                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();
                    if (isNew)
                    {
                        using (var cmd = BuildInsert(conn, title, genre, platformId, cover, desc, rawgId))
                            cmd.ExecuteNonQuery();
                    }
                    else
                    {
                        string sql = hasExtraColumns
                            ? "UPDATE game SET title = @title, genre = @genre, platform_id = @pid, cover_url = @cover, " +
                              "description = @desc, rawg_id = COALESCE(@rawg, rawg_id) WHERE id = @id"
                            : "UPDATE game SET title = @title, genre = @genre, platform_id = @pid, cover_url = @cover WHERE id = @id";
                        using (var cmd = new NpgsqlCommand(sql, conn))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@title", title));
                            cmd.Parameters.Add(new NpgsqlParameter("@genre", genre));
                            cmd.Parameters.Add(new NpgsqlParameter("@pid", platformId));
                            cmd.Parameters.Add(new NpgsqlParameter("@cover", NpgsqlDbType.Text) { Value = cover.Length == 0 ? (object)DBNull.Value : cover });
                            if (hasExtraColumns)
                            {
                                cmd.Parameters.Add(new NpgsqlParameter("@desc", NpgsqlDbType.Text) { Value = desc.Length == 0 ? (object)DBNull.Value : desc });
                                cmd.Parameters.Add(new NpgsqlParameter("@rawg", NpgsqlDbType.Integer) { Value = rawgId.HasValue ? (object)rawgId.Value : DBNull.Value });
                            }
                            cmd.Parameters.Add(new NpgsqlParameter("@id", int.Parse(txtId.Text)));
                            cmd.ExecuteNonQuery();
                        }
                    }
                }

                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }
    }
}
