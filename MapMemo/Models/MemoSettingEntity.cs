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
        /// ペンアイコンのツールチップにリウェイト履歴を表示するかどうか
        /// </summary>
        /// <remarks>デフォルトは true。</remarks>
        public bool ShowReweightHistory { get; set; } = true;

        /// <summary>
        /// カバー画像のホバーヒントに説明文を表示するかどうか
        /// </summary>
        /// <remarks>デフォルトは true。</remarks>
        public bool CoverHoverHint { get; set; } = true;

        /// <summary>
        /// カバー画像ホバーヒントに表示する最大文字数（合計）
        /// </summary>
        public int CoverHoverMaxChars { get; set; } = 200;

        // 設定画面の increment-setting と同じ範囲。読み込み時もこの範囲に丸める
        public const int MemoMaxLinesMin = 5, MemoMaxLinesMax = 30;
        // ツールチップのメモは最大10行（1行は全角17文字なので、文字数は 17×10=170 まで）。
        // 6行以上ではペンアイコンの下に置くと画面の下端で切れるので、HoverHintController_SetupAndShowHintPanel_Patch でアイコンの横へ移す
        public const int TooltipMaxCharsMin = 20, TooltipMaxCharsMax = 170;
        public const int TooltipMaxLinesMin = 3, TooltipMaxLinesMax = 10;

        /// <summary>
        /// メモに入力できる最大行数
        /// </summary>
        public int MemoMaxLines { get; set; } = 10;

        /// <summary>
        /// ペンアイコンのツールチップに表示するメモの最大文字数（全角換算）
        /// </summary>
        public int TooltipMaxChars { get; set; } = 85;

        /// <summary>
        /// ペンアイコンのツールチップに表示するメモの最大行数
        /// </summary>
        public int TooltipMaxLines { get; set; } = 5;

        public const int DefaultPenIconSize = 100;
        private int penIconSize = DefaultPenIconSize;
        public int PenIconSize
        {
            get => penIconSize;
            set => penIconSize = (System.Math.Max(50, System.Math.Min(150, value)) + 2) / 5 * 5;
        }

        // ペンアイコンを動かせる範囲（初期位置からのずれ、設定画面のスライダーと同じ）。詳細パネルの少し外まで。
        // 上へはこれ以上動かすとプレイリストの画像の裏に隠れ、右と下へは中央の画面（160 × 80）からはみ出す（1.39.1～1.44.1 の実画面で確認）
        public const int PenOffsetXMin = -30, PenOffsetXMax = 50;
        public const int PenOffsetYMin = -36, PenOffsetYMax = 16;

        /// <summary>
        /// ペンアイコンの初期位置からのずれ（右が正）
        /// </summary>
        public int PenOffsetX { get; set; } = 0;

        /// <summary>
        /// ペンアイコンの初期位置からのずれ（上が正）
        /// </summary>
        public int PenOffsetY { get; set; } = 0;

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
