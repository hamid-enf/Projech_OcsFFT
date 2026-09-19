// =====================================================================
// ENF OcsFFT — App / Loc.cs
// ---------------------------------------------------------------------------
// Code-side string-table lookup (R110: English-only product). XAML uses
// {DynamicResource Str.<key>}; code that SETS text (hint lines, status bars,
// headers built at runtime) uses Loc.Get("Str.<key>"). Missing key -> the
// key itself is returned (honest: a visible key beats an empty label or
// a crash; the static check keeps the dictionaries in sync anyway).
// =====================================================================

using System.Windows;

namespace Enf.OcsFFT.App
{
    /// <summary>Resolve a localized string key set from code.</summary>
    public static class Loc
    {
        /// <summary>The localized text for a Str.* key (the key itself when absent).</summary>
        public static string Get(string key)
        {
            string value = null;
            Application app = Application.Current;
            if (app != null)
            {
                value = app.TryFindResource(key) as string;
            }
            return string.IsNullOrEmpty(value) ? key : value;
        }
    }
}
