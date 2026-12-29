using System;
using System.Reflection;
using MapMemo.Models;

namespace MapMemo.Patches
{

    /// <summary>
    /// StandardLevelDetailViewController.SetData のポストフィックスパッチを提供します。
    /// </summary>
    public class StandardLevelDetailViewController_SetData_Patch
    {
        /// <summary>
        /// SetData 呼び出し後に実行されるポストフィックス。
        /// 選択されたレベルから LevelContext を作成して処理を委譲します。
        /// </summary>
        /// <param name="__instance">パッチ対象のインスタンス（StandardLevelDetailViewController）</param>
        /// <param name="beatmapLevel">SetData に渡された BeatmapLevel オブジェクト</param>
        public static void Postfix(object __instance, object beatmapLevel)
        {
            // Postfix の例外はゲーム本体の SetData の呼び出し元まで届くため、ここで止める
            try
            {
                var mapLevel = beatmapLevel as BeatmapLevel;
                if (mapLevel == null) return;

                LevelContext levelContext = new LevelContext(mapLevel);
                if (Plugin.VerboseLogs)
                {
                    Plugin.Log?.Info($"SetData called with "
                        + $"level: {mapLevel.songName} by {mapLevel.songAuthorName}, ID: {mapLevel.levelID}");
                    levelContext.DebugLog();
                }
                // 詳細画面のViewを取得
                var view = ViewField?.GetValue(__instance) as StandardLevelDetailView;

                if (!levelContext.IsValid())
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"MapMemo: Suppressing SelectionHook due to non-meaningful "
                        + $"key='{levelContext.GetLevelId()}'");
                    return;
                }
                // OnSongSelected は中で例外を受け止めるので、待たずに戻る
                levelContext.DetailView = view;
                _ = SelectionHook.OnSongSelected(view, levelContext);
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"SetData postfix failed: {ex}");
            }
        }

        private static readonly FieldInfo ViewField = typeof(StandardLevelDetailViewController)
            .GetField("_standardLevelDetailView", BindingFlags.NonPublic | BindingFlags.Instance);

    }
}
