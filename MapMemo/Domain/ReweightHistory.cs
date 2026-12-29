using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mapmemo.Models;
using MapMemo.Utilities;
using Newtonsoft.Json;

namespace MapMemo.Domain
{
    /// <summary>
    /// ScoreSaber のリウェイトの記録の保存・取得・検索を行います。
    /// 1 ページごとに保存するため、途中で終了しても次回は未取得のページから続けられます。
    /// 検索は読み込み済みの記録だけを使い、通信しません。
    /// </summary>
    internal sealed class ReweightHistory
    {
        internal static readonly TimeSpan IndexInterval = TimeSpan.FromHours(24);
        internal static readonly TimeSpan PageDelay = TimeSpan.FromSeconds(2);

        /// <summary>保存ファイルの中身。</summary>
        private sealed class Data
        {
            public DateTime? index_checked_at { get; set; }
            public List<ReweightPageLink> index { get; set; } = new List<ReweightPageLink>();
            public Dictionary<string, ReweightPage> pages { get; set; } = new Dictionary<string, ReweightPage>();
            public Dictionary<string, Failure> failed { get; set; } = new Dictionary<string, Failure>();
        }

        private sealed class Failure
        {
            public DateTime at { get; set; }
            public int count { get; set; }
        }

        private struct Entry
        {
            internal string Mapper;
            internal ReweightChange Change;
        }

        // メモのファイル名は「hash(曲名 - 作者).json」のため、# で始まる名前はメモとして読み込まれない
        private readonly string path;
        private Data data;
        private bool disabled;
        private volatile int version;

        /// <summary>検索できる記録が増えるたびに変わる番号（画面を更新するかの判定に使う）。</summary>
        internal int Version => version;

        // (難易度, 正規化した曲名) → 行。取得中のスレッドと画面の両方から使うため lock で守る
        private readonly Dictionary<(string difficulty, string name), List<Entry>> entries =
            new Dictionary<(string, string), List<Entry>>();

        internal ReweightHistory(string path) => this.path = path;

        /// <summary>
        /// 保存済みの記録を読み込みます。読み込み済みなら何もしません。
        /// </summary>
        internal void Load()
        {
            if (data != null) return;
            var loaded = new Data();
            if (File.Exists(path))
            {
                try
                {
                    loaded = JsonConvert.DeserializeObject<Data>(File.ReadAllText(path))
                        ?? throw new JsonSerializationException("The reweight file does not contain an object.");
                    loaded.index = (loaded.index ?? new List<ReweightPageLink>())
                        .Where(p => !string.IsNullOrEmpty(p?.slug) && !string.IsNullOrEmpty(p.url)).ToList();
                    // 中身の無いページは捨てて、次回に読み直す
                    loaded.pages = (loaded.pages ?? new Dictionary<string, ReweightPage>())
                        .Where(p => p.Value?.rows != null && p.Value.rows.Count > 0 && p.Value.rows.All(r => r != null))
                        .ToDictionary(p => p.Key, p => p.Value);
                    loaded.failed = (loaded.failed ?? new Dictionary<string, Failure>())
                        .Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value);
                }
                catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is InvalidCastException)
                {
                    Log($"The file is broken: {ex.Message}");
                    loaded = new Data();
                    // 退避できなかったファイルは上書きしない
                    if (SafeFile.MoveAsideCorrupted(path) == null) disabled = true;
                }
                catch (Exception ex)
                {
                    Log($"The file could not be read: {ex.Message}");
                    loaded = new Data();
                    disabled = true;
                }
            }
            foreach (var page in loaded.pages.Values) AddEntries(page);
            data = loaded;
        }

        /// <summary>
        /// 一覧を確認し（1 日 1 回まで）、未取得のページを古い順に 1 ページずつ読みます。
        /// ページを読めなかったときは、そこでやめて次回に続きから読みます。
        /// cancel（プレイの開始・ゲームの終了）で中断したときは OperationCanceledException になります。
        /// </summary>
        internal async Task Update(Func<string, CancellationToken, Task<string>> fetch, Func<DateTime> utcNow,
            TimeSpan pageDelay, CancellationToken cancel)
        {
            Load();
            if (disabled) return;

            if (!IsRecent(data.index_checked_at, utcNow()))
            {
                // 途中で終了しても 1 日 1 回を守れるよう、読む前に日時を残す
                var before = data.index_checked_at;
                data.index_checked_at = utcNow();
                if (!Save()) return;
                try
                {
                    var html = await fetch(ScoreSaberReweights.IndexUrl, cancel).ConfigureAwait(false);
                    cancel.ThrowIfCancellationRequested();
                    data.index = ScoreSaberReweights.ParseIndex(html);
                    if (!Save()) return;
                }
                catch (Exception) when (cancel.IsCancellationRequested)
                {
                    // プレイの開始で中断した分は、確認したことにしない
                    data.index_checked_at = before;
                    Save();
                    throw new OperationCanceledException(cancel);
                }
                catch (Exception ex)
                {
                    Log($"The index could not be read: {ex.Message}");
                }
            }

            foreach (var page in MissingPages(utcNow()))
            {
                await Task.Delay(pageDelay, cancel).ConfigureAwait(false);
                try
                {
                    var html = await fetch(page.url, cancel).ConfigureAwait(false);
                    cancel.ThrowIfCancellationRequested();
                    var parsed = ScoreSaberReweights.ParsePage(html);
                    data.pages[page.slug] = parsed;
                    data.failed.Remove(page.slug);
                    AddEntries(parsed);
                }
                catch (Exception) when (cancel.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancel);
                }
                catch (Exception ex)
                {
                    Log($"{page.slug} could not be read: {ex.Message}");
                    data.failed.TryGetValue(page.slug, out var failure);
                    data.failed[page.slug] = new Failure { at = utcNow(), count = (failure?.count ?? 0) + 1 };
                    Save();
                    return;
                }
                if (!Save()) return;
            }
        }

        /// <summary>
        /// まだ読んでいないページ。前に失敗したページは最後に回し、2 回以上失敗したページは 1 日空けます。
        /// </summary>
        private List<ReweightPageLink> MissingPages(DateTime now)
        {
            return data.index
                .Where(p => !data.pages.ContainsKey(p.slug) &&
                    !(data.failed.TryGetValue(p.slug, out var f) && f.count >= 2 && IsRecent(f.at, now)))
                .OrderBy(p => data.failed.ContainsKey(p.slug)).ToList();
        }

        private static bool IsRecent(DateTime? at, DateTime now) =>
            at != null && now >= at.Value && now - at.Value < IndexInterval;

        // 保存できなければ、同じページを読み続けないよう、この起動中の取得をやめる
        private bool Save()
        {
            try
            {
                SafeFile.WriteAllText(path, JsonConvert.SerializeObject(data));
                return true;
            }
            catch (Exception ex)
            {
                Log($"The file could not be saved: {ex.Message}");
                disabled = true;
                return false;
            }
        }

        private void AddEntries(ReweightPage page)
        {
            var added = new List<((string, string) key, Entry entry)>();
            foreach (var row in page.rows)
            {
                var difficulty = ScoreSaberReweights.DifficultyName(row.difficulty);
                var name = ScoreSaberReweights.Normalize(row.name);
                var mapper = ScoreSaberReweights.MapperKey(row.mapper);
                if (difficulty == null || name.Length == 0 || mapper.Length == 0) continue;
                added.Add(((difficulty, name), new Entry
                {
                    Mapper = mapper,
                    Change = new ReweightChange { Date = page.date, Old = row.old, New = row.@new }
                }));
            }
            lock (entries)
            {
                foreach (var (key, entry) in added)
                {
                    if (!entries.TryGetValue(key, out var list)) entries[key] = list = new List<Entry>();
                    list.Add(entry);
                }
                version++;
            }
        }

        /// <summary>
        /// 曲名（または「曲名 副題」）・難易度・譜面作者がすべて一致する記録を、Easy → Expert+ の順に返します。
        /// 1 つに決まらない難易度は返しません。
        /// <paramref name="since"/> より前の日付の記録は除きます。
        /// </summary>
        internal List<ReweightedDifficulty> Find(string songName, string songSubName, string mappers,
            IEnumerable<string> difficulties, DateTime since = default)
        {
            var result = new List<ReweightedDifficulty>();
            var mapper = ScoreSaberReweights.MapperKey(mappers);
            var name = ScoreSaberReweights.Normalize(songName);
            if (name.Length == 0 || mapper.Length == 0) return result;
            var names = new[] { name, ScoreSaberReweights.Normalize(songName + " " + songSubName) }.Distinct().ToArray();
            var available = new HashSet<string>(difficulties.Select(ScoreSaberReweights.DifficultyName));

            lock (entries)
            {
                foreach (var difficulty in ScoreSaberReweights.Difficulties.Where(available.Contains))
                {
                    var found = names.Select(n => !entries.TryGetValue((difficulty, n), out var list)
                            ? new List<ReweightChange>()
                            : list.Where(e => e.Mapper == mapper && e.Change.Date >= since)
                                .Select(e => e.Change).Distinct().OrderBy(c => c.Date).ToList())
                        .Where(changes => changes.Count > 0).ToList();
                    // 「曲名」と「曲名 副題」の両方に記録がある、または同じ日に違う変更がある場合は、どの譜面の記録か決められない
                    if (found.Count != 1 || found[0].Select(c => c.Date).Distinct().Count() != found[0].Count) continue;
                    result.Add(new ReweightedDifficulty { Name = difficulty, Changes = found[0] });
                }
            }
            return result;
        }

        /// <summary>
        /// BeatSaver の情報から、選択中の譜面の記録になり得る最初の日付を求めます。
        /// 公開中のバージョンではない譜面では false を返します（どの記録も使えません）。
        /// 情報が無い、または以前のバージョンで保存したキャッシュのため判断できないときは、日付を制限しません。
        /// </summary>
        internal static bool TryGetFirstDate(BeatSaverMap map, string hash, out DateTime since)
        {
            since = DateTime.MinValue;
            if (map == null) return true;
            if (hash != null && map.versions != null && map.versions.Count > 0)
            {
                var version = map.versions.FirstOrDefault(v => hash.Equals(v?.hash, StringComparison.OrdinalIgnoreCase));
                if (version == null) return false;
                // このバージョンのアップロードより前の記録は、古いバージョンのもの。
                // 見出しの日付はタイムゾーンが分からないため、1 日の余裕を持って比べる
                if (version.createdAt != null) since = version.createdAt.Value.ToUniversalTime().Date.AddDays(-1);
            }
            if (map.ranked == false)
            {
                // 取得した時点で未ランクなら、それまでの記録は別の譜面のもの。キャッシュには期限が無いため、
                // あとでランク譜面になった場合に備えて、取得より後の記録は残す
                var unranked = map.DataTimeStamp.ToUniversalTime().Date.AddDays(2);
                if (unranked > since) since = unranked;
            }
            return true;
        }

        private static void Log(string message)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Debug("ReweightHistory: " + message);
        }
    }
}
