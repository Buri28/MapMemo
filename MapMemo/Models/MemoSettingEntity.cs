using Newtonsoft.Json;

namespace Mapmemo.Models
{
    public class MemoSettingEntity
    {
        /// <summary>
        /// 履歴の最大保存件数
        /// </summary>
        public int HistoryMaxCount { get; set; } = 1000;
        /// <summary>
        /// 履歴の表示件数
        /// </summary>
        public int HistoryShowCount { get; set; } = 3;

        /// <summary>
        /// ツールチップに BeatSaver の情報を表示するかどうか
        /// </summary>
        /// <remarks>デフォルトは true。</remarks>
        public bool TooltipShowBsr { get; set; } = true;
        /// <summary>
        /// ツールチップにレーティング情報を表示するかどうか
        /// </summary>
        /// <remarks>デフォルトは true。</remarks>
        /// </summary>
        public bool TooltipShowRating { get; set; } = true;

        /// <summary>
        /// カバー画像のホバーヒントに説明文を表示するかどうか
        /// </summary>
        /// <remarks>デフォルトは true。</remarks>
        public bool CoverHoverHint { get; set; } = true;

        /// <summary>
        /// カバー画像ホバーヒントに表示する最大文字数（合計）
        /// </summary>
        public int CoverHoverMaxChars { get; set; } = 200;

        /// <summary>
        /// 空のメモを自動作成するかどうか
        /// </summary>
        /// <remarks>デフォルトは false。</remarks>
        ///     
        /// </summary>
        public bool AutoCreateEmptyMemo { get; set; } = false;
        /// <summary>
        /// BeatSaver へのアクセスモード
        /// </summary>
        public string BeatSaverAccessMode { get; set; } = "Semi-Auto";

        public bool AutoTranslateDescription { get; set; }

        [JsonIgnore]
        internal bool TinyHonyakuRouterSelected => UseTinyHonyakuRouter ?? !UseOllama;

        public bool? UseTinyHonyakuRouter { get; set; }
        public bool UseOllama { get; set; }
        /// <summary>
        /// 廃止した Managed MTranServer の保存値。読み込むと TinyHonyakuRouter に移す（保存し直すと消える）。本体やモデルは取得しない。
        /// </summary>
        [JsonProperty("UseManagedMTran")]
        private bool LegacyUseManagedMTran { set => legacyManagedMTran = value; }
        private bool legacyManagedMTran;

        // JSON の項目順に依存しないよう、読み込みの完了後に TinyHonyakuRouter へ移す
        [System.Runtime.Serialization.OnDeserialized]
        private void MigrateLegacyEngine(System.Runtime.Serialization.StreamingContext context)
        {
            if (!legacyManagedMTran) return;
            UseTinyHonyakuRouter = true;
            UseOllama = false;
            legacyManagedMTran = false;
        }
        public string OllamaSource { get; set; }
        public string DescriptionTranslationTarget { get; set; }

        /// <summary>
        /// イベント表示を有効にするかどうか
        /// </summary>
        public bool EventModeEnabled { get; set; } = true;

        /// <summary>
        /// テスト用にイベントを手動で上書きするかどうか
        /// </summary>
        [JsonIgnore]
        public bool EventDebugOverrideEnabled { get; set; } = false;

        /// <summary>
        /// 選択中のイベント番号
        /// </summary>
        [JsonIgnore]
        public string EventTheme { get; set; } = "0: Auto";
    }
}
