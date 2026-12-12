using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mapmemo.Models;
using Mapmemo.Networking;
using MapMemo.Utilities;
using Newtonsoft.Json;
using UnityEngine;

namespace MapMemo.Domain
{
    public class BeatSaverManager : MonoBehaviour
    {
        public static BeatSaverManager Instance { get; private set; }

        private readonly string _cachePath = Path.Combine(
            BeatSaberUtils.GetBeatSaberUserDataPath("MapMemo"),
            "#beatsaver_cache.json");
        private Dictionary<string, BeatSaverMap> _cache = null;
        private readonly Dictionary<string, List<(Action<BeatSaverMap> Success, Action<string> Error)>> pendingRequests =
            new Dictionary<string, List<(Action<BeatSaverMap>, Action<string>)>>();

        private void Awake()
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("BsrManager Awake");
            if (Instance != null)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(this.gameObject);
        }
        /// <summary>
        /// キャッシュファイルを読み込みます。
        /// 壊れたファイルは .bak に退避し（次の保存で全件消えないように）、中身の無い項目（id・stats が null）は捨てます。
        /// </summary>
        public void LoadCache()
        {
            // 保存を待っている項目があれば、読み直す前に書いておく（メニューを作り直したときに消えないように）
            if (_saveScheduled) WriteCache();
            _cache = new Dictionary<string, BeatSaverMap>();
            _saveDisabled = false;
            if (File.Exists(_cachePath))
            {
                try
                {
                    string json = File.ReadAllText(_cachePath);
                    var loaded = JsonConvert.DeserializeObject<Dictionary<string, BeatSaverMap>>(json);
                    if (loaded == null && !string.IsNullOrWhiteSpace(json))
                        throw new JsonSerializationException("The cache file does not contain an object.");
                    var dropped = 0;
                    if (loaded != null)
                    {
                        foreach (var pair in loaded)
                        {
                            if (IsUsable(pair.Value)) _cache[pair.Key] = pair.Value;
                            else dropped++;
                        }
                    }
                    if (dropped > 0)
                    {
                        if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaverManager: Dropped {dropped} cache entries without map data.");
                        WriteCache();
                    }
                }
                catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is InvalidCastException)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaverManager: Cache file is broken: {ex.Message}");
                    SafeFile.MoveAsideCorrupted(_cachePath);
                }
                catch (Exception ex)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaverManager: Cache file could not be read: {ex.Message}");
                    // 読めなかったファイルを空のキャッシュで上書きしないよう、この起動中は保存しない
                    _saveDisabled = true;
                }
            }
            Plugin.Log?.Info($"BeatSaverManager: Loaded cache with {_cache.Count} entries.");
        }

        /// <summary>
        /// 画面に出せる中身（id と stats）があるかを返します。
        /// </summary>
        internal static bool IsUsable(BeatSaverMap map)
        {
            return map != null && !string.IsNullOrEmpty(map.id) && map.stats != null;
        }

        private bool _saveDisabled;
        private bool _saveScheduled;

        /// <summary>
        /// キャッシュの保存を予約します。続けて何件も届いたときに、そのたびにファイル全体を書き直さないよう、少し待ってまとめて書きます。
        /// </summary>
        private void SaveCache()
        {
            if (_saveScheduled) return;
            _saveScheduled = true;
            StartCoroutine(SaveCacheLater());
        }

        private IEnumerator SaveCacheLater()
        {
            yield return new WaitForSecondsRealtime(1f);
            if (!_saveScheduled) yield break;
            WriteCache();
        }

        private void WriteCache()
        {
            _saveScheduled = false;
            if (_saveDisabled || _cache == null) return;
            try
            {
                string json = JsonConvert.SerializeObject(_cache, Formatting.Indented);
                SafeFile.WriteAllText(_cachePath, json);
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaverManager: Failed to save cache: {ex.Message}");
            }
        }

        private void OnApplicationQuit()
        {
            // 予約中の保存があれば、終了前に書いておく
            if (_saveScheduled) WriteCache();
        }

        private void OnDestroy()
        {
            if (Instance == this && _saveScheduled) WriteCache();
        }

        public BeatSaverMap TryGetCache(string hash)
        {
            if (_cache == null || string.IsNullOrEmpty(hash)) return null;
            if (_cache.TryGetValue(hash, out BeatSaverMap map) && IsUsable(map))
            {
                return map;
            }
            else
            {
                return null;
            }
        }

        // 失敗した hash をしばらく覚えておく（Auto で曲を選ぶたびに、同じ 404 やオフラインの問い合わせを繰り返さないため）
        private static readonly TimeSpan FailureRetryInterval = TimeSpan.FromMinutes(10);
        private readonly Dictionary<string, (DateTime At, string Error)> recentFailures =
            new Dictionary<string, (DateTime, string)>();

        /// <summary>
        /// BeatSaver から譜面の情報を取得します。
        /// <paramref name="force"/> が true（GET LATEST など、ユーザーが明示的に押したとき）は、直前の失敗を覚えていても問い合わせます。
        /// </summary>
        public void TryRequestAsync(string hash, Action<BeatSaverMap> onSuccess, Action<string> onError, bool force = false)
        {
            if (string.IsNullOrEmpty(hash))
            {
                onError?.Invoke("Invalid levelHash format.");
                return;
            }
            // BeatSaver に無い曲（OST・hash の形でない LevelId）は問い合わせない
            if (BeatSaberUtils.GetBeatSaverHash(hash) == null)
            {
                onError?.Invoke("Not a BeatSaver map.");
                return;
            }
            if (!force && recentFailures.TryGetValue(hash, out var failure) &&
                DateTime.UtcNow - failure.At < FailureRetryInterval)
            {
                onError?.Invoke(failure.Error);
                return;
            }

            if (pendingRequests.TryGetValue(hash, out var requests))
            {
                requests.Add((onSuccess, onError));
                return;
            }

            requests = new List<(Action<BeatSaverMap>, Action<string>)> { (onSuccess, onError) };
            pendingRequests.Add(hash, requests);
            StartCoroutine(RunRequest(hash));
        }

        /// <summary>
        /// BeatSaver への問い合わせを行い、成功・失敗・例外のどの場合でも待っている呼び出し元へ必ず結果を返します。
        /// 返さないと、その hash は「通信中」のまま残り、二度と取得されなくなるためです。
        /// </summary>
        private IEnumerator RunRequest(string hash)
        {
            var completed = false;
            // 問い合わせには先頭 40 文字の hash だけを使う（キャッシュのキーは従来どおり LevelId の hash 部分）
            var request = BeatSaverClient.Instance.GetMapInfoFromLevelHash(BeatSaberUtils.GetBeatSaverHash(hash), (result, url) =>
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"BeatSaverManager: Fetched map info from {url} for hash {hash}");
                completed = true;
                try
                {
                    // 結果に取得日時(DataTimeStamp)をセット
                    result.DataTimeStamp = DateTime.Now;
                    Store(hash, result);
                }
                catch (Exception ex)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaverManager: Could not store map info: {ex}");
                    CompleteRequest(hash, null, "Could not store BeatSaver map data.");
                    return;
                }
                CompleteRequest(hash, result, null);
            }, error =>
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug("BeatSaver API error: " + error);
                completed = true;
                CompleteRequest(hash, null, error);
            });

            while (true)
            {
                object current;
                try
                {
                    if (!request.MoveNext()) break;
                    current = request.Current;
                }
                catch (Exception ex)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaverManager: Request failed: {ex}");
                    break;
                }
                yield return current;
            }

            if (!completed)
                CompleteRequest(hash, null, "BeatSaver request ended without a result.");
        }

        private void CompleteRequest(string hash, BeatSaverMap map, string error)
        {
            if (!pendingRequests.TryGetValue(hash, out var requests)) return;
            pendingRequests.Remove(hash);
            if (map != null) recentFailures.Remove(hash);
            else recentFailures[hash] = (DateTime.UtcNow, error);
            foreach (var request in requests)
            {
                try
                {
                    if (map != null)
                        request.Success?.Invoke(map);
                    else
                        request.Error?.Invoke(error);
                }
                catch (Exception ex)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaver callback failed: {ex}");
                }
            }
        }

        /// <summary>
        /// キャッシュにマップ情報を保存します。
        /// </summary>
        /// <param name="hash"></param>
        /// <param name="map"></param>
        public void Store(string hash, BeatSaverMap map)
        {
            if (IsUsable(map))
            {
                // パネルより先に結果が届いても落ちないよう、まだ読んでいなければ先にキャッシュを読む
                if (_cache == null) LoadCache();
                if (Plugin.VerboseLogs) Plugin.Log?.Info(
                    $"BeatSaverManager: Storing map for hash {hash} with map.id {map.id}");
                _cache[hash] = map;
                if (Plugin.VerboseLogs) Plugin.Log?.Info(
                    $"BeatSaverManager: Cache now has {_cache.Count} entries.");
                SaveCache();
            }
            else
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"BeatSaverManager: Not storing null map for hash {hash}");
            }
        }
    }
}
