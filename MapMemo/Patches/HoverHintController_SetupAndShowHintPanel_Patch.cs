using HarmonyLib;
using HMUI;
using MapMemo.UI.Menu;
using MapMemo.Utilities;
using System.Reflection;
using UnityEngine;

namespace MapMemo.Patches
{
    /// <summary>
    /// ペンアイコンのツールチップが中央の画面からはみ出すときに、ペンアイコンの左（入らなければ右）へ移します。
    /// ゲームはツールチップをアイコンの上、入らなければ下に置くだけで、はみ出した部分は画面の外で切れます。
    /// メモを10行表示すると、上にも下にも入りません（1.40.8 の実画面で、下端の行が切れた）。
    /// リウェイトの推移も加わって画面より高くなるときは、全体が入るように縮小します。
    /// リウェイト履歴は 1 難易度 1 行で表示するため、履歴があるときだけ文字の欄を広げます。
    /// あわせて、直前の長い文の大きさがパネルに残る問題と、行数が多いと斜めの枠から文字が出る問題を直します。
    /// 置き方の処理（HoverHintPanel.CalculatePanelPosition）は 1.39.1 / 1.40.8 / 1.42.3 / 1.44.1 で同じです。
    /// </summary>
    internal static class HoverHintController_SetupAndShowHintPanel_Patch
    {
        // HoverHintPanel の _containerPadding（8, 8）と _separator（2）と同じ値
        private const float ContainerPadding = 8f;
        private const float Separator = 2f;
        // 縮小するときに、画面の上下に残す余白
        private const float MinPadding = 2f;
        // パネルの背景の傾き（ImageView の skew）。この高さ（約3行）までは、ゲームの余白に収まる
        private const float PanelSkew = 0.18f;
        private const float SkewFreeHeight = 20f;
        // リウェイト履歴の行に合わせて広げる文字の欄の上限（画面の幅は 160）。これより長い行は矢印の後で折り返す
        private const float MaxHistoryWidth = 100f;
        // 端数の誤差で一番長い行が折り返さないように、欄の幅に足す余裕
        private const float WidthMargin = 0.5f;

        // ゲームが設定した文字の欄の幅（パネルは共用なので、ほかのホバーヒントではこの幅に戻す）
        private static float? textWidth;

        private static readonly FieldInfo panelField =
            AccessTools.Field(typeof(HoverHintController), "_hoverHintPanel");
        private static readonly FieldInfo textField =
            AccessTools.Field(typeof(HoverHintPanel), "_text");
        private static readonly FieldInfo controllerField =
            AccessTools.Field(typeof(HoverHint), "_hoverHintController");
        private static readonly MethodInfo showMethod =
            AccessTools.Method(typeof(HoverHintController), "SetupAndShowHintPanel");

        // 最後に表示したホバーヒント（パネルは全部のホバーヒントで共用）
        private static HoverHint lastShown;

        public static void Apply(Harmony harmony)
        {
            if (showMethod == null || panelField == null)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug("HoverHintController.SetupAndShowHintPanel was not found");
                return;
            }
            try
            {
                harmony.Patch(showMethod, prefix: PatchMethod(nameof(Prefix)), postfix: PatchMethod(nameof(Postfix)));
            }
            catch (System.Exception e)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"HoverHintController_SetupAndShowHintPanel_Patch.Apply: {e}");
            }
        }

        private static HarmonyMethod PatchMethod(string name) => new HarmonyMethod(
            typeof(HoverHintController_SetupAndShowHintPanel_Patch).GetMethod(
                name, BindingFlags.Static | BindingFlags.NonPublic));

        /// <summary>
        /// 指定したホバーヒントが表示中なら、今の文字列で表示し直します。閉じる途中のときも、閉じる予定は変えません。
        /// </summary>
        internal static void ShowAgain(HoverHint hoverHint)
        {
            try
            {
                if (hoverHint == null || lastShown != hoverHint || showMethod == null) return;
                var controller = controllerField?.GetValue(hoverHint) as HoverHintController;
                if (controller == null) return;
                var panel = panelField?.GetValue(controller) as HoverHintPanel;
                if (panel != null && panel.isShown) showMethod.Invoke(controller, new object[] { hoverHint });
            }
            catch (System.Exception e)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"HoverHintController_SetupAndShowHintPanel_Patch.ShowAgain: {e}");
            }
        }

        private static void Prefix(HoverHintController __instance, HoverHint hoverHint)
        {
            try
            {
                lastShown = hoverHint;
                ForgetOldTextSize(panelField.GetValue(__instance) as HoverHintPanel);
                bool pen = hoverHint != null && MemoPanelController.IsPenHoverHint(hoverHint);
                if (pen) MemoPanelController.Instance.UpdatePenTooltip();
                FitHistoryWidth(panelField.GetValue(__instance) as HoverHintPanel, pen ? hoverHint.text : null);
            }
            catch (System.Exception e)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"HoverHintController_SetupAndShowHintPanel_Patch.Prefix: {e}");
            }
        }

        /// <summary>
        /// パネルの大きさは代替フォント（日本語・⭐ など）のメッシュの範囲も含めて決まりますが、使わなくなったメッシュには
        /// 前の文の範囲が残ります。パネルは全部のホバーヒントで共用なので、ほかの短い説明も大きく表示されてしまいます。
        /// 使うメッシュの範囲は、このあとの文字の更新で計算し直されます。
        /// </summary>
        private static void ForgetOldTextSize(HoverHintPanel panel)
        {
            if (panel == null || !(textField?.GetValue(panel) is TMPro.TextMeshProUGUI text)) return;
            foreach (var sub in text.GetComponentsInChildren<TMPro.TMP_SubMeshUI>(true))
                if (sub.mesh != null) sub.mesh.bounds = default;
        }

        /// <summary>
        /// リウェイト履歴の一番長い行に合わせて文字の欄を広げます。履歴がない文では元の幅に戻します。
        /// 履歴は左寄せのため、欄の幅が文より広いと、パネル（文の範囲に合わせた大きさ）から左にはみ出します。
        /// そのため、履歴があるときは欄の幅を一番長い行の幅にします。
        /// </summary>
        private static void FitHistoryWidth(HoverHintPanel panel, string tooltip)
        {
            if (panel == null || !(textField?.GetValue(panel) is TMPro.TextMeshProUGUI text)) return;
            if (textWidth == null) textWidth = text.rectTransform.rect.width;
            float width = textWidth.Value;
            int history = tooltip?.LastIndexOf(MemoPresets.HistoryHeading, System.StringComparison.Ordinal) ?? -1;
            if (history >= 0)
            {
                foreach (var row in tooltip.Substring(history + MemoPresets.HistoryHeading.Length).Split('\n'))
                    width = Mathf.Max(width, Mathf.Min(MaxHistoryWidth, text.GetPreferredValues(row).x + 1f));
                // 欄の幅で折り返したときの一番長い行の幅まで縮める（折り返しの位置は変わらない）。
                // 本文に % 指定のタグがあるときは、基準の幅が変わると本文の配置も変わるため縮めない
                if (tooltip.IndexOf("%>", 0, history, System.StringComparison.Ordinal) < 0)
                    width = Mathf.Min(width, text.GetPreferredValues(tooltip, width, 0f).x + WidthMargin);
            }
            text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        private static void Postfix(HoverHintController __instance, HoverHint hoverHint)
        {
            try
            {
                if (hoverHint == null || !MemoPanelController.IsPenHoverHint(hoverHint)) return;
                var panel = panelField.GetValue(__instance) as HoverHintPanel;
                if (panel == null || !panel.isShown) return;
                var rect = panel.transform as RectTransform;
                var screen = rect?.parent as RectTransform;
                if (screen == null) return;

                var size = rect.sizeDelta;
                // 背景は斜めなので、高いほど上下の端で文字が左右にはみ出す。その分だけ幅を広げる
                size.x += PanelSkew * Mathf.Max(0f, size.y - SkewFreeHeight);
                // パネルは中央基準だが、左寄せの履歴があると文の範囲が左右対称にならないことがある
                // （本文の行頭の空白、欄を縮めなかったときなど）。ずれの分も広げて、文を枠の内側に収める
                if (hoverHint.text.Contains(MemoPresets.HistoryHeading) &&
                    textField?.GetValue(panel) is TMPro.TextMeshProUGUI text)
                    size.x += 2f * Mathf.Abs(text.bounds.center.x);

                var edge = screen.rect.size * 0.5f;
                // 画面の端から、ゲームと同じ余白をとる
                var half = edge - new Vector2(ContainerPadding, ContainerPadding);
                Vector2 center = screen.InverseTransformPoint(hoverHint.worldCenter);
                var hintHalf = hoverHint.size * 0.5f + Vector2.one * MemoPanelController.Instance.ExtraIconClearance;

                // ゲームと同じ置き方（アイコンの上、入らなければ下）
                var pos = new Vector2(
                    Mathf.Clamp(center.x, -half.x + size.x * 0.5f, half.x - size.x * 0.5f),
                    center.y + hintHalf.y + Separator + size.y * 0.5f);
                if (pos.y > half.y - size.y * 0.5f) pos.y = center.y - hintHalf.y - Separator - size.y * 0.5f;
                rect.sizeDelta = size;
                rect.anchoredPosition = pos;
                // 上下とも画面の枠に入っていれば、この置き方のままにする
                if (pos.y - size.y * 0.5f >= -edge.y && pos.y + size.y * 0.5f <= edge.y) return;
                // 大きさは次に表示するときにゲームが 1 に戻す。高さだけでなく、アイコンの左右の広い側にも入る大きさにする
                float leftSpace = center.x - hintHalf.x - Separator + half.x;
                float rightSpace = half.x - (center.x + hintHalf.x + Separator);
                var scale = Mathf.Min(1f, (edge.y - MinPadding) * 2f / size.y,
                    Mathf.Max(leftSpace, rightSpace) / size.x);
                rect.localScale = Vector3.one * scale;
                size *= scale;

                // 左に入れば左、入らなければ右（幅が広い側と同じ大きさまで縮小しているので、どちらかには入る）
                float x = size.x <= leftSpace + 0.01f
                    ? center.x - hintHalf.x - Separator - size.x * 0.5f
                    : center.x + hintHalf.x + Separator + size.x * 0.5f;

                // 縦はアイコンの高さに合わせ、画面の内側に収める（余白をとれない高さのときは画面の中央に置く）
                float y = size.y >= half.y * 2f
                    ? 0f
                    : Mathf.Clamp(center.y, -half.y + size.y * 0.5f, half.y - size.y * 0.5f);
                rect.anchoredPosition = new Vector2(x, y);
                if (Plugin.VerboseLogs) Plugin.Log?.Info(
                    $"Pen tooltip moved beside the icon: from={pos} to=({x:F1},{y:F1}) size={size} scale={scale:F2}");
            }
            catch (System.Exception e)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"HoverHintController_SetupAndShowHintPanel_Patch: {e}");
            }
        }
    }
}
