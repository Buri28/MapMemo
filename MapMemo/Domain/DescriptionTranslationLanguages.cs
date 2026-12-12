using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace MapMemo.Domain
{
    internal static class DescriptionTranslationLanguages
    {
        private const uint MuiLanguageName = 0x8;

        internal const string SpanishSpain = "es-ES";
        internal const string SpanishLatinAmerica = "es-419";

        internal static IReadOnlyList<(string Code, string Name)> Options { get; } =
            Array.AsReadOnly(new (string Code, string Name)[]
            {
                ("en", "English"),
                ("fr", "French"),
                ("de", "German"),
                ("ja", "Japanese"),
                ("ko", "Korean"),
                (SpanishSpain, "Spanish (Spain)"),
                (SpanishLatinAmerica, "Spanish (LatAm)")
            });

        internal static bool IsSupported(string code) => Options.Any(option => option.Code == code);

        private static readonly Lazy<string> systemDefault = new Lazy<string>(() => ForLocale(GetDisplayLocale()));

        internal static string SystemDefault => systemDefault.Value;

        internal static string ForLocale(string locale)
        {
            var normalized = (locale ?? string.Empty).ToLowerInvariant();
            var language = normalized.Split('-')[0];
            // Languages without a translation target fall back to English, which most players can read.
            if (language != "es") return IsSupported(language) ? language : "en";

            switch (normalized)
            {
                case "es":
                case "es-es":
                case "es-es_tradnl":
                    return SpanishSpain;
                case "es-419":
                case "es-ar":
                case "es-bo":
                case "es-br":
                case "es-bz":
                case "es-cl":
                case "es-co":
                case "es-cr":
                case "es-cu":
                case "es-do":
                case "es-ec":
                case "es-gt":
                case "es-hn":
                case "es-mx":
                case "es-ni":
                case "es-pa":
                case "es-pe":
                case "es-pr":
                case "es-py":
                case "es-sv":
                case "es-us":
                case "es-uy":
                case "es-ve":
                    return SpanishLatinAmerica;
                default:
                    // Other Spanish regions (for example es-GQ) are closer to the Spanish of Spain.
                    return SpanishSpain;
            }
        }

        private static string GetDisplayLocale()
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                // Windows returns the user's display languages in preference order.
                uint length = 0;
                if (GetUserPreferredUILanguages(MuiLanguageName, out _, IntPtr.Zero, ref length) && length > 0)
                {
                    var names = Marshal.AllocHGlobal((int)length * sizeof(char));
                    try
                    {
                        if (GetUserPreferredUILanguages(MuiLanguageName, out var count, names, ref length) && count > 0)
                            return Marshal.PtrToStringUni(names);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(names);
                    }
                }
            }

            return CultureInfo.CurrentUICulture.Name;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool GetUserPreferredUILanguages(
            uint flags, out uint numberOfLanguages, IntPtr languages, ref uint length);
    }
}
