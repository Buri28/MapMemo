using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Mapmemo.Networking
{
    // The Windows version of TinyHonyakuRouter that GitHub offers (the latest release).
    internal sealed class TinyHonyakuRouterRelease
    {
        internal string Version, Name, Url, Sha256;
        internal long Size;
    }

    // Installs and starts TinyHonyakuRouter from MapMemo, after the user pressed Install in the game.
    // Same steps as the shared installer of Stats (tinyhonyakurouter_setup.py): the Windows ZIP of the latest GitHub release,
    // checked with its published size and SHA-256, unpacked whole into %LOCALAPPDATA%\TinyHonyakuRouter\app, then
    // "TinyHonyakuRouter.exe --setup-startup" (start at sign-in, first install only) and "--startup" (tray only).
    internal static class TinyHonyakuRouterInstaller
    {
        internal const string Name = "TinyHonyakuRouter";
        internal const string Exe = "TinyHonyakuRouter.exe";
        internal const string Repository = "Buri28/TinyHonyakuRouter";
        internal const string RepositoryPage = "https://github.com/" + Repository;
        private const string LatestRelease = "https://api.github.com/repos/" + Repository + "/releases/latest";
        // Files every Windows-version ZIP has.
        internal static readonly string[] ExeFiles = { Exe, "bergamot/host.html", "bergamot/bergamot-translator-worker.wasm" };
        // Windows-TinyHonyakuRouter-<version>.zip. Not the source ZIP or the OPUS-MT add-on.
        private static readonly Regex Asset = new Regex(@"^Windows-TinyHonyakuRouter-[0-9][0-9A-Za-z._-]*\.zip$");

        internal const string Description =
            "TinyHonyakuRouter runs on this PC (127.0.0.1).\n" +
            "It translates between English and Japanese for apps like MyBeatSaberStats and MapMemo.\n" +
            "You choose the translation engine.";
        internal const string StartupNote =
            "TinyHonyakuRouter starts at Windows sign-in after the first install.\n" +
            "Use the tray menu to turn this off.";

        // Tests only: another install folder and a loopback release API (same idea as TINYHONYAKUROUTER_PORT).
        internal static string Root => Environment.GetEnvironmentVariable("TINYHONYAKUROUTER_INSTALL_ROOT") is string root && root.Length > 0
            ? root
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
        internal static string App => Path.Combine(Root, "app");
        private static string ReleaseApi
        {
            get
            {
                var test = Environment.GetEnvironmentVariable("TINYHONYAKUROUTER_RELEASE_API");
                return !string.IsNullOrEmpty(test) && Uri.TryCreate(test, UriKind.Absolute, out var uri) && uri.IsLoopback ? test : LatestRelease;
            }
        }

        internal static bool Installed => File.Exists(Path.Combine(App, Exe));

        private static readonly HttpClient Http = CreateHttp();

        private static HttpClient CreateHttp()
        {
            var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true, UseProxy = true }) { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MapMemo");  // GitHub needs a User-Agent
            return http;
        }

        // Where the ZIP may come from: GitHub's release download (or the test API's own server).
        private static bool AllowedSource(string url)
        {
            if (ReleaseApi == LatestRelease)
                return url.StartsWith(RepositoryPage + "/releases/download/", StringComparison.Ordinal);
            var api = new Uri(ReleaseApi);
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback && uri.Port == api.Port;
        }

        internal static async Task<TinyHonyakuRouterRelease> FindRelease()
        {
            JObject data;
            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                using (var reply = await Http.GetAsync(ReleaseApi, timeout.Token).ConfigureAwait(false))
                {
                    if (!reply.IsSuccessStatusCode)
                        throw new InvalidOperationException(
                            $"No TinyHonyakuRouter release is available on GitHub (HTTP {(int)reply.StatusCode}). See {RepositoryPage}");
                    data = JObject.Parse(await reply.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
            {
                throw new InvalidOperationException("Could not reach GitHub to find TinyHonyakuRouter. Check the connection and retry.", ex);
            }
            foreach (var asset in (data["assets"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var name = (string)asset["name"] ?? "";
                var url = (string)asset["browser_download_url"] ?? "";
                var digest = (string)asset["digest"] ?? "";
                var size = (long?)asset["size"] ?? 0;
                if (Asset.IsMatch(name) && AllowedSource(url) && digest.StartsWith("sha256:") && digest.Length == 71 && size > 0)
                    return new TinyHonyakuRouterRelease
                    {
                        Version = (string)data["tag_name"] ?? "", Name = name, Url = url, Size = size, Sha256 = digest.Substring(7).ToLowerInvariant()
                    };
            }
            throw new InvalidOperationException("No TinyHonyakuRouter Windows ZIP with a published SHA-256 digest is available.");
        }

        // Download, check and unpack into App. progress(received, size) runs on a worker thread.
        internal static async Task Install(TinyHonyakuRouterRelease release, Action<long, long> progress, CancellationToken cancel)
        {
            if (Installed) return;
            if (Directory.Exists(App))  // not ours (this installer puts app in place whole): leave it as it is
                throw new IOException($"{App} exists but has no {Exe}. Delete or rename it, then retry.");
            if (!AllowedSource(release.Url)) throw new InvalidOperationException("The TinyHonyakuRouter ZIP is not from its GitHub release.");
            Directory.CreateDirectory(Root);
            var stage = Path.Combine(Root, ".install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                var archive = Path.Combine(stage, Name + ".zip");
                using (var reply = await Http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
                using (cancel.Register(reply.Dispose))  // net48 reads may ignore the token on a stalled connection
                {
                    reply.EnsureSuccessStatusCode();
                    using (var input = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = File.Create(archive))
                    using (var sha = SHA256.Create())
                    {
                        var buffer = new byte[65536];
                        long received = 0;
                        int read;
                        while ((read = await input.ReadAsync(buffer, 0, buffer.Length, cancel).ConfigureAwait(false)) > 0)
                        {
                            cancel.ThrowIfCancellationRequested();
                            received += read;
                            if (received > release.Size) throw new InvalidDataException("The TinyHonyakuRouter ZIP exceeds its published size.");
                            sha.TransformBlock(buffer, 0, read, null, 0);
                            await output.WriteAsync(buffer, 0, read, cancel).ConfigureAwait(false);
                            progress?.Invoke(received, release.Size);
                        }
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        var hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                        if (received != release.Size || hash != release.Sha256)
                            throw new InvalidDataException("The TinyHonyakuRouter ZIP failed the integrity check.");
                    }
                }
                cancel.ThrowIfCancellationRequested();
                var unpacked = Path.Combine(stage, "app");
                Unpack(archive, unpacked);
                cancel.ThrowIfCancellationRequested();  // Stop Install while unpacking: put nothing in place
                if (Directory.Exists(App))
                {
                    if (Installed) return;  // installed meanwhile (Stats): keep it
                    throw new IOException($"{App} exists but has no {Exe}. Delete or rename it, then retry.");
                }
                Directory.Move(unpacked, App);
            }
            finally
            {
                try { Directory.Delete(stage, true); } catch (Exception) { }
            }
        }

        internal static void Unpack(string archive, string folder)
        {
            var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            using (var zip = ZipFile.OpenRead(archive))
            {
                var names = zip.Entries.Select(entry => entry.FullName.Replace('\\', '/')).ToList();
                if (!ExeFiles.All(names.Contains))
                    throw new InvalidDataException($"The ZIP is not the Windows version of TinyHonyakuRouter ({string.Join(", ", ExeFiles)} are needed).");
                foreach (var entry in zip.Entries)
                {
                    var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The TinyHonyakuRouter ZIP has a file outside its folder: " + entry.FullName);
                    if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                    {
                        Directory.CreateDirectory(target);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, false);
                }
            }
        }

        // Start at sign-in once per user (the exe records it and later installs keep what the user chose).
        // Returns a warning to show, or null. Translation works without start at sign-in.
        internal static Task<string> SetupStartup() => Task.Run(() =>
        {
            try
            {
                var info = new ProcessStartInfo(Path.Combine(App, Exe), "--setup-startup")
                {
                    WorkingDirectory = App, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var process = Process.Start(info))
                {
                    var error = process.StandardError.ReadToEndAsync();
                    process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(60000))
                    {
                        try { process.Kill(); } catch (Exception) { }
                        return "Start at sign-in setup did not finish.";
                    }
                    if (process.ExitCode == 0) return null;
                    var reason = error.Result.Trim();
                    return process.ExitCode == 7
                        ? "Start at sign-in was turned on, but could not be recorded."
                        : "Start at sign-in setup did not finish." + (reason.Length > 0 ? " " + reason : "");
                }
            }
            catch (Exception ex) { return "Start at sign-in setup did not finish. " + ex.Message; }
        });

        // Start the installed exe in the tray (no window over the game) and wait until it answers.
        internal static async Task Start()
        {
            if (await TinyHonyakuRouterClient.Ready().ConfigureAwait(false)) return;
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(App, Exe), "--startup")
                {
                    // Shell start: the resident app does not inherit Beat Saber's handles (it keeps the environment).
                    WorkingDirectory = App, UseShellExecute = true
                })?.Dispose();
            }
            catch (Exception ex) { throw new InvalidOperationException("TinyHonyakuRouter did not start. " + ex.Message, ex); }
            for (var i = 0; i < 60; i++)
            {
                if (await TinyHonyakuRouterClient.Ready().ConfigureAwait(false)) return;
                // A copy started at sign-in may still be starting: the new process then exits at once, so keep waiting.
                await Task.Delay(250).ConfigureAwait(false);
            }
            throw new InvalidOperationException("TinyHonyakuRouter did not start. Check port " + new Uri(TinyHonyakuRouterClient.Url).Port + ".");
        }
    }
}
