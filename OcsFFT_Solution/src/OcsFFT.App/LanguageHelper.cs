// =====================================================================
// ENF OcsFFT — App / LanguageHelper.cs
// ---------------------------------------------------------------------------
// R110 (2026-09-19, ENF directive): the product is ENGLISH-ONLY — the fa-IR
// dictionary, the language combo and the RTL plumbing were RETIRED. What
// remains is the structurally required wiring: Strings/Strings.xaml (the
// Str.* string table — the standard for every UI string) must be merged
// into MergedDictionaries and RE-MERGED after every theme swap, because
// ApplyTheme clears the merged dictionaries (the R102 lesson — without
// this, a theme switch would drop every Str.* label).
// =====================================================================

using System;
using System.Windows;
using System.Windows.Markup;

namespace Enf.OcsFFT.App
{
    /// <summary>Merges the string table and keeps it alive across theme swaps.</summary>
    public static class LanguageHelper
    {
        /// <summary>(Re-)merge Strings/Strings.xaml — called at startup and
        /// after every theme swap. Also pins every open window to en-US.</summary>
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
            dictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("Strings/Strings.xaml", UriKind.Relative)
            });
            XmlLanguage xmlLanguage = XmlLanguage.GetLanguage("en-US");
            foreach (Window window in Application.Current.Windows)
            {
                window.Language = xmlLanguage;
            }
        }
    }
}
