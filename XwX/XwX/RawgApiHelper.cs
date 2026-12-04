using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace GameAccountRental
{
    /// <summary>Ошибка работы с RAWG. Fatal = true — продолжать массовые запросы бессмысленно (ключ, лимит).</summary>
    public class RawgException : Exception
    {
        public bool Fatal { get; private set; }
        public RawgException(string message, bool fatal = false) : base(message) { Fatal = fatal; }
    }

    /// <summary>
    /// Конфигурация RAWG. API-ключ хранится в App.config:
    ///   &lt;appSettings&gt;&lt;add key="RawgApiKey" value="ВАШ_КЛЮЧ" /&gt;&lt;/appSettings&gt;
    /// (нужна ссылка на сборку System.Configuration). Получить ключ: https://rawg.io/apidocs
    /// </summary>
    public static class RawgConfig
    {
        public const string KeySetting = "RawgApiKey";
        public const string BaseUrl = "https://api.rawg.io/api";

        public static string ApiKey
        {
            get
            {
                string key = System.Configuration.ConfigurationManager.AppSettings[KeySetting];
                if (string.IsNullOrWhiteSpace(key) || key.Trim().StartsWith("PUT_"))
                    throw new RawgException(
                        "API-ключ RAWG не задан. Откройте App.config и впишите ключ в параметр \"" + KeySetting + "\".", true);
                return key.Trim();
            }
        }
    }

    /// <summary>Данные об игре, полученные из RAWG.</summary>
    public class RawgGameInfo
    {
        public int Id;
        public string Name;
        public string CoverUrl;
        public string Genre;
        public string Description = "";
        /// <summary>Платформы/сервисы с названиями строго как в таблице platform.</summary>
        public List<string> Platforms = new List<string>();
    }

    public static class RawgApiHelper
    {
        /// <summary>true — описание автоматически переводится на русский (Google Translate, неофициальный бесплатный endpoint).</summary>
        public static bool TranslateToRussian = true;

        private const int TranslateChunkSize = 1500;
        private const string TranslateUrl = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=ru&dt=t&q=";

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        static RawgApiHelper()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        /// <summary>
        /// Шаг 1: поиск по названию (первый результат). Шаг 2: запрос деталей (описание, платформы).
        /// Возвращает null, если игра не найдена.
        /// </summary>
        public static async Task<RawgGameInfo> SearchGameAsync(string title)
        {
            string key = RawgConfig.ApiKey;

            // ---- шаг 1: поиск ----
            string searchUrl = RawgConfig.BaseUrl + "/games?key=" + Uri.EscapeDataString(key) +
                               "&search=" + Uri.EscapeDataString(title) + "&page_size=1";
            object searchRoot = MiniJson.Parse(await GetAsync(searchUrl).ConfigureAwait(false));

            var results = Get(searchRoot, "results") as List<object>;
            if (results == null || results.Count == 0) return null;

            object first = results[0];
            object idObj = Get(first, "id");
            if (!(idObj is double)) return null;

            var info = new RawgGameInfo
            {
                Id = (int)(double)idObj,
                Name = Str(first, "name"),
                CoverUrl = Str(first, "background_image")
            };

            var genres = Get(first, "genres") as List<object>;
            if (genres != null && genres.Count > 0) info.Genre = Str(genres[0], "name");

            // ---- шаг 2: детали ----
            string detailsUrl = RawgConfig.BaseUrl + "/games/" + info.Id + "?key=" + Uri.EscapeDataString(key);
            object details = MiniJson.Parse(await GetAsync(detailsUrl).ConfigureAwait(false));

            info.Description = (Str(details, "description_raw") ?? "").Trim();
            if (TranslateToRussian && info.Description.Length > 0)
                info.Description = await TranslateToRussianAsync(info.Description).ConfigureAwait(false);
            info.Platforms = MapPlatforms(details);
            return info;
        }

        // ---------- перевод описания на русский ----------

        private class Chunk
        {
            public string Text;
            public string Sep;     // чем соединять с следующим куском: "\n" (граница абзаца) или " " (граница предложения)
        }

        /// <summary>
        /// Переводит текст с английского на русский. Длинный текст режется на куски до 1500 символов
        /// (по абзацам, затем по предложениям) и склеивается обратно. Если переводчик недоступен
        /// или вернул ошибку — возвращается исходный английский текст, чтобы сохранение игры не падало.
        /// </summary>
        public static async Task<string> TranslateToRussianAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            try
            {
                List<Chunk> chunks = SplitText(text, TranslateChunkSize);
                var sb = new StringBuilder();
                for (int i = 0; i < chunks.Count; i++)
                {
                    if (i > 0) await Task.Delay(150).ConfigureAwait(false);   // не частим с запросами
                    string translated = await TranslateChunkAsync(chunks[i].Text).ConfigureAwait(false);
                    sb.Append(translated);
                    if (i < chunks.Count - 1) sb.Append(chunks[i].Sep);
                }
                string result = sb.ToString().Trim();
                return result.Length > 0 ? result : text;
            }
            catch
            {
                return text;
            }
        }

        private static async Task<string> TranslateChunkAsync(string chunk)
        {
            string url = TranslateUrl + Uri.EscapeDataString(chunk);
            using (HttpResponseMessage resp = await Http.GetAsync(url).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException("Переводчик вернул ошибку " + (int)resp.StatusCode);

                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

                // ответ: [[["перевод","оригинал",...], ["перевод 2","оригинал 2",...]], null, "en", ...]
                var root = MiniJson.Parse(body) as List<object>;
                var segments = root != null && root.Count > 0 ? root[0] as List<object> : null;
                if (segments == null) throw new InvalidOperationException("Неожиданный ответ переводчика");

                var sb = new StringBuilder();
                foreach (object seg in segments)
                {
                    var parts = seg as List<object>;
                    if (parts != null && parts.Count > 0 && parts[0] is string) sb.Append((string)parts[0]);
                }
                if (sb.Length == 0) throw new InvalidOperationException("Пустой ответ переводчика");
                return sb.ToString();
            }
        }

        /// <summary>Режет текст на куски не длиннее max: сначала по абзацам, слишком длинные абзацы — по предложениям.</summary>
        private static List<Chunk> SplitText(string text, int max)
        {
            var chunks = new List<Chunk>();
            var cur = new StringBuilder();
            Action flush = () =>
            {
                string t = cur.ToString().Trim();
                if (t.Length > 0) chunks.Add(new Chunk { Text = t, Sep = "\n" });
                cur.Clear();
            };

            foreach (string para in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (para.Length > max)
                {
                    flush();
                    foreach (string piece in SplitSentences(para, max))
                        chunks.Add(new Chunk { Text = piece, Sep = " " });
                    if (chunks.Count > 0) chunks[chunks.Count - 1].Sep = "\n";
                    continue;
                }

                if (cur.Length > 0 && cur.Length + 1 + para.Length > max) flush();
                if (cur.Length > 0) cur.Append('\n');
                cur.Append(para);
            }
            flush();
            return chunks;
        }

        private static List<string> SplitSentences(string para, int max)
        {
            var res = new List<string>();
            int start = 0;
            while (start < para.Length)
            {
                int len = Math.Min(max, para.Length - start);
                if (start + len < para.Length)
                {
                    int cut = para.LastIndexOfAny(new[] { '.', '!', '?' }, start + len - 1, len);
                    if (cut > start) len = cut - start + 1;
                    else
                    {
                        int sp = para.LastIndexOf(' ', start + len - 1, len);
                        if (sp > start) len = sp - start;
                    }
                }
                string piece = para.Substring(start, len).Trim();
                if (piece.Length > 0) res.Add(piece);
                start += len;
            }
            return res;
        }

        /// <summary>Сопоставление данных RAWG с названиями из таблицы platform (без дубликатов).</summary>
        private static List<string> MapPlatforms(object details)
        {
            var result = new List<string>();
            Action<string> add = name => { if (!result.Contains(name)) result.Add(name); };

            // магазины
            var stores = Get(details, "stores") as List<object>;
            if (stores != null)
                foreach (object st in stores)
                {
                    string slug = Str(Get(st, "store"), "slug");
                    if (slug == "steam") add("Steam");
                    else if (slug == "gog") add("GOG");
                    else if (slug == "epic-games") add("Epic Games");
                    else if (slug == "origin" || slug == "ea-app") add("EA app");
                }

            // платформы
            bool hasPc = false;
            var platforms = Get(details, "platforms") as List<object>;
            if (platforms != null)
                foreach (object pl in platforms)
                {
                    string slug = Str(Get(pl, "platform"), "slug") ?? "";
                    if (slug == "pc") hasPc = true;
                    else if (slug.StartsWith("playstation")) add("PlayStation Network");
                    else if (slug.StartsWith("xbox")) add("Xbox Live");
                }

            // издатели (только для PC-игр)
            if (hasPc)
            {
                var publishers = Get(details, "publishers") as List<object>;
                if (publishers != null)
                    foreach (object pub in publishers)
                    {
                        string slug = Str(pub, "slug");
                        if (slug == "electronic-arts") add("EA app");
                        else if (slug == "ubisoft") add("Ubisoft Connect");
                    }
            }
            return result;
        }

        private static async Task<string> GetAsync(string url)
        {
            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(url).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (resp.IsSuccessStatusCode) return body;

                    int code = (int)resp.StatusCode;
                    if (code == 401 || code == 403)
                        throw new RawgException("RAWG отклонил API-ключ (проверьте параметр RawgApiKey в App.config).", true);
                    if (code == 429)
                        throw new RawgException("Превышен лимит запросов RAWG. Попробуйте позже.", true);
                    throw new RawgException("RAWG вернул ошибку " + code + ".");
                }
            }
            catch (TaskCanceledException)
            {
                throw new RawgException("Превышено время ожидания ответа от RAWG.");
            }
            catch (HttpRequestException ex)
            {
                throw new RawgException("Нет связи с RAWG: " + ex.Message);
            }
        }

        // ---------- доступ к разобранному JSON ----------

        private static object Get(object obj, string key)
        {
            var d = obj as Dictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }

        private static string Str(object obj, string key)
        {
            return Get(obj, key) as string;
        }
    }

    /// <summary>Минимальный JSON-парсер (без внешних библиотек): объекты → Dictionary, массивы → List, числа → double.</summary>
    internal static class MiniJson
    {
        public static object Parse(string s)
        {
            int i = 0;
            return ParseValue(s, ref i);
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("Некорректный ответ RAWG (пустой JSON).");
            char c = s[i];

            if (c == '{')
            {
                i++;
                var d = new Dictionary<string, object>();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    SkipWs(s, ref i);
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    Expect(s, ref i, ':');
                    d[key] = ParseValue(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, '}');
                    return d;
                }
            }
            if (c == '[')
            {
                i++;
                var list = new List<object>();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (true)
                {
                    list.Add(ParseValue(s, ref i));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, ']');
                    return list;
                }
            }
            if (c == '"') return ParseString(s, ref i);
            if (Match(s, i, "true")) { i += 4; return true; }
            if (Match(s, i, "false")) { i += 5; return false; }
            if (Match(s, i, "null")) { i += 4; return null; }

            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("Некорректный ответ RAWG (JSON).");
            return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        private static bool Match(string s, int i, string word)
        {
            return string.CompareOrdinal(s, i, word, 0, word.Length) == 0;
        }

        private static void Expect(string s, ref int i, char ch)
        {
            if (i >= s.Length || s[i] != ch) throw new FormatException("Некорректный ответ RAWG (JSON).");
            i++;
        }

        private static string ParseString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }

                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("Некорректный ответ RAWG (JSON).");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: sb.Append(e); break;   // \" \\ \/
                }
            }
            throw new FormatException("Некорректный ответ RAWG (строка не закрыта).");
        }
    }
}
