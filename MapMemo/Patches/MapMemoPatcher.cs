using HarmonyLib;
using MapMemo.Patches;
using System.Reflection;

namespace MapMemo.UI.Patches
{
    /// <summary>
    /// Harmonyパッチ適用ユーティリティ
    /// </summary>
    public static class MapMemoPatcher
    {
        /// <summary>
        /// Harmonyパッチを適用します
        /// 型は参照しているゲームの DLL から直接取ります。全アセンブリに GetTypes() をかけて探すと、
        /// 依存先が欠けた他の MOD があるときに ReflectionTypeLoadException で 1 つもパッチが当たらなくなるためです。
        /// </summary>
        public static void ApplyPatches(Harmony harmony)
        {
            var viewControllerType = typeof(StandardLevelDetailViewController);
            var postfix = new HarmonyMethod(typeof(StandardLevelDetailViewController_SetData_Patch)
                .GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public));
            var patched = 0;

            foreach (var method in viewControllerType.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            {
                if (method.Name != "SetData") continue;
                //1.public void SetData(BeatmapLevel beatmapLevel, bool hidePracticeButton, string playButtonText, BeatmapDifficultyMask allowedBeatmapDifficultyMask, BeatmapCharacteristicSO[] notAllowedCharacteristics) 
                //2.public void SetData(BeatmapLevelPack pack, BeatmapLevel beatmapLevel, bool hidePracticeButton, bool canBuyPack, string playButtonText, BeatmapDifficultyMask allowedBeatmapDifficultyMask, BeatmapCharacteristicSO[] notAllowedCharacteristics)
                // 1から2が呼ばれるため、2のみパッチを当てる　1.39.1では1は呼ばれない
                var parameters = method.GetParameters();
                if (parameters.Length == 7 &&
                    parameters[0].ParameterType.Name == "BeatmapLevelPack" &&
                    parameters[1].ParameterType.Name == "BeatmapLevel")
                {
                    if (Plugin.VerboseLogs) MapMemo.Plugin.Log?.Info(
                            $"Patching SetData overload: {method}");
                    harmony.Patch(method, postfix: postfix);
                    patched++;
                }
            }
            if (patched == 0 && Plugin.VerboseLogs)
                Plugin.Log?.Debug("ApplyPatches: StandardLevelDetailViewController.SetData was not found");
            // ツールチップパネルのレイアウト強制再計算パッチ（多行→1行切り替え時のサイズ残り問題対策）
            // ツールチップの大きさは結局制御できなかったためパッチは削除
            //HoverHintController_ShowHint_Patch.Apply(harmony);
            // ペンアイコンのツールチップが画面からはみ出すときに、アイコンの横へ移す
            HoverHintController_SetupAndShowHintPanel_Patch.Apply(harmony);

            if (Plugin.VerboseLogs) Plugin.Log?.Info("ApplyPatches: end");
        }
    }
}
