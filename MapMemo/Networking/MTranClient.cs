using System;
using System.Collections;
using System.Text;
using MapMemo.Domain;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Mapmemo.Networking
{
    internal enum TranslationFailure
    {
        None,
        // The server could not be reached, closed the connection without a reply, or did not answer in time.
        ServerUnavailable,
        // The server answered, but not with a usable translation for this text.
        Rejected
    }

    internal static class MTranClient
    {
        private const string Url = "http://127.0.0.1:8989/translate";
        // MTranServer runs on this PC, so a long wait means it is stuck rather than slow.
        internal const float TimeoutSeconds = 15f;

        public static IEnumerator Translate(string description, string target,
            Action<string, TranslationFailure, string> onCompleted)
        {
            // MTranServer uses one target code for both Spanish variants.
            var serverTarget = target == DescriptionTranslationLanguages.SpanishSpain ||
                target == DescriptionTranslationLanguages.SpanishLatinAmerica ? "es" : target;
            var payload = JsonConvert.SerializeObject(new { from = "auto", to = serverTarget, text = description, html = false });
            using (var request = new UnityWebRequest(Url, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.redirectLimit = 0;
                var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                var operation = request.SendWebRequest();
                while (!operation.isDone && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                if (!operation.isDone)
                {
                    request.Abort();
                    onCompleted(null, TranslationFailure.ServerUnavailable,
                        $"Translation timed out after {TimeoutSeconds:0} seconds.");
                }
                else if (request.result == UnityWebRequest.Result.ConnectionError && request.responseCode <= 0)
                {
                    // Includes a refused connection and a connection closed without a reply (curl error 52).
                    onCompleted(null, TranslationFailure.ServerUnavailable,
                        $"Could not get a reply from MTranServer: {request.error}");
                }
                else if (request.responseCode >= 500)
                {
                    // 5xx is usually temporary (for example while the model is loading), so do not give up on this text.
                    onCompleted(null, TranslationFailure.ServerUnavailable,
                        $"MTranServer is not ready (HTTP {request.responseCode}): {request.error}");
                }
                else if (request.result != UnityWebRequest.Result.Success || request.responseCode != 200)
                {
                    onCompleted(null, TranslationFailure.Rejected,
                        $"Translation failed (HTTP {request.responseCode}): {request.error}");
                }
                else
                {
                    var translation = ReadTranslation(request.downloadHandler.text);
                    onCompleted(translation,
                        translation == null ? TranslationFailure.Rejected : TranslationFailure.None,
                        translation == null ? "MTranServer returned no translation." : null);
                }
            }
        }

        private static string ReadTranslation(string json)
        {
            try
            {
                var result = JObject.Parse(json)["result"];
                var text = result?.Type == JTokenType.String ? (string)result : null;
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
