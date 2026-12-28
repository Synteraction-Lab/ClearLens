using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkPattern.Localization
{
    [CreateAssetMenu(fileName = "DarkPatternLocalizationConfig", menuName = "DarkPattern/Localization Config", order = 20)]
    public sealed class DarkPatternLocalizationConfig : ScriptableObject
    {
        public const string ResourceName = "DarkPatternLocalizationConfig";

        [Header("Locales")]
        [SerializeField] private string defaultLocaleCode = "en";
        [SerializeField] private string fallbackLocaleCode = "en";
        [SerializeField] private string pseudoLocaleCode = "qps-ploc";
        [SerializeField] private List<string> supportedLocaleCodes = new List<string> { "en", "zh-Hans", "qps-ploc" };

        [Header("String Tables")]
        [SerializeField] private string systemTableName = "darkpattern_system";
        [SerializeField] private string itemsTableName = "darkpattern_items";
        [SerializeField] private string scenariosTableName = "darkpattern_scenarios";

        [Header("External JSON")]
        [SerializeField] private string externalJsonFolder = "Assets/LocalizationExternal";
        [SerializeField] private string stringTableAssetFolder = "Assets/Localization/StringTables";
        [SerializeField] private string localeAssetFolder = "Assets/Localization/Locales";

        [Header("Fallbacks")]
        [SerializeField] private bool logMissingTranslations = true;
        [SerializeField] private string playerPrefsLocaleKey = "DarkPattern.SelectedLocale";

        public string DefaultLocaleCode => NormalizeCode(defaultLocaleCode, "en");
        public string FallbackLocaleCode => NormalizeCode(fallbackLocaleCode, DefaultLocaleCode);
        public string PseudoLocaleCode => NormalizeCode(pseudoLocaleCode, "qps-ploc");
        public IReadOnlyList<string> SupportedLocaleCodes => supportedLocaleCodes;
        public string SystemTableName => NormalizeText(systemTableName, "darkpattern_system");
        public string ItemsTableName => NormalizeText(itemsTableName, "darkpattern_items");
        public string ScenariosTableName => NormalizeText(scenariosTableName, "darkpattern_scenarios");
        public string ExternalJsonFolder => NormalizeText(externalJsonFolder, "Assets/LocalizationExternal");
        public string StringTableAssetFolder => NormalizeText(stringTableAssetFolder, "Assets/Localization/StringTables");
        public string LocaleAssetFolder => NormalizeText(localeAssetFolder, "Assets/Localization/Locales");
        public bool LogMissingTranslations => logMissingTranslations;
        public string PlayerPrefsLocaleKey => NormalizeText(playerPrefsLocaleKey, "DarkPattern.SelectedLocale");

        private void OnValidate()
        {
            defaultLocaleCode = NormalizeCode(defaultLocaleCode, "en");
            fallbackLocaleCode = NormalizeCode(fallbackLocaleCode, defaultLocaleCode);
            pseudoLocaleCode = NormalizeCode(pseudoLocaleCode, "qps-ploc");
            systemTableName = NormalizeText(systemTableName, "darkpattern_system");
            itemsTableName = NormalizeText(itemsTableName, "darkpattern_items");
            scenariosTableName = NormalizeText(scenariosTableName, "darkpattern_scenarios");
            externalJsonFolder = NormalizeText(externalJsonFolder, "Assets/LocalizationExternal");
            stringTableAssetFolder = NormalizeText(stringTableAssetFolder, "Assets/Localization/StringTables");
            localeAssetFolder = NormalizeText(localeAssetFolder, "Assets/Localization/Locales");
            playerPrefsLocaleKey = NormalizeText(playerPrefsLocaleKey, "DarkPattern.SelectedLocale");
            supportedLocaleCodes ??= new List<string>();

            EnsureLocaleListed(defaultLocaleCode);
            EnsureLocaleListed(fallbackLocaleCode);
            EnsureLocaleListed(pseudoLocaleCode);
        }

        public bool IsSupportedLocale(string localeCode)
        {
            string normalized = NormalizeCode(localeCode, string.Empty);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            foreach (string supported in supportedLocaleCodes)
            {
                if (string.Equals(NormalizeCode(supported, string.Empty), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void EnsureLocaleListed(string localeCode)
        {
            string normalized = NormalizeCode(localeCode, string.Empty);
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            foreach (string supported in supportedLocaleCodes)
            {
                if (string.Equals(NormalizeCode(supported, string.Empty), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            supportedLocaleCodes.Add(normalized);
        }

        private static string NormalizeCode(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string NormalizeText(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }
    }
}
