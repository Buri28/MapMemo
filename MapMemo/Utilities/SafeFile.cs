using System;
using System.IO;
using System.Text;

namespace MapMemo.Utilities
{
    /// <summary>
    /// ファイルを壊さずに書き換えるためのユーティリティ。
    /// 一時ファイルに書き切ってから置き換えるので、書き込み中に落ちても元のファイルが残ります。
    /// </summary>
    internal static class SafeFile
    {
        internal static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        /// <summary>
        /// 一時ファイルに書いてから、指定したパスへ置き換えます。
        /// </summary>
        internal static void WriteAllText(string path, string content, Encoding encoding = null)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = path + ".tmp";
            File.WriteAllText(temp, content, encoding ?? Utf8NoBom);
            ReplaceWith(temp, path);
        }

        /// <summary>
        /// 書き終えた一時ファイルで、指定したパスを置き換えます。
        /// </summary>
        internal static void ReplaceWith(string temp, string path)
        {
            if (!File.Exists(path))
            {
                File.Move(temp, path);
                return;
            }
            try
            {
                File.Replace(temp, path, null);
            }
            catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is UnauthorizedAccessException)
            {
                // 置き換えに失敗しても元のファイルを先に消さない。上書きコピーで中身を入れ替える
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"SafeFile: File.Replace failed for '{path}', copying instead: {ex.Message}");
                File.Copy(temp, path, true);
                File.Delete(temp);
            }
        }

        /// <summary>
        /// 読めなかったファイルを「元の名前.corrupt-日時.bak」に退避し、退避先のパスを返します。
        /// 退避できなかった場合は null を返します（元のファイルはそのまま残ります）。
        /// </summary>
        internal static string MoveAsideCorrupted(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                var backup = $"{path}.corrupt-{stamp}.bak";
                for (var i = 2; File.Exists(backup); i++)
                    backup = $"{path}.corrupt-{stamp}-{i}.bak";
                File.Move(path, backup);
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"SafeFile: Moved unreadable file '{path}' to '{backup}'");
                return backup;
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"SafeFile: Could not move aside '{path}': {ex}");
                return null;
            }
        }
    }
}
