using System.Threading.Tasks;
using MapMemo.Domain;
using MapMemo.Models;
using MapMemo.Services;
using MapMemo.UI.Edit;
using MapMemo.UI.Menu;
using UnityEngine;

namespace MapMemo.Patches
{
    /// <summary>
    /// 選曲イベントなどから呼び出されるフックの土台ユーティリティ。
    /// </summary>
    // 実環境ではLevelSelection/DetailViewのイベントから呼び出す
    public static class SelectionHook
    {
        //private static MemoPanelController currentPanel;
        /// <summary>
        /// 曲が選択されたときに呼ばれるハンドラ。MemoPanelController を取得して表示を更新します。
        /// </summary>
        public static async Task OnSongSelected(
            MonoBehaviour view, LevelContext levelContext)
        {
            try
            {
                await OnSongSelectedCore(view, levelContext);
            }
            catch (System.Exception ex)
            {
                // 例外を呼び出し元（ゲーム本体の SetData）に返さず、デバッグ時だけ記録する
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"SelectionHook.OnSongSelected failed: {ex}");
            }
        }

        private static async Task OnSongSelectedCore(
            MonoBehaviour view, LevelContext levelContext)
        {
            // viewはStandardLevelDetailViewを想定
            if (Plugin.VerboseLogs) Plugin.Log?.Info(
                    $"SelectionHook: OnSongSelected "
                    + $"parent='{view?.name}' key='{levelContext.GetLevelId()}' \n"
                    + $"song='{levelContext.GetSongName()}' author='{levelContext.GetSongAuthor()}'"
                    + $" levelAuthor='{levelContext.GetLevelAuthor()}'");
            if (view == null) return;
            if (MemoEditModalController.Instance != null)
                MemoEditModalController.Instance.OnLevelSelected(levelContext);
            // インスタンス取得タイミングはUpdateBeatSaverDataAsyncより前
            var ctrl = MemoPanelController.GetInstance(view, levelContext);
            var levelId = levelContext.GetLevelId();
            // BeatSaver に無い曲（OST など）は問い合わせない
            if (MemoSettingsManager.Instance.BeatSaverAccessMode == "Auto" && Utilities.BeatSaberUtils.IsCustomLevel(levelId))
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info("SelectionHook: BeatSaverAccessMode is 'Auto', fetching BeatSaver data.");
                // BeatSaverからデータを取得してMemoPanelを更新
                var levelHash = Utilities.BeatSaberUtils.GetLevelHash(levelId);
                MemoService.Instance.UpdateBeatSaverDataAsync(levelHash, map =>
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Info($"SelectionHook: "
                    + $"Using BeatSaver map info: id='{map.id}' for hash '{levelHash}'");
                    if (ctrl != null && ctrl == MemoPanelController.Instance)
                    {
                        if (Plugin.VerboseLogs) Plugin.Log?.Info("SelectionHook: Refreshing MemoPanelController instance after fetching BeatSaver data.");
                        ctrl.Refresh();
                    }
                },
                error =>
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug("Failed to fetch BeatSaver data: " + error);
                });
            }
            else
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info("SelectionHook: not fetching BeatSaver data.");
                // ただちにMemoPanelを更新
                if (ctrl != null) await ctrl.Refresh();
            }
        }

        /// <summary>
        /// 文字列が有意な値かどうかを判定します（unknown やプレースホルダを除外）。
        /// </summary>
        private static bool IsMeaningful(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            if (t.Equals("unknown", System.StringComparison.OrdinalIgnoreCase)) return false;
            if (t.Equals("unknown|unknown", System.StringComparison.OrdinalIgnoreCase)) return false;
            if (t.Equals("!Not Defined!", System.StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }
}
