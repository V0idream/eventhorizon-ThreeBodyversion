using Services.Localization;

namespace GameServices.Captains
{
    // The base game falls back to English resources. This mod ships Chinese
    // copy, so keep the same fallback as the original two officers without
    // logging missing keys on non-Chinese installations.
    internal static class CaptainLabels
    {
        internal static string Text(ILocalization localization, string suffix, string fallback)
        {
            if (localization?.Language != "Chinese") return fallback;
            var key = "$TBCaptain" + suffix;
            var text = localization.GetString(key);
            return string.IsNullOrEmpty(text) || text == key ? fallback : text;
        }
    }
}
