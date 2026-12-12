


using System;
using System.IO;
using IPA.Utilities;

namespace MapMemo.Utilities
{
    /// <summary>
    /// Beat Saber 関連のユーティリティメソッドを提供します。
    /// </summary>
    public static class BeatSaberUtils
    {
        /// <summary>
        /// LevelId がカスタムレベルかどうかを判定します。
        /// </summary>
        public static bool IsCustomLevel(string levelId)
        {
            return !string.IsNullOrEmpty(levelId) && levelId.StartsWith("custom_level_");
        }

        /// <summary>
        /// LevelId からレベルハッシュを取得します。
        /// </summary>
        public static string GetLevelHash(string levelId)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"BeatSaberUtils: Getting hash for levelID='{levelId}'");
            if (string.IsNullOrEmpty(levelId) || !levelId.StartsWith("custom_level_"))
            {
                return levelId;
            }
            return levelId != "unknown" ? levelId.Substring("custom_level_".Length) : "unknown";
        }
        /// <summary>
        /// LevelId から BeatSaver に問い合わせる hash（先頭 40 文字の16進）を取り出します。
        /// SongCore は重複した曲の LevelId に「_xxxxx (曲名 - 作者)」を付けるため、そのまま問い合わせると
        /// 曲名のカンマで複数 hash の問い合わせと解釈され、中身の無い結果が返ります。
        /// BeatSaver の hash の形でなければ（OST・フォルダ名の LevelId など）null を返します。
        /// </summary>
        public static string GetBeatSaverHash(string levelIdOrHash)
        {
            if (string.IsNullOrEmpty(levelIdOrHash)) return null;
            var s = levelIdOrHash.StartsWith("custom_level_") ? levelIdOrHash.Substring("custom_level_".Length) : levelIdOrHash;
            if (s.Length < 40) return null;
            for (var i = 0; i < 40; i++)
            {
                var c = s[i];
                var hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return null;
            }
            // 41 文字目が英数字なら 40 文字の hash ではない
            if (s.Length > 40 && char.IsLetterOrDigit(s[40])) return null;
            return s.Substring(0, 40);
        }

        /// <summary>
        /// UserData パスを取得する。
        /// パスが存在しない場合は null を返す。
        /// </summary>
        public static string GetBeatSaberUserDataPath(string baseDir = "MapMemo")
        {
            try
            {
                // IPA の UnityGame API から UserData パスを取得
                string userDataPath = Path.Combine(UnityGame.UserDataPath, baseDir);

                // Menu/Gameplay 共にノイズになるため Debug に降格
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaberUtils:UserData path: {userDataPath}");

                return userDataPath;
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"BeatSaberUtils: Error determining Beat Saber UserData path: {ex}\n{ex.StackTrace}");
                return null;
            }
        }


    }
}