using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.GameplaySetup;
using MapMemo.Domain;
using MapMemo.Services;
using MapMemo.UI.Common;
using MapMemo.UI.Menu;
using TMPro;
using UnityEngine;

namespace MapMemo.UI.Settings
{
    /// <summary>
    /// MapMemo の設定画面を提供するコントローラー。
    /// GameplaySetup のタブに BSML を追加します。
    /// </summary>
    public class MapMemoSettingsController : MonoBehaviour, INotifyPropertyChanged
    {
        /// デバッグ用イベント設定 UI の表示フラグ。true の場合、イベント関連の設定項目を表示します。
        private const bool ShowEventDebugControls = false;

        [UIValue("beatsaverAccessModeOptions")]
        public List<object> BeatSaverAccessModeOptions = new List<object> { "Manual", "Semi-Auto", "Auto" };

        [UIValue("translationEngineOptions")]
        private readonly List<object> translationEngineOptions =
            new List<object> { TinyHonyakuRouterDescription.Engine, "MTranServer", "Ollama" };

        [UIComponent("tinyhonyakurouter-setup-button")]
        private UnityEngine.UI.Button tinyHonyakuRouterSetupButton = null;

        private string TinyHonyakuRouterSetupLabel => tinyHonyakuRouterReady ? "Check TinyHonyakuRouter model" : Mapmemo.Networking.TinyHonyakuRouterClient.SetupLabel;
        private bool tinyHonyakuRouterReady;

        private IEnumerator RefreshTinyHonyakuRouterLabel()
        {
            var task = Mapmemo.Networking.TinyHonyakuRouterClient.Ready();
            while (!task.IsCompleted) yield return null;
            tinyHonyakuRouterReady = task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && task.Result;
            if (tinyHonyakuRouterSetupButton != null) tinyHonyakuRouterSetupButton.GetComponentInChildren<TextMeshProUGUI>(true).text = TinyHonyakuRouterSetupLabel;
        }

        [UIAction("tinyhonyakurouter-setup")]
        private void OpenTinyHonyakuRouterSetup()
        {
            if (settingUp) return;
            if (TinyHonyakuRouterDescription.Instance.Downloading || TinyHonyakuRouterDescription.Instance.Installing)
            {
                tinyHonyakuRouterSetupStatus.text = TinyHonyakuRouterDescription.Instance.Status ?? "";
                return;
            }
            StartCoroutine(RunTinyHonyakuRouterSetup());
        }

        // True while the Check / Install button runs (pressing it again does nothing).
        private bool settingUp;

        // Unity stops the coroutine without running its finally when the tab is hidden.
        private void OnDisable() => settingUp = false;

        [UIComponent("tinyhonyakurouter-setup-status")]
        private TextMeshProUGUI tinyHonyakuRouterSetupStatus = null;

        private IEnumerator RunTinyHonyakuRouterSetup()
        {
            settingUp = true;
            try
            {
                yield return CheckTinyHonyakuRouter();
            }
            finally { settingUp = false; }
        }

        private IEnumerator CheckTinyHonyakuRouter()
        {
            var tinyHonyakuRouter = TinyHonyakuRouterDescription.Instance;
            tinyHonyakuRouterSetupStatus.text = "Checking TinyHonyakuRouter…";
            yield return RefreshTinyHonyakuRouterLabel();
            if (!tinyHonyakuRouterReady)
            {
                // Start it, or find the release and ask here in the game. Wait for a translation that is still failing.
                while (tinyHonyakuRouter.Busy) yield return null;
                tinyHonyakuRouter.OpenSetup();
                tinyHonyakuRouterSetupStatus.text = Mapmemo.Networking.TinyHonyakuRouterInstaller.Installed
                    ? "Starting TinyHonyakuRouter…" : "Checking the TinyHonyakuRouter release…";
                while (tinyHonyakuRouter.Busy) yield return null;
                if (tinyHonyakuRouter.NeedsInstall)
                {
                    tinyHonyakuRouterSetupStatus.text = "TinyHonyakuRouter is not installed. Review it and install.";
                    ShowConfirm(() => routerChoice.SetInstall(tinyHonyakuRouter.Release), null);
                    yield break;
                }
                yield return RefreshTinyHonyakuRouterLabel();
                if (!tinyHonyakuRouterReady)
                {
                    tinyHonyakuRouterSetupStatus.text = tinyHonyakuRouter.Status ?? "Retry from Settings.";
                    yield break;
                }
            }
            // Models are chosen and downloaded here in the game (TinyHonyakuRouter shows no Windows dialog for MapMemo).
            tinyHonyakuRouterSetupStatus.text = "Checking TinyHonyakuRouter models…";
            var ready = tinyHonyakuRouter.HasModel();
            while (!ready.IsCompleted) yield return null;
            if (ready.IsFaulted || ready.IsCanceled)
            {
                tinyHonyakuRouterSetupStatus.text = ready.Exception?.GetBaseException().Message ?? "Retry from Settings.";
                yield break;
            }
            if (ready.Result)
            {
                tinyHonyakuRouterSetupStatus.text = "TinyHonyakuRouter is ready.";
                yield break;
            }
            var offers = tinyHonyakuRouter.CheckModels();
            while (!offers.IsCompleted) yield return null;
            if (offers.IsFaulted || offers.IsCanceled)
            {
                tinyHonyakuRouterSetupStatus.text = offers.Exception?.GetBaseException().Message ?? "Retry from Settings.";
                yield break;
            }
            if (offers.Result.Count == 0)
            {
                tinyHonyakuRouterSetupStatus.text = "TinyHonyakuRouter has no model to download for this language. Choose an engine in TinyHonyakuRouter on Windows.";
                yield break;
            }
            tinyHonyakuRouterSetupStatus.text = "No translation model is ready. Choose a model to download.";
            ShowConfirm(() => routerChoice.Set(offers.Result),
                "TinyHonyakuRouter has no model for the translation language. Choose a model to download.");
        }

        private void ShowConfirm(System.Action set, string modelIntro)
        {
            set();
            routerIntro.text = routerChoice.IntroText(modelIntro);
            routerNote.text = routerChoice.NoteText;
            routerHeading.text = routerChoice.Heading;
            routerConfirmButton.GetComponentInChildren<TextMeshProUGUI>(true).text = routerChoice.ConfirmLabel;
            ShowRouterChoice();
            routerConfirm.Show(true, true);
        }

        [UIComponent("thr-heading")] private TextMeshProUGUI routerHeading = null;
        [UIComponent("thr-confirm-button")] private UnityEngine.UI.Button routerConfirmButton = null;

        [UIComponent("thr-confirm")] private HMUI.ModalView routerConfirm = null;
        [UIComponent("thr-intro")] private TextMeshProUGUI routerIntro = null;
        [UIComponent("thr-choice")] private TextMeshProUGUI routerChoiceTitle = null;
        [UIComponent("thr-details")] private TextMeshProUGUI routerDetails = null;
        [UIComponent("thr-note")] private TextMeshProUGUI routerNote = null;
        [UIComponent("thr-prev")] private UnityEngine.UI.Button routerPrevious = null;
        [UIComponent("thr-next")] private UnityEngine.UI.Button routerNext = null;
        private readonly TinyHonyakuRouterDownloadChoice routerChoice = new TinyHonyakuRouterDownloadChoice();

        private void ShowRouterChoice()
        {
            foreach (var text in new[] { routerIntro, routerChoiceTitle, routerDetails, routerNote }) text.richText = false;
            routerChoiceTitle.text = routerChoice.Title;
            routerDetails.text = routerChoice.Details;
            routerPrevious.interactable = routerChoice.Several;
            routerNext.interactable = routerChoice.Several;
            routerPrevious.gameObject.SetActive(!routerChoice.IsInstall);
            routerNext.gameObject.SetActive(!routerChoice.IsInstall);
        }

        [UIAction("thr-prev")]
        private void PreviousRouterModel()
        {
            routerChoice.Move(-1);
            ShowRouterChoice();
        }

        [UIAction("thr-next")]
        private void NextRouterModel()
        {
            routerChoice.Move(1);
            ShowRouterChoice();
        }

        [UIAction("thr-cancel")]
        private void CancelRouterDownload()
        {
            routerConfirm.Hide(true);
            if (routerChoice.IsInstall)
            {
                TinyHonyakuRouterDescription.Instance.DeclineInstall();
                tinyHonyakuRouterSetupStatus.text = "Install cancelled.";
            }
            else tinyHonyakuRouterSetupStatus.text = "Download cancelled.";
        }

        [UIAction("thr-download")]
        private void StartRouterDownload()
        {
            routerConfirm.Hide(true);
            var router = TinyHonyakuRouterDescription.Instance;
            if (routerChoice.IsInstall)
            {
                if (!router.Install())
                {
                    tinyHonyakuRouterSetupStatus.text = "MapMemo is translating. Press the button again in a moment.";
                    return;
                }
                StartCoroutine(FollowRouterInstall());
                return;
            }
            if (!router.Download(routerChoice.Selected))
            {
                tinyHonyakuRouterSetupStatus.text = router.Downloading ? router.Status ?? ""
                    : "MapMemo is translating. Press the button again in a moment.";
                return;
            }
            StartCoroutine(FollowRouterDownload());
        }

        // Shows the install progress; after the install, checks the models as the button does.
        private IEnumerator FollowRouterInstall()
        {
            var router = TinyHonyakuRouterDescription.Instance;
            while (router.Installing)
            {
                if (tinyHonyakuRouterSetupStatus != null) tinyHonyakuRouterSetupStatus.text = router.Status ?? "";
                yield return null;
            }
            yield return RefreshTinyHonyakuRouterLabel();
            if (router.SetupResult != "ok")
            {
                if (tinyHonyakuRouterSetupStatus != null) tinyHonyakuRouterSetupStatus.text = router.SetupResult ?? "";
                yield break;
            }
            // A warning about start at sign-in, if any, stays in the memo editor status.
            if (!settingUp) StartCoroutine(RunTinyHonyakuRouterSetup());
        }

        // Shows the progress under the button (the memo editor shows it too).
        private IEnumerator FollowRouterDownload()
        {
            var router = TinyHonyakuRouterDescription.Instance;
            while (router.Downloading)
            {
                if (tinyHonyakuRouterSetupStatus != null) tinyHonyakuRouterSetupStatus.text = router.Status ?? "";
                yield return null;
            }
            // The description may be translated right after the download; show how the download ended.
            if (tinyHonyakuRouterSetupStatus != null)
                tinyHonyakuRouterSetupStatus.text = router.DownloadResult == "ok"
                    ? "The model has been downloaded. TinyHonyakuRouter is ready." : router.DownloadResult ?? "";
        }

        [UIValue("translationEngine")]
        private string TranslationEngine
        {
            get => MemoSettingsManager.Instance.DescriptionTranslationEngine;
            set => MemoSettingsManager.Instance.DescriptionTranslationEngine = value;
        }

        [UIValue("ollamaSource")]
        private string OllamaSource
        {
            get => DescriptionTranslationLanguages.Options.First(
                option => option.Code == MemoSettingsManager.Instance.OllamaSource).Name;
            set => MemoSettingsManager.Instance.OllamaSource =
                DescriptionTranslationLanguages.Options.FirstOrDefault(option => option.Name == value).Code;
        }

        [UIValue("descriptionTranslationTargetOptions")]
        private readonly List<object> descriptionTranslationTargetOptions =
            DescriptionTranslationLanguages.Options.Select(option => (object)option.Name).ToList();

        [UIValue("descriptionTranslationTarget")]
        private string DescriptionTranslationTarget
        {
            get => DescriptionTranslationLanguages.Options.First(
                option => option.Code == MemoSettingsManager.Instance.DescriptionTranslationTarget).Name;
            set => MemoSettingsManager.Instance.DescriptionTranslationTarget =
                DescriptionTranslationLanguages.Options.FirstOrDefault(option => option.Name == value).Code;
        }

        [UIValue("eventThemeOptions")]
        public List<object> EventThemeOptions = new List<object>
        {
            "0: Auto",
            "1: Halloween",
            "2: April Fool",
            "3: Christmas",
            "4: New Year"
        };

        /// <summary> プロパティ変更通知イベント。</summary>
        public event PropertyChangedEventHandler PropertyChanged;
        /// <summary> 設定タブ追加済みフラグ。</summary>
        private static bool _tabAdded = false;
        /// <summary> 履歴クリア完了メッセージ表示用の TextMeshProUGUI。</summary>
        [UIComponent("history-clear-message")]
        private TextMeshProUGUI historyClearMessage = null;
        /// <summary> デバッグ用イベント設定コンテナ。</summary>
        [UIComponent("event-debug-controls")]
        private RectTransform eventDebugControls = null;
        /// <summary> メモサービスのインスタンス。</summary>
        private MemoService memoService = MemoService.Instance;

        /// <summary>
        /// MonoBehaviour の初期化時に呼ばれます。
        /// </summary>
        private void Awake()
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MapMemoSettingsViewController Awake");
        }

        /// <summary>
        /// BSML 解析後にデバッグ用 UI の表示状態を調整します。
        /// </summary>
        [UIAction("#post-parse")]
        private void OnPostParse()
        {
            ApplyEventDebugControlsVisibility();
            StartCoroutine(RefreshTinyHonyakuRouterLabel());
        }

        /// <summary>
        /// プロパティ変更を通知します。
        /// </summary>
        protected void NotifyPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /// <summary>
        /// デバッグ用イベント設定 UI の表示状態を反映します。
        /// </summary>
        private void ApplyEventDebugControlsVisibility()
        {
            if (eventDebugControls == null)
            {
                return;
            }

            eventDebugControls.gameObject.SetActive(ShowEventDebugControls);
        }

        /// <summary>
        /// 起動時に一度だけ呼ばれ、Mods タブに設定画面を追加します。
        /// </summary>
        private IEnumerator Start()
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MapMemoSettingsViewController Start");
            if (_tabAdded) yield break;
            // ModsタブにMapMemo設定画面を追加
            yield return new WaitUntil(() => GameplaySetup.Instance != null);

            GameplaySetup.Instance.AddTab(
                "Map Memo",
                "MapMemo.Resources.MapMemoSettings.bsml",
                this,
                MenuType.Solo | MenuType.Online);
            _tabAdded = true;
        }

        /// <summary>
        /// メモパネルがあれば表示を更新します。曲を一度も選んでいないとき（Online のロビー、メニューの作り直し直後）はパネルが無いため何もしません。
        /// </summary>
        private static void RefreshMemoPanel()
        {
            var panel = MemoPanelController.Instance;
            if (panel != null) panel.Refresh();
        }

        // 整数フォーマッタ
        /// <summary>
        /// UI バインド用の整数フォーマッタ。
        /// </summary>
        [UIAction("FormatInt")] private string FormatInt(float value) => ((int)value).ToString();

        /// <summary>
        /// 履歴の最大保存件数（設定）。UI からの変更はここで保存されます。
        /// </summary>
        [UIValue("historyMaxCount")]
        public int HistoryMaxCount
        {
            get => memoService.GetHistoryMaxCount();
            set
            {
                Plugin.Log?.Info($"historyMaxCount: {value}");
                if (memoService.GetHistoryMaxCount() == value) return;

                memoService.SaveHistoryMaxCount(value);
                NotifyPropertyChanged();
            }
        }

        /// <summary>
        /// サジェストに表示する履歴件数（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("historyShowCount")]
        public int HistoryShowCount
        {
            get => memoService.GetHistoryShowCount();
            set
            {
                Plugin.Log?.Info($"historyShowCount: {value}");
                if (memoService.GetHistoryShowCount() == value) return;
                memoService.SaveHistoryShowCount(value);
                NotifyPropertyChanged();
            }
        }
        /// <summary>
        /// ツールチップに BSR を表示するか（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("tooltipShowBsr")]
        public bool TooltipShowBsr
        {
            get => memoService.GetTooltipShowBsr();
            set
            {
                Plugin.Log?.Info($"tooltipShowBsr: {value}");
                if (memoService.GetTooltipShowBsr() == value) return;
                memoService.SaveTooltipShowBsr(value);
                NotifyPropertyChanged();
                RefreshMemoPanel();
            }
        }
        /// <summary>
        /// ツールチップに Rating を表示するか（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("tooltipShowRating")]
        public bool TooltipShowRating
        {
            get => memoService.GetTooltipShowRating();
            set
            {
                Plugin.Log?.Info($"tooltipShowRating: {value}");
                if (memoService.GetTooltipShowRating() == value) return;
                memoService.SaveTooltipShowRating(value);
                NotifyPropertyChanged();
                RefreshMemoPanel();
            }
        }

        /// <summary>
        /// 設定 UI でカバー画像のホバーヒントに説明文を表示するかが変更されたときに呼ばれます。
        /// </summary>
        [UIValue("coverHoverHint")]
        public bool CoverHoverHint
        {
            get => memoService.GetCoverHoverHint();
            set
            {
                Plugin.Log?.Info($"coverHoverHint: {value}");
                if (memoService.GetCoverHoverHint() == value) return;
                memoService.SaveCoverHoverHint(value);
                NotifyPropertyChanged();
                RefreshMemoPanel();
            }
        }

        /// <summary>
        /// カバー画像ホバーヒントの最大文字数（合計）（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("coverHoverMaxChars")]
        public int CoverHoverMaxChars
        {
            get => memoService.GetCoverHoverMaxChars();
            set
            {
                if (memoService.GetCoverHoverMaxChars() == value) return;
                memoService.SaveCoverHoverMaxChars(value);
                NotifyPropertyChanged();
            }
        }

        /// <summary>
        /// プレイ後に空のメモを自動作成するか（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("autoCreateEmptyMemo")]
        public bool AutoCreateEmptyMemo
        {
            get => memoService.IsAutoCreateEmptyMemo();
            set
            {
                Plugin.Log?.Info($"autoCreateEmptyMemo: {value}");
                if (memoService.IsAutoCreateEmptyMemo() == value) return;
                memoService.SaveAutoCreateEmptyMemo(value);
                NotifyPropertyChanged();
            }
        }
        /// <summary>
        /// BeatSaver へのアクセスモード（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("beatsaverAccessMode")]
        public string BeatsaverAccessMode
        {
            get => memoService.GetBeatSaverAccessMode();
            set
            {
                Plugin.Log?.Info($"beatsaverAccessMode: {value}");
                if (memoService.GetBeatSaverAccessMode() == value) return;
                memoService.SaveBeatSaverAccessMode(value);
                NotifyPropertyChanged();
            }
        }

        /// <summary>
        /// イベント表示を有効にするか（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("eventModeEnabled")]
        public bool EventModeEnabled
        {
            get => memoService.GetEventModeEnabled();
            set
            {
                Plugin.Log?.Info($"eventModeEnabled: {value}");
                if (memoService.GetEventModeEnabled() == value) return;
                memoService.SaveEventModeEnabled(value);
                NotifyPropertyChanged();
                RefreshMemoPanel();
            }
        }

        /// <summary>
        /// テスト用のイベント上書きを有効にするか（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("eventDebugOverrideEnabled")]
        public bool EventDebugOverrideEnabled
        {
            get => memoService.GetEventDebugOverrideEnabled();
            set
            {
                Plugin.Log?.Info($"eventDebugOverrideEnabled: {value}");
                if (memoService.GetEventDebugOverrideEnabled() == value) return;
                memoService.SaveEventDebugOverrideEnabled(value);
                NotifyPropertyChanged();
                RefreshMemoPanel();
            }
        }

        /// <summary>
        /// 選択中のイベント番号（設定）。UI の変更はここで保存されます。
        /// </summary>
        [UIValue("eventTheme")]
        public string EventTheme
        {
            get => memoService.GetEventTheme();
            set
            {
                Plugin.Log?.Info($"eventTheme: {value}");
                if (memoService.GetEventTheme() == value) return;
                memoService.SaveEventTheme(value);
                NotifyPropertyChanged();
                RefreshMemoPanel();
            }
        }

        /// <summary>
        /// 設定画面から履歴をクリアするアクション。
        /// </summary>
        [UIAction("on-clear-history")]
        private void OnClearHistory()
        {
            memoService.DeleteHistory();
            UIHelper.Instance.ShowTemporaryMessage(historyClearMessage,
                "<color=#FF0000>History cleared.</color>");
        }

        /// <summary>
        /// 設定 UI で履歴最大件数が変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-history-max-count-changed")]
        private void OnHistoryMaxCountChange(float value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnHistoryMaxCountChange: {value}");
            HistoryMaxCount = (int)value;
        }

        /// <summary>
        /// 設定 UI で履歴表示件数が変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-history-show-count-changed")]
        private void OnHistoryShowCountChange(float value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnHistoryShowCountChange: {value}");
            HistoryShowCount = (int)value;
        }

        /// <summary>
        /// 設定 UI でツールチップに BSR を表示するかが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-tooltip-show-bsr-changed")]
        private void OnTooltipShowBsrChanged(bool value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnTooltipShowBsrChanged: {value}");
            TooltipShowBsr = value;
        }

        /// <summary>
        /// 設定 UI でツールチップに Rating を表示するかが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-tooltip-show-rating-changed")]
        private void OnTooltipShowRatingChanged(bool value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnTooltipShowRatingChanged: {value}");
            TooltipShowRating = value;
        }

        /// <summary>
        /// 設定 UI でカバー画像のホバーヒントに説明文を表示するかが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-cover-hover-hint-changed")]
        private void OnCoverHoverHintChanged(bool value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnCoverHoverHintChanged: {value}");
            CoverHoverHint = value;
        }

        /// <summary>
        /// 設定 UI でプレイ後に空のメモを作成するかが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-auto-create-empty-memo-changed")]
        private void OnAutoCreateEmptyMemoChanged(bool value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnAutoCreateEmptyMemoChanged: {value}");
            AutoCreateEmptyMemo = value;
        }
        /// <summary>
        /// 設定 UI で BeatSaver へのアクセスモードが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-beatsaver-access-mode-changed")]
        private void OnBeatsaverAccessModeChanged(object value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnBeatsaverAccessModeChanged: {value}");
            BeatsaverAccessMode = (string)value;
        }

        /// <summary>
        /// 設定 UI でイベント表示有効フラグが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-event-mode-enabled-changed")]
        private void OnEventModeEnabledChanged(bool value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnEventModeEnabledChanged: {value}");
            EventModeEnabled = value;
        }

        /// <summary>
        /// 設定 UI でテスト用イベント上書きフラグが変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-event-debug-override-enabled-changed")]
        private void OnEventDebugOverrideEnabledChanged(bool value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnEventDebugOverrideEnabledChanged: {value}");
            EventDebugOverrideEnabled = value;
        }

        /// <summary>
        /// 設定 UI でイベント番号が変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-event-theme-changed")]
        private void OnEventThemeChanged(object value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnEventThemeChanged: {value}");
            EventTheme = (string)value;
        }

        /// <summary>
        /// 設定 UI でカバー画像ホバーヒントの最大文字数が変更されたときに呼ばれます。
        /// </summary>
        [UIAction("on-cover-hover-max-chars-changed")]
        private void OnCoverHoverMaxCharsChanged(float value)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"OnCoverHoverMaxCharsChanged: {value}");
            CoverHoverMaxChars = (int)value;
        }
    }
}
