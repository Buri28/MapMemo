using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Mapmemo.Models;
using MapMemo.Models;
using MapMemo.Utilities;
using Newtonsoft.Json;

namespace MapMemo.Domain
{
    /// <summary>
    /// メモの永続化（ファイルベース）を提供する静的ユーティリティクラス。
    /// 将来的にはインターフェイス化して差し替え可能にできます。
    /// </summary>
    public static class MemoRepository
    {
        /// <summary> メモ保存用のユーザーデータディレクトリパス。</summary>
        private static readonly string UserDataDir =
            BeatSaberUtils.GetBeatSaberUserDataPath("MapMemo");

        /// <summary>
        /// メモ保存用ディレクトリを作成します。
        /// </summary>
        public static void EnsureDir()
        {
            if (!Directory.Exists(UserDataDir)) Directory.CreateDirectory(UserDataDir);
        }

        /// <summary>
        /// 未定義または空の文字列を 'unknown' に正規化します。
        /// </summary>
        private static string NormalizeUnknown(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "unknown";
            var trimmed = s.Trim();
            // BSML/Unity の未定義表示やプレースホルダを 'unknown' に正規化
            if (trimmed.Equals("unknown", StringComparison.OrdinalIgnoreCase)) return "unknown";
            if (trimmed.Equals("!Not Defined!", StringComparison.OrdinalIgnoreCase)) return "unknown";
            return trimmed;
        }

        /// <summary>
        /// key、songName、levelAuthor からファイル名を構築します。
        /// </summary>
        public static string BuildFileName(string hash, string songName, string levelAuthor, string bsrCode = null)
        {
            // 空やnullを許容し、フォールバック名を用いる
            var normalizedKey = hash;

            string effectiveKey = SanitizeFileSegment(normalizedKey);
            string sanitizedName = SanitizeFileSegment(NormalizeUnknown(songName));
            string sanitizedLevelAuthor = SanitizeFileSegment(NormalizeUnknown(levelAuthor));
            if (!string.IsNullOrEmpty(bsrCode))
            {
                sanitizedLevelAuthor += $" [{SanitizeFileSegment(bsrCode)}]";
            }

            return Path.Combine(UserDataDir,
                $"{effectiveKey}({sanitizedName} - {sanitizedLevelAuthor}).json");
        }

        /// <summary>
        /// ファイル名として不正な文字を安全な文字に置き換えます。
        /// </summary>
        public static string SanitizeFileSegment(string s)
        {
            var invalid = new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
            foreach (var c in invalid)
            {
                s = s.Replace(c.ToString(), "_");
            }
            return s;
        }

        /// <summary>
        /// 同期的にメモを読み込みます。UI スレッドでの同期表示に使用します。
        /// 中身が壊れていて読めないファイルは .bak に退避してから「メモ無し」として扱います。
        /// 退避しないと、次の保存や空のメモの自動作成で、元のファイルが黙って消えるためです。
        /// </summary>
        public static MemoEntry Load(LevelContext levelContext)
        {
            return Load(levelContext, out _);
        }

        /// <summary>
        /// 同期的にメモを読み込みます。
        /// <paramref name="unreadable"/> は、ファイルはあるが読めなかった（ロックなど、中身以外の理由）ときに true になります。
        /// このときはファイルを残しているので、呼び出し側は上書きしないでください。
        /// </summary>
        public static MemoEntry Load(LevelContext levelContext, out bool unreadable)
        {
            unreadable = false;
            var key = levelContext.GetLevelId();

            FileInfo existFileInfo;
            try
            {
                EnsureDir();
                existFileInfo = GetMatchKeyFile(levelContext.GetLevelHash());
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"MemoRepository.Load: could not search memo files: {ex.Message}");
                unreadable = true;
                return null;
            }
            if (existFileInfo == null) return null;
            string path = existFileInfo.FullName;

            if (!File.Exists(path)) return null;
            string json;
            try
            {
                json = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"MemoRepository.Load: could not read '{path}': {ex.Message}");
                unreadable = true;
                return null;
            }
            try
            {
                var entry = JsonConvert.DeserializeObject<MemoEntry>(json);
                if (entry == null) throw new JsonSerializationException("The memo file does not contain an object.");
                entry.key = entry.key ?? key;
                entry.songName = entry.songName ?? levelContext.GetSongName();
                entry.songAuthor = entry.songAuthor ?? levelContext.GetSongAuthor();
                entry.levelAuthor = entry.levelAuthor ?? levelContext.GetLevelAuthor();
                return entry;
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is InvalidCastException)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"MemoRepository.Load: memo file is broken '{path}': {ex.Message}");
                if (SafeFile.MoveAsideCorrupted(path) == null)
                {
                    // 退避できなかったファイルは残したまま、上書きもさせない
                    unreadable = true;
                }
                return null;
            }
        }
        /// <summary>
        /// 指定されたキーにマッチするメモファイルを取得します。
        /// </summary>
        /// <param name="key">メモのキー（LevelId）</param>
        public static FileInfo GetMatchKeyFile(string hash)
        {
            EnsureDir();
            var prefix = hash;

            var files = Directory.GetFiles(UserDataDir, $"{prefix}(*.json");
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoRepository.GetMatchKeyFile: "
                + $"Searching for keyPrefix='{prefix}' found {files.Length} files");
            if (files.Length == 0) return null;
            return new FileInfo(files[0]);
        }

        // 同じメモへの保存（プレイ後の自動作成と SAVE など）が重なっても、片方の途中に割り込まないよう 1 件ずつ保存する
        private static readonly SemaphoreSlim saveLock = new SemaphoreSlim(1, 1);

        /// <summary>
        /// メモを非同期で保存します。メモが空文字の場合はファイルを削除します。
        /// 新しい内容を一時ファイルに書き切ってから置き換え、ファイル名が変わったときだけ古いファイルを消します。
        /// 先に消してから書くと、書き込みに失敗したときにメモが無くなるためです。
        /// </summary>
        public static async Task SaveAsync(MemoEntry entry, bool isEmptyFile = false)
        {
            await saveLock.WaitAsync();
            try
            {
                EnsureDir();
                var oldFile = GetMatchKeyFile(entry.GetLevelHash());
                // 空のメモの自動作成は、ロックを待つ間に SAVE などでメモができていたら書かない（ユーザーのメモを空で上書きしないため）
                if (isEmptyFile && oldFile != null)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoRepository.SaveAsync: memo already exists, skip auto-create '{oldFile.FullName}'");
                    return;
                }
                // メモが空文字（0文字）の場合はファイルを削除して終了
                if (string.IsNullOrEmpty(entry.memo) && !isEmptyFile)
                {
                    DeleteMemoFile(oldFile, entry);
                    return;
                }

                string path = BuildFileName(entry.GetLevelHash() ?? "unknown",
                                entry.songName ?? "unknown",
                                entry.levelAuthor ?? "unknown",
                                entry.bsrCode ?? "unknown");
                entry.updatedAt = DateTime.UtcNow;
                var json = JsonConvert.SerializeObject(entry, Formatting.Indented);
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoRepository.SaveAsync: "
                                                + $"path='{path}' "
                                                + entry.ToString());
                var temp = path + ".tmp";
                using (var sw = new StreamWriter(temp, false, Encoding.UTF8))
                {
                    await sw.WriteAsync(json);
                }
                SafeFile.ReplaceWith(temp, path);

                // 曲名・作者名・BSR が変わってファイル名が変わったときだけ、古いファイルを消す
                if (oldFile != null && !string.Equals(Path.GetFullPath(oldFile.FullName), Path.GetFullPath(path),
                        StringComparison.OrdinalIgnoreCase))
                    DeleteMemoFile(oldFile, entry);
            }
            finally
            {
                saveLock.Release();
            }
        }

        /// <summary>
        /// 既存のメモファイルを削除します（メモを空にしたとき、またはファイル名が変わったとき）。
        /// </summary>
        private static void DeleteMemoFile(FileInfo existFileInfo, MemoEntry entry)
        {
            if (existFileInfo == null) return;
            try
            {
                File.Delete(existFileInfo.FullName);
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoRepository.SaveAsync: "
                    + $"Deleted old file path='{existFileInfo.FullName}' hash='{entry.GetLevelHash()}'");
            }
            catch (Exception e)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"MemoRepository.SaveAsync: "
                                + $"Failed to delete old file '{existFileInfo.FullName}': {e.Message}");
            }
        }
    }
}
