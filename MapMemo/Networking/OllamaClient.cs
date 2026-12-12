using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mapmemo.Networking
{
    internal sealed class OllamaClient
    {
        internal const string DefaultUrl = "http://127.0.0.1:11434";
        internal const string Model = "translategemma:4b";
        internal const string DownloadDetails =
            "Download translategemma:4b?\nEstimated size: about 3.3 GB\nhttps://ollama.com/library/translategemma:4b";
        private static readonly HttpClient Http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false
        }) { Timeout = TimeSpan.FromSeconds(120) };

        private readonly Uri endpoint;
        internal OllamaClient(string url = DefaultUrl)
        {
            endpoint = new Uri(url);
            if (endpoint.Scheme != "http" || (endpoint.Host != "127.0.0.1" && endpoint.Host != "[::1]") ||
                endpoint.UserInfo != "" || endpoint.PathAndQuery != "/" || endpoint.Fragment != "")
                throw new ArgumentException("Ollama requires a loopback URL.", nameof(url));
        }

        internal async Task<bool> IsInstalled()
        {
            string json;
            try
            {
                json = await Http.GetStringAsync(new Uri(endpoint, "/api/tags")).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
            {
                throw new InvalidOperationException(
                    "Start Ollama (ollama serve), or install it from https://ollama.com/download.", ex);
            }
            if (!(JObject.Parse(json)["models"] is JArray models))
                throw new InvalidDataException("Ollama returned an invalid model list.");
            foreach (var model in models)
            {
                if ((string)(model["model"] ?? model["name"]) != Model) continue;
                if (!string.IsNullOrEmpty((string)model["remote_host"]) ||
                    !string.IsNullOrEmpty((string)model["remote_model"]))
                    throw new InvalidDataException("The selected Ollama model is a cloud alias. A local model is required.");
                return true;
            }
            return false;
        }

        internal async Task Pull(Action<string> progress)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "/api/pull")))
            {
                request.Content = Body(new { model = Model, stream = true });
                using (var reply = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    reply.EnsureSuccessStatusCode();
                    using (var reader = new StreamReader(await reply.Content.ReadAsStreamAsync().ConfigureAwait(false)))
                    {
                        bool success = false;
                        while (true)
                        {
                            var read = reader.ReadLineAsync();
                            using (var timeout = new System.Threading.CancellationTokenSource())
                            {
                                if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(120), timeout.Token))
                                        .ConfigureAwait(false) != read)
                                    throw new TimeoutException("Ollama download timed out.");
                                timeout.Cancel();
                            }
                            var line = await read.ConfigureAwait(false);
                            if (line == null) break;
                            if (string.IsNullOrWhiteSpace(line)) continue;
                            var entry = JObject.Parse(line);
                            var error = (string)entry["error"];
                            if (!string.IsNullOrWhiteSpace(error)) throw new InvalidDataException(error);
                            var status = (string)entry["status"];
                            var total = (long?)entry["total"];
                            var completed = (long?)entry["completed"];
                            if (total > 0 && completed.HasValue)
                                progress($"Downloading model… {100.0 * completed.Value / total.Value:0}%");
                            else if (!string.IsNullOrWhiteSpace(status))
                                progress($"Ollama: {status}");
                            success |= status == "success";
                        }
                        if (!success) throw new InvalidDataException("Ollama did not complete the download.");
                    }
                }
            }
        }

        internal async Task<string> Translate(string text, string source, string sourceName, string target, string targetName)
        {
            var prompt =
                $"You are a professional {sourceName} ({source}) to {targetName} ({target}) translator. " +
                $"Your goal is to accurately convey the meaning and nuances of the original {sourceName} text " +
                $"while adhering to {targetName} grammar, vocabulary, and cultural sensitivities.\n" +
                $"Produce only the {targetName} translation, without any additional explanations or commentary. " +
                $"Please translate the following {sourceName} text into {targetName}:\n\n\n{text}";
            using (var body = Body(new { model = Model, stream = false, messages = new[] { new { role = "user", content = prompt } } }))
            using (var reply = await Http.PostAsync(new Uri(endpoint, "/api/chat"), body).ConfigureAwait(false))
            {
                reply.EnsureSuccessStatusCode();
                var json = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                var translation = ((string)JObject.Parse(json)["message"]?["content"])?.Trim();
                if (string.IsNullOrEmpty(translation)) throw new InvalidDataException("Ollama returned no translation.");
                return translation;
            }
        }

        private static StringContent Body(object value) =>
            new StringContent(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json");
    }
}
