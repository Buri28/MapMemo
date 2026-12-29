using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mapmemo.Networking
{
    // TinyHonyakuRouter (the translation hub app) picks the engine and manages models; MapMemo only asks for a translation.
    internal sealed class TinyHonyakuRouterClient
    {
        // TINYHONYAKUROUTER_PORT is for tests only (the installer and TinyHonyakuRouter read the same variable).
        internal static readonly string Url = "http://127.0.0.1:" +
            (int.TryParse(Environment.GetEnvironmentVariable("TINYHONYAKUROUTER_PORT"), out var port) && port > 0 && port < 65536 ? port : 8766);
        // What TinyHonyakuRouter answers in "service" of /health.
        private const string Service = "tinyhonyakurouter";
        internal const string NotRunning = "TinyHonyakuRouter is offline. Choose Install TinyHonyakuRouter or Start TinyHonyakuRouter.";
        private static readonly HttpClient Http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false
        }) { Timeout = TimeSpan.FromSeconds(250) };

        internal static async Task<bool> Ready()
        {
            using (var timeout = new System.Threading.CancellationTokenSource(2500))
            {
                try
                {
                    using (var response = await Http.GetAsync(Url + "/health", timeout.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) return false;
                        var data = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                        return (string)data["service"] == Service && (bool?)data["ok"] == true;
                    }
                }
                catch (Exception) { return false; }
            }
        }

        internal static string SetupLabel => TinyHonyakuRouterInstaller.Installed ? "Start TinyHonyakuRouter" : "Install TinyHonyakuRouter";

        // Only the exe (the Windows version) counts as installed.
        internal static bool Installed(string app) =>
            File.Exists(Path.Combine(app, TinyHonyakuRouterInstaller.Exe));

        private readonly Uri endpoint;
        internal TinyHonyakuRouterClient(string url = null) => endpoint = new Uri(url ?? Url);

        // TinyHonyakuRouter supports English and Japanese only; fail early with a clear message for other targets.
        internal static bool IsSupportedTarget(string target) => target == "en" || target == "ja";

        // Tells TinyHonyakuRouter that MapMemo asks about model downloads in the game: no Windows dialog,
        // and the 409 lists the models that can be downloaded. The value is the language of the texts (English).
        private const string DownloadsHeader = "X-TinyHonyakuRouter-Downloads";

        private static HttpRequestMessage Request(HttpMethod method, Uri uri, object payload = null)
        {
            var request = new HttpRequestMessage(method, uri);
            request.Headers.Add(DownloadsHeader, "en");
            if (payload != null)
                request.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            else if (method == HttpMethod.Post)
                request.Content = new StringContent("", Encoding.UTF8, "application/json");
            return request;
        }

        private async Task<JObject> Send(HttpMethod method, string path, object payload = null)
        {
            HttpResponseMessage reply;
            using (var request = Request(method, new Uri(endpoint, path), payload))
            {
                try
                {
                    reply = await Http.SendAsync(request).ConfigureAwait(false);
                }
                catch (OperationCanceledException ex)
                {
                    throw new InvalidOperationException("TinyHonyakuRouter did not answer in time. Retry.", ex);
                }
                catch (HttpRequestException ex)
                {
                    throw new InvalidOperationException(NotRunning, ex);
                }
            }
            using (reply)
            {
                var json = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                JObject data = null;
                try { data = JObject.Parse(json); } catch (JsonException) { }
                if (!reply.IsSuccessStatusCode)
                    throw new InvalidDataException(
                        $"TinyHonyakuRouter: {(string)data?["error"] ?? reply.ReasonPhrase} (HTTP {(int)reply.StatusCode})");
                return data ?? throw new InvalidDataException("TinyHonyakuRouter returned no data.");
            }
        }

        // The models TinyHonyakuRouter can download so that source → target can be translated (empty when none is needed or possible).
        internal async Task<List<TinyHonyakuRouterOffer>> Offers(string source, string target)
        {
            var data = await Send(HttpMethod.Get, $"/download?source={source}&target={target}").ConfigureAwait(false);
            if (data["downloads"] == null)
                throw new InvalidDataException("This TinyHonyakuRouter cannot download models from MapMemo. Update TinyHonyakuRouter.");
            return TinyHonyakuRouterOffer.List(data["downloads"]);
        }

        // True when an engine in TinyHonyakuRouter can already translate into target.
        internal async Task<bool> HasModel(string target)
        {
            var data = await Send(HttpMethod.Get, "/engines").ConfigureAwait(false);
            return (data["engines"] as JObject)?.Properties()
                .SelectMany(engine => engine.Value as JArray ?? new JArray())
                .OfType<JObject>()
                .Any(item => (bool?)item["available"] == true &&
                    (item["pairs"] as JArray)?.Any(pair => (string)pair.Last == target) == true) == true;
        }

        // Starts the download the user approved in MapMemo. TinyHonyakuRouter downloads one model at a time.
        internal Task<JObject> StartDownload(string id) => Send(HttpMethod.Post, "/download", new { id });

        internal Task<JObject> DownloadState() => Send(HttpMethod.Get, "/download");

        internal Task<JObject> StopDownload() => Send(HttpMethod.Post, "/download/cancel");

        // A one-shot selection keeps the Router's desktop default unchanged.
        internal async Task<string> Translate(string text, string target, string engine = null)
        {
            object payload = new { source = "auto", target, text };
            if (engine != null) payload = new { source = "auto", target, text, engine, model = "default" };
            using (var request = Request(HttpMethod.Post, new Uri(endpoint, "/translate"), payload))
            {
                HttpResponseMessage reply;
                try
                {
                    reply = await Http.SendAsync(request).ConfigureAwait(false);
                }
                catch (OperationCanceledException ex)
                {
                    throw new InvalidOperationException("TinyHonyakuRouter did not answer in time. Retry.", ex);
                }
                catch (HttpRequestException ex)
                {
                    throw new InvalidOperationException(NotRunning, ex);
                }
                using (reply)
                {
                    var json = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                    JObject data = null;
                    try { data = JObject.Parse(json); } catch (JsonException) { }
                    if (!reply.IsSuccessStatusCode)
                    {
                        var message = $"TinyHonyakuRouter: {(string)data?["error"] ?? reply.ReasonPhrase} (HTTP {(int)reply.StatusCode})";
                        var offers = TinyHonyakuRouterOffer.List(data?["downloads"]);
                        if ((int)reply.StatusCode == 409 && offers.Count > 0) throw new TinyHonyakuRouterModelMissing(message, offers);
                        throw new InvalidDataException(message);
                    }
                    var translation = ((string)data?["translation"])?.Trim();
                    if (string.IsNullOrEmpty(translation)) throw new InvalidDataException("TinyHonyakuRouter returned no translation.");
                    return translation;
                }
            }
        }
    }

    // A model TinyHonyakuRouter offers to download (texts in English).
    internal sealed class TinyHonyakuRouterOffer
    {
        internal string Id, Engine, Model, Source, Size, Destination;
        internal bool Background;
        internal bool Setup => Id?.StartsWith("browser:") == true || Id?.StartsWith("libre:") == true;

        internal static List<TinyHonyakuRouterOffer> List(JToken downloads) =>
            (downloads as JArray)?.OfType<JObject>()
                .Where(item => !string.IsNullOrEmpty((string)item["id"]))
                .Select(item => new TinyHonyakuRouterOffer
                {
                    Background = (bool?)item["background"] == true, Id = (string)item["id"], Engine = (string)item["engine"], Model = (string)item["model"],
                    Source = (string)item["source"], Size = (string)item["size"], Destination = (string)item["destination"]
                }).ToList() ?? new List<TinyHonyakuRouterOffer>();
    }

    // No model can translate the text, but TinyHonyakuRouter can download one (the user chooses in the game).
    internal sealed class TinyHonyakuRouterModelMissing : Exception
    {
        internal List<TinyHonyakuRouterOffer> Offers { get; }
        internal TinyHonyakuRouterModelMissing(string message, List<TinyHonyakuRouterOffer> offers) : base(message) => Offers = offers;
    }
}
