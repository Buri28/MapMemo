using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mapmemo.Networking;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MapMemo.Domain
{
    // The cover hint and memo editor share a single TinyHonyakuRouter operation.
    // Models are downloaded only after the user pressed Download in MapMemo's own dialog (never a Windows dialog).
    internal sealed class TinyHonyakuRouterDescription
    {
        internal const string Engine = "TinyHonyakuRouter";
        internal static TinyHonyakuRouterDescription Instance { get; } = new TinyHonyakuRouterDescription(new TinyHonyakuRouterClient());
        private readonly TinyHonyakuRouterClient client;

        internal TinyHonyakuRouterDescription(TinyHonyakuRouterClient client) => this.client = client;
        private readonly Dictionary<(string Text, string Target), string> Translations =
            new Dictionary<(string, string), string>();
        private (string Text, string Target) current;
        private bool busy;
        private bool stopRequested;
        // The settings changed while a request ran: forget its outcome when it ends and ask again.
        private bool resetPending;

        internal string Status { get; private set; }
        internal bool Busy => busy;
        // True while a model download approved in MapMemo runs (the button stops it).
        internal bool Downloading { get; private set; }
        internal bool CanRetry => Downloading || Installing ? !stopRequested : !busy && !string.IsNullOrEmpty(Status);
        // The models TinyHonyakuRouter offered after it could not translate (shown in the download dialog).
        internal List<TinyHonyakuRouterOffer> Offers { get; private set; } = new List<TinyHonyakuRouterOffer>();
        internal bool MissingModel => !busy && Offers.Count > 0;
        // How the last download ended: "ok", or the message shown when it failed or was stopped.
        internal string DownloadResult { get; private set; }

        // Raised when the user should choose a model to download (the memo editor shows its dialog).
        internal event Action ReviewRequested;

        internal string Display(string text) =>
            Translations.TryGetValue(Key(text), out var translated) ? translated : text;

        internal void Select(string text)
        {
            var next = Key(text);
            var changed = !current.Equals(next);
            current = next;
            if (changed && !busy && Offers.Count != 0) Reset();
            if (!busy && string.IsNullOrEmpty(Status) && NeedsTranslation()) Start();
        }

        internal void Retry()
        {
            if (Downloading) StopDownload();
            else if (Installing) StopInstall();
            else if (NeedsInstall) ReviewRequested?.Invoke();
            else if (Status == TinyHonyakuRouterClient.NotRunning) OpenSetup();
            else if (MissingModel) ReviewRequested?.Invoke();
            else if (CanRetry && NeedsTranslation()) Start();
        }

        // TinyHonyakuRouter is not running. When it is installed, start it (no question: nothing is downloaded).
        // Otherwise find the latest release and ask in the game (ReviewRequested with Release set).
        internal void OpenSetup()
        {
            if (busy) return;
            busy = true;
            BeatSaverManager.Instance.StartCoroutine(Prepare());
        }

        // The release the user is asked to install (shown in the dialog), or null.
        internal TinyHonyakuRouterRelease Release { get; private set; }
        internal bool NeedsInstall => !busy && Release != null;
        // True while the approved install runs (the button stops the download).
        internal bool Installing { get; private set; }
        // How the last setup ended: "ok", or the message shown when it failed or was stopped.
        internal string SetupResult { get; private set; }
        private CancellationTokenSource installCancel;
        private volatile string installProgress;

        private IEnumerator Prepare()
        {
            if (TinyHonyakuRouterInstaller.Installed)
            {
                SetStatus("Starting TinyHonyakuRouter…");
                var started = TinyHonyakuRouterInstaller.Start();
                while (!started.IsCompleted) yield return null;
                busy = false;
                SetupResult = started.IsFaulted ? started.Exception.GetBaseException().Message : "ok";
                if (ApplyPendingReset()) yield break;
                if (started.IsFaulted)
                {
                    SetStatus(SetupResult);
                    yield break;
                }
                SetStatus(null);
                if (NeedsTranslation()) Start();
                yield break;
            }
            SetStatus("Checking the TinyHonyakuRouter release…");
            var found = TinyHonyakuRouterInstaller.FindRelease();
            while (!found.IsCompleted) yield return null;
            busy = false;
            if (ApplyPendingReset()) yield break;  // settings changed while checking: no dialog
            if (found.IsFaulted || found.IsCanceled)
            {
                SetupResult = found.Exception?.GetBaseException().Message ?? "Setup cancelled.";
                SetStatus(SetupResult);
                yield break;
            }
            Release = found.Result;
            SetStatus("TinyHonyakuRouter is not installed. Review it and install.");
            ReviewRequested?.Invoke();
        }

        // The user pressed Install in MapMemo. False when something else runs.
        internal bool Install()
        {
            if (busy || Release == null) return false;
            busy = true;
            Installing = true;
            stopRequested = false;
            installCancel = new CancellationTokenSource();
            BeatSaverManager.Instance.StartCoroutine(RunInstall(Release, installCancel.Token));
            return true;
        }

        // The user cancelled the install dialog.
        internal void DeclineInstall()
        {
            if (busy || Release == null) return;
            Release = null;
            SetupResult = "Install cancelled.";
            SetStatus(TinyHonyakuRouterClient.NotRunning);
        }

        internal void StopInstall()
        {
            if (!Installing || stopRequested) return;
            stopRequested = true;
            SetStatus("Stopping the install…");
            installCancel?.Cancel();
        }

        private IEnumerator RunInstall(TinyHonyakuRouterRelease release, CancellationToken cancel)
        {
            installProgress = null;
            SetStatus($"Installing TinyHonyakuRouter {release.Version}…");
            var install = TinyHonyakuRouterInstaller.Install(release, (done, total) =>
                installProgress = $"Installing TinyHonyakuRouter {release.Version}… {done / 1e6:0.0} MB / {total / 1e6:0.0} MB ({done * 100 / Math.Max(total, 1)}%)", cancel);
            while (!install.IsCompleted)
            {
                var progress = installProgress;
                if (!stopRequested && progress != null && progress != Status) SetStatus(progress);
                yield return null;
            }
            if (install.IsFaulted || install.IsCanceled)
            {
                EndInstall(install.IsCanceled || cancel.IsCancellationRequested ? "Install stopped."
                    : install.Exception.GetBaseException().Message, keepRelease: true);
                yield break;
            }
            if (cancel.IsCancellationRequested)
            {
                EndInstall("Install stopped.", keepRelease: true);
                yield break;
            }
            SetStatus("Setting up TinyHonyakuRouter…");
            var startup = TinyHonyakuRouterInstaller.SetupStartup();
            while (!startup.IsCompleted) yield return null;
            var started = TinyHonyakuRouterInstaller.Start();
            while (!started.IsCompleted) yield return null;
            if (started.IsFaulted)
            {
                EndInstall(started.Exception.GetBaseException().Message, keepRelease: false);
                yield break;
            }
            // A warning about start at sign-in stays visible (Retry then translates); without one, translate now.
            EndInstall(startup.Result, keepRelease: false, ok: true);
            if (!busy && startup.Result == null && NeedsTranslation()) Start();
        }

        private void EndInstall(string message, bool keepRelease, bool ok = false)
        {
            busy = false;
            Installing = false;
            stopRequested = false;
            if (!keepRelease) Release = null;
            SetupResult = ok ? "ok" : message;
            if (ApplyPendingReset()) return;
            SetStatus(message);
        }

        // Asks TinyHonyakuRouter which models it can download for the translation target (Settings).
        // The source is the other of English and Japanese.
        internal Task<List<TinyHonyakuRouterOffer>> CheckModels()
        {
            var target = MemoSettingsManager.Instance.DescriptionTranslationTarget;
            if (!TinyHonyakuRouterClient.IsSupportedTarget(target))
                return Task.FromException<List<TinyHonyakuRouterOffer>>(new InvalidOperationException(
                    "TinyHonyakuRouter translates English and Japanese only. Choose English or Japanese as the target."));
            return client.Offers(target == "ja" ? "en" : "ja", target);
        }

        internal Task<bool> HasModel() => client.HasModel(MemoSettingsManager.Instance.DescriptionTranslationTarget);

        // The user pressed Download for this model in MapMemo.
        // False when another translation or download runs (nothing is started).
        internal bool Download(TinyHonyakuRouterOffer offer)
        {
            if (busy || offer == null) return false;
            busy = true;
            Downloading = true;
            stopRequested = false;
            BeatSaverManager.Instance.StartCoroutine(RunDownload(offer));
            return true;
        }

        internal void StopDownload()
        {
            if (!Downloading || stopRequested) return;
            stopRequested = true;
            SetStatus("Stopping the download…");
        }

        internal static string Progress(string model, long done, long? total)
        {
            string Size(long bytes) => bytes >= 1000000000 ? $"{bytes / 1e9:0.0} GB" : $"{bytes / 1e6:0.0} MB";
            if (total.HasValue && total.Value > 0)
                return $"Downloading {model}… {Size(done)} / {Size(total.Value)} ({done * 100 / total.Value}%)";
            return done > 0 ? $"Downloading {model}… {Size(done)} received" : $"Downloading {model}…";
        }

        private IEnumerator RunDownload(TinyHonyakuRouterOffer offer)
        {
            var key = current;
            bool fromTranslation = Offers.Contains(offer);
            if (offer.Setup && !offer.Background)
            {
                EndDownload("Update TinyHonyakuRouter for background setup or choose another engine.");
                yield break;
            }
            var label = offer.Setup ? offer.Engine : offer.Model;
            SetStatus(Progress(label, 0, null));
            var started = client.StartDownload(offer.Id);
            while (!started.IsCompleted) yield return null;
            if (started.IsFaulted || started.IsCanceled)
            {
                EndDownload(started.Exception?.GetBaseException().Message ?? "The download did not start.");
                yield break;
            }
            JObject state = started.Result;
            while (true)
            {
                if ((string)state["id"] != offer.Id)
                {
                    EndDownload("The active download changed. Choose a model again.");
                    yield break;
                }
                if ((string)state["state"] != "running") break;
                // Wait for the server to accept our request before sending Stop.
                if (stopRequested) _ = client.StopDownload().ContinueWith(task => _ = task.Exception);
                else if (state["percent"]?.Type == JTokenType.Integer)
                    SetStatus($"Downloading {label}… ({(int)state["percent"]}%)");
                else SetStatus(Progress(label, (long?)state["done"] ?? 0, (long?)state["total"]));
                var wait = Time.realtimeSinceStartup + 0.5f;
                while (Time.realtimeSinceStartup < wait) yield return null;
                var poll = client.DownloadState();
                while (!poll.IsCompleted) yield return null;
                if (poll.IsFaulted || poll.IsCanceled)
                {
                    EndDownload(poll.Exception?.GetBaseException().Message ?? "Lost the download state.");
                    yield break;
                }
                state = poll.Result;
            }
            if (!current.Equals(key)) resetPending = true;
            if (stopRequested && (string)state["state"] == "ok")
            {
                EndDownload("Download stopped.");
                yield break;
            }
            if ((string)state["state"] != "ok")
            {
                EndDownload((string)state["message"] ?? "The download did not finish.");
                yield break;
            }
            Offers = new List<TinyHonyakuRouterOffer>();
            EndDownload(null);
            if (!busy && NeedsTranslation()) Start(fromTranslation && offer.Setup && current.Equals(key) ? offer.Engine : null);
        }

        private void EndDownload(string message)
        {
            busy = false;
            Downloading = false;
            stopRequested = false;
            DownloadResult = message ?? "ok";
            if (ApplyPendingReset()) return;
            SetStatus(message);
        }

        // Forget the failure so that the next selection asks again (settings changed).
        internal void Reset()
        {
            if (busy)
            {
                resetPending = true;
                return;
            }
            Status = null;
            Offers = new List<TinyHonyakuRouterOffer>();
            Release = null;
        }

        // After a request that started before the settings changed: drop its status and offers, and translate
        // the current selection with the new settings. True when it did.
        private bool ApplyPendingReset()
        {
            if (!resetPending) return false;
            resetPending = false;
            Offers = new List<TinyHonyakuRouterOffer>();
            SetStatus(null);
            if (NeedsTranslation()) Start();
            return true;
        }

        private static (string Text, string Target) Key(string text) =>
            (text, MemoSettingsManager.Instance.DescriptionTranslationTarget);

        private bool NeedsTranslation()
        {
            var settings = MemoSettingsManager.Instance;
            return settings.UseTinyHonyakuRouter && settings.AutoTranslateDescription &&
                !string.IsNullOrWhiteSpace(current.Text) && !Translations.ContainsKey(current);
        }

        private void Start(string engine = null)
        {
            if (!TinyHonyakuRouterClient.IsSupportedTarget(current.Target))
            {
                SetStatus("TinyHonyakuRouter translates English and Japanese only. Choose English or Japanese as the target.");
                return;
            }
            busy = true;
            Offers = new List<TinyHonyakuRouterOffer>();
            Release = null;
            BeatSaverManager.Instance.StartCoroutine(Run(engine));
        }

        private IEnumerator Run(string engine)
        {
            SetStatus("Translating with TinyHonyakuRouter…");
            var key = current;
            var task = client.Translate(key.Text, key.Target, engine);
            while (!task.IsCompleted) yield return null;
            busy = false;
            if (!task.IsFaulted && !task.IsCanceled) Translations[key] = task.Result;
            if (ApplyPendingReset()) yield break;
            if (!key.Equals(current))
            {
                Reset();
                if (NeedsTranslation()) Start();
                yield break;
            }
            if (task.IsFaulted || task.IsCanceled)
            {
                var error = task.Exception?.GetBaseException();
                if (error is TinyHonyakuRouterModelMissing missing)
                {
                    Offers = missing.Offers;
                    SetStatus("No translation model is ready. Download one to translate.");
                    yield break;
                }
                SetStatus(error?.Message ?? "TinyHonyakuRouter translation cancelled.");
                yield break;
            }
            SetStatus(null);
            // The selection may have changed while translating.
            if (NeedsTranslation()) Start();
        }

        private void SetStatus(string message)
        {
            Status = message;
            DescriptionTranslation.NotifyCurrentTranslationAvailable();
        }
    }
}
