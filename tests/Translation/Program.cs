using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MapMemo.Domain;

static class Program
{
    private static OllamaDescription ollama;
    private const string Original = "Hello";
    private static readonly List<string> Statuses = new List<string>();

    static void Main(string[] args)
    {
        // The download dialog breaks long URLs and paths itself (TextMeshPro would widen the dialog instead).
        var url = "Source: Mozilla Remote Settings (model source of Firefox Translations) https://firefox.settings.services.mozilla.com/v1/buckets/main/collections/translations-models-v2/records";
        var wrapped = MapMemo.UI.Common.TinyHonyakuRouterDownloadChoice.Wrap(url);
        Check(wrapped.Split('\n').All(line => line.Length <= MapMemo.UI.Common.TinyHonyakuRouterDownloadChoice.LineLength), "long line: " + wrapped);
        Check(wrapped.Replace("\n", "").Replace(" ", "") == url.Replace(" ", ""), "text lost: " + wrapped);
        var path = @"Saved to: C:\Users\someone\AppData\Local\Temp\thr-mod-screen-qit82c1x\home\.config\tinyhonyakurouter\models\bergamot-en-ja";
        Check(MapMemo.UI.Common.TinyHonyakuRouterDownloadChoice.Wrap(path).Split('\n').All(line => line.Length <= 64), "long path line");
        var choice = new MapMemo.UI.Common.TinyHonyakuRouterDownloadChoice();
        choice.Set(new List<Mapmemo.Networking.TinyHonyakuRouterOffer> { new Mapmemo.Networking.TinyHonyakuRouterOffer { Id = "a", Engine = "builtin", Model = "m1" },
            new Mapmemo.Networking.TinyHonyakuRouterOffer { Id = "b", Engine = "ollama", Model = "m2" } });
        choice.Move(-1);
        Check(choice.Selected.Id == "b" && choice.Title.StartsWith("2 / 2") && choice.Several, "choice cycles");
        foreach (var (json, expected) in new[] {
            ("{}", true), ("{UseOllama:true}", false), ("{UseTinyHonyakuRouter:false,UseOllama:false,UseManagedMTran:true}", true), ("{UseManagedMTran:true}", true),
            ("{UseManagedMTran:true,UseTinyHonyakuRouter:false}", true), ("{UseManagedMTran:true,UseOllama:true}", true), ("{UseOllama:true,UseManagedMTran:true}", true),
            ("{UseTinyHonyakuRouter:false}", false), ("{UseTinyHonyakuRouter:true}", true) })
        {
            var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<Mapmemo.Models.MemoSettingEntity>(json);
            Check(saved.TinyHonyakuRouterSelected == expected, "TinyHonyakuRouter migration " + json);
        }
        InstallerTests.Run();
        // Install or Start label: only the exe (Windows version) counts as installed.
        var app = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mapmemo-thr-" + Guid.NewGuid().ToString("N"));
        try
        {
            System.IO.Directory.CreateDirectory(app);
            System.IO.File.WriteAllText(System.IO.Path.Combine(app, "README.md"), "");
            Check(!Mapmemo.Networking.TinyHonyakuRouterClient.Installed(app), "app without the exe counted as installed");
            System.IO.File.WriteAllText(System.IO.Path.Combine(app, "TinyHonyakuRouter.exe"), "");
            Check(Mapmemo.Networking.TinyHonyakuRouterClient.Installed(app), "exe not counted as installed");
        }
        finally { if (System.IO.Directory.Exists(app)) System.IO.Directory.Delete(app, true); }
        var mode = args[0];
        if (mode.StartsWith("tinyhonyakurouter-"))
        {
            var service = new TinyHonyakuRouterDescription(new Mapmemo.Networking.TinyHonyakuRouterClient(args[1]));
            MemoSettingsManager.Instance.UseTinyHonyakuRouter = true;
            MemoSettingsManager.Instance.AutoTranslateDescription = true;
            DescriptionTranslation.CurrentTranslationAvailable += () => Statuses.Add(service.Status);
            service.Select(Original);
            if (mode == "tinyhonyakurouter-matrix")
            {
                if (args[2] == "ready")
                {
                    Until(() => service.Display(Original) == "Translated");
                    return;
                }
                Until(() => service.MissingModel);
                var selected = service.Offers[0];
                Check(service.Download(selected), "approval");
                if (args[2] == "stop")
                {
                    Until(() => service.Status?.Contains("50%") == true);
                    service.StopDownload();
                }
                Until(() => !service.Busy);
                if (args[2] == "ok")
                {
                    Until(() => service.Display(Original) == "Translated");
                    Check(Statuses.Exists(s => s?.Contains("50%") == true), "progress");
                }
                else
                {
                    Check(service.MissingModel && service.Display(Original) == Original, "alternatives lost");
                    Check(service.Status == args[2], service.Status);
                }
                return;
            }
            if (mode == "tinyhonyakurouter-ready") Until(() => service.Display(Original) == "Translated");
            else if (mode == "tinyhonyakurouter-reset")
            {
                // The settings change while the request runs: its "no model" answer is dropped and the text is asked again.
                service.Reset();
                Until(() => service.MissingModel);
                Check(service.Status.StartsWith("No translation model"), "second answer not shown");
            }
            else if (mode == "tinyhonyakurouter-stop-early")
            {
                Until(() => service.MissingModel);
                service.Download(service.Offers[0]);
                service.Retry();  // Stop before TinyHonyakuRouter answered the start
                Check(!service.CanRetry, "stop pressed twice");
                Until(() => !service.Downloading);
                Check(service.Status == "Stopped." && service.DownloadResult == "Stopped." && service.Display(Original) == Original,
                    "early stop not applied: " + service.Status);
            }
            else if (mode == "tinyhonyakurouter-download" || mode == "tinyhonyakurouter-stop")
            {
                // The model is chosen and approved in MapMemo; nothing is downloaded before Download.
                Until(() => service.MissingModel);
                Check(service.Offers.Count == 2 && service.Offers[0].Id == "builtin" && service.Offers[1].Size == "About 3.3 GB",
                    "offers not read");
                var reviewed = 0;
                service.ReviewRequested += () => reviewed++;
                service.Retry();
                Check(reviewed == 1 && !service.Busy, "the retry button did not open the download dialog");
                service.Download(service.Offers[0]);
                service.Download(service.Offers[0]);
                if (mode == "tinyhonyakurouter-download")
                {
                    Until(() => service.Display(Original) == "Translated");
                    Check(Statuses.Exists(status => status != null && status.Contains("(50%)")), "missing progress");
                    Check(!service.Downloading && service.Status == null && service.DownloadResult == "ok", "download state left over");
                }
                else
                {
                    Until(() => service.Status != null && service.Status.Contains("(50%)"));
                    Check(service.Downloading && service.CanRetry, "no stop button while downloading");
                    service.Retry();
                    Until(() => !service.Downloading);
                    Check(service.Status == "Stopped." && service.Display(Original) == Original, "stop not reported");
                }
            }
            else
            {
                Until(() => service.CanRetry);
                Check(service.Display(Original) == Original, "TinyHonyakuRouter failed to keep original");
                if (mode == "tinyhonyakurouter-offline")
                    Check(service.Status == Mapmemo.Networking.TinyHonyakuRouterClient.NotRunning, "missing setup action");
                else Check(service.MissingModel, "missing model action");
            }
            return;
        }
        ollama = new OllamaDescription(new Mapmemo.Networking.OllamaClient(args[1]));
        var settings = MemoSettingsManager.Instance;
        settings.UseOllama = mode != "mtran";
        settings.AutoTranslateDescription = true;
        DescriptionTranslation.CurrentTranslationAvailable += () => Statuses.Add(ollama.Status);
        if (settings.UseOllama) ollama.Select(Original);
        else DescriptionTranslation.SelectSource(Original);

        if (mode == "mtran" || mode == "installed")
        {
            Until(() => Display() == "Translated");
            return;
        }

        if (mode == "offline")
        {
            Until(() => ollama.CanRetry);
            Check(ollama.Status.Contains("ollama serve"), "missing startup instructions");
            Check(Display() == Original, "original changed");
            return;
        }

        if (mode == "settings-after-failure" || mode == "settings-before-failure")
        {
            if (mode == "settings-after-failure")
                Until(() => ollama.CanRetry);
            else
            {
                BeatSaverManager.Instance.Step();
                Console.WriteLine("listing started");
                Check(Console.ReadLine() == "continue", "missing driver response for the delayed listing");
            }

            settings.OllamaSource = "fr";
            ollama.Reset();
            ollama.Select(Original);
            Check(!ollama.CanRetry && !ollama.NeedsApproval, "obsolete Ollama status survived the settings change");
            Console.WriteLine("settings changed");
            Until(() => Display() == "Translated");
            Check(!ollama.CanRetry && !ollama.NeedsApproval, "obsolete Ollama status returned");
            return;
        }

        Until(() => ollama.NeedsApproval);
        Check(Display() == Original, "original changed before approval");
        Console.WriteLine("approval pending");
        Check(Console.ReadLine() == "continue", "missing test driver approval");
        if (mode == "cancel")
        {
            ollama.Cancel();
            ollama.Select("Next map");
            Check(ollama.CanRetry, "cancel did not keep the original");
            Check(Display() == Original, "original changed after cancel");
            return;
        }

        ollama.Download();
        ollama.Download();
        if (mode == "failed")
        {
            Until(() => ollama.CanRetry);
            Check(ollama.Status.Contains("mock pull error"), "missing pull error");
            Check(Display() == Original, "original changed after failure");
            Console.WriteLine("retry pending");
            Check(Console.ReadLine() == "continue", "missing test driver retry");
            ollama.Retry();
            Until(() => ollama.NeedsApproval);
            Console.WriteLine("approval pending");
            Check(Console.ReadLine() == "continue", "missing approval for retry");
            ollama.Download();
        }
        Until(() => Display() == "Translated");
        if (mode != "shared") Check(Statuses.Exists(status => status != null && status.Contains("50%")), "missing progress");
    }

    private static string Display() => MemoSettingsManager.Instance.UseOllama
        ? ollama.Display(Original)
        : DescriptionTranslation.DisplayText(Original);

    private static void Until(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            BeatSaverManager.Instance.Step();
            Thread.Sleep(5);
        }
        Check(done(), "translation flow timed out: " + ollama?.Status);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

namespace MapMemo.Domain
{
    internal sealed class MemoSettingsManager
    {
        internal static MemoSettingsManager Instance { get; } = new MemoSettingsManager();
        internal bool UseOllama { get; set; }
        internal bool UseTinyHonyakuRouter { get; set; }
        internal bool AutoTranslateDescription { get; set; }
        internal string OllamaSource { get; set; } = "en";
        internal string DescriptionTranslationTarget => "ja";
    }

    internal sealed class BeatSaverManager
    {
        internal static BeatSaverManager Instance { get; } = new BeatSaverManager();
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        internal void StartCoroutine(IEnumerator routine) => routines.Add(routine);
        internal void Step()
        {
            foreach (var routine in routines.ToArray())
                if (!routine.MoveNext()) routines.Remove(routine);
        }
    }

    internal static class Plugin
    {
        internal static bool VerboseLogs => false;
        internal static Logger Log => null;
        internal sealed class Logger { public void Debug(string message) { } }
    }
}

// Minimal Unity adapters let the real MTran coroutine use the driver's HTTP mock.
namespace UnityEngine
{
    internal static class Time
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        internal static float realtimeSinceStartup => (float)Clock.Elapsed.TotalSeconds;
    }
}

namespace UnityEngine.Networking
{
    internal sealed class UploadHandlerRaw
    {
        internal readonly byte[] Body;
        public UploadHandlerRaw(byte[] body) => Body = body;
    }

    internal sealed class DownloadHandlerBuffer { public string text; }

    internal sealed class UnityWebRequest : IDisposable
    {
        internal const string kHttpVerbPOST = "POST";
        internal enum Result { Success, ConnectionError, ProtocolError }
        private readonly string url;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly HttpClient http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        public UploadHandlerRaw uploadHandler;
        public DownloadHandlerBuffer downloadHandler;
        public int redirectLimit;
        public Result result;
        public long responseCode;
        public string error => result == Result.Success ? null : "Mock request failed";
        public UnityWebRequest(string url, string verb) => this.url = url;
        public void SetRequestHeader(string name, string value) { }
        public void Abort() => cancellation.Cancel();
        public void Dispose() { cancellation.Dispose(); http.Dispose(); }
        public Operation SendWebRequest() => new Operation(Send());

        private async Task Send()
        {
            // Keep the real MTran path and body while routing to the driver's reserved port.
            var target = new UriBuilder(url) { Port = int.Parse(Environment.GetEnvironmentVariable("MAPMEMO_TEST_PORT")) };
            using var body = new ByteArrayContent(uploadHandler.Body);
            using var response = await http.PostAsync(target.Uri, body, cancellation.Token);
            responseCode = (int)response.StatusCode;
            result = response.IsSuccessStatusCode ? Result.Success : Result.ProtocolError;
            downloadHandler.text = await response.Content.ReadAsStringAsync();
        }

        internal sealed class Operation
        {
            private readonly Task task;
            internal Operation(Task task) => this.task = task;
            public bool isDone => task.IsCompleted;
        }
    }
}


// The in-game installer of TinyHonyakuRouter against a loopback "GitHub" (release JSON and ZIPs).
static class InstallerTests
{
    static byte[] Zip(params (string Name, string Text)[] files)
    {
        using var memory = new System.IO.MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(memory, System.IO.Compression.ZipArchiveMode.Create, true))
            foreach (var (name, text) in files)
            {
                using var writer = new System.IO.StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        return memory.ToArray();
    }

    static string Sha(byte[] data) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).ToLowerInvariant();

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("installer: " + message);
    }

    static Exception Fails(Func<Task> action)
    {
        try { action().GetAwaiter().GetResult(); }
        catch (Exception ex) { return ex; }
        return null;
    }

    internal static void Run()
    {
        var good = Zip(("TinyHonyakuRouter.exe", "exe"), ("bergamot/host.html", "h"), ("bergamot/bergamot-translator-worker.wasm", "w"), ("LICENSE", "l"));
        var notWindows = Zip(("TinyHonyakuRouter.exe", "exe"), ("src/x.py", "x"));
        var escape = Zip(("TinyHonyakuRouter.exe", "exe"), ("bergamot/host.html", "h"), ("bergamot/bergamot-translator-worker.wasm", "w"), ("../outside.txt", "x"));
        var files = new Dictionary<string, byte[]> { ["/good.zip"] = good, ["/notwindows.zip"] = notWindows, ["/escape.zip"] = escape };
        var listener = new System.Net.HttpListener();
        var port = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        port.Start();
        var number = ((System.Net.IPEndPoint)port.LocalEndpoint).Port;
        port.Stop();
        var origin = $"http://localhost:{number}";
        listener.Prefixes.Add(origin + "/");
        listener.Start();
        string release = null;
        var serving = Task.Run(() =>
        {
            while (listener.IsListening)
            {
                System.Net.HttpListenerContext context;
                try { context = listener.GetContext(); } catch (Exception) { return; }
                var path = context.Request.Url.AbsolutePath;
                var body = path == "/release" && release != null ? System.Text.Encoding.UTF8.GetBytes(release)
                    : files.TryGetValue(path, out var data) ? data : null;
                context.Response.StatusCode = body == null ? 404 : 200;
                if (body != null) context.Response.OutputStream.Write(body, 0, body.Length);
                context.Response.Close();
            }
        });
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mapmemo-install-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("TINYHONYAKUROUTER_INSTALL_ROOT", root);
        Environment.SetEnvironmentVariable("TINYHONYAKUROUTER_RELEASE_API", origin + "/release");
        try
        {
            string Asset(string name, string file, byte[] data, string url = null) =>
                $"{{\"name\":\"{name}\",\"size\":{data.Length},\"digest\":\"sha256:{Sha(data)}\",\"browser_download_url\":\"{url ?? origin + file}\"}}";
            Mapmemo.Networking.TinyHonyakuRouterRelease Find() =>
                Mapmemo.Networking.TinyHonyakuRouterInstaller.FindRelease().GetAwaiter().GetResult();
            // No release yet (the repository answers 404): a clear message, nothing installed.
            Check(Fails(() => Mapmemo.Networking.TinyHonyakuRouterInstaller.FindRelease())?.Message.Contains("No TinyHonyakuRouter release") == true, "404 message");
            // Only the Windows ZIP with a digest, from the release's own server.
            release = "{\"tag_name\":\"v9.9.9\",\"assets\":[" + Asset("TinyHonyakuRouter-9.9.9.zip", "/good.zip", good) + "," +
                Asset("Windows-TinyHonyakuRouter-9.9.9.zip", "/good.zip", good, "https://example.com/good.zip") + "," +
                Asset("Windows-TinyHonyakuRouter-9.9.9.zip", "/good.zip", good) + "]}";
            var found = Find();
            Check(found.Version == "v9.9.9" && found.Url == origin + "/good.zip" && found.Size == good.Length && found.Sha256 == Sha(good), "release choice");
            // A wrong digest: nothing is placed and the work folder is removed.
            var bad = new Mapmemo.Networking.TinyHonyakuRouterRelease { Version = "v9", Name = found.Name, Url = found.Url, Size = good.Length, Sha256 = new string('0', 64) };
            Check(Fails(() => Mapmemo.Networking.TinyHonyakuRouterInstaller.Install(bad, null, default)) is System.IO.InvalidDataException, "digest checked");
            Check(!System.IO.Directory.Exists(Mapmemo.Networking.TinyHonyakuRouterInstaller.App), "nothing placed after a bad digest");
            Check(System.IO.Directory.GetDirectories(root).Length == 0, "work folder left");
            // Not the Windows version, or a file outside the folder: refused.
            Release(notWindows, "/notwindows.zip", "not the Windows version");
            Release(escape, "/escape.zip", "outside its folder");
            Check(!System.IO.File.Exists(System.IO.Path.Combine(root, "outside.txt")), "file written outside");
            // The good ZIP: unpacked whole into app, with progress.
            long seen = 0;
            Mapmemo.Networking.TinyHonyakuRouterInstaller.Install(found, (done, total) => seen = done, default).GetAwaiter().GetResult();
            Check(Mapmemo.Networking.TinyHonyakuRouterInstaller.Installed && seen == good.Length, "installed");
            Check(System.IO.File.Exists(System.IO.Path.Combine(Mapmemo.Networking.TinyHonyakuRouterInstaller.App, "bergamot", "host.html")), "bergamot unpacked");
            // An app folder without the exe is not ours: left as it is.
            System.IO.Directory.Delete(Mapmemo.Networking.TinyHonyakuRouterInstaller.App, true);
            System.IO.Directory.CreateDirectory(Mapmemo.Networking.TinyHonyakuRouterInstaller.App);
            System.IO.File.WriteAllText(System.IO.Path.Combine(Mapmemo.Networking.TinyHonyakuRouterInstaller.App, "mine.txt"), "keep");
            Check(Fails(() => Mapmemo.Networking.TinyHonyakuRouterInstaller.Install(found, null, default))?.Message.Contains("has no TinyHonyakuRouter.exe") == true, "foreign app");
            Check(System.IO.File.Exists(System.IO.Path.Combine(Mapmemo.Networking.TinyHonyakuRouterInstaller.App, "mine.txt")), "foreign app touched");
            // Stop: the download is cancelled and nothing is placed.
            System.IO.Directory.Delete(Mapmemo.Networking.TinyHonyakuRouterInstaller.App, true);
            using (var stop = new System.Threading.CancellationTokenSource())
            {
                stop.Cancel();
                Check(Fails(() => Mapmemo.Networking.TinyHonyakuRouterInstaller.Install(found, null, stop.Token)) is OperationCanceledException, "stop");
            }
            Check(!System.IO.Directory.Exists(Mapmemo.Networking.TinyHonyakuRouterInstaller.App), "nothing placed after stop");
            // Stop pressed when the whole ZIP has arrived (before unpacking): nothing is placed, work folder removed.
            using (var late = new System.Threading.CancellationTokenSource())
            {
                Check(Fails(() => Mapmemo.Networking.TinyHonyakuRouterInstaller.Install(found, (done, total) => { if (done == total) late.Cancel(); }, late.Token)) is OperationCanceledException, "late stop");
            }
            Check(!System.IO.Directory.Exists(Mapmemo.Networking.TinyHonyakuRouterInstaller.App), "nothing placed after a late stop");
            Check(System.IO.Directory.GetDirectories(root).Length == 0, "work folder left after a late stop");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TINYHONYAKUROUTER_INSTALL_ROOT", null);
            Environment.SetEnvironmentVariable("TINYHONYAKUROUTER_RELEASE_API", null);
            listener.Stop();
            if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true);
        }

        void Release(byte[] data, string file, string message)
        {
            var info = new Mapmemo.Networking.TinyHonyakuRouterRelease { Version = "v9", Name = "Windows-TinyHonyakuRouter-9.zip", Url = origin + file, Size = data.Length, Sha256 = Sha(data) };
            var error = Fails(() => Mapmemo.Networking.TinyHonyakuRouterInstaller.Install(info, null, default));
            Check(error?.Message.Contains(message) == true, message + ": " + error?.Message);
            Check(!System.IO.Directory.Exists(Mapmemo.Networking.TinyHonyakuRouterInstaller.App), "placed: " + message);
        }
    }
}
