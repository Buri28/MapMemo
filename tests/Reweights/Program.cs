using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mapmemo.Models;
using MapMemo.Domain;
using MapMemo.Utilities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MapMemo
{
    // SafeFile と ReweightHistory が使うログの代わり
    internal sealed class TestLog { internal void Debug(string message) => Console.WriteLine(message); }
    internal static class Plugin
    {
        internal static bool VerboseLogs = false;
        internal static TestLog Log = new TestLog();
    }

    internal static class Program
    {
        private static readonly string Fixtures = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures");
        private static readonly string Work = Path.Combine(Path.GetTempPath(), "mapmemo-reweights-" + Guid.NewGuid().ToString("N"));
        private static readonly string[] AllDiffs = { "Easy", "Normal", "Hard", "Expert", "ExpertPlus" };
        private static DateTime now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        private static int count;

        private static async Task<int> Main(string[] args)
        {
            Directory.CreateDirectory(Work);
            try
            {
                Parse();
                await Fetching();
                await Matching();
                await RankedPresets();
                await HistoryStars();
                Presets();
                Trends();
                if (args.Length > 0) await RealData(args[0], args.Length > 1 ? args[1] : null);
                Console.WriteLine($"Reweights tests passed ({count} checks)");
                return 0;
            }
            finally { Directory.Delete(Work, true); }
        }

        // ペンの★と矢印の条件（MyBeatSaberStats の test_memo_icon_shows_the_last_reweight_direction と同じ場合）
        private static void Trends()
        {
            ReweightedDifficulty Chart(params (double old, double @new)[] changes) => new ReweightedDifficulty
            {
                Name = "Expert+",
                Changes = changes.Select((c, i) => new ReweightChange
                {
                    Date = new DateTime(2025, 1, 1).AddMonths(i), Old = c.old, New = c.@new
                }).ToList()
            };
            var none = new Dictionary<int, double>();
            int Trend(ReweightedDifficulty chart, double? v3, string selected = "Expert+") => MemoPresets.Trend(
                MemoPresets.History(new[] { chart }, none,
                    v3 == null ? none : new Dictionary<int, double> { { 9, v3.Value } }), selected);

            Check(Trend(Chart((5, 6)), null) == 1, "trend up");
            Check(Trend(Chart((6, 5)), null) == -1, "trend down");
            Check(Trend(Chart((5, 6)), 5.5) == -1, "trend against v3");
            Check(Trend(Chart((6, 5), (5, 7)), null) == 1, "trend of the last reweight");
            Check(Trend(Chart((5, 6)), 6.004) == 0, "trend same after rounding");
            Check(Trend(Chart((5, 5)), null) == 0, "trend unchanged");
            Check(Trend(Chart((5, 6)), null, "Easy") == 0, "trend without history for the difficulty");
            Check(Trend(Chart((5, 6)), null, null) == 0, "trend without a selected difficulty");
            ReweightedDifficulty AfterV3(double old, double @new) => new ReweightedDifficulty
            {
                Name = "Expert+",
                Changes = new List<ReweightChange> { new ReweightChange { Date = new DateTime(2026, 12, 20), Old = old, New = @new } }
            };
            Check(Trend(AfterV3(3.5, 3.8), 3.5) == 1, "trend of a reweight after v3");
            Check(Trend(AfterV3(3.8, 3.5), 3.5) == -1, "trend of a reweight after v3 (down)");
            var v3Only = MemoPresets.History(new ReweightedDifficulty[0],
                new Dictionary<int, double> { { 1, 2.5 } }, new Dictionary<int, double> { { 1, 3.5 } });
            Check(v3Only.Count == 1 && MemoPresets.Trend(v3Only, "Easy") == 1, "trend of a v3 only change");
        }

        private static void Check(bool ok, string name)
        {
            count++;
            if (!ok) throw new Exception("FAIL: " + name);
        }

        private static void Throws<T>(Action action, string name) where T : Exception
        {
            try { action(); }
            catch (T) { count++; return; }
            throw new Exception("FAIL: " + name);
        }

        private static string Page(string heading, params string[] rows) =>
            $"<h1 id=\"x\" tabindex=\"-1\">{heading} <a href=\"#x\">&ZeroWidthSpace;</a></h1><table tabindex=\"0\"><thead><tr><th>Map Name</th><th>Difficulty</th>" +
            "<th style=\"text-align:center\">Mapper(s)</th><th>Star Rating Change</th></tr></thead><tbody>" +
            string.Join("", rows.Select(r => "<tr>" + string.Join("", r.Split('|').Select(c => $"<td>{c}</td>")) + "</tr>")) + "</tbody></table>";

        // ---- HTML の読み取り

        private static void Parse()
        {
            var index = ScoreSaberReweights.ParseIndex(File.ReadAllText(Path.Combine(Fixtures, "reweights_index.html")));
            Check(index.First().slug == "2022/August-2022", "the index starts with the oldest page: " + index.First().slug);
            Check(index.Select(p => p.slug).Distinct().Count() == index.Count, "no duplicate links");
            Check(index.Any(p => p.slug == "2023/Global-May-2023") && index.Any(p => p.slug == "2024/Global-August-2024"), "global pages");
            Check(index.First().url == "https://wiki.scoresaber.com/ranking/reweights/2022/August-2022.html", index.First().url);
            Throws<FormatException>(() => ScoreSaberReweights.ParseIndex("<html></html>"), "index without links");

            var page = ScoreSaberReweights.ParsePage(File.ReadAllText(Path.Combine(Fixtures, "November-2026.html")));
            Check(page.date == new DateTime(2026, 11, 15) && page.rows.Count == 18, $"fixture {page.date} {page.rows.Count}");
            var first = page.rows[0];
            Check((first.name, first.difficulty, first.mapper, first.old, first.@new) == ("Anomaly", "Expert+", "VoltageO & Bitz", 14.25, 14.2),
                JsonConvert.SerializeObject(first));
            Check(page.rows[1].name == "⨍iиorzᾶ", "Unicode name");

            Throws<FormatException>(() => ScoreSaberReweights.ParsePage("<h1>Monthly Reweight - 1 May 2026</h1>"), "no table");
            Throws<FormatException>(() => ScoreSaberReweights.ParsePage(Page("Monthly Reweight", "A|Easy|B|⭐ 1 → ⭐ 2")), "no date");
            Throws<FormatException>(() => ScoreSaberReweights.ParsePage(Page("Monthly Reweight - 1 May 2026", "A|Easy|⭐ 1 → ⭐ 2")), "three cells");
            Throws<FormatException>(() => ScoreSaberReweights.ParsePage(Page("Monthly Reweight - 1 May 2026")), "no rows");
            Check(ScoreSaberReweights.ParsePage(Page("Global Reweight - 2 August 2024", "<a href=\"x\">A &amp; B</a>|Expert+|C|⭐ 1 → ⭐ 2.5"))
                .rows.Single().name == "A & B", "tags and entities");
            Check(ScoreSaberReweights.DifficultyName("ExpertPlus") == "Expert+" && ScoreSaberReweights.DifficultyName("Expert +") == "Expert+" &&
                ScoreSaberReweights.DifficultyName("Other") == null, "difficulty names");
        }

        // ---- 取得・再開・1 日 1 回

        private sealed class FakeWiki
        {
            internal readonly List<string> Requests = new List<string>();
            internal readonly Dictionary<string, string> Pages = new Dictionary<string, string>();
            internal Action<string> OnRequest;

            internal FakeWiki(params (string slug, string html)[] pages)
            {
                foreach (var (slug, html) in pages) Add(slug, html);
            }

            internal void Add(string slug, string html)
            {
                Pages[Url(slug)] = html;
                Pages[ScoreSaberReweights.IndexUrl] = string.Join("", Pages.Keys.Where(k => k != ScoreSaberReweights.IndexUrl)
                    .Select(k => $"<a href=\"{k.Substring("https://wiki.scoresaber.com".Length)}\">x</a>"));
            }

            internal static string Url(string slug) => $"https://wiki.scoresaber.com/ranking/reweights/{slug}.html";

            internal Task<string> Fetch(string url, CancellationToken cancel)
            {
                Requests.Add(url == ScoreSaberReweights.IndexUrl ? "index" : url.Substring(Url("").Length - 5).Replace(".html", ""));
                OnRequest?.Invoke(Requests.Last());
                cancel.ThrowIfCancellationRequested();
                if (!Pages.TryGetValue(url, out var html)) throw new System.Net.Http.HttpRequestException("404");
                return Task.FromResult(html);
            }

            internal string Take()
            {
                var text = string.Join(" ", Requests);
                Requests.Clear();
                return text;
            }
        }

        private static Task Run(ReweightHistory history, FakeWiki wiki, CancellationToken cancel = default) =>
            history.Update(wiki.Fetch, () => now, TimeSpan.Zero, cancel);

        private static string Stars(ReweightHistory history, string song, string sub, string mapper, DateTime since = default) =>
            string.Join(" ", history.Find(song, sub, mapper, AllDiffs, since).Select(d => d.Name + ":" + string.Join(">", d.Stars())));

        private static async Task Fetching()
        {
            var path = Path.Combine(Work, "fetch", "#scoresaber_reweights.json");
            var wiki = new FakeWiki(
                ("2026/March-2026", Page("Monthly Reweight - 3 March 2026", "Song|Easy|M|⭐ 2 → ⭐ 3")),
                ("2026/January-2026", Page("Monthly Reweight - 1 January 2026", "Song|Easy|M|⭐ 1 → ⭐ 1.5")),
                ("2026/February-2026", Page("Monthly Reweight - 2 February 2026", "Song|Easy|M|⭐ 1.5 → ⭐ 2")));

            // 2 ページ目の途中でゲームが終了（プレイが開始）しても、1 ページ目は残る
            var stop = new CancellationTokenSource();
            wiki.OnRequest = r => { if (r == "2026/February-2026") stop.Cancel(); };
            var cancelled = false;
            try { await Run(new ReweightHistory(path), wiki, stop.Token); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && wiki.Take() == "index 2026/January-2026 2026/February-2026", "stopped in February");
            wiki.OnRequest = null;

            // 再起動後は、一覧を読み直さず、未取得のページだけを読む
            now = now.AddHours(23);
            var history = new ReweightHistory(path);
            history.Load();
            Check(Stars(history, "Song", "", "M") == "Easy:1.00>1.50", "January was kept");
            await Run(history, wiki);
            Check(wiki.Take() == "2026/February-2026 2026/March-2026", "resumed with the missing pages only");
            Check(Stars(history, "Song", "", "M") == "Easy:1.00>1.50>2.00>3.00", "all pages");
            await Run(history, wiki);
            Check(wiki.Take() == "", "nothing within a day");

            // 1 日後は一覧を 1 回だけ読み、新しいページだけを読む
            now = now.AddHours(2);
            wiki.Add("2026/Global-April-2026", Page("Global Reweight - 4 April 2026", "Song|Easy|M|⭐ 3 → ⭐ 4"));
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "index 2026/Global-April-2026", "only the new page after a day");
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "", "once a day after a restart");

            // 一覧の失敗も 1 日 1 回に数え、記録は残る
            now = now.AddDays(2);
            var offline = new FakeWiki();
            history = new ReweightHistory(path);
            await Run(history, offline);
            await Run(new ReweightHistory(path), offline);
            Check(offline.Take() == "index", "a failed index counts as the daily check");
            Check(Stars(history, "Song", "", "M") == "Easy:1.00>1.50>2.00>3.00>4.00", "kept after a failure");

            // 一覧の途中でプレイが始まったときは、確認したことにしない
            now = now.AddDays(2);
            stop = new CancellationTokenSource();
            wiki.OnRequest = r => stop.Cancel();
            try { await Run(new ReweightHistory(path), wiki, stop.Token); } catch (OperationCanceledException) { }
            wiki.OnRequest = null;
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "index index", "an interrupted index is read again");

            // 壊れたページはそこでやめて後回しにし、2 回失敗したら 1 日空ける
            now = now.AddDays(2);
            wiki.Add("2026/May-2026", "<html>maintenance</html>");
            wiki.Add("2026/June-2026", Page("Monthly Reweight - 6 June 2026", "Song|Easy|M|⭐ 4 → ⭐ 5"));
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "index 2026/May-2026", "stops at a broken page");
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "2026/June-2026 2026/May-2026", "the broken page goes last");
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "", "waits a day after two failures");
            wiki.Add("2026/May-2026", Page("Monthly Reweight - 5 May 2026", "Other|Easy|M|⭐ 4 → ⭐ 5"));
            now = now.AddDays(1);
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "index 2026/May-2026", "the broken page is read later");

            // HttpClient のタイムアウト（中断していない TaskCanceledException）は、中断ではなく失敗として扱う
            now = now.AddDays(2);
            wiki.Add("2026/July-2026", Page("Monthly Reweight - 7 July 2026", "Song|Easy|M|⭐ 5 → ⭐ 6"));
            wiki.OnRequest = r => { if (r != "index") throw new TaskCanceledException(); };
            await Run(new ReweightHistory(path), wiki);
            wiki.OnRequest = null;
            await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "index 2026/July-2026 2026/July-2026", "a timeout is a failure and is retried");

            // 保存できないときは、そこで取得をやめる
            var blocked = Path.Combine(Work, "blocked", "#scoresaber_reweights.json");
            Directory.CreateDirectory(blocked + ".tmp");
            history = new ReweightHistory(blocked);
            await Run(history, wiki);
            await Run(history, wiki);
            Check(wiki.Take() == "", "no request when the file cannot be saved");

            // 読めない保存ファイルは退避して読み直す
            File.WriteAllText(path, "{ broken");
            history = new ReweightHistory(path);
            await Run(history, wiki);
            Check(wiki.Take().StartsWith("index 2026/January-2026") && Directory.GetFiles(Path.GetDirectoryName(path), "*.bak").Length == 1, "broken file");

            // ほかのプログラムが開いていて読めないファイルは、上書きも通信もしない
            var saved = File.ReadAllText(path);
            now = now.AddDays(2);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) await Run(new ReweightHistory(path), wiki);
            Check(wiki.Take() == "" && File.ReadAllText(path) == saved, "locked file");
        }

        // ---- 照合

        private static async Task<ReweightHistory> HistoryOf(string name, params (string slug, string html)[] pages)
        {
            var history = new ReweightHistory(Path.Combine(Work, name, "#scoresaber_reweights.json"));
            await Run(history, new FakeWiki(pages));
            return history;
        }

        private static async Task Matching()
        {
            now = now.AddDays(10);
            var history = await HistoryOf("match",
                ("2026/January-2026", Page("Monthly Reweight - 10 January 2026",
                    "Cafe&#769;  Song|Expert+|B, A &amp; C|⭐ 11.48 → ⭐ 12.78", "Cafe&#769;  Song|Easy|A, B &amp; C|⭐ 4.19 → ⭐ 4.99",
                    "Title Sub|Hard|M|⭐ 5 → ⭐ 6", "Both|Hard|M|⭐ 5 → ⭐ 6", "Both Sub|Hard|M|⭐ 7 → ⭐ 8",
                    "Dup|Hard|M|⭐ 5 → ⭐ 6", "Dup|Hard|M|⭐ 7 → ⭐ 8", "Dup|Easy|M|⭐ 1 → ⭐ 2", "Dup|Easy|M|⭐ 1 → ⭐ 2")),
                ("2026/February-2026", Page("Monthly Reweight - 10 February 2026",
                    "CAFÉ song|Expert+|A, B &amp; C|⭐ 12.78 → ⭐ 13.1", "Café Song|Easy|A, B &amp; C|⭐ 5 → ⭐ 5.1")));

            Check(Stars(history, "café SONG", "", "c,a,b") == "Easy:4.19>4.99>5.00>5.10 Expert+:11.48>12.78>13.10", "case, accents, spaces and mapper order");
            Check(Stars(history, "Café", "Song", "A & B & C") == "Easy:4.19>4.99>5.00>5.10 Expert+:11.48>12.78>13.10", "song name with the sub name");
            Check(Stars(history, "Title", "Sub", "M") == "Hard:5.00>6.00" && Stars(history, "Title", "", "M") == "", "the sub name is needed");
            Check(Stars(history, "Café Song", "", "A, B") == "", "different mappers");
            Check(Stars(history, "Café Song 2", "", "A,B,C") == "", "different song");
            Check(Stars(history, "Café Song", "", "") == "", "unknown mapper");
            Check(history.Find("Café Song", "", "A,B,C", new[] { "Hard", "Easy" }).Single().Name == "Easy", "only difficulties in the map");
            Check(Stars(history, "Both", "Sub", "M") == "", "both names have records");
            Check(Stars(history, "Dup", "", "M") == "Easy:1.00>2.00", "two different changes on one day are ambiguous");
            Check(Stars(history, "Café Song", "", "A,B,C", new DateTime(2026, 1, 20)) ==
                "Easy:5.00>5.10 Expert+:12.78>13.10", "changes before this version was uploaded");

            // BeatSaver の応答（形は実際の応答から）と、以前のバージョンのキャッシュ
            var map = JsonConvert.DeserializeObject<BeatSaverMap>("{\"id\":\"1f806\",\"ranked\":true,\"stats\":{\"score\":0.9}," +
                "\"lastPublishedAt\":\"2023-06-06T14:22:09Z\",\"versions\":[{\"hash\":\"9f79ec\",\"state\":\"Published\",\"createdAt\":\"2022-12-24T03:08:35.436Z\"}]}");
            Check(ReweightHistory.TryGetFirstDate(map, "9F79EC", out var since) && since == new DateTime(2022, 12, 23), "ranked, current version (one day of margin)");
            Check(!ReweightHistory.TryGetFirstDate(map, "AAAAAA", out _), "another version");
            map = JsonConvert.DeserializeObject<BeatSaverMap>(JsonConvert.SerializeObject(map));
            Check(map.ranked == true && map.versions.Single().hash == "9f79ec", "kept in the cache");
            map.ranked = false;
            map.DataTimeStamp = new DateTime(2026, 1, 20, 12, 0, 0, DateTimeKind.Utc);
            map = JsonConvert.DeserializeObject<BeatSaverMap>(JsonConvert.SerializeObject(map));
            Check(ReweightHistory.TryGetFirstDate(map, "9F79EC", out since) && Stars(history, "Title", "Sub", "M", since) == "", "not ranked: no earlier records");
            Check(Stars(history, "Café Song", "", "A,B,C", since) == "Easy:5.00>5.10 Expert+:12.78>13.10", "ranked after the BeatSaver data was cached");
            var old = JsonConvert.DeserializeObject<BeatSaverMap>("{\"id\":\"1\",\"stats\":{\"score\":1}}");
            Check(ReweightHistory.TryGetFirstDate(old, "9F79EC", out since) && since == DateTime.MinValue, "old cache entries are unknown");
            Check(!JsonConvert.SerializeObject(old).Contains("ranked") && !JsonConvert.SerializeObject(old).Contains("versions"), "old cache entries stay as they are");
            Check(ReweightHistory.TryGetFirstDate(null, "9F79EC", out since) && since == DateTime.MinValue, "no data is unknown");
        }

        // ---- 挿入文字列

        private static ReweightedDifficulty Diff(string name, params double[] oldNew) => new ReweightedDifficulty
        {
            Name = name,
            Changes = Enumerable.Range(0, oldNew.Length / 2).Select(i => new ReweightChange { Old = oldNew[i * 2], New = oldNew[i * 2 + 1] }).ToList()
        };

        private static async Task RankedPresets()
        {
            int calls = 0;
            var service = new RankedStars((path, token) =>
            {
                calls++;
                if (path.StartsWith("leaderboard/"))
                    return Task.FromResult(JsonConvert.SerializeObject(new[] { 9, 7, 5, 3, 1 }.Select(i =>
                        new { difficulty = i, leaderboardId = i, gameMode = "SoloStandard" })));
                int code = int.Parse(path.Split('/').Last().Split('?')[0]);
                int realm = path.EndsWith("1") ? 1 : 2;
                double stars = code == 5 ? (realm == 1 ? 4.12 : 5) : code == 7 ? 6.78 : 9.13;
                return Task.FromResult(JsonConvert.SerializeObject(new {
                    map = new { hash = code == 1 ? "other" : "HASH" },
                    difficulty = new { difficulty = code, gameMode = "SoloStandard" },
                    realm = new { realmId = code == 3 ? 0 : realm, stars,
                        leaderboardStatus = code == (realm == 1 ? 9 : 7) ? "UNRANKED" : "RANKED" }
                }));
            });
            var rows = await service.Load("hash", "Standard", default);
            Check(rows[0] == "<color=#FF962E>Hard</color> ⭐4.12\n<color=#FF525D>Expert</color> ⭐6.78", "PPv2.9");
            Check(rows[1] == "<color=#FF962E>Hard</color> ⭐5.00\n<color=#BC78FF>Expert+</color> ⭐9.13", "PPv3");
            int before = calls;
            await service.Load("HASH", "Standard", default);
            Check(before == calls, "hash cache");
            Check((await service.Load("HASH", "OneSaber", default)).All(string.IsNullOrEmpty), "mode");
            foreach (bool fail in new[] { true, false })
            foreach (int available in new[] { 0, 1, 2 })
            {
                var single = new RankedStars((path, token) =>
                {
                    if (path.StartsWith("leaderboard/"))
                        return Task.FromResult("[{gameMode:'SoloStandard',difficulty:5,leaderboardId:5}]");
                    int requested = path.EndsWith("1") ? 1 : 2;
                    if (fail && requested != available) throw new IOException();
                    string status = requested == available ? "RANKED" : "UNRANKED";
                    return Task.FromResult("{map:{hash:'H'},difficulty:{gameMode:'SoloStandard',difficulty:5}," +
                        "realm:{realmId:" + requested + ",stars:4,leaderboardStatus:'" + status + "'}}");
                });
                var result = await single.Load("H", "Standard", default);
                for (int i = 0; i < 2; i++) Check((result[i] != "") == (available == i + 1), "isolated failure");
            }
        }

        // ツールチップ用の取得：PPv3 は全難易度、PPv2.9 はリウェイトの記録が無い難易度だけ
        private static async Task HistoryStars()
        {
            var requests = new List<string>();
            var service = new RankedStars((path, token) =>
            {
                requests.Add(path);
                if (path.StartsWith("leaderboard/"))
                    return Task.FromResult("[{gameMode:'SoloStandard',difficulty:3,leaderboardId:3}," +
                        "{gameMode:'SoloStandard',difficulty:5,leaderboardId:5},{gameMode:'SoloStandard',difficulty:7,leaderboardId:7}]");
                int code = int.Parse(path.Split('/').Last().Split('?')[0]);
                int realm = path.EndsWith("1") ? 1 : 2;
                return Task.FromResult("{map:{hash:'H'},difficulty:{gameMode:'SoloStandard',difficulty:" + code + "}," +
                    "realm:{realmId:" + realm + ",stars:" + (code + realm) + ",leaderboardStatus:'" +
                    (code == 7 && realm == 2 ? "UNRANKED" : "RANKED") + "'}}");
            });
            var reweighted = new[] { 5 };
            Check(!service.IsFresh("H", "Standard", true, reweighted), "not fetched yet");
            await service.LoadHistory("H", "Standard", reweighted, default);
            Check(string.Join(" ", requests.Select(r => r.Split('/').Last())) ==
                "H 3?realmId=2 5?realmId=2 7?realmId=2 3?realmId=1", "history requests: " + string.Join(" ", requests));
            var stars = service.Cached("h", "Standard");
            Check(stars.v3.Count == 2 && stars.v3[3] == 5 && stars.v3[5] == 7 && stars.v2.Count == 1 && stars.v2[3] == 4, "history stars");
            Check(service.IsFresh("H", "Standard", true, reweighted) && !service.IsFresh("H", "Standard"), "fresh for history only");
            await service.LoadHistory("H", "Standard", reweighted, default);
            Check(requests.Count == 5, "cached history");
            await service.Load("H", "Standard", default);
            Check(requests.Count == 7 && service.IsFresh("H", "Standard"), "the editor fetches only the missing PPv2.9 stars");

            // 後の取得が失敗しても、先に取得できた★は消さない。同時の取得は同じ難易度を二度読まない
            var down = false;
            int count = 0;
            var flaky = new RankedStars((path, token) =>
            {
                if (down) throw new IOException();
                Interlocked.Increment(ref count);
                if (path.StartsWith("leaderboard/"))
                    return Task.FromResult("[{gameMode:'SoloStandard',difficulty:3,leaderboardId:3}]");
                int realm = path.EndsWith("1") ? 1 : 2;
                return Task.FromResult("{map:{hash:'H'},difficulty:{gameMode:'SoloStandard',difficulty:3}," +
                    "realm:{realmId:" + realm + ",stars:4,leaderboardStatus:'RANKED'}}");
            });
            await Task.WhenAll(flaky.LoadHistory("H", "Standard", new[] { 3 }, default), flaky.LoadHistory("H", "Standard", new[] { 3 }, default));
            Check(count == 2, "concurrent loads do not read twice: " + count);
            down = true;
            await flaky.Load("H", "Standard", default);
            Check(flaky.Cached("H", "Standard").v3.Count == 1, "a later failure keeps the fetched stars");

            var offline = new RankedStars((path, token) => throw new IOException());
            await offline.LoadHistory("H", "Standard", reweighted, default);
            Check(offline.IsFresh("H", "Standard", true, reweighted) && offline.Cached("H", "Standard").v3.Count == 0,
                "a failure is not retried at once");
            Check(offline.HasFailed("h", "Standard") && !service.HasFailed("H", "Standard") && !service.HasFailed("X", "Standard"), "failure state");
        }

        private static void Presets()
        {
            var stars = new Dictionary<int, double> { [1] = 3.46, [3] = 4.43, [9] = 9.21 };
            var old = new Dictionary<int, double> { [3] = 4.32, [5] = 5.09, [7] = 7.35 };
            Check(MemoPresets.Reweights(MemoPresets.History(new[] { Diff("Easy", 4.59, 5.21), Diff("Hard", 7.65, 7.06, 7.05, 7.46) }, old, stars)) ==
                "<color=#35C878>Es</color>⭐4.59(v2.9)→⭐5.21→⭐3.46(v3)\n" +
                "<color=#429AFF>N </color>⭐4.32(v2.9)→⭐4.43(v3)\n" +
                "<color=#FF962E>H </color>⭐7.65(v2.9)→⭐7.06→⭐7.05→⭐7.46",
                "history: v3 at the end, not reweighted shows v2.9 and v3, missing values are not guessed");
            Check(MemoPresets.Reweights(MemoPresets.History(new ReweightedDifficulty[0], null, stars)) == "" &&
                MemoPresets.Reweights(MemoPresets.History(new ReweightedDifficulty[0], old, null)) == "", "no history without both values");
            Check(MemoPresets.Reweights(MemoPresets.History(new[] { Diff("Expert+", 11.48, 12.78) }, null, null)) ==
                "<color=#BC78FF>E+</color>⭐11.48(v2.9)→⭐12.78", "PPv3 not available");
            Tooltip();
            Check(MemoPresets.Ranked(new Dictionary<int,double>()) == "", "unknown difficulties");
            Check(MemoPresets.OnNewLine("a", "x") == "\na" && MemoPresets.OnNewLine("a", "x\n") == "a" && MemoPresets.OnNewLine("a", "x<BR>") == "a" &&
                MemoPresets.OnNewLine("a", "") == "a" && MemoPresets.OnNewLine("", "x") == "", "a block starts on its own line");
        }

        // ---- ツールチップ

        private static ReweightedDifficulty Dated(string name, params (string date, double old, double @new)[] changes) => new ReweightedDifficulty
        {
            Name = name,
            Changes = changes.Select(c => new ReweightChange { Date = DateTime.Parse(c.date), Old = c.old, New = c.@new }).ToList()
        };

        private static void Tooltip()
        {
            List<MemoPresets.HistoryRow> Rows(IDictionary<int, double> v3, params ReweightedDifficulty[] difficulties) =>
                MemoPresets.History(difficulties, null, v3);
            var saved = Diff("Hard", 7.20, 8.09);
            var v3Stars = new Dictionary<int, double> { [5] = 7.5 };
            var memo = MemoPresets.Reweights(Rows(v3Stars, saved));
            Check(MemoPresets.WithReweights(memo, Rows(v3Stars, saved)) == memo, "tooltip: skip inserted history");
            var legacy = "<color=#FF962E>Hard</color>⭐7.20→⭐8.09";
            var unspaced = memo.Replace("H </color>", "H</color>");
            Check(unspaced != memo && MemoPresets.WithReweights(unspaced, Rows(v3Stars, saved)) == unspaced,
                "tooltip: skip history inserted without the space after N / H");
            Check(MemoPresets.WithReweights("memo", MemoPresets.History(new[] { Diff("Easy", 2.95, 3.65) },
                    new Dictionary<int, double> { [5] = 4.13 }, new Dictionary<int, double> { [1] = 1.76, [5] = 2.84 })) ==
                "memo\n<align=left>[Reweight history]\n<color=#35C878>Es</color>⭐2.95(v2.9)→⭐3.65→⭐1.76(v3)\n" +
                "<color=#FF962E>H </color>⭐4.13(v2.9)→⭐2.84(v3)", "tooltip: mixed difficulties are all listed");
            Check(MemoPresets.WithReweights("memo", MemoPresets.History(new ReweightedDifficulty[0],
                    new Dictionary<int, double> { [5] = 4.13 }, new Dictionary<int, double> { [5] = 2.84 })) ==
                "memo\n<align=left>[Reweight history]\n<color=#FF962E>H </color>⭐4.13(v2.9)→⭐2.84(v3)", "tooltip: listed without any PPv2.9 reweight");
            Check(MemoPresets.WithReweights(legacy, Rows(null, saved)) == legacy, "tooltip: skip history inserted in the old form");
            Check(MemoPresets.WithReweights(legacy, Rows(v3Stars, saved)).Contains("7.50(v3)"), "tooltip: the old form lacks v3");
            Check(MemoPresets.WithReweights(memo, Rows(v3Stars, Diff("Hard", 7.20, 8.09, 8.09, 8.21))).Contains("8.21"),
                "tooltip: show newer history");

            Check(MemoPresets.WithReweights("memo", Rows(null)) == "memo", "tooltip: no records, nothing added");
            Check(MemoPresets.WithReweights("memo", Rows(v3Stars, saved)) ==
                "memo\n<align=left>[Reweight history]\n<color=#FF962E>H </color>⭐7.20(v2.9)→⭐8.09→⭐7.50(v3)", "tooltip: short row");
            Check(MemoPresets.WithReweights("memo", Rows(v3Stars, Diff("Hard", 7.65, 7.06, 7.05, 7.46))) ==
                "memo\n<align=left>[Reweight history]\n<nobr><color=#FF962E>H </color>⭐7.65(v2.9)→</nobr> <nobr>⭐7.06→</nobr> " +
                "<nobr>⭐7.05→</nobr> <nobr>⭐7.46→</nobr> <nobr>⭐7.50(v3)</nobr>", "tooltip: a long row wraps after an arrow");

            var two = Rows(v3Stars, saved, Diff("Expert+", 7.65, 7.06, 7.05, 7.46));
            var shortRow = "<color=#FF962E>H </color>⭐7.20(v2.9)→⭐8.09→⭐7.50(v3)";
            var plain = MemoPresets.WithReweights("<b>memo</b>", two);
            Check(MemoPresets.WithReweights("<b>memo</b>", two, "Hard") == plain.Replace(shortRow, "<b>" + shortRow + "</b>"),
                "tooltip: only the selected row is bold");
            var lastRow = plain.Substring(plain.LastIndexOf('\n') + 1);
            Check(MemoPresets.WithReweights("<b>memo</b>", two, "Expert+") == plain.Replace(lastRow, "<b>" + lastRow + "</b>"),
                "tooltip: a long selected row is bold as a whole");
            Check(MemoPresets.WithReweights("<b>memo</b>", two, "Easy") == plain, "tooltip: nothing bold without a row");
        }

        // ---- 実データ（任意）：引数 1 = 保存済みの wiki の HTML のフォルダ、引数 2 = MyBeatSaberStats の履歴（検証用）

        private static async Task RealData(string pages, string expected)
        {
            now = now.AddDays(10);
            var history = new ReweightHistory(Path.Combine(Work, "real", "#scoresaber_reweights.json"));
            var started = DateTime.Now;
            await history.Update((url, _) => Task.FromResult(File.ReadAllText(Path.Combine(pages, url == ScoreSaberReweights.IndexUrl
                ? "index.html" : url.Substring("https://wiki.scoresaber.com/ranking/reweights/".Length).Replace('/', '_')))), () => now, TimeSpan.Zero, default);
            var file = Path.Combine(Work, "real", "#scoresaber_reweights.json");
            Console.WriteLine($"real data: {(DateTime.Now - started).TotalSeconds:F1} s, {new FileInfo(file).Length / 1024} KB");
            var saved = (JObject)JObject.Parse(File.ReadAllText(file))["pages"];
            Console.WriteLine($"real data: {saved.Count} pages, {saved.Properties().Sum(p => p.Value["rows"].Count())} rows");
            if (expected == null) return;

            var stats = JObject.Parse(File.ReadAllText(Path.Combine(expected, "cache", "scoresaber_reweight_history.json")));
            foreach (var page in ((JObject)stats["pages"]).Properties())
            {
                var mine = saved[page.Name]["rows"].Select(r => $"{r["name"]}|{r["difficulty"]}|{r["mapper"]}|{(double)r["old"]}|{(double)r["new"]}");
                Check(mine.SequenceEqual(page.Value["rows"].Select(r => $"{r[0]}|{r[1]}|{r[2]}|{(double)r[3]}|{(double)r[4]}")) &&
                    ((DateTime)saved[page.Name]["date"]).ToString("yyyy-MM-dd") == ((JValue)page.Value["date"]).ToString(System.Globalization.CultureInfo.InvariantCulture), "same rows as Stats: " + page.Name);
            }
            // SS のランク譜面の曲名・副題・作者で引いた結果を、Stats の照合結果と比べる
            int same = 0, different = 0;
            var maps = JObject.Parse(File.ReadAllText(Path.Combine(expected, "scoresaber_ranked_maps.json")))["leaderboards"].Children<JProperty>()
                .Select(p => p.Value).Where(l => (string)l["difficulty"]["gameMode"] == "SoloStandard").GroupBy(l => ((string)l["songHash"]).ToUpperInvariant());
            foreach (var map in maps)
            {
                var l = map.First();
                var diffs = map.Select(x => new Dictionary<int, string> { [1] = "Easy", [3] = "Normal", [5] = "Hard", [7] = "Expert", [9] = "ExpertPlus" }[(int)x["difficulty"]["difficulty"]]);
                var mine = string.Join(" ", history.Find((string)l["songName"], (string)l["songSubName"], (string)l["levelAuthorName"], diffs)
                    .Select(d => d.Name + ":" + string.Join(",", d.Changes.Select(c => $"{c.Old}>{c.New}"))));
                var theirs = string.Join(" ", ScoreSaberReweights.Difficulties.Select(d => (d, rows: stats["charts"][map.Key]?["Standard"]?[d])).Where(x => x.rows != null)
                    .Select(x => x.d + ":" + string.Join(",", x.rows.Select(r => $"{(double)r[1]}>{(double)r[2]}"))));
                if (mine == theirs) { if (mine != "") same++; continue; }
                different++;
                Console.WriteLine($"  differs: {l["songName"]} / {l["songSubName"]} / {l["levelAuthorName"]} ranked {l["rankedDate"]}\n    MapMemo: {mine}\n    Stats:   {theirs}");
            }
            Console.WriteLine($"real data: {same} maps match Stats, {different} differ");
        }
    }
}
