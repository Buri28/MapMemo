using System;
using System.Collections.Generic;
using Mapmemo.Networking;
using UnityEngine;

namespace MapMemo.Domain
{
    // Both views use the same requests and results on Unity's main thread.
    internal static class DescriptionTranslation
    {
        // How long to stop contacting MTranServer after it could not be reached.
        internal const float ServerRetryDelaySeconds = 60f;

        private static readonly Dictionary<(string Source, string Target), string> translations =
            new Dictionary<(string, string), string>();
        // Texts the server answered without a usable translation. Kept until the translation settings change.
        private static readonly HashSet<(string Source, string Target)> rejected =
            new HashSet<(string, string)>();
        private static (string Source, string Target)? inFlight;
        private static int inFlightId;
        private static float inFlightStartedAt;
        private static int requestCount;
        // Only the latest selection waits; older ones are dropped so the current map is translated next.
        private static (string Source, string Target)? queued;
        private static float serverRetryAt;
        // Increased when the settings change, so that failures of requests started before do not count.
        private static int generation;
        private static string currentSource;

        internal static event Action CurrentTranslationAvailable;

        internal static string DisplayText(string source)
        {
            var settings = MemoSettingsManager.Instance;
            if (settings.UseTinyHonyakuRouter && settings.AutoTranslateDescription) return TinyHonyakuRouterDescription.Instance.Display(source);
            if (settings.UseOllama && settings.AutoTranslateDescription) return OllamaDescription.Instance.Display(source);
            return settings.AutoTranslateDescription && !string.IsNullOrWhiteSpace(source) &&
                translations.TryGetValue((source, settings.DescriptionTranslationTarget), out var translation)
                ? translation
                : source;
        }

        /// <summary>
        /// Forgets failed translations so that the next selection asks MTranServer again.
        /// Called when the translation settings change.
        /// </summary>
        internal static void ResetFailures()
        {
            TinyHonyakuRouterDescription.Instance.Reset();
            generation++;
            rejected.Clear();
            serverRetryAt = 0f;
        }

        internal static void SelectSource(string source)
        {
            currentSource = source;
            var settings = MemoSettingsManager.Instance;
            if (settings.UseTinyHonyakuRouter)
            {
                queued = null;
                TinyHonyakuRouterDescription.Instance.Select(source);
                return;
            }
            if (settings.UseOllama)
            {
                queued = null;
                OllamaDescription.Instance.Select(source);
                return;
            }
            if (!settings.AutoTranslateDescription || string.IsNullOrWhiteSpace(source)) return;

            // A request that never finished (for example a stopped coroutine) must not block translation forever.
            if (inFlight.HasValue && Time.realtimeSinceStartup - inFlightStartedAt > MTranClient.TimeoutSeconds + 5f)
                inFlight = null;

            var key = (Source: source, Target: settings.DescriptionTranslationTarget);
            if (!NeedsRequest(key)) return;

            if (inFlight.HasValue)
            {
                queued = key;
                return;
            }

            Start(key);
        }

        private static bool NeedsRequest((string Source, string Target) key) =>
            !translations.ContainsKey(key) && !rejected.Contains(key) && !inFlight.Equals(key) &&
            Time.realtimeSinceStartup >= serverRetryAt;

        private static void Start((string Source, string Target) key)
        {
            var id = ++requestCount;
            var startedGeneration = generation;
            inFlight = key;
            inFlightId = id;
            inFlightStartedAt = Time.realtimeSinceStartup;
            BeatSaverManager.Instance.StartCoroutine(MTranClient.Translate(key.Source, key.Target,
                (translation, failure, error) => Complete(key, id, startedGeneration, translation, failure, error)));
        }

        private static void Complete((string Source, string Target) key, int id, int startedGeneration,
            string translation, TranslationFailure failure, string error)
        {
            if (inFlightId == id) inFlight = null;
            var settings = MemoSettingsManager.Instance;
            if (translation != null)
            {
                translations[key] = translation;
                if (currentSource == key.Source && !settings.UseTinyHonyakuRouter && !settings.UseOllama &&
                    settings.AutoTranslateDescription &&
                    settings.DescriptionTranslationTarget == key.Target)
                    NotifyCurrentTranslationAvailable();
            }
            else
            {
                if (Plugin.VerboseLogs) Plugin.Log?.Debug($"Description translation failed: {error}");
                if (startedGeneration != generation)
                {
                    // The settings changed while this request was running; the new settings get a fresh try.
                }
                else if (failure == TranslationFailure.ServerUnavailable)
                {
                    serverRetryAt = Time.realtimeSinceStartup + ServerRetryDelaySeconds;
                    queued = null;
                }
                else
                {
                    rejected.Add(key);
                }
            }

            if (!queued.HasValue || inFlight.HasValue) return;
            var next = queued.Value;
            queued = null;
            if (next.Source == currentSource && !settings.UseTinyHonyakuRouter && !settings.UseOllama &&
                settings.AutoTranslateDescription &&
                settings.DescriptionTranslationTarget == next.Target && NeedsRequest(next))
                Start(next);
        }

        internal static void NotifyCurrentTranslationAvailable()
        {
            var handlers = CurrentTranslationAvailable;
            if (handlers == null) return;
            // One view failing must not keep the other views from showing the translation.
            foreach (Action handler in handlers.GetInvocationList())
            {
                try
                {
                    handler();
                }
                catch (Exception ex)
                {
                    if (Plugin.VerboseLogs) Plugin.Log?.Debug($"Showing the translation failed: {ex}");
                }
            }
        }
    }
}
