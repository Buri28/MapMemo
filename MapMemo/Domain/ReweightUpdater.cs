using System;
using System.Collections;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MapMemo.UI.Menu;
using MapMemo.Utilities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MapMemo.Domain
{
    /// <summary>
    /// メニューの表示中に、ScoreSaber のリウェイトの記録を裏で取得します。プレイ中は通信・解析を行いません。
    /// 通信・解析・保存は別スレッドで行い、ここではプレイの開始を検知して中断します。
    /// </summary>
    public class ReweightUpdater : MonoBehaviour
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 16 * 1024 * 1024
        };

        internal static ReweightHistory History { get; private set; }

        private CancellationTokenSource cancel;
        private int shownVersion;

        private IEnumerator Start()
        {
            var userData = BeatSaberUtils.GetBeatSaberUserDataPath("MapMemo");
            if (userData == null) yield break;
            History = new ReweightHistory(Path.Combine(userData, "#scoresaber_reweights.json"));

            // 起動直後の読み込みと重ならないように待つ
            yield return new WaitForSecondsRealtime(5f);
            while (true)
            {
                while (InGameplay()) yield return new WaitForSecondsRealtime(1f);

                bool cancelled;
                using (cancel = new CancellationTokenSource())
                {
                    var token = cancel.Token;
                    var task = Task.Run(() => History.Update(Fetch, () => DateTime.UtcNow, ReweightHistory.PageDelay, token));
                    while (!task.IsCompleted)
                    {
                        if (InGameplay()) cancel.Cancel();
                        else ShowNewRecords();
                        yield return new WaitForSecondsRealtime(0.25f);
                    }
                    cancelled = token.IsCancellationRequested;
                    var error = task.Exception?.GetBaseException();
                    if (error != null && Plugin.VerboseLogs) Plugin.Log?.Debug($"ReweightUpdater: {error}");
                }
                cancel = null;
                if (!InGameplay()) ShowNewRecords();
                // 中断したときは、メニューに戻ってから続きを読む。それ以外は、1 時間おきに確認の時期かを見る
                if (!cancelled) yield return new WaitForSecondsRealtime(3600f);
            }
        }

        // 記録が増えたら、選択中の譜面のツールチップに反映する
        private void ShowNewRecords()
        {
            if (shownVersion == History.Version) return;
            shownVersion = History.Version;
            try
            {
                var panel = MemoPanelController.Instance;
                if (panel != null) panel.OnReweightsChanged();
            }
            catch (Exception ex)
            {
                // 表示の失敗で Start が終わると、プレイの開始を検知できなくなる
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"ReweightUpdater: {ex}");
            }
        }

        private void OnApplicationQuit() => cancel?.Cancel();

        private void OnDestroy() => cancel?.Cancel();

        // 通常・ミッション・チュートリアル・マルチプレイのどれでも GameCore が読み込まれる（読み込み中も含む）
        internal static bool InGameplay()
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).name == "GameCore") return true;
            return false;
        }

        private static async Task<string> Fetch(string url, CancellationToken token)
        {
            using (var response = await Http.GetAsync(url, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                return Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
            }
        }
    }
}
