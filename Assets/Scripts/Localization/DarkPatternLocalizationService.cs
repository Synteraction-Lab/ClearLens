using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace DarkPattern.Localization
{
    public static class DarkPatternLocalizationService
    {
        private const string MissingTranslationPrefix = "No translation found";
        private const string DefaultDefaultLocaleCode = "en";
        private const string DefaultFallbackLocaleCode = "en";
        private const string DefaultPseudoLocaleCode = "qps-ploc";
        private const string DefaultSystemTableName = "darkpattern_system";
        private const string DefaultItemsTableName = "darkpattern_items";
        private const string DefaultScenariosTableName = "darkpattern_scenarios";
        private const string DefaultPlayerPrefsLocaleKey = "DarkPattern.SelectedLocale";
        private static readonly string[] DefaultSupportedLocaleCodes = { "en", "zh-Hans", "qps-ploc" };
        private static DarkPatternLocalizationConfig _config;
        private static bool _initialized;

        public static event Action LocaleChanged;

        public static DarkPatternLocalizationConfig Config
        {
            get
            {
                if (_config == null)
                {
                    _config = Resources.Load<DarkPatternLocalizationConfig>(DarkPatternLocalizationConfig.ResourceName);
                }

                return _config;
            }
        }

        public static string DefaultLocaleCode => Config != null ? Config.DefaultLocaleCode : DefaultDefaultLocaleCode;
        public static string FallbackLocaleCode => Config != null ? Config.FallbackLocaleCode : DefaultFallbackLocaleCode;
        public static string PseudoLocaleCode => Config != null ? Config.PseudoLocaleCode : DefaultPseudoLocaleCode;
        public static IReadOnlyList<string> SupportedLocaleCodes => Config != null ? Config.SupportedLocaleCodes : DefaultSupportedLocaleCodes;
        public static string SystemTableName => Config != null ? Config.SystemTableName : DefaultSystemTableName;
        public static string ItemsTableName => Config != null ? Config.ItemsTableName : DefaultItemsTableName;
        public static string ScenariosTableName => Config != null ? Config.ScenariosTableName : DefaultScenariosTableName;
        public static bool LogMissingTranslations => Config == null || Config.LogMissingTranslations;
        public static string PlayerPrefsLocaleKey => Config != null ? Config.PlayerPrefsLocaleKey : DefaultPlayerPrefsLocaleKey;

        public static string SelectedLocaleCode
        {
            get
            {
                return TryGetActiveLocale(out Locale selected) ? selected.Identifier.Code : DefaultLocaleCode;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RuntimeInitialize()
        {
            EnsureInitialized();
            string savedLocale = PlayerPrefs.GetString(PlayerPrefsLocaleKey, DefaultLocaleCode);
            SetLocale(savedLocale, persist: false);
        }

        public static void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            if (!LocalizationSettings.HasSettings)
            {
                return;
            }

            LocalizationSettings.SelectedLocaleChanged += HandleSelectedLocaleChanged;
            _initialized = true;
        }

        public static bool SetLocale(string localeCode, bool persist = true)
        {
            EnsureInitialized();

            string normalized = NormalizeLocaleCode(localeCode, DefaultLocaleCode);
            Locale locale = FindLocale(normalized);
            if (locale == null)
            {
                locale = FindLocale(FallbackLocaleCode) ?? FindLocale(DefaultLocaleCode);
            }

            if (locale == null)
            {
                if (LogMissingTranslations)
                {
                    Debug.LogWarning($"DarkPatternLocalizationService: locale '{normalized}' is not configured in Unity Localization.");
                }

                return false;
            }

            bool changed = LocalizationSettings.SelectedLocale != locale;
            if (changed)
            {
                LocalizationSettings.SelectedLocale = locale;
            }

            if (persist)
            {
                PlayerPrefs.SetString(PlayerPrefsLocaleKey, locale.Identifier.Code);
                PlayerPrefs.Save();
            }

            if (!changed)
            {
                LocaleChanged?.Invoke();
            }

            return true;
        }

        public static bool TryGetLocale(string localeCode, out Locale locale)
        {
            EnsureInitialized();
            locale = FindLocale(localeCode);
            return locale != null;
        }

        public static string GetSystemString(string key, string fallback, params object[] arguments)
        {
            return GetString(SystemTableName, key, fallback, arguments);
        }

        public static string GetScenarioString(UnityEngine.Object owner, string fieldName, string fallback, params object[] arguments)
        {
            string key = BuildScenarioKey(owner, fieldName);
            return GetString(ScenariosTableName, key, fallback, arguments);
        }

        public static string GetScenarioString(string scenarioName, string fieldName, string fallback, params object[] arguments)
        {
            string key = $"scenario.{NormalizeKeyToken(scenarioName)}.{NormalizeKeyToken(fieldName)}";
            return GetString(ScenariosTableName, key, fallback, arguments);
        }

        public static string GetItemDisplayName(Item item, string fallbackBaseName)
        {
            string fallback = NormalizeDisplayFallback(fallbackBaseName);
            string key = BuildItemNameKey(item, fallback);
            return GetString(ItemsTableName, key, fallback);
        }

        public static string GetItemDisplayNameForLocale(Item item, string fallbackBaseName, string localeCode)
        {
            string fallback = string.IsNullOrWhiteSpace(fallbackBaseName) ? "Item" : fallbackBaseName.Trim();
            string key = BuildItemNameKey(item, fallback);
            return GetStringForLocale(ItemsTableName, key, fallback, localeCode);
        }

        public static string GetShoppingListEntryDisplayName(string fallbackName)
        {
            string fallback = string.IsNullOrWhiteSpace(fallbackName)
                ? GetSystemString(DarkPatternLocalizationKeys.System.UnnamedItem, "Unnamed Item")
                : fallbackName.Trim();
            string key = BuildShoppingListEntryKey(fallback);
            return GetSystemString(key, fallback);
        }

        public static string GetItemTooltipTitle(Item item, string fallback)
        {
            string key = BuildItemFieldKey(item, "tooltipTitle", fallback);
            return GetString(ItemsTableName, key, fallback);
        }

        public static string GetItemTooltipDescription(Item item, string fallback)
        {
            string key = BuildItemFieldKey(item, "tooltipDescription", fallback);
            return GetString(ItemsTableName, key, fallback);
        }

        public static string GetString(string tableName, string key, string fallback, params object[] arguments)
        {
            EnsureInitialized();

            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(key))
            {
                return FormatFallback(fallback, arguments);
            }

            if (!TryGetActiveLocale(out Locale locale))
            {
                return FormatFallback(fallback, arguments);
            }

            try
            {
                PseudoLocale pseudoLocale = locale as PseudoLocale;
                Locale lookupLocale = pseudoLocale != null
                    ? FindLocale(FallbackLocaleCode) ?? FindLocale(DefaultLocaleCode)
                    : locale;
                if (lookupLocale == null)
                {
                    return FormatFallback(fallback, arguments);
                }

                string value = ResolveLocalizedString(tableName, key, lookupLocale, arguments);

                if (IsMissingTranslation(value, key))
                {
                    value = ResolveFallbackLocaleString(tableName, key, fallback, lookupLocale, arguments);
                    LogMissing(tableName, key, value);
                }

                value = string.IsNullOrEmpty(value) ? FormatFallback(fallback, arguments) : value;
                return pseudoLocale != null ? pseudoLocale.GetPseudoString(value) : value;
            }
            catch (Exception exception)
            {
                if (LogMissingTranslations)
                {
                    Debug.LogWarning($"DarkPatternLocalizationService: failed to resolve '{tableName}/{key}' for locale '{locale.Identifier.Code}': {exception.Message}");
                }

                return FormatFallback(fallback, arguments);
            }
        }

        public static string GetStringForLocale(string tableName, string key, string fallback, string localeCode, params object[] arguments)
        {
            EnsureInitialized();

            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(key))
            {
                return FormatFallback(fallback, arguments);
            }

            Locale locale = FindLocale(localeCode) ?? FindLocale(DefaultLocaleCode) ?? FindLocale(FallbackLocaleCode);
            if (locale == null)
            {
                return FormatFallback(fallback, arguments);
            }

            try
            {
                PseudoLocale pseudoLocale = locale as PseudoLocale;
                Locale lookupLocale = pseudoLocale != null
                    ? FindLocale(FallbackLocaleCode) ?? FindLocale(DefaultLocaleCode)
                    : locale;
                if (lookupLocale == null)
                {
                    return FormatFallback(fallback, arguments);
                }

                string value = ResolveLocalizedString(tableName, key, lookupLocale, arguments);
                return IsMissingTranslation(value, key)
                    ? ResolveFallbackLocaleString(tableName, key, fallback, lookupLocale, arguments)
                    : value;
            }
            catch (Exception)
            {
                return FormatFallback(fallback, arguments);
            }
        }

        public static string BuildScenarioKey(UnityEngine.Object owner, string fieldName)
        {
            string scenarioName = owner != null ? owner.GetType().Name : "unknown";
            return $"scenario.{NormalizeKeyToken(scenarioName)}.{NormalizeKeyToken(fieldName)}";
        }

        public static string BuildItemNameKey(Item item, string fallbackBaseName = null)
        {
            return BuildItemFieldKey(item, "name", fallbackBaseName);
        }

        public static string BuildShoppingListEntryKey(string fallbackName)
        {
            return $"shopping_list.entry.{NormalizeKeyToken(fallbackName)}";
        }

        public static string BuildItemFieldKey(Item item, string fieldName, string fallbackBaseName = null)
        {
            string source = null;
            if (item != null && !string.IsNullOrWhiteSpace(item.ProductId))
            {
                source = item.ProductId;
            }

            if (string.IsNullOrWhiteSpace(source))
            {
                source = fallbackBaseName;
            }

            if (string.IsNullOrWhiteSpace(source) && item != null)
            {
                source = item.GetCanonicalPriceTagBaseName();
            }

            return $"item.{NormalizeKeyToken(source)}.{NormalizeKeyToken(fieldName)}";
        }

        public static string NormalizeKeyToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "unknown";
            }

            string trimmed = value.Trim();
            char[] chars = new char[trimmed.Length * 2];
            int count = 0;
            bool lastWasSeparator = false;
            char previous = '\0';

            foreach (char current in trimmed)
            {
                char lower = char.ToLowerInvariant(current);
                bool isAllowed = char.IsLetterOrDigit(lower);
                if (isAllowed)
                {
                    if (count > 0 &&
                        char.IsUpper(current) &&
                        (char.IsLower(previous) || char.IsDigit(previous)) &&
                        !lastWasSeparator)
                    {
                        chars[count++] = '_';
                    }

                    chars[count++] = lower;
                    lastWasSeparator = false;
                    previous = current;
                    continue;
                }

                if (!lastWasSeparator)
                {
                    chars[count++] = '_';
                    lastWasSeparator = true;
                }

                previous = current;
            }

            string normalized = new string(chars, 0, count).Trim('_');
            return string.IsNullOrEmpty(normalized) ? "unknown" : normalized;
        }

        private static Locale FindLocale(string localeCode)
        {
            string normalized = NormalizeLocaleCode(localeCode, string.Empty);
            if (string.IsNullOrEmpty(normalized))
            {
                return null;
            }

            try
            {
                if (!TryGetLocaleProvider(out ILocalesProvider provider, out List<Locale> locales))
                {
                    return null;
                }

                Locale exact = locales.FirstOrDefault(candidate =>
                    candidate != null &&
                    string.Equals(candidate.Identifier.Code, normalized, StringComparison.OrdinalIgnoreCase));
                return exact ?? provider.GetLocale(normalized);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void HandleSelectedLocaleChanged(Locale locale)
        {
            LocaleChanged?.Invoke();
        }

        private static bool IsMissingTranslation(string value, string key)
        {
            if (string.IsNullOrEmpty(value))
            {
                return true;
            }

            if (value.IndexOf(MissingTranslationPrefix, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        private static void LogMissing(string tableName, string key, string fallback)
        {
            if (!LogMissingTranslations)
            {
                return;
            }

            Debug.LogWarning($"DarkPatternLocalizationService: missing '{tableName}/{key}' for locale '{SelectedLocaleCode}', using fallback '{fallback}'.");
        }

        private static bool TryGetActiveLocale(out Locale locale)
        {
            locale = null;
            if (!TryGetLocaleProvider(out ILocalesProvider provider, out List<Locale> locales))
            {
                return false;
            }

            try
            {
                locale = LocalizationSettings.SelectedLocale;
            }
            catch (Exception)
            {
                locale = null;
            }

            locale ??= FindLocaleInProvider(provider, locales, DefaultLocaleCode);
            locale ??= FindLocaleInProvider(provider, locales, FallbackLocaleCode);
            locale ??= locales.FirstOrDefault(candidate => candidate != null);
            return locale != null;
        }

        private static bool TryGetLocaleProvider(out ILocalesProvider provider, out List<Locale> locales)
        {
            provider = null;
            locales = null;

            try
            {
                if (!LocalizationSettings.HasSettings)
                {
                    return false;
                }

                provider = LocalizationSettings.AvailableLocales;
                if (provider is IPreloadRequired preloadRequired && !preloadRequired.PreloadOperation.IsDone)
                {
                    preloadRequired.PreloadOperation.WaitForCompletion();
                }

                locales = provider?.Locales;
                return locales != null && locales.Count > 0;
            }
            catch (Exception)
            {
                provider = null;
                locales = null;
                return false;
            }
        }

        private static Locale FindLocaleInProvider(ILocalesProvider provider, IEnumerable<Locale> locales, string localeCode)
        {
            string normalized = NormalizeLocaleCode(localeCode, string.Empty);
            if (string.IsNullOrEmpty(normalized))
            {
                return null;
            }

            Locale exact = locales?.FirstOrDefault(candidate =>
                candidate != null &&
                string.Equals(candidate.Identifier.Code, normalized, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
            {
                return exact;
            }

            try
            {
                return provider?.GetLocale(normalized);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string NormalizeDisplayFallback(string fallbackBaseName)
        {
            if (string.IsNullOrWhiteSpace(fallbackBaseName))
            {
                return GetSystemString(DarkPatternLocalizationKeys.System.ItemFallback, "Item");
            }

            return fallbackBaseName.Trim();
        }

        private static string NormalizeLocaleCode(string localeCode, string fallback)
        {
            return string.IsNullOrWhiteSpace(localeCode) ? fallback : localeCode.Trim();
        }

        private static string FormatFallback(string fallback, object[] arguments)
        {
            string value = fallback ?? string.Empty;
            if (arguments == null || arguments.Length == 0)
            {
                return value;
            }

            try
            {
                return string.Format(value, arguments);
            }
            catch (FormatException)
            {
                return value;
            }
        }

        /// <summary>
        /// Text for a key that has no translation in the requested locale: the fallback locale's text (English), and only
        /// if that is missing too, the text stored in the scene or code.
        /// </summary>
        private static string ResolveFallbackLocaleString(string tableName, string key, string fallback, Locale missingLocale, object[] arguments)
        {
            Locale fallbackLocale = FindLocale(FallbackLocaleCode);
            if (fallbackLocale != null && fallbackLocale != missingLocale)
            {
                string value = ResolveLocalizedString(tableName, key, fallbackLocale, arguments);
                if (!IsMissingTranslation(value, key))
                {
                    return value;
                }
            }

            return FormatFallback(fallback, arguments);
        }

        private static string ResolveLocalizedString(string tableName, string key, Locale locale, object[] arguments)
        {
            string trimmedTableName = tableName.Trim();
            string trimmedKey = key.Trim();
            if (arguments == null || arguments.Length == 0)
            {
                LocalizedDatabase<StringTable, StringTableEntry>.TableEntryResult result =
                    LocalizationSettings.StringDatabase.GetTableEntry(trimmedTableName, trimmedKey, locale);
                return result.Entry?.LocalizedValue;
            }

            IList<object> argumentList = arguments.Cast<object>().ToList();
            return LocalizationSettings.StringDatabase.GetLocalizedString(trimmedTableName, trimmedKey, argumentList, locale);
        }
    }
}
