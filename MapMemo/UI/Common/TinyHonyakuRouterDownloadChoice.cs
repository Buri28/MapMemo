using System;
using System.Collections.Generic;
using System.Text;
using Mapmemo.Networking;

namespace MapMemo.UI.Common
{
    // The model choice in MapMemo's download dialog (memo editor and Settings): one offer at a time, < and > switch.
    internal sealed class TinyHonyakuRouterDownloadChoice
    {
        internal const string Intro =
            "TinyHonyakuRouter has no model to translate this text. Choose a model to download.";
        internal const string Note = "Nothing is sent or downloaded until you press Download.";

        private List<TinyHonyakuRouterOffer> offers = new List<TinyHonyakuRouterOffer>();
        private int index;
        // Set when the dialog asks to install TinyHonyakuRouter itself (instead of a model).
        internal TinyHonyakuRouterRelease Release { get; private set; }
        internal bool IsInstall => Release != null;

        internal void Set(List<TinyHonyakuRouterOffer> list)
        {
            offers = list ?? new List<TinyHonyakuRouterOffer>();
            index = 0;
            Release = null;
        }

        internal void SetInstall(TinyHonyakuRouterRelease release)
        {
            offers = new List<TinyHonyakuRouterOffer>();
            index = 0;
            Release = release;
        }

        internal string Heading => IsInstall ? "Install TinyHonyakuRouter" : "Download a translation model";
        internal string ConfirmLabel => IsInstall ? "Install" : "Download";
        internal string IntroText(string modelIntro) => IsInstall ? TinyHonyakuRouterInstaller.Description : modelIntro;
        internal string NoteText => IsInstall ? "Nothing is downloaded or installed until you press Install." : Note;

        internal bool Any => offers.Count > 0;
        internal bool Several => !IsInstall && offers.Count > 1;
        internal TinyHonyakuRouterOffer Selected => Any ? offers[index] : null;

        internal void Move(int step)
        {
            if (!Any) return;
            index = ((index + step) % offers.Count + offers.Count) % offers.Count;
        }

        internal string Title => IsInstall ? $"{TinyHonyakuRouterInstaller.Name} {Release.Version}" : Any ? $"{index + 1} / {offers.Count}   {Selected.Engine} / {Selected.Model}" : "";

        internal string Details
        {
            get
            {
                if (IsInstall)
                    return string.Join("\n",
                        "Repository: " + TinyHonyakuRouterInstaller.RepositoryPage,
                        "File: " + Release.Name,
                        "Source: " + Release.Url,
                        Wrap($"Size: {Release.Size / 1e6:0.0} MB (SHA-256 checked)"),
                        Wrap("Installed to: " + TinyHonyakuRouterInstaller.App),
                        TinyHonyakuRouterInstaller.StartupNote);
                var offer = Selected;
                if (offer == null) return "";
                return string.Join("\n",
                    Wrap("Engine: " + offer.Engine),
                    Wrap("Model: " + offer.Model),
                    Wrap(offer.Setup && !offer.Background
                        ? "Update TinyHonyakuRouter or choose another engine."
                        : "Source: " + offer.Source),
                    Wrap("Estimated size: " + offer.Size),
                    Wrap("Saved to: " + offer.Destination));
            }
        }

        // Characters per line in the dialog. TextMeshPro does not break URLs and paths, which then widen the dialog.
        internal const int LineLength = 64;

        // Breaks a line at spaces, and inside long words (URLs, paths) after / or \ or at the limit.
        internal static string Wrap(string text, int width = LineLength)
        {
            var lines = new List<string>();
            var line = new StringBuilder();
            foreach (var word in (text ?? "").Split(' '))
            {
                var rest = word;
                if (line.Length > 0 && line.Length + 1 + rest.Length > width)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                }
                while (rest.Length > width)
                {
                    var cut = Math.Max(rest.LastIndexOfAny(new[] { '/', '\\' }, width - 1) + 1, 0);
                    if (cut < width / 2) cut = width;
                    lines.Add(rest.Substring(0, cut));
                    rest = rest.Substring(cut);
                }
                if (line.Length > 0) line.Append(' ');
                line.Append(rest);
            }
            if (line.Length > 0) lines.Add(line.ToString());
            return string.Join("\n", lines);
        }
    }
}
