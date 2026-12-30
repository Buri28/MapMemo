using Newtonsoft.Json;
using System;
using System.IO;
using UnityEngine;
using Mapmemo.Models;
using MapMemo.Utilities;

namespace MapMemo.Domain
{
    /// <summary>
    /// MapMemo の設定を読み書きするユーティリティクラス。
    /// </summary>
    public class MemoSettingsManager : MonoBehaviour
    {
        /// <summary> シングルトンインスタンス。</summary>
        public static MemoSettingsManager Instance { get; private set; }
        /// <summary> 設定ファイルのパス。</summary>
        private static readonly string SettingsPath = Path.Combine(
            BeatSaberUtils.GetBeatSaberUserDataPath("MapMemo"), "#settings.json");
        /// <summary> 設定エンティティ。</summary>
        private MemoSettingEntity settingsEntity { get; set; }

        /// <summary>
        /// 履歴の最大保存件数を取得または設定します。設定時は保存も行います。
        /// </summary>
        public int HistoryMaxCount
        {
            get => settingsEntity.HistoryMaxCount;
            set { settingsEntity.HistoryMaxCount = value; Save(); }
        }
        /// <summary>
        /// 履歴の表示件数を取得または設定します。 設定時は保存も行います。
        /// </summary>
        public int HistoryShowCount
        {
            get => settingsEntity.HistoryShowCount;
            set { settingsEntity.HistoryShowCount = value; Save(); }
        }
        /// <summary>
        /// ツールチップに BSR を表示するかを取得または設定します。設定時は保存も行います。
        /// </summary>
        public bool TooltipShowBsr
        {
            get => settingsEntity.TooltipShowBsr;
            set { settingsEntity.TooltipShowBsr = value; Save(); }
        }
        /// <summary>
        /// ツールチップに Rating を表示するかを取得または設定します。設定時は保存も行います。
        /// </summary>
        public bool TooltipShowRating
        {
            get => settingsEntity.TooltipShowRating;
            set { settingsEntity.TooltipShowRating = value; Save(); }
        }

        /// <summary>
        /// カバー画像のホバーヒントに説明文を表示するかを取得または設定します。設定時は保存も行います。
        /// </summary>
        public bool CoverHoverHint
        {
            get => settingsEntity.CoverHoverHint;
            set { settingsEntity.CoverHoverHint = value; Save(); }
        }

        /// <summary>
        /// カバー画像ホバーヒントの最大文字数（合計）を取得または設定します。設定時は保存も行います。
        /// </summary>
        public int CoverHoverMaxChars
        {
            get => settingsEntity.CoverHoverMaxChars;
            set { settingsEntity.CoverHoverMaxChars = value; Save(); }
        }

        /// <summary>
        /// メモに入力できる最大行数を取得または設定します。設定時は保存も行います。
        /// </summary>
        public int MemoMaxLines
        {
            get => settingsEntity.MemoMaxLines;
            set { settingsEntity.MemoMaxLines = value; Save(); }
        }

        /// <summary>
        /// ペンアイコンのツールチップに表示するメモの最大文字数（全角換算）を取得または設定します。設定時は保存も行います。
        /// </summary>
        public int TooltipMaxChars
        {
            get => settingsEntity.TooltipMaxChars;
            set { settingsEntity.TooltipMaxChars = value; Save(); }
        }

        /// <summary>
        /// ペンアイコンのツールチップに表示するメモの最大行数を取得または設定します。設定時は保存も行います。
        /// </summary>
        public int TooltipMaxLines
        {
            get => settingsEntity.TooltipMaxLines;
            set { settingsEntity.TooltipMaxLines = value; Save(); }
        }

        public int PenIconSize
        {
            get => settingsEntity.PenIconSize;
            set { settingsEntity.PenIconSize = value; Save(); }
        }

        /// <summary> ペンアイコンの初期位置からのずれ（右が正）。</summary>
        public int PenOffsetX => settingsEntity.PenOffsetX;
        /// <summary> ペンアイコンの初期位置からのずれ（上が正）。</summary>
        public int PenOffsetY => settingsEntity.PenOffsetY;

        /// <summary>
        /// ペンアイコンの初期位置からのずれを設定して保存します。
        /// </summary>
        public void SetPenOffset(int x, int y)
        {
            settingsEntity.PenOffsetX = x;
            settingsEntity.PenOffsetY = y;
            Save();
        }

        /// <summary>
        /// 空のメモを自動作成するかを取得または設定します。設定時は保存も行います。
        /// </summary>
        public bool AutoCreateEmptyMemo
        {
            get => settingsEntity.AutoCreateEmptyMemo;
            set { settingsEntity.AutoCreateEmptyMemo = value; Save(); }
        }
        /// <summary>
        /// BeatSaverのアクセスモードを取得または設定します。設定時は保存も行います。
        /// </summary>
        public string BeatSaverAccessMode
        {
            get => settingsEntity.BeatSaverAccessMode;
            set { settingsEntity.BeatSaverAccessMode = value; Save(); }
        }

        internal event Action DescriptionTranslationSettingsChanged;

        internal event Action ReweightHistorySettingChanged;

        /// <summary>
        /// ペンアイコンのツールチップにリウェイト履歴を表示するかどうかを取得または設定します。
        /// </summary>
        public bool ShowReweightHistory
        {
            get => settingsEntity.ShowReweightHistory;
            set
            {
                if (settingsEntity.ShowReweightHistory == value) return;
                settingsEntity.ShowReweightHistory = value;
                Save();
                ReweightHistorySettingChanged?.Invoke();
            }
        }

        private void NotifyDescriptionTranslationSettingsChanged()
        {
            OllamaDescription.Instance.Reset();
            var handlers = DescriptionTranslationSettingsChanged;
            if (handlers == null) return;
            // 1 つの画面で失敗しても、ほかの画面の表示更新は続ける
            foreach (Action handler in handlers.GetInvocationList())
            {
                try
                {
                    handler();
                }
                catch (Exception ex)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"Translation settings handler failed: {ex}");
                }
            }
        }

        internal bool AutoTranslateDescription
        {
            get => settingsEntity.AutoTranslateDescription;
            set
            {
                if (settingsEntity.AutoTranslateDescription == value) return;
                settingsEntity.AutoTranslateDescription = value;
                Save();
                DescriptionTranslation.ResetFailures();
                NotifyDescriptionTranslationSettingsChanged();
            }
        }

        internal bool UseTinyHonyakuRouter => settingsEntity.TinyHonyakuRouterSelected;
        internal bool UseOllama => !UseTinyHonyakuRouter && settingsEntity.UseOllama;

        internal string DescriptionTranslationEngine
        {
            get => UseTinyHonyakuRouter ? TinyHonyakuRouterDescription.Engine : UseOllama ? "Ollama" : "MTranServer";
            set
            {
                if (DescriptionTranslationEngine == value) return;
                settingsEntity.UseTinyHonyakuRouter = value == TinyHonyakuRouterDescription.Engine;
                settingsEntity.UseOllama = value == "Ollama";
                Save();
                DescriptionTranslation.ResetFailures();
                NotifyDescriptionTranslationSettingsChanged();
            }
        }

        internal string OllamaSource
        {
            get => DescriptionTranslationLanguages.IsSupported(settingsEntity.OllamaSource)
                ? settingsEntity.OllamaSource : "en";
            set
            {
                if (!DescriptionTranslationLanguages.IsSupported(value) || OllamaSource == value) return;
                settingsEntity.OllamaSource = value;
                Save();
                NotifyDescriptionTranslationSettingsChanged();
            }
        }

        internal string DescriptionTranslationTarget
        {
            get => DescriptionTranslationLanguages.IsSupported(settingsEntity.DescriptionTranslationTarget)
                ? settingsEntity.DescriptionTranslationTarget
                : DescriptionTranslationLanguages.SystemDefault;
            set
            {
                if (!DescriptionTranslationLanguages.IsSupported(value) ||
                    settingsEntity.DescriptionTranslationTarget == value) return;

                var previous = DescriptionTranslationTarget;
                settingsEntity.DescriptionTranslationTarget = value;
                Save();
                if (previous == value) return;
                DescriptionTranslation.ResetFailures();
                NotifyDescriptionTranslationSettingsChanged();
            }
        }

        /// <summary>
        /// イベント表示を有効にするかどうかを取得または設定します。設定時は保存も行います。
        /// </summary>
        public bool EventModeEnabled
        {
            get => settingsEntity.EventModeEnabled;
            set { settingsEntity.EventModeEnabled = value; Save(); }
        }

        /// <summary>
        /// テスト用のイベント上書きを有効にするかどうかを取得または設定します。ランタイムのみで保持します。
        /// </summary>
        public bool EventDebugOverrideEnabled
        {
            get => settingsEntity.EventDebugOverrideEnabled;
            set { settingsEntity.EventDebugOverrideEnabled = value; }
        }

        /// <summary>
        /// 選択中のイベント番号を取得または設定します。ランタイムのみで保持します。
        /// </summary>
        public string EventTheme
        {
            get => settingsEntity.EventTheme;
            set { settingsEntity.EventTheme = value; }
        }

        /// <summary>
        /// MonoBehaviour の初期化時に呼ばれ、シングルトン登録と DontDestroyOnLoad を実行します。
        /// </summary>
        private void Awake()
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoSettingsManager Awake");
            if (Instance != null)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            settingsEntity = Load();
            if (Plugin.VerboseLogs) Plugin.Log?.Info(
                $"Settings loaded: HistoryMaxCount={settingsEntity.HistoryMaxCount}, " +
                $"HistoryShowCount={settingsEntity.HistoryShowCount}");
            DontDestroyOnLoad(this.gameObject);
        }

        /// <summary>
        /// 設定ファイルを読み込み、インスタンスを返します。
        /// 壊れたファイル（途中で切れた・手で編集して書き間違えた）は .bak に退避し、既定値で続けます。
        /// 読み込みの例外で Awake が止まると、設定が null のまま MOD のほぼ全部が動かなくなるためです。
        /// </summary>
        private MemoSettingEntity Load()
        {
            MemoSettingEntity entity = null;
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    entity = JsonConvert.DeserializeObject<MemoSettingEntity>(json);
                    if (entity == null && !string.IsNullOrWhiteSpace(json))
                        throw new JsonSerializationException("The settings file does not contain an object.");
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is InvalidCastException)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"Settings file is unreadable, using defaults: {ex.Message}");
                SafeFile.MoveAsideCorrupted(SettingsPath);
                entity = null;
            }
            catch (Exception ex)
            {
                // 読めない理由がファイルの中身ではない（ロックなど）ときは、ファイルを残したまま既定値で続ける
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"Settings file could not be read, using defaults: {ex}");
                entity = null;
            }
            entity = entity ?? new MemoSettingEntity();
            Normalize(entity);
            return entity;
        }

        /// <summary>
        /// 範囲外や未知の値を既定値に戻します（手で編集した設定ファイルでも画面が壊れないようにするため）。
        /// </summary>
        private static void Normalize(MemoSettingEntity entity)
        {
            var defaults = new MemoSettingEntity();
            if (entity.BeatSaverAccessMode != "Manual" && entity.BeatSaverAccessMode != "Semi-Auto" &&
                entity.BeatSaverAccessMode != "Auto")
                entity.BeatSaverAccessMode = defaults.BeatSaverAccessMode;
            // 設定画面のスライダーと同じ範囲に収める
            if (entity.HistoryMaxCount < 0 || entity.HistoryMaxCount > 5000)
                entity.HistoryMaxCount = defaults.HistoryMaxCount;
            if (entity.HistoryShowCount < 0 || entity.HistoryShowCount > 10)
                entity.HistoryShowCount = defaults.HistoryShowCount;
            if (entity.CoverHoverMaxChars < 1)
                entity.CoverHoverMaxChars = defaults.CoverHoverMaxChars;
            entity.MemoMaxLines = Math.Max(MemoSettingEntity.MemoMaxLinesMin,
                Math.Min(MemoSettingEntity.MemoMaxLinesMax, entity.MemoMaxLines));
            entity.TooltipMaxChars = Math.Max(MemoSettingEntity.TooltipMaxCharsMin,
                Math.Min(MemoSettingEntity.TooltipMaxCharsMax, entity.TooltipMaxChars));
            entity.TooltipMaxLines = Math.Max(MemoSettingEntity.TooltipMaxLinesMin,
                Math.Min(MemoSettingEntity.TooltipMaxLinesMax, entity.TooltipMaxLines));
            entity.PenOffsetX = Math.Max(MemoSettingEntity.PenOffsetXMin,
                Math.Min(MemoSettingEntity.PenOffsetXMax, entity.PenOffsetX));
            entity.PenOffsetY = Math.Max(MemoSettingEntity.PenOffsetYMin,
                Math.Min(MemoSettingEntity.PenOffsetYMax, entity.PenOffsetY));
        }

        /// <summary>
        /// 設定をファイルに保存します。一時ファイルに書いてから置き換えるので、途中で落ちても壊れたファイルは残りません。
        /// </summary>
        private void Save()
        {
            try
            {
                var json = JsonConvert.SerializeObject(settingsEntity, Formatting.Indented);
                SafeFile.WriteAllText(SettingsPath, json);
                if (Plugin.VerboseLogs) Plugin.Log?.Info("Settings saved.");
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"Settings could not be saved: {ex}");
            }
        }
    }
}
