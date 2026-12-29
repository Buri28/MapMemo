using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MapMemo.Utilities;
using Newtonsoft.Json.Linq;

namespace MapMemo.Domain
{
    internal sealed class RankedStars
    {
        // ツールチップと編集画面で同じキャッシュを使い、同じ譜面を二度取得しない
        internal static readonly RankedStars Shared = new RankedStars();
        private static readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private sealed class Entry
        {
            internal DateTime Until;
            internal Dictionary<int, long> Ids;
            // realm 1（PPv2.9）・2（PPv3）の、難易度の番号 → ランク★
            internal readonly Dictionary<int, double>[] Ratings = { new Dictionary<int, double>(), new Dictionary<int, double>() };
            internal readonly HashSet<int>[] Done = { new HashSet<int>(), new HashSet<int>() };
            internal bool Failed;
            // 同じ譜面の取得は 1 つずつ行い、後の取得は足りない分だけを読む
            internal readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        }

        // 取得に失敗した後、取り直すまでの秒数
        internal const int FailureSeconds = 30;

        private readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
        private readonly Func<string, CancellationToken, Task<string>> fetch;

        internal RankedStars(Func<string, CancellationToken, Task<string>> fetch = null)
        {
            this.fetch = fetch ?? Download;
        }

        private static async Task<string> Download(string path, CancellationToken token)
        {
            using (var response = await Client.GetAsync("https://scoresaber.com/api/" + path, token))
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return "";
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        private static string Key(string hash, string mode) => hash.ToUpperInvariant() + ":" + mode;

        /// <summary>
        /// 期限内で、必要な分がそろっていれば true。
        /// historyOnly は PPv3 と、reweighted に無い難易度の PPv2.9 だけを必要とする。
        /// </summary>
        internal bool IsFresh(string hash, string mode, bool historyOnly = false, ICollection<int> reweighted = null)
        {
            lock (cache)
            {
                if (!cache.TryGetValue(Key(hash, mode), out var hit) || hit.Until <= DateTime.UtcNow) return false;
                if (hit.Failed) return true; // 失敗した直後は取り直さない
                return hit.Ids != null && Missing(hit, 2, historyOnly, reweighted).Count == 0
                    && Missing(hit, 1, historyOnly, reweighted).Count == 0;
            }
        }

        /// <summary>直前の取得に失敗し、30 秒たつまで取り直さない状態なら true。</summary>
        internal bool HasFailed(string hash, string mode)
        {
            lock (cache) return cache.TryGetValue(Key(hash, mode), out var hit) && hit.Failed;
        }

        /// <summary>取得済みの現在の★（PPv2.9, PPv3）。期限切れでも返し、通信しない。</summary>
        internal (Dictionary<int, double> v2, Dictionary<int, double> v3) Cached(string hash, string mode)
        {
            lock (cache)
                return cache.TryGetValue(Key(hash, mode), out var hit)
                    ? (new Dictionary<int, double>(hit.Ratings[0]), new Dictionary<int, double>(hit.Ratings[1]))
                    : (new Dictionary<int, double>(), new Dictionary<int, double>());
        }

        private static List<int> Missing(Entry entry, int realm, bool historyOnly, ICollection<int> reweighted) =>
            entry.Ids.Keys.Where(code => !entry.Done[realm - 1].Contains(code) && (realm == 2 || !historyOnly ||
                    // PPv2.9 の★は、PPv3 でランクされていてリウェイトの記録が無い難易度にだけ使う
                    entry.Ratings[1].ContainsKey(code) && reweighted?.Contains(code) != true))
                .ToList();

        internal async Task<string[]> Load(string hash, string mode, CancellationToken token)
        {
            var entry = await Fetch(hash, mode, false, null, token);
            lock (cache)
                return new[] { MemoPresets.Ranked(entry.Ratings[0]), MemoPresets.Ranked(entry.Ratings[1]) };
        }

        /// <summary>リウェイト履歴に使う★だけを取得します（結果は Cached で読みます）。</summary>
        internal Task LoadHistory(string hash, string mode, ICollection<int> reweighted, CancellationToken token) =>
            Fetch(hash, mode, true, reweighted, token);

        private async Task<Entry> Fetch(string hash, string mode, bool historyOnly, ICollection<int> reweighted,
            CancellationToken token)
        {
            var key = Key(hash, mode);
            Entry entry;
            lock (cache)
            {
                if (!cache.TryGetValue(key, out entry) || entry.Until <= DateTime.UtcNow)
                {
                    // 期限切れの値は、取り直すまで表示に使えるように引き継ぐ
                    var next = new Entry { Until = DateTime.UtcNow.AddSeconds(900) };
                    if (entry != null)
                        for (int i = 0; i < 2; i++)
                            foreach (var pair in entry.Ratings[i]) next.Ratings[i][pair.Key] = pair.Value;
                    if (cache.Count >= 128) cache.Clear();
                    cache[key] = entry = next;
                }
            }

            await entry.Gate.WaitAsync(token);
            try
            {
                lock (cache)
                    if (entry.Failed || entry.Ids != null && Missing(entry, 2, historyOnly, reweighted).Count == 0
                        && Missing(entry, 1, historyOnly, reweighted).Count == 0) return entry;
                await ReadMissing(entry, hash, mode, historyOnly, reweighted, token);
                return entry;
            }
            finally { entry.Gate.Release(); }
        }

        private async Task ReadMissing(Entry entry, string hash, string mode, bool historyOnly,
            ICollection<int> reweighted, CancellationToken token)
        {
            bool failed = false;
            try
            {
                await Task.Delay(350, token);
                if (entry.Ids == null)
                {
                    // Only use the legacy API to discover IDs. Its stars are not realm-specific.
                    var json = await fetch("leaderboard/get-difficulties/" + hash, token);
                    var ids = (json == "" ? new JArray() : JArray.Parse(json)).OfType<JObject>()
                        .Where(d => (string)d["gameMode"] == "Solo" + mode)
                        .GroupBy(d => (int)d["difficulty"])
                        .Where(g => g.Key >= 1 && g.Key <= 9 && g.Key % 2 == 1)
                        .ToDictionary(g => g.Key, g => (long)g.First()["leaderboardId"]);
                    lock (cache) entry.Ids = ids;
                }

                // PPv3 を先に読む（PPv2.9 が要る難易度は、PPv3 の結果で決まる）
                foreach (int realm in new[] { 2, 1 })
                {
                    List<int> codes;
                    lock (cache) codes = Missing(entry, realm, historyOnly, reweighted);
                    var ratings = new Dictionary<int, double>();
                    try
                    {
                        foreach (var code in codes)
                        {
                            token.ThrowIfCancellationRequested();
                            var body = await fetch($"v2/leaderboards/{entry.Ids[code]}?realmId={realm}", token);
                            if (body == "") continue;
                            var board = JObject.Parse(body);
                            var info = board["realm"] as JObject;
                            var diff = board["difficulty"] as JObject;
                            if (!string.Equals((string)board["map"]?["hash"], hash, StringComparison.OrdinalIgnoreCase)
                                || (string)diff?["gameMode"] != "Solo" + mode || (int?)diff?["difficulty"] != code
                                || (int?)info?["realmId"] != realm || (string)info["leaderboardStatus"] != "RANKED") continue;
                            var stars = info["stars"];
                            if (stars?.Type == JTokenType.Float || stars?.Type == JTokenType.Integer)
                                ratings[code] = (double)stars;
                        }
                        lock (cache)
                            foreach (var code in codes)
                            {
                                entry.Done[realm - 1].Add(code);
                                if (ratings.TryGetValue(code, out var stars)) entry.Ratings[realm - 1][code] = stars;
                                else entry.Ratings[realm - 1].Remove(code);
                            }
                    }
                    // 読めなかった分は書き換えない（先に取得できた値・期限切れの値は残す）
                    catch (Exception) when (!token.IsCancellationRequested) { failed = true; }
                }
            }
            catch (Exception) when (!token.IsCancellationRequested) { failed = true; }
            token.ThrowIfCancellationRequested();
            if (failed)
                lock (cache)
                {
                    entry.Failed = true;
                    entry.Until = DateTime.UtcNow.AddSeconds(FailureSeconds);
                }
        }
    }
}
