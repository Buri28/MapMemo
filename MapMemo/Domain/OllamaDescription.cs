using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapmemo.Networking;

namespace MapMemo.Domain
{
    // The cover hint and memo editor share a single Ollama operation.
    internal sealed class OllamaDescription
    {
        internal static OllamaDescription Instance { get; } = new OllamaDescription(new OllamaClient());
        private readonly OllamaClient client;

        internal OllamaDescription(OllamaClient client) => this.client = client;
        private readonly Dictionary<(string Text, string Source, string Target), string> Translations =
            new Dictionary<(string, string, string), string>();
        private (string Text, string Source, string Target) current;
        private bool busy;
        private int generation;
        private volatile string progress;

        internal string Status { get; private set; }
        internal bool NeedsApproval { get; private set; }
        internal bool CanRetry => !busy && !NeedsApproval && !string.IsNullOrEmpty(Status);

        internal string Display(string text) =>
            Translations.TryGetValue(Key(text), out var translated) ? translated : text;

        internal void Select(string text)
        {
            current = Key(text);
            if (!busy && !NeedsApproval && string.IsNullOrEmpty(Status) && NeedsTranslation())
                Start(false);
        }

        internal void Download()
        {
            if (NeedsApproval && !busy && NeedsTranslation()) Start(true);
        }

        internal void Cancel()
        {
            if (!NeedsApproval) return;
            NeedsApproval = false;
            SetStatus("Model download cancelled.");
        }

        internal void Retry()
        {
            if (CanRetry && NeedsTranslation()) Start(false);
        }

        internal void Reset()
        {
            generation++;
            NeedsApproval = false;
            Status = null;
            current = default;
        }

        private (string Text, string Source, string Target) Key(string text)
        {
            var settings = MemoSettingsManager.Instance;
            return (text, settings.OllamaSource, settings.DescriptionTranslationTarget);
        }

        private bool NeedsTranslation()
        {
            var settings = MemoSettingsManager.Instance;
            return settings.UseOllama && settings.AutoTranslateDescription &&
                !string.IsNullOrWhiteSpace(current.Text) && !Translations.ContainsKey(current);
        }

        private void Start(bool download)
        {
            busy = true;
            NeedsApproval = false;
            BeatSaverManager.Instance.StartCoroutine(Run(download, generation));
        }

        private IEnumerator Run(bool download, int startedGeneration)
        {
            if (DiscardIfStale(startedGeneration)) yield break;
            SetStatus(download ? "Downloading model…" : "Checking local Ollama…");
            var listed = client.IsInstalled();
            while (!listed.IsCompleted) yield return null;
            if (DiscardIfStale(startedGeneration, listed)) yield break;
            if (!CheckListing(listed)) yield break;
            if (!NeedsTranslation())
            {
                Finish(null);
                yield break;
            }

            if (download && !listed.Result)
            {
                progress = null;
                var pull = client.Pull(message => progress = message);
                while (!pull.IsCompleted)
                {
                    if (startedGeneration == generation && progress != null && progress != Status)
                        SetStatus(progress);
                    yield return null;
                }
                if (DiscardIfStale(startedGeneration, pull)) yield break;
                if (pull.IsFaulted || pull.IsCanceled)
                {
                    Finish(pull.Exception?.GetBaseException().Message ?? "Download cancelled.");
                    yield break;
                }
                listed = client.IsInstalled();
                while (!listed.IsCompleted) yield return null;
                if (DiscardIfStale(startedGeneration, listed)) yield break;
                if (!CheckListing(listed)) yield break;
            }
            if (!NeedsTranslation())
            {
                Finish(null);
                yield break;
            }
            if (!listed.Result)
            {
                NeedsApproval = !download;
                Finish(download ? "Ollama did not list the downloaded model." : "Download required.");
                yield break;
            }

            var key = current;
            var source = DescriptionTranslationLanguages.Options.First(option => option.Code == key.Source);
            var target = DescriptionTranslationLanguages.Options.First(option => option.Code == key.Target);
            SetStatus("Translating with Ollama…");
            var chat = client.Translate(key.Text, source.Code, source.Name, target.Code, target.Name);
            while (!chat.IsCompleted) yield return null;
            if (DiscardIfStale(startedGeneration, chat)) yield break;
            if (chat.IsFaulted || chat.IsCanceled)
            {
                Finish(chat.Exception?.GetBaseException().Message ?? "Ollama translation cancelled.");
                yield break;
            }
            Translations[key] = chat.Result;
            Finish(null);
            if (!busy && NeedsTranslation()) Start(false);
        }

        private bool DiscardIfStale(int startedGeneration, Task finished = null)
        {
            if (startedGeneration == generation) return false;
            // Let an approved pull finish, but discard the obsolete operation's outcome.
            _ = finished?.Exception;
            busy = false;
            if (NeedsTranslation()) Start(false);
            return true;
        }

        private bool CheckListing(Task<bool> listed)
        {
            if (!listed.IsFaulted && !listed.IsCanceled) return true;
            Finish(listed.Exception?.GetBaseException().Message ?? "Ollama model check cancelled.");
            return false;
        }

        private void Finish(string message)
        {
            busy = false;
            SetStatus(message);
        }

        private void SetStatus(string message)
        {
            Status = message;
            DescriptionTranslation.NotifyCurrentTranslationAvailable();
        }
    }
}
