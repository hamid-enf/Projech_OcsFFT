// =====================================================================
// ENF OcsFFT — App / LanguageHelper.cs
// ---------------------------------------------------------------------------
// R102 (Epoch 1.7): the fa-IR localization MECHANISM (decision D2 — the
// mechanism now, the full translation later). Exactly the theme pattern:
//   * the language lives as a Strings/ dictionary in MergedDictionaries;
//     switching = remove + re-merge (instant, no restart);
//   * ApplyTheme CLEARS MergedDictionaries, so every theme swap re-applies
//     the language via Reapply() — a theme switch can never drop it;
//   * fa-IR also flips FlowDirection (RightToLeft) and the XmlLanguage of
//     every open window; windows created later call ApplyToNewWindow;
//   * persisted as Appearance.Language ("en" | "fa-IR", honest fallback
//     to English for anything unrecognized).
// =====================================================================

using System;
using System.Windows;
using System.Windows.Markup;

namespace Enf.OcsFFT.App
{
    /// <summary>Applies the UI language: strings dictionary + RTL direction.</summary>
    public static class LanguageHelper
    {
        public const string English = "en";
        public const string Farsi = "fa-IR";

        private static string _current = English;

        /// <summary>The applied language ("en" or "fa-IR").</summary>
        public static string CurrentLanguage
        {
            get { return _current; }
        }

        /// <summary>True when the current language reads right-to-left.</summary>
        public static bool IsRightToLeft
        {
            get { return _current == Farsi; }
        }

        /// <summary>Normalize any stored value, apply the dictionary + RTL to all windows.</summary>
        public static void Apply(string language)
        {
            _current = Normalize(language);
            Reapply();
        }

        /// <summary>(Re-)merge the language dictionary — called at startup, on
        /// language change, and after every theme swap (which clears the
        /// merged dictionaries). Also refreshes RTL on all open windows.</summary>
        public static void Reapply()
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            for (int i = dictionaries.Count - 1; i >= 0; i--)
            {
                ResourceDictionary dictionary = dictionaries[i];
                if (dictionary.Source != null && dictionary.Source.OriginalString.Contains("Strings/"))
                {
                    dictionaries.RemoveAt(i);
                }
            }
            string file = _current == Farsi ? "Strings/Strings.fa-IR.xaml" : "Strings/Strings.xaml";
            dictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(file, UriKind.Relative)
            });
            FlowDirection direction = IsRightToLeft
                ? FlowDirection.RightToLeft
                : FlowDirection.LeftToRight;
            XmlLanguage xmlLanguage = XmlLanguage.GetLanguage(
                _current == Farsi ? "fa-IR" : "en-US");
            foreach (Window window in Application.Current.Windows)
            {
                window.FlowDirection = direction;
                window.Language = xmlLanguage;
            }
        }

        /// <summary>Set direction + language on a window created AFTER the last
        /// Apply (new windows are not in Application.Current.Windows yet).</summary>
        public static void ApplyToNewWindow(Window window)
        {
            if (window == null) return;
            window.FlowDirection = IsRightToLeft
                ? FlowDirection.RightToLeft
                : FlowDirection.LeftToRight;
            window.Language = XmlLanguage.GetLanguage(_current == Farsi ? "fa-IR" : "en-US");
        }

        /// <summary>Canonical form of a stored language value ("en" | "fa-IR").</summary>
        public static string Normalize(string language)
        {
            if (string.IsNullOrEmpty(language)) return English;
            string value = language.Trim().ToLowerInvariant();
            if (value == "fa" || value == "fa-ir" || value == "fa_ir"
                || value == "farsi" || value == "persian")
            {
                return Farsi;
            }
            return English;
        }
    }
}
