using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TMPro;
using HMUI;
using System.Globalization;
using MapMemo.UI.Menu;
using MapMemo.Utilities;
using MapMemo.Services;
using MapMemo.UI.Common;
using MapMemo.Models;
using MapMemo.Domain;
using UnityEngine.UI;
using Mapmemo.Models;
using BeatSaberMarkupLanguage.Components.Settings;

namespace MapMemo.UI.Edit
{
    /// <summary>
    /// メモ編集用のモーダルコントローラー。BSML のバインドとユーザー入力処理、サジェスト表示を担当します。
    /// </summary>
    public class MemoEditModalController : BSMLAutomaticViewController
    {
        // モーダルのシングルトンインスタンス
        public static MemoEditModalController Instance;

        // Shift 状態（true = 小文字モード）
        public bool isShift { get; private set; } = false;

        // かなモード状態（true = カタカナ、false = ひらがな）
        public bool isKanaMode { get; private set; } = false;
        // 濁点/半濁点変換モード状態（0 = 濁点無効、1 = 濁点有効、2 = 半濁点有効）
        public int dakutenMode { get; private set; } = 0;

        // UI コンポーネント
        [UIComponent("modal")] private ModalView modal = null;
        // メモ編集用テキストコンポーネント
        [UIComponent("memoText")] public TextMeshProUGUI memoText;
        // BSRコード表示コンポーネント
        [UIComponent("bsrCode")] private TextMeshProUGUI bsrCodeText = null;

        [UIComponent("description")] private TextMeshProUGUI descriptionText = null;
        [UIComponent("auto-translate-description")] private ToggleSetting autoTranslateDescriptionToggle = null;
        [UIComponent("lastPublishedAt")] private TextMeshProUGUI lastPublishedAtText = null;
        [UIComponent("levelAuthor")] private TextMeshProUGUI levelAuthorText = null;
        [UIComponent("score")] private TextMeshProUGUI scoreText = null;
        // 確定済みテキスト
        private string confirmedText = "";
        // Split only at line ends. The caret and pending underline are display-only.
        private string followingText = "";

        private void QuickInput(string key)
        {
            if (key == "Back") { OnCharBackspace(); return; }
            if (key == "Enter") { OnCharEnter(); return; }
            var before = confirmedText + pendingText;
            if (key == "Prev line" || key == "Next line")
            {
                var full = before + followingText;
                int pos = MemoPresets.LineEnd(full, before.Length, key == "Prev line");
                confirmedText = full.Substring(0, pos);
                followingText = full.Substring(pos);
            }
            else
            {
                var insert = key == V2Key || key == V3Key || key == ReweightsKey
                    ? MemoPresets.OnNewLine(QuickBlock(key), before) : MemoPresets.Label(key);
                if (insert.Length == 0) { RefreshQuickButtons(); return; }
                if (OverLimit(before + insert + followingText)) return;
                confirmedText = before + insert;
            }
            pendingText = "";
            ClearSuggestions();
            UpdateMemoText();
            UpdateMemoScrollView();
        }

        private const string V2Key = "PPv2.9";
        private const string V3Key = "PPv3";
        private readonly RankedStars ranked = RankedStars.Shared;
        private System.Threading.CancellationTokenSource request;
        private System.Threading.Tasks.Task<string[]> pendingStars;
        private string starHash, starMode;

        private void StopStars()
        {
            request?.Cancel();
            request?.Dispose();
            request = null;
            pendingStars = null;
        }

        private string RankedBlock(string key)
        {
            var hash = BeatSaberUtils.GetBeatSaverHash(levelContext.GetLevelId());
            var mode = levelContext.SelectedMode()?.serializedName;
            if (!selectionMatches || string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(mode) || ReweightUpdater.InGameplay())
            {
                StopStars();
                return "";
            }
            if (pendingStars == null || hash != starHash || mode != starMode ||
                (pendingStars.IsCompleted && !ranked.IsFresh(hash, mode)))
            {
                StopStars();
                starHash = hash;
                starMode = mode;
                request = new System.Threading.CancellationTokenSource();
                var token = request.Token;
                pendingStars = System.Threading.Tasks.Task.Run(() => ranked.Load(hash, mode, token), token);
            }
            return pendingStars.Status == System.Threading.Tasks.TaskStatus.RanToCompletion
                ? pendingStars.Result[key == V2Key ? 0 : 1] : "";
        }
        private const string ReweightsKey = "Reweight history";
        // 譜面によって内容が変わる Quick ボタン（入れる内容が無いときは無効にする）
        private readonly Dictionary<string, Button> quickBlockButtons = new Dictionary<string, Button>();

        private string QuickBlock(string key)
        {
            if (levelContext == null) return "";
            return key == ReweightsKey ? HistoryBlock() : RankedBlock(key);
        }

        // 現在の★の取得が終わるまで空（ボタンは無効）。取得できなければ、保存済みの PPv2.9 のリウェイトだけになる
        private string HistoryBlock()
        {
            RankedBlock(V3Key); // 未取得なら取得を始める
            if (pendingStars != null && !pendingStars.IsCompleted) return "";
            var hash = BeatSaberUtils.GetBeatSaverHash(levelContext.GetLevelId());
            var mode = levelContext.SelectedMode()?.serializedName;
            var stars = !selectionMatches || string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(mode)
                ? default : ranked.Cached(hash, mode);
            return MemoPresets.Reweights(MemoPresets.History(levelContext.Reweights(beatSaverMap), stars.v2, stars.v3));
        }

        private void RefreshQuickButtons()
        {
            foreach (var pair in quickBlockButtons)
                if (pair.Value != null) pair.Value.interactable = QuickBlock(pair.Key).Length > 0;
        }

        /// <summary>
        /// 編集画面を開いている間、モードの切り替え・リウェイトの取得・BeatSaver の情報の到着を Quick ボタンに反映します。
        /// </summary>
        private sealed class QuickButtonRefresher : MonoBehaviour
        {
            internal MemoEditModalController Owner;
            private float next;
            private void OnDisable() => Owner?.StopStars();

            private void Update()
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 0.25f;
                if (Owner != null) Owner.RefreshQuickButtons();
            }
        }

        // 設定の行数を超えるなら、その行数をメッセージで伝えて true を返す
        private bool OverLimit(string text)
        {
            int maxLines = memoService.GetMemoMaxLines();
            if (!UIHelper.Instance.IsOverMaxLine(memoText, maxLines, text.Replace("\n", "↲\n"))) return false;
            UIHelper.Instance.ShowTemporaryMessage(message, $"Not enough space ({maxLines} lines).");
            return true;
        }

        // 未確定テキスト
        private string pendingText = "";
        // 最終更新日時表示コンポーネント
        [UIComponent("last-updated")] private TextMeshProUGUI lastUpdated = null;
        // サジェストリストコンポーネント
        [UIComponent("suggestion-list")] private CustomListTableData suggestionList = null;
        // サジェストリストコントローラー
        private SuggestionListHandler suggestionHandler = null;
        // 入力キーコントローラー
        private InputKeyHandler keyHandler = null;
        // レベルコンテキスト(マップ情報)
        private LevelContext levelContext;

        // BeatSaverマップ情報
        private BeatSaverMap beatSaverMap;
        private bool selectionMatches = true;

        [UIValue("autoTranslateDescription")]
        private bool AutoTranslateDescription
        {
            get => MemoSettingsManager.Instance.AutoTranslateDescription;
            set => MemoSettingsManager.Instance.AutoTranslateDescription = value;
        }

        // メッセージ表示コンポーネント
        [UIComponent("message")]
        private TextMeshProUGUI message = null;

        [UIComponent("memo-scroll")]
        private ScrollView memoScrollView = null;

        [UIComponent("description-scroll")]
        private ScrollView descriptionScrollView = null;

        [UIComponent("dataTimeStamp")]
        private TextMeshProUGUI dataTimeStampText = null;

        // 全体の最大加重文字数
        // private static int MAX_TOTAL_WEIGHTED_LENGTH = 87;
        // メモサービス
        private MemoService memoService = MemoService.Instance;

        //// ◆画面初期表示関連メソッド Start ◆////

        /// <summary>
        /// モーダルを表示します。指定の LevelContext に基づき該当メモをロードして表示します。
        /// </summary>
        /// <param name="parent">親パネルコントローラー</param>
        /// <param name="levelContext">メモのキー</param>
        public static void Show(
            MemoPanelController parent, LevelContext levelContext)
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.Show: called");
            // モーダルのインスタンスを取得する
            var modalCtrl = GetInstance(parent, levelContext);
            modalCtrl.Show();

            modalCtrl.UpdateDescriptionScrollView();
            modalCtrl.UpdateMemoScrollView();
        }

        /// <summary>
        /// モーダルを表示します。
        /// </summary>
        public void Show()
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.Show: called");
            try
            {
                var modalStatus = ReferenceEquals(modal, null) ? "modal=null" : "modal!=null";
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.Show: showing modal {modalStatus}");
                modal?.Show(true, true);
                // 画面の左側半分あたりに表示するように位置調整
                RepositionModalToLeftHalf(modal);
            }
            catch (System.Exception ex)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"MemoEditModal.Show: ModalView.Show failed: {ex}; modal may not be visible");
            }
        }
        /// <summary>
        /// モーダルを画面左半分に移動して表示位置を調整します。
        /// </summary>
        private void RepositionModalToLeftHalf(ModalView modal)
        {
            if (modal == null) return;
            try
            {
                var rt = modal.gameObject.GetComponent<RectTransform>();
                if (rt != null)
                {
                    float offsetX = 0f;
                    var parentCanvas = modal.gameObject.GetComponentInParent<Canvas>();
                    if (parentCanvas != null)
                    {
                        var canvasRt = parentCanvas.GetComponent<RectTransform>();
                        if (canvasRt != null)
                        {
                            offsetX = -1f * (canvasRt.rect.width * 0.5f);
                        }
                    }
                    if (offsetX == 0f)
                    {
                        offsetX = -1f * (UnityEngine.Screen.width * 0.5f);
                    }
                    var current = rt.anchoredPosition;
                    rt.anchoredPosition = new Vector2(current.x + offsetX, current.y);
                    if (MapMemo.Plugin.VerboseLogs) MapMemo.Plugin.Log?.Info($"MemoEditModal.RepositionModalToLeftHalf: shifted modal anchoredPosition by {offsetX} (newX={rt.anchoredPosition.x})");
                }
            }
            catch (Exception ex)
            {
                if (Plugin.VerboseLogs) MapMemo.Plugin.Log?.Debug($"MemoEditModal.RepositionModalToLeftHalf: exception {ex}");
            }
        }

        /// <summary>
        /// モーダルのインスタンスを取得または生成する
        /// </summary>
        /// <param name="existingMemoInfo"></param>
        /// <param name="parent"></param>
        /// <param name="key"></param>
        /// <param name="songName"></param>
        /// <param name="songAuthor"></param>
        /// <returns></returns>
        private static MemoEditModalController GetInstance(
            MemoPanelController parent,
            LevelContext levelContext)
        {
            // if (ReferenceEquals(Instance, null) || Instance.modal == null)
            if (ReferenceEquals(Instance, null))
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.GetInstance: creating new modal instance");
                // インスタンスを生成
                Instance = BeatSaberUI.CreateViewController<MemoEditModalController>();
                // 親パネルにアタッチ
                Instance.InitializeModal(parent);
            }
            // 必要なパラメータを設定
            Instance.InitializeParameters(levelContext);
            return Instance;
        }
        /// <summary>
        /// モーダルの初期化処理。BSMLパース、辞書/履歴/キーバインドの読み込み、キー表示の初期化を行います。
        /// </summary>
        /// <param name="parent">親パネルコントローラー</param>
        public void InitializeModal(MemoPanelController parent)
        {
            // BSML をパースしてモーダルにアタッチする
            this.ParseBSML(
                BeatSaberMarkupLanguage.Utilities.GetResourceContent(
                    typeof(MemoEditModalController).Assembly,
                    "MapMemo.Resources.MemoEdit.bsml"),
                    parent.HostGameObject);
            // リソースのロード
            // memoService.LoadResources();

            // ボタンの見た目を整えるヘルパーを呼び出す
            keyHandler.InitializeAppearance();
            MemoSettingsManager.Instance.DescriptionTranslationSettingsChanged += OnDescriptionTranslationSettingsChanged;
            DescriptionTranslation.CurrentTranslationAvailable += RefreshDescriptionTranslation;
            TinyHonyakuRouterDescription.Instance.ReviewRequested += ShowRouterDownload;
        }

        /// <summary>
        /// モーダルのパラメータを初期化します。レベルコンテキストと既存メモ情報を設定します。
        /// </summary>
        /// <param name="levelContext">レベルコンテキスト</param>
        public void InitializeParameters(LevelContext levelContext)
        {
            // 既存のメモを読み込む (LevelContext を使用してキー/曲情報を解決)
            var existingMemoInfo = memoService.LoadMemo(levelContext);

            var memo = existingMemoInfo?.memo ?? "";
            this.lastUpdated.text = existingMemoInfo != null ?
                "Updated:" + this.memoService.FormatLocal(existingMemoInfo.updatedAt) : "";
            this.levelContext = levelContext;
            selectionMatches = true;
            if (autoTranslateDescriptionToggle != null) autoTranslateDescriptionToggle.ReceiveValue();
            // BeatSaver情報を表示
            if (bsrCodeText != null)
            {
                var hash = levelContext.GetLevelHash();
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.InitializeParameters: "
                    + $"Fetching BeatSaver map info for hash '{hash}'");

                var beatSaverMap = BeatSaverManager.Instance.TryGetCache(hash);
                // BeatSaber情報タブを初期化
                InitBeatSaverData();
                if (beatSaverMap != null)
                {
                    // キャッシュヒット時：即座にUIに反映
                    SetBeatSaverData(beatSaverMap);

                    if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.InitializeParameters: "
                        + $"Using cached BeatSaver map info: id='{beatSaverMap.id}' for hash '{hash}'");
                }
                else
                {
                    if (MemoSettingsManager.Instance.BeatSaverAccessMode == "Manual")
                    {
                        if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.InitializeParameters: "
                        + $"BeatSaverAccessMode is 'Manual', skipping BeatSaver data fetch.");
                    }
                    else
                    {
                        memoService.UpdateBeatSaverDataAsync(hash, map =>
                        {
                            if (this.levelContext != levelContext || !selectionMatches) return;
                            // リクエスト成功時：UIに反映
                            SetBeatSaverData(map);
                            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.InitializeParameters: "
                            + $"Using cached BeatSaver map info: id='{map.id}' for hash '{hash}'");
                            UpdateDescriptionScrollView();

                            if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.InitializeParameters: Refreshing instance");
                            // 親パネルの更新
                            if (MemoPanelController.Instance != null) MemoPanelController.Instance.Refresh();
                        },
                        error =>
                        {
                            if (this.levelContext != levelContext || !selectionMatches || this.beatSaverMap != null) return;
                            // エラー時：エラーメッセージを表示
                            bsrCodeText.text = "N/A";
                            descriptionText.text = "N/A";
                            UpdateDescriptionScrollView();
                            if (Plugin.VerboseLogs) Plugin.Log?.Debug("Failed to fetch BeatSaver data: " + error);
                        });
                    }
                }
            }
            // メモ内容を初期化
            if (this.memoText != null)
            {
                this.memoText.richText = true;
                this.memoText.enableWordWrapping = true;
                this.confirmedText = memo ?? "";
                followingText = "";
                this.pendingText = "";
                this.UpdateMemoText();
                UpdateMemoScrollView();
            }
            RefreshQuickButtons();
            // サジェストリストを初期化
            this.suggestionHandler.Clear();
        }

        /// <summary>
        /// BeatSaverデータ表示コンポーネントを初期化します。
        /// </summary>
        private void InitBeatSaverData()
        {
            beatSaverMap = null;
            bsrCodeText.text = "BSR: ";
            if (MemoSettingsManager.Instance.BeatSaverAccessMode == "Manual")
            {
                descriptionText.text = "Manual Mode: Press \"GET LATEST\" to fetch latest data.";
            }
            else
            {
                descriptionText.text = "Loading...";
            }
            lastPublishedAtText.text = "Published date: ";
            levelAuthorText.text = "Mappers: ";
            scoreText.text = "Rating: ";
            dataTimeStampText.text = "";

        }

        /// <summary>
        /// BeatSaverデータをUIコンポーネントに設定します。
        /// </summary>
        /// <param name="beatSaverMap"></param>
        private void SetBeatSaverData(Mapmemo.Models.BeatSaverMap beatSaverMap)
        {
            // 中身の無い情報（id・stats が null）は表示しない（例外で編集画面が開かなくなるため）
            if (!BeatSaverManager.IsUsable(beatSaverMap)) return;
            this.beatSaverMap = beatSaverMap;
            var score = beatSaverMap.stats.score.ToString("P2");
            var upVotes = beatSaverMap.stats.upvotes.ToString("N0");
            var downVotes = beatSaverMap.stats.downvotes.ToString("N0");
            var published = beatSaverMap.lastPublishedAt.ToLocalTime().ToString("yyyy-MM-dd");
            var mappers = levelContext.GetLevelAuthor();

            // スコアに応じてグラデーションする
            var iScore = beatSaverMap.stats.score;
            string gradientColor = UIHelper.Instance.GetMultiGradientColor((int)(iScore * 100));

            bsrCodeText.text = "BSR: " + beatSaverMap.id;
            descriptionText.enableWordWrapping = true;
            RefreshDescriptionTranslation();
            lastPublishedAtText.text = $"<color={gradientColor}>Published date: {published}</color>";
            levelAuthorText.text = $"<color={gradientColor}>Mappers: {mappers}</color>";

            scoreText.text = $"<color={gradientColor}>Rating: {score} (<color=#00FF00>⬆{upVotes}</color> / <color=#FF0000>⬇{downVotes}</color>)</color>";
            dataTimeStampText.text = $"({beatSaverMap.DataTimeStamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")})";

        }

        internal void OnLevelSelected(LevelContext selection)
        {
            if (levelContext == null || modal == null) return;

            var matches = levelContext.GetLevelId() == selection.GetLevelId();
            if (selectionMatches == matches) return;

            selectionMatches = matches;
            DismissDownloadConfirmation();
            RefreshDescriptionTranslation();
        }

        internal void SyncBeatSaverData(LevelContext selection, BeatSaverMap map)
        {
            if (!selectionMatches || levelContext == null || map == null || beatSaverMap == map ||
                levelContext.GetLevelId() != selection.GetLevelId()) return;
            SetBeatSaverData(map);
        }

        [UIComponent("ollama-status-row")] private RectTransform ollamaStatusRow = null;
        [UIComponent("ollama-status")] private TextMeshProUGUI ollamaStatus = null;
        [UIComponent("ollama-review")] private UnityEngine.UI.Button ollamaReview = null;
        [UIComponent("ollama-retry")] private UnityEngine.UI.Button ollamaRetry = null;
        [UIComponent("ollama-download-details")] private TextMeshProUGUI ollamaDownloadDetails = null;
        [UIComponent("ollama-confirm")] private ModalView ollamaConfirm = null;
        private Action<bool> answerDownload;

        [UIAction("ollama-review")]
        private void ReviewModelDownload()
        {
            var settings = MemoSettingsManager.Instance;
            if (!selectionMatches || !settings.AutoTranslateDescription) return;
            var ollama = OllamaDescription.Instance;
            if (settings.UseOllama && ollama.NeedsApproval)
            {
                ollamaDownloadDetails.text = Mapmemo.Networking.OllamaClient.DownloadDetails;
                answerDownload = approved =>
                {
                    if (approved) ollama.Download();
                    else ollama.Cancel();
                };
            }
            else return;
            ollamaDownloadDetails.richText = false;
            ollamaConfirm.Show(true, false);
        }

        [UIAction("ollama-cancel")]
        private void CancelModelDownload() => AnswerDownload(false);

        [UIAction("ollama-download")]
        private void DownloadModel() => AnswerDownload(true);

        private void AnswerDownload(bool approved)
        {
            var answer = answerDownload;
            DismissDownloadConfirmation();
            if (selectionMatches && MemoSettingsManager.Instance.AutoTranslateDescription)
                answer?.Invoke(approved);
        }

        [UIComponent("thr-confirm")] private ModalView routerConfirm = null;
        [UIComponent("thr-intro")] private TextMeshProUGUI routerIntro = null;
        [UIComponent("thr-choice")] private TextMeshProUGUI routerChoiceTitle = null;
        [UIComponent("thr-details")] private TextMeshProUGUI routerDetails = null;
        [UIComponent("thr-note")] private TextMeshProUGUI routerNote = null;
        [UIComponent("thr-prev")] private UnityEngine.UI.Button routerPrevious = null;
        [UIComponent("thr-next")] private UnityEngine.UI.Button routerNext = null;
        [UIComponent("thr-heading")] private TextMeshProUGUI routerHeading = null;
        [UIComponent("thr-confirm-button")] private UnityEngine.UI.Button routerConfirmButton = null;
        private readonly TinyHonyakuRouterDownloadChoice routerChoice = new TinyHonyakuRouterDownloadChoice();
        private bool routerConfirmShown;

        // TinyHonyakuRouter could not translate (or is not installed): the user chooses here, in the game,
        // a model to download or whether to install TinyHonyakuRouter.
        private void ShowRouterDownload()
        {
            // Only while the memo editor is open (Settings shows its own dialog).
            if (this != Instance || routerConfirm == null || !selectionMatches || modal == null || !modal.gameObject.activeInHierarchy) return;
            var router = TinyHonyakuRouterDescription.Instance;
            if (router.NeedsInstall) routerChoice.SetInstall(router.Release);
            else if (router.MissingModel) routerChoice.Set(router.Offers);
            else return;
            DismissDownloadConfirmation();
            routerIntro.text = routerChoice.IntroText(TinyHonyakuRouterDownloadChoice.Intro);
            routerNote.text = routerChoice.NoteText;
            routerHeading.text = routerChoice.Heading;
            routerConfirmButton.GetComponentInChildren<TextMeshProUGUI>(true).text = routerChoice.ConfirmLabel;
            ShowRouterChoice();
            routerConfirmShown = true;
            routerConfirm.Show(true, false);
        }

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
            var install = routerChoice.IsInstall;
            DismissDownloadConfirmation();
            if (install) TinyHonyakuRouterDescription.Instance.DeclineInstall();
        }

        [UIAction("thr-download")]
        private void StartRouterDownload()
        {
            var install = routerChoice.IsInstall;
            var offer = routerChoice.Selected;
            DismissDownloadConfirmation();
            if (!selectionMatches || !MemoSettingsManager.Instance.UseTinyHonyakuRouter) return;
            if (install) TinyHonyakuRouterDescription.Instance.Install();
            else TinyHonyakuRouterDescription.Instance.Download(offer);
        }

        [UIAction("ollama-retry")]
        private void RetryTranslation()
        {
            if (MemoSettingsManager.Instance.UseTinyHonyakuRouter) TinyHonyakuRouterDescription.Instance.Retry();
            else if (MemoSettingsManager.Instance.UseOllama) OllamaDescription.Instance.Retry();
        }

        private void RefreshDescriptionTranslation()
        {
            if (this != Instance || descriptionText == null || beatSaverMap == null) return;

            var original = beatSaverMap.description;
            if (ollamaStatusRow != null)
            {
                var settings = MemoSettingsManager.Instance;
                    var ollama = OllamaDescription.Instance;
                var tinyHonyakuRouter = TinyHonyakuRouterDescription.Instance;
                var status = selectionMatches && settings.AutoTranslateDescription
                    ? settings.UseTinyHonyakuRouter ? tinyHonyakuRouter.Status
                    : settings.UseOllama ? ollama.Status : null
                    : null;
                ollamaStatusRow.gameObject.SetActive(!string.IsNullOrEmpty(status));
                ollamaStatus.richText = false;
                ollamaStatus.text = status ?? "";
                ollamaReview.gameObject.SetActive(!settings.UseTinyHonyakuRouter &&
                    ollama.NeedsApproval);
                ollamaRetry.GetComponentInChildren<TMPro.TextMeshProUGUI>(true).text =
                    settings.UseTinyHonyakuRouter && status == Mapmemo.Networking.TinyHonyakuRouterClient.NotRunning
                    ? Mapmemo.Networking.TinyHonyakuRouterClient.SetupLabel
                    : settings.UseTinyHonyakuRouter && tinyHonyakuRouter.Downloading ? "Stop Download"
                    : settings.UseTinyHonyakuRouter && tinyHonyakuRouter.Installing ? "Stop Install"
                    : settings.UseTinyHonyakuRouter && tinyHonyakuRouter.NeedsInstall ? "Install TinyHonyakuRouter"
                    : settings.UseTinyHonyakuRouter && tinyHonyakuRouter.MissingModel ? "Download Model" : "Retry";
                ollamaRetry.gameObject.SetActive(settings.UseTinyHonyakuRouter ? tinyHonyakuRouter.CanRetry
                    : ollama.CanRetry);
            }
            var text = selectionMatches ? DescriptionTranslation.DisplayText(original) : original;
            descriptionText.text = text ?? "";
            UpdateDescriptionScrollView();
        }

        private void OnDescriptionTranslationSettingsChanged()
        {
            // ソフトリスタート後に残った古いモーダルは、破棄済みの部品に触らない
            if (this != Instance) return;
            DismissDownloadConfirmation();
            if (autoTranslateDescriptionToggle != null)
                autoTranslateDescriptionToggle.ReceiveValue();
            RefreshDescriptionTranslation();
        }

        private void DismissDownloadConfirmation()
        {
            if (routerConfirmShown)
            {
                routerConfirmShown = false;
                routerConfirm.Hide(true);
            }
            if (answerDownload == null) return;
            answerDownload = null;
            ollamaConfirm.Hide(true);
        }

        protected override void OnDestroy()
        {
            var settings = MemoSettingsManager.Instance;
            if (settings != null)
                settings.DescriptionTranslationSettingsChanged -= OnDescriptionTranslationSettingsChanged;
            DescriptionTranslation.CurrentTranslationAvailable -= RefreshDescriptionTranslation;
            TinyHonyakuRouterDescription.Instance.ReviewRequested -= ShowRouterDownload;
            StopStars();
            base.OnDestroy();
        }

        /// <summary>
        /// BSML をパースしてモーダルにアタッチします。
        /// </summary>
        /// <param name="bsml"></param>
        /// <param name="host"></param>
        private void ParseBSML(string bsml, GameObject host)
        {
            BSMLParser.Instance.Parse(bsml, host, this);
            var hostName = host?.name ?? "(null)";
            var modalStatus = ReferenceEquals(modal, null) ? "modal=null" : "modal!=null";
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal: BSML parsed and attached to host '{hostName}' {modalStatus}");
        }

        /// <summary>
        /// BSML パース後の初期化処理。キーコントローラーとサジェストリストコントローラーをセットアップします。
        /// </summary>
        [UIAction("#post-parse")]
        private void OnPostParse()
        {
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal: OnPostParse called — setting up pick list");

            keyHandler = new InputKeyHandler(
                modal.gameObject.GetComponentsInChildren<ClickableText>(true),
                modal.gameObject.GetComponentsInChildren<TextMeshProUGUI>(true)
            );

            suggestionHandler = new SuggestionListHandler(suggestionList);
            suggestionHandler.SuggestionSelected += (value, subtext) =>
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"SuggestList selected: {value}");

                if (string.IsNullOrEmpty(value)) return;
                AppendSelectedString(value, subtext);
                suggestionHandler.Clear();
            };

            // ボタンのクリックリスナーを設定
            keyHandler.SetupKeyClickListeners();
            foreach (var button in modal.GetComponentsInChildren<Button>(true))
            {
                var label = button.GetComponentInChildren<TMP_Text>(true);
                if (label == null || !label.text.StartsWith("quick:", StringComparison.Ordinal)) continue;
                var key = label.text.Substring(6);
                label.richText = true;
                label.text = MemoPresets.Label(key);
                button.onClick.AddListener(() => QuickInput(key));
                if (key == V2Key || key == V3Key || key == ReweightsKey) quickBlockButtons[key] = button;
            }
            modal.gameObject.AddComponent<QuickButtonRefresher>().Owner = this;
        }

        /// <summary>
        /// モーダルが有効化されたときに呼ばれます。ボタンラベルの更新等を行います。
        /// </summary>
        private void OnEnable()
        {
            // モーダルが有効化されたときに呼ばれる
            if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal: OnEnable called");
            // ボタンのラベルを更新する このタイミングではNullReferenceがでる
            // keyController.UpdateAlphaButtonLabels(isShift);
        }

        //// ◆画面初期表示関連メソッド End ◆////

        /// <summary>
        /// 未確定テキストを確定します。
        /// </summary>
        private void CommitMemo()
        {
            // 確定処理
            confirmedText += pendingText;

            pendingText = "";
            if (memoText != null)
            {
                UpdateMemoText();
            }
        }

        /// <summary>
        /// メモ表示テキストを更新します。
        /// </summary>
        private void UpdateMemoText()
        {
            var raw = confirmedText + GetPendingText() + (followingText.Length == 0 ? "" : "<color=#57CEFF>|</color>" + followingText);
            var display = raw.Replace("\n", "↲\n");

            memoText.text = display;
            memoText.ForceMeshUpdate();
        }

        // ...existing code...
        /// <summary>
        /// 保存ボタン押下時の処理。メモを保存して親パネルを更新します。
        /// </summary>
        [UIAction("on-save")]
        public async void OnSave()
        {
            try
            {
                var text = confirmedText + pendingText + followingText;
                var bsrCode = beatSaverMap != null ? beatSaverMap.id : "";
                // メモを保存
                await memoService.SaveMemoAsync(levelContext, text, bsrCode);
                // 最終更新日時の表示を更新
                lastUpdated.text = memoService.FormatLocal(DateTime.UtcNow);
                // 親パネルの反映
                var parentPanelLocal = MemoPanelController.Instance;
                //  入力履歴に追加
                MemoService.Instance.AddHistory(pendingText);
                // 確定状態にする
                CommitMemo();

                // 保存完了メッセージを表示
                UIHelper.Instance.ShowTemporaryMessage(
                    message, "<color=#00FF00>Memo Saved.</color>");
                if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.OnSave: Refreshing instance");
                // 親パネルを更新
                if (parentPanelLocal != null) await parentPanelLocal.Refresh();
            }
            catch (System.Exception ex)
            {
                if (Plugin.VerboseLogs) MapMemo.Plugin.Log?.Debug($"MemoEditModal.OnSave: exception {ex}");
            }
            finally
            {
                // モーダルは閉じずに編集を継続できるようにする
                if (Plugin.VerboseLogs) MapMemo.Plugin.Log?.Info("MemoEditModal.OnSave: keeping modal open after save");
            }
        }

        [UIAction("on-cancel")]
        /// <summary>
        /// キャンセル時の処理（モーダルを非表示にする）。
        /// </summary>
        public void OnCancel()
        {
            DismissDownloadConfirmation();
            if (modal != null)
            {
                modal.Hide(true);
            }
            else
            {
                DismissModal();
            }
        }

        /// <summary>
        /// モーダルを閉じる内部ユーティリティ。
        /// </summary>
        private void DismissModal()
        {
            // 呼び出し側で明示的に閉じたい場合のみ使用。既定では閉じない。
            if (modal != null)
            {
                modal.Hide(true);
            }
            else if (gameObject != null)
            {
                gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// かなキーボードやサジェスト選択から受け取った文字列を未確定入力として追加します。
        /// </summary>
        private void AppendSelectedString(string s, string subText = null)
        {
            pendingText = "";

            if (string.IsNullOrEmpty(s)) return;

            var iter = StringInfo.GetTextElementEnumerator(s);
            while (iter.MoveNext())
            {
                // 行数を超えたら残りの文字も入れない（後ろの小さい文字だけが飛び飛びに入らないように）
                if (!Append(iter.GetTextElement(), false)) break;
            }
            // 履歴に追加
            memoService.AddHistory(s, subText);
            // 確定処理
            CommitMemo();
        }

        /// <summary>
        /// 指定した文字列を現在の未確定テキストに追加します。
        /// 入力制限（行数/文字数）を超えないように制御します。
        /// </summary>
        public bool Append(string s, bool isSuggestUpdate = true)
        {
            if (string.IsNullOrEmpty(s)) return false;

            var escaped = StringUtils.EscapeBsmlTag(s);
            if (OverLimit(confirmedText + pendingText + escaped + followingText)) return false;
            pendingText += escaped;

            // サジェストリストを更新
            if (isSuggestUpdate)
            {
                UpdateSuggestions();
            }
            // テキストコンポーネントを更新
            if (memoText != null)
            {
                UpdateMemoText();
            }
            return true;
        }

        /// <summary>
        /// サジェストリストをクリアします。
        /// </summary>
        private void ClearSuggestions()
        {
            if (suggestionHandler != null)
            {
                suggestionHandler.Clear();
                return;
            }
            suggestionList.Data.Clear();
            suggestionList.TableView.ClearSelection();
            suggestionList.TableView.ReloadData();
        }

        /// <summary>
        /// サジェスト候補を更新します。
        /// </summary>
        private void UpdateSuggestions()
        {
            if (suggestionHandler != null)
            {
                suggestionHandler.UpdateSuggestions(pendingText);
                return;
            }
            suggestionList.Data.Clear();
            suggestionList.TableView.ReloadData();
        }

        /// <summary>
        /// 現在の未確定テキストを装飾して返します。
        /// </summary>
        private string GetPendingText()
        {
            // 未確定テキストが空の場合は空文字を返す
            if (string.IsNullOrEmpty(pendingText)) return "";
            // 未確定テキストを黄色の下線付きで装飾して返す
            return "<color=#FFFF00><u>" + pendingText + "</u></color>";
        }

        /// <summary>
        /// スペース入力ハンドラ（BSML action）。スペースを追加します。
        /// </summary>
        [UIAction("on-char-space")] private void OnCharSpace() => Append(" ");

        /// <summary>
        /// バックスペース操作の処理。未確定文字を優先的に削除し、必要なら確定文字を削除します。
        /// </summary>
        [UIAction("on-char-backspace")]
        private void OnCharBackspace()
        {
            if (pendingText.Length > 0)
            {
                this.pendingText = RemoveLastTextElement(pendingText);
                UpdateMemoText();
                UpdateSuggestions();
                return;
            }

            if (string.IsNullOrEmpty(confirmedText))
            {
                return;
            }

            confirmedText = MemoPresets.Backspace(confirmedText);
            UpdateMemoText();
            UpdateSuggestions();
        }

        /// <summary>
        /// 文字列の最後のテキスト要素（結合文字を考慮）を削除して返します。
        /// </summary>
        private static string RemoveLastTextElement(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            var si = new StringInfo(text);
            int count = si.LengthInTextElements;

            if (count <= 1) return string.Empty;

            return si.SubstringByTextElements(0, count - 1);
        }

        /// <summary>
        /// Shift ボタンのトグル処理（A〜Z ラベルの切替を行う）。
        /// </summary>
        [UIAction("on-char-shift")]
        private void OnCharShift()
        {
            // Shift をトグルして A〜Z ボタン表示を切替
            isShift = !isShift;
            keyHandler.UpdateAlphaButtonLabels(isShift);
        }

        /// <summary>
        /// かなモード切替処理（ひらがな/カタカナの切替）。
        /// </summary>
        [UIAction("on-char-toggle-kana")]
        private void OnCharToggleKana()
        {
            isKanaMode = !isKanaMode;
            keyHandler.UpdateKanaModeButtonLabel(isKanaMode);
        }

        /// <summary>
        /// 濁点/半濁点変換モード切替処理
        /// </summary>
        [UIAction("on-char-toggle-dakuten")]
        private void OnCharToggleDakuten()
        {
            dakutenMode = (dakutenMode + 1) % 3; // 0=無効、1=濁点有効、2=半濁点有効
            keyHandler.UpdateDakutenButtonLabel(dakutenMode);
        }

        /// <summary>
        /// かな変換ボタン押下時の処理
        /// 最後の1文字をカタカナからひらがなに変換しサジェストリストを更新します。
        /// </summary>
        [UIAction("on-char-kana")]
        private void OnCharKana()
        {
            // 最後の1文字をカタカナからひらがなに変換しサジェストリストを更新
            if (pendingText.Length == 0) return;
            var lastChar = pendingText.LastOrDefault().ToString();
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharKana: "
                                + $"lastChar='{lastChar}'");
            if (StringUtils.IsKatakana(lastChar, out string newChar))
            {
                // 最後の文字をひらがなに置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharKana: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
            else if (StringUtils.IsHiragana(lastChar, out string newChar2))
            {
                // 最後の文字をカタカナに置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar2;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharKana: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
        }
        // /// <summary>
        // /// カタカナ変換ボタン押下時の処理
        // /// 最後の1文字をひらがなからカタカナに変換しサジェストリストを更新します。
        // /// </summary>
        // [UIAction("on-char-katakana")]
        // private void OnCharKatakana()
        // {
        //     // 最後の1文字をひらがなからカタカナに変換しサジェストリストを更新
        //     if (pendingText.Length == 0) return;
        //     var lastChar = pendingText.LastOrDefault().ToString();
        //     if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharKatakana: "
        //                         + $"lastChar='{lastChar}'");
        //     if (StringUtils.IsHiragana(lastChar, out string newChar))
        //     {
        //         // 最後の文字をカタカナに置き換える
        //         pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar;
        //         if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharKatakana: "
        //                         + $"pendingText='{pendingText}'");
        //         UpdateMemoText();
        //         UpdateSuggestions();
        //     }
        // }

        [UIAction("on-char-dakuten")]
        private void OnCharDakuten()
        {
            // 最後の文字が濁点の対象だったら濁点に変換しサジェストリストを更新
            // 最後の文字を取得
            if (pendingText.Length == 0) return;
            var lastChar = pendingText.LastOrDefault().ToString();

            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharDakuten: "
                                + $"lastChar='{lastChar}' isKanaMode={isKanaMode}");
            if (StringUtils.IsDakutenConvertible(lastChar, out string newChar))
            {
                // 最後の文字を濁点文字に置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharDakuten: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
        }

        [UIAction("on-char-handakuten")]
        private void OnCharHandakuten()
        {
            // 最後の文字が半濁点の対象だったら半濁点に変換しサジェストリストを更新
            // 最後の文字を取得
            if (pendingText.Length == 0) return;
            var lastChar = pendingText.LastOrDefault().ToString();
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharHandakuten: "
                                + $"lastChar='{lastChar}' isKanaMode={isKanaMode}");
            if (StringUtils.IsHandakutenConvertible(lastChar, out string newChar))
            {
                // 最後の文字を半濁点文字に置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharHandakuten: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
        }
        /// <summary>
        /// 大文字/小文字変換ボタン押下時の処理
        /// </summary>
        [UIAction("on-char-upper-lower")]
        private void OnCharUpperLower()
        {
            // 最後の文字が大文字の英字だったら小文字に、または小文字の英字だったら大文字に変換しサジェストリストを更新
            // 最後の文字を取得
            if (pendingText.Length == 0) return;
            var lastChar = pendingText.LastOrDefault().ToString();
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharUpperLower: "
                                + $"lastChar='{lastChar}'");
            if (StringUtils.IsAlphabetUppercase(lastChar, out string newLowerChar))
            {
                // 最後の文字を小文字に置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newLowerChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharUpperLower: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
            else if (StringUtils.IsAlphabetLowercase(lastChar, out string newUpperChar))
            {
                // 最後の文字を大文字に置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newUpperChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharUpperLower: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
        }
        /// <summary>
        /// 大文字変換ボタン押下時の処理
        /// </summary>
        [UIAction("on-char-lower")]
        private void OnCharLower()
        {
            // 最後の文字が大文字の英字だったら小文字に変換しサジェストリストを更新
            // 最後の文字を取得
            if (pendingText.Length == 0) return;
            var lastChar = pendingText.LastOrDefault().ToString();
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharLower: "
                                + $"lastChar='{lastChar}'");
            if (StringUtils.IsAlphabetUppercase(lastChar, out string newChar))
            {
                // 最後の文字を小文字に置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharLower: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
        }

        [UIAction("on-char-upper")]
        private void OnCharUpper()
        {
            // 最後の文字が小文字の英字だったら大文字に変換しサジェストリストを更新
            // 最後の文字を取得
            if (pendingText.Length == 0) return;
            var lastChar = pendingText.LastOrDefault().ToString();
            if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharUpper: "
                                + $"lastChar='{lastChar}'");
            if (StringUtils.IsAlphabetLowercase(lastChar, out string newChar))
            {
                // 最後の文字を大文字に置き換える
                pendingText = pendingText.Substring(0, pendingText.Length - 1) + newChar;
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharUpper: "
                                + $"pendingText='{pendingText}'");
                UpdateMemoText();
                UpdateSuggestions();
            }
        }

        /// <summary>
        /// 確定ボタン押下時の処理
        /// </summary>
        [UIAction("on-char-enter")]
        private void OnCharEnter()
        {
            if (pendingText.Length > 0)
            {
                // 入力履歴に追加
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.OnCharEnter: "
                                                    + $"adding to history: '{pendingText}'");
                memoService.AddHistory(pendingText);
                // 未確定文字を確定文字にする
                CommitMemo();
                UpdateSuggestions();
            }
            else
            {
                Append("\n");
                CommitMemo();
            }

        }

        /// <summary>
        /// クリアボタン押下時の処理。メモ内容を全削除します。
        /// </summary>
        [UIAction("on-clear")]
        private void OnClear()
        {
            followingText = "";
            confirmedText = "";
            pendingText = "";
            UpdateMemoText();
            UpdateSuggestions();
        }

        /// <summary>
        /// BeatSaverデータ更新ボタン押下時の処理。最新のBeatSaverデータを取得してUIに反映します。
        /// </summary>
        [UIAction("on-update-data")]
        private void OnUpdateData()
        {
            var requestContext = levelContext;
            if (requestContext == null) return;
            var hash = requestContext.GetLevelHash();

            // ユーザーが押したときは、直前の失敗を覚えていても問い合わせる
            memoService.UpdateBeatSaverDataAsync(hash, map =>
            {
                if (levelContext != requestContext || !selectionMatches) return;
                // リクエスト成功時：UIに反映
                SetBeatSaverData(map);
                if (Plugin.VerboseLogs) Plugin.Log?.Info($"MemoEditModal.InitializeParameters: "
                + $"Using cached BeatSaver map info: id='{map.id}' for hash '{hash}'");
                UpdateDescriptionScrollView();

                if (Plugin.VerboseLogs) Plugin.Log?.Info("MemoEditModal.OnUpdateData: Refreshing instance");
                // 親パネルの更新
                if (MemoPanelController.Instance != null) MemoPanelController.Instance.Refresh();
            },
            error =>
            {
                // 表示中の情報があるときは、取得に失敗しても残しておく（BSR だけ N/A にしない）
                if (levelContext != requestContext || !selectionMatches || beatSaverMap != null) return;
                // エラー時：エラーメッセージを表示
                bsrCodeText.text = "N/A";
                if (Plugin.VerboseLogs) Plugin.Log?.Debug("Failed to fetch BeatSaver data: " + error);
            }, force: true);
        }

        /// <summary>
        /// 説明スクロールビューの状態を更新します。
        /// </summary>
        public void UpdateDescriptionScrollView()
        {
            // 2. スクロールビューの状態を更新
            if (descriptionScrollView != null)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info("Updating description scroll view");
                LayoutRebuilder.ForceRebuildLayoutImmediate(descriptionText.rectTransform.parent as RectTransform);
                // 内容のサイズ変更を反映させる（これがないとスクロールバーが古いままになる）
                descriptionScrollView.UpdateContentSize();
            }
        }
        /// <summary>
        /// メモスクロールビューの状態を更新します。
        /// </summary>
        public void UpdateMemoScrollView()
        {
            // 2. スクロールビューの状態を更新
            if (memoScrollView != null)
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Info("Updating memo scroll view");
                LayoutRebuilder.ForceRebuildLayoutImmediate(memoText.rectTransform.parent as RectTransform);
                // 内容のサイズ変更を反映させる（これがないとスクロールバーが古いままになる）
                memoScrollView.UpdateContentSize();
            }
        }
    }
}
