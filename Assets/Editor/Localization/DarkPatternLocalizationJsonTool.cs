using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DarkPattern.Localization;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace DarkPattern.Localization.Editor
{
    public static class DarkPatternLocalizationJsonTool
    {
        private const string MenuRoot = "DarkPattern/Localization/";
        private const string MainScenePath = "Assets/Main.unity";
        private static readonly Regex PlaceholderRegex = new Regex(@"\{[A-Za-z0-9_]+(?::[^{}]+)?\}", RegexOptions.Compiled);
        private static readonly Regex NumericPlaceholderRegex = new Regex(@"^\{\d+(?::[^{}]+)?\}$", RegexOptions.Compiled);
        private static readonly Regex StableGeneratedSuffixRegex = new Regex(@"\s#\d+\b", RegexOptions.Compiled);
        private static readonly Regex SerializedItemBlockRegex = new Regex(
            @"m_EditorClassIdentifier: Assembly-CSharp::Item(?<block>.*?)(?:\n--- !u!|\z)",
            RegexOptions.Compiled | RegexOptions.Singleline);

        [MenuItem(MenuRoot + "Create Default Config")]
        public static void CreateDefaultConfigAsset()
        {
            DarkPatternLocalizationConfig config = LoadConfigAsset();
            Selection.activeObject = config;
        }

        [MenuItem(MenuRoot + "Import Localization JSON")]
        public static void ImportAllJsonMenu()
        {
            IReadOnlyList<string> messages = ImportAllJson();
            ReportMessages("Import Localization JSON", messages);
        }

        [MenuItem(MenuRoot + "Export Localization JSON")]
        public static void ExportAllJsonMenu()
        {
            IReadOnlyList<string> messages = ExportAllJson();
            ReportMessages("Export Localization JSON", messages);
        }

        [MenuItem(MenuRoot + "Validate Localization JSON")]
        public static void ValidateAllJsonMenu()
        {
            IReadOnlyList<string> messages = ValidateAllJson();
            ReportMessages("Validate Localization JSON", messages);
        }

        [MenuItem(MenuRoot + "Validate Scene Localization Sync")]
        public static void ValidateSceneLocalizationSyncMenu()
        {
            IReadOnlyList<string> messages = ValidateSceneLocalizationSync();
            ReportMessages("Validate Scene Localization Sync", messages);
        }

        [MenuItem(MenuRoot + "Repair Localization Project Settings")]
        public static void RepairLocalizationProjectSettingsMenu()
        {
            IReadOnlyList<string> messages = RepairLocalizationProjectSettings();
            ReportMessages("Repair Localization Project Settings", messages);
        }

        public static IReadOnlyList<string> ImportAllJson()
        {
            var messages = new List<string>();
            DarkPatternLocalizationConfig config = LoadConfigAsset();
            EnsureDirectory(config.StringTableAssetFolder);
            EnsureDirectory(config.LocaleAssetFolder);
            EnsureLocalizationProjectSetup(config, messages);
            if (HasError(messages))
            {
                return messages;
            }

            foreach (string path in EnumerateJsonFiles(config.ExternalJsonFolder))
            {
                messages.AddRange(ImportJsonFile(path, config));
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return messages.Count == 0 ? new[] { "No localization JSON files found." } : messages;
        }

        public static IReadOnlyList<string> ExportAllJson()
        {
            var messages = new List<string>();
            DarkPatternLocalizationConfig config = LoadConfigAsset();
            EnsureDirectory(config.ExternalJsonFolder);

            string[] tableNames =
            {
                config.SystemTableName,
                config.ItemsTableName,
                config.ScenariosTableName
            };

            foreach (string tableName in tableNames.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(tableName);
                if (collection == null)
                {
                    messages.Add($"Skipped '{tableName}': String Table Collection does not exist yet.");
                    continue;
                }

                LocalizationJsonDocument document = BuildJsonDocument(collection, config);
                string path = Path.Combine(config.ExternalJsonFolder, $"{tableName}.json");
                WriteDocument(path, document);
                messages.Add($"Exported '{tableName}' to {path}.");
            }

            AssetDatabase.Refresh();
            return messages.Count == 0 ? new[] { "No String Table Collections were exported." } : messages;
        }

        public static IReadOnlyList<string> ValidateAllJson()
        {
            var messages = new List<string>();
            DarkPatternLocalizationConfig config = LoadConfigAsset();

            foreach (string path in EnumerateJsonFiles(config.ExternalJsonFolder))
            {
                messages.AddRange(ValidateJsonFile(path));
            }

            return messages.Count == 0 ? new[] { "No localization JSON validation issues found." } : messages;
        }

        public static IReadOnlyList<string> ValidateSceneLocalizationSync()
        {
            var messages = new List<string>();
            DarkPatternLocalizationConfig config = LoadConfigAsset();
            string itemsJsonPath = Path.Combine(config.ExternalJsonFolder, $"{config.ItemsTableName}.json");
            LocalizationJsonDocument itemsDocument = ReadDocument(itemsJsonPath, messages);
            if (itemsDocument == null)
            {
                return messages;
            }

            ValidateDocument(itemsDocument, itemsJsonPath, messages);
            ValidateSceneItemsAgainstJson(MainScenePath, itemsDocument, config, messages);

            return messages.Count == 0
                ? new[] { "Scene localization sync is OK." }
                : messages;
        }

        public static IReadOnlyList<string> RepairLocalizationProjectSettings()
        {
            var messages = new List<string>();
            DarkPatternLocalizationConfig config = LoadConfigAsset();
            EnsureDirectory(config.StringTableAssetFolder);
            EnsureDirectory(config.LocaleAssetFolder);
            EnsureLocalizationProjectSetup(config, messages);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return messages.Count == 0 ? new[] { "Localization project settings are already configured." } : messages;
        }

        public static IReadOnlyList<string> ValidateJsonFile(string path)
        {
            var messages = new List<string>();
            LocalizationJsonDocument document = ReadDocument(path, messages);
            if (document == null)
            {
                return messages;
            }

            ValidateDocument(document, path, messages);
            if (messages.Count == 0)
            {
                messages.Add($"{path}: OK");
            }

            return messages;
        }

        public static IReadOnlyList<string> ImportJsonFile(string path, DarkPatternLocalizationConfig config = null)
        {
            var messages = new List<string>();
            config ??= LoadConfigAsset();
            EnsureLocalizationProjectSetup(config, messages);
            if (HasError(messages))
            {
                return messages;
            }

            LocalizationJsonDocument document = ReadDocument(path, messages);
            if (document == null)
            {
                return messages;
            }

            ValidateDocument(document, path, messages);
            if (messages.Any(message => message.IndexOf(": ERROR:", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return messages;
            }

            List<Locale> locales = EnsureLocales(document.Locales, config, messages);
            EnsureLocales(new[] { config.PseudoLocaleCode }, config, messages);
            if (HasError(messages))
            {
                return messages;
            }

            StringTableCollection collection = EnsureStringTableCollection(document.Table, locales, config, messages);
            if (collection == null)
            {
                return messages;
            }

            foreach (Locale locale in locales)
            {
                StringTable table = EnsureTable(collection, locale, messages);
                if (table == null)
                {
                    continue;
                }

                foreach (LocalizationJsonEntry jsonEntry in document.Entries)
                {
                    string localeCode = locale.Identifier.Code;
                    string value = jsonEntry.Values != null && jsonEntry.Values.TryGetValue(localeCode, out string localizedValue)
                        ? localizedValue
                        : string.Empty;

                    StringTableEntry tableEntry = GetOrCreateEntry(table, jsonEntry, value ?? string.Empty);
                    tableEntry.Value = value ?? string.Empty;
                    tableEntry.IsSmart = ShouldUseSmartString(jsonEntry.Placeholders);
                    AddOrReplaceComment(tableEntry, jsonEntry.Context);
                }

                EditorUtility.SetDirty(table);
                EditorUtility.SetDirty(table.SharedData);
            }

            messages.Add($"Imported '{document.Table}' from {path}.");
            return messages;
        }

        private static void EnsureLocalizationProjectSetup(DarkPatternLocalizationConfig config, List<string> messages)
        {
            LocalizationSettings settings = EnsureActiveLocalizationSettingsAsset(messages);
            if (settings == null)
            {
                return;
            }

            ReportDuplicateLocaleAssets(config, messages);
            List<Locale> locales = EnsureLocales(config.SupportedLocaleCodes, config, messages);
            if (HasError(messages))
            {
                return;
            }

            Locale projectLocale = locales.FirstOrDefault(locale =>
                    locale != null &&
                    string.Equals(locale.Identifier.Code, config.DefaultLocaleCode, StringComparison.OrdinalIgnoreCase))
                ?? locales.FirstOrDefault(locale =>
                    locale != null &&
                    string.Equals(locale.Identifier.Code, config.FallbackLocaleCode, StringComparison.OrdinalIgnoreCase))
                ?? locales.FirstOrDefault(locale => locale != null);

            if (projectLocale != null && LocalizationSettings.ProjectLocale != projectLocale)
            {
                LocalizationSettings.ProjectLocale = projectLocale;
                messages.Add($"Set Localization project locale to '{projectLocale.Identifier.Code}'.");
            }

            LocalizationSettings.InitializeSynchronously = true;
            settings.ResetState();
            EditorUtility.SetDirty(settings);
        }

        private static LocalizationSettings EnsureActiveLocalizationSettingsAsset(List<string> messages)
        {
            LocalizationSettings active = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (active == null)
            {
                active = FindLocalizationSettingsAsset();
                if (active == null)
                {
                    EnsureDirectory("Assets/Localization");
                    string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Localization/Localization Settings.asset");
                    active = ScriptableObject.CreateInstance<LocalizationSettings>();
                    active.name = "Default Localization Settings";
                    AssetDatabase.CreateAsset(active, path);
                    messages.Add($"Created active Localization Settings asset at {path}.");
                }
                else
                {
                    messages.Add($"Using existing Localization Settings asset at {AssetDatabase.GetAssetPath(active)}.");
                }

                LocalizationEditorSettings.ActiveLocalizationSettings = active;
                messages.Add("Registered active Localization Settings in EditorBuildSettings.");
            }

            LocalizationSettings.Instance = active;
            return active;
        }

        private static LocalizationSettings FindLocalizationSettingsAsset()
        {
            return AssetDatabase.FindAssets("t:LocalizationSettings")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<LocalizationSettings>)
                .FirstOrDefault(settings => settings != null);
        }

        private static LocalizationJsonDocument BuildJsonDocument(StringTableCollection collection, DarkPatternLocalizationConfig config)
        {
            var locales = collection.StringTables
                .Where(table => table != null)
                .Select(table => table.LocaleIdentifier.Code)
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (locales.Count == 0)
            {
                locales.Add(config.DefaultLocaleCode);
            }

            var document = new LocalizationJsonDocument
            {
                Table = collection.TableCollectionName,
                SourceLocale = config.DefaultLocaleCode,
                Locales = locales,
                Entries = new List<LocalizationJsonEntry>()
            };

            foreach (var row in collection.GetRowEnumerator())
            {
                List<StringTableEntry> rowEntries = row.TableEntries.ToList();
                var entry = new LocalizationJsonEntry
                {
                    Key = row.KeyEntry.Key,
                    Id = row.KeyEntry.Id,
                    Context = string.Empty,
                    MaxLength = 0,
                    Placeholders = new List<string>(),
                    Values = new Dictionary<string, string>()
                };

                for (int i = 0; i < collection.StringTables.Count; i++)
                {
                    StringTable table = collection.StringTables[i];
                    StringTableEntry tableEntry = i < rowEntries.Count ? rowEntries[i] : null;
                    string localeCode = table.LocaleIdentifier.Code;
                    string value = tableEntry?.Value ?? string.Empty;
                    entry.Values[localeCode] = value;

                    if (string.IsNullOrWhiteSpace(entry.Context))
                    {
                        entry.Context = GetComment(tableEntry);
                    }
                }

                string sourceValue = entry.Values.TryGetValue(document.SourceLocale, out string valueForPlaceholders)
                    ? valueForPlaceholders
                    : entry.Values.Values.FirstOrDefault() ?? string.Empty;
                entry.Placeholders = ExtractPlaceholders(sourceValue);
                document.Entries.Add(entry);
            }

            return document;
        }

        private static List<Locale> EnsureLocales(IEnumerable<string> localeCodes, DarkPatternLocalizationConfig config, List<string> messages)
        {
            var locales = new List<Locale>();
            var seenLocaleCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string localeCode in localeCodes ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(localeCode))
                {
                    continue;
                }

                string normalizedLocaleCode = localeCode.Trim();
                if (!seenLocaleCodes.Add(normalizedLocaleCode))
                {
                    continue;
                }

                Locale locale = FindOrCreateLocale(normalizedLocaleCode, config, messages);
                if (locale != null)
                {
                    locales.Add(locale);
                }
            }

            return locales;
        }

        private static Locale FindOrCreateLocale(string localeCode, DarkPatternLocalizationConfig config, List<string> messages)
        {
            Locale registeredLocale = FindRegisteredEditorLocale(localeCode);
            List<Locale> assetLocales = FindLocaleAssets(localeCode, config);
            Locale locale = SelectPreferredLocale(localeCode, config, registeredLocale, assetLocales);
            if (locale != null)
            {
                RegisterLocaleIfMissing(locale, registeredLocale, messages);
                return locale;
            }

            EnsureDirectory(config.LocaleAssetFolder);
            string canonicalPath = GetCanonicalLocaleAssetPath(localeCode, config);
            UnityEngine.Object existingAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(canonicalPath);
            if (existingAsset != null)
            {
                if (existingAsset is Locale existingLocale &&
                    string.Equals(existingLocale.Identifier.Code, localeCode, StringComparison.OrdinalIgnoreCase))
                {
                    RegisterLocaleIfMissing(existingLocale, registeredLocale, messages);
                    return existingLocale;
                }

                messages.Add($"{canonicalPath}: ERROR: cannot create locale '{localeCode}' because the canonical locale asset path is occupied by incompatible asset '{existingAsset.name}'.");
                return null;
            }

            if (File.Exists(canonicalPath))
            {
                messages.Add($"{canonicalPath}: ERROR: cannot create locale '{localeCode}' because the canonical locale asset path already exists but is not a loadable Locale asset.");
                return null;
            }

            locale = CreateEditorLocale(localeCode, config);
            AssetDatabase.CreateAsset(locale, canonicalPath);
            LocalizationEditorSettings.AddLocale(locale);
            messages.Add($"Created locale '{localeCode}' at {canonicalPath}.");
            return locale;
        }

        private static Locale FindRegisteredEditorLocale(string localeCode)
        {
            Locale locale = LocalizationEditorSettings.GetLocale(localeCode);
            if (locale != null)
            {
                return locale;
            }

            return LocalizationEditorSettings.GetPseudoLocales()
                .FirstOrDefault(candidate =>
                    candidate != null &&
                    string.Equals(candidate.Identifier.Code, localeCode, StringComparison.OrdinalIgnoreCase));
        }

        private static List<Locale> FindLocaleAssets(string localeCode, DarkPatternLocalizationConfig config)
        {
            return FindAllLocaleAssets(config)
                .Where(locale => string.Equals(locale.Identifier.Code, localeCode, StringComparison.OrdinalIgnoreCase))
                .OrderBy(locale => GetLocalePreferenceRank(localeCode, config, locale))
                .ThenBy(locale => GetLocaleAssetPath(locale), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<Locale> FindAllLocaleAssets(DarkPatternLocalizationConfig config)
        {
            string localeFolder = NormalizeAssetPath(config.LocaleAssetFolder);
            if (!Directory.Exists(localeFolder))
            {
                return new List<Locale>();
            }

            string[] searchFolders = { localeFolder };
            return AssetDatabase.FindAssets("t:Locale", searchFolders)
                .Concat(AssetDatabase.FindAssets("t:PseudoLocale", searchFolders))
                .Distinct(StringComparer.Ordinal)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => AssetDatabase.LoadAssetAtPath<Locale>(path))
                .Where(locale => locale != null && !string.IsNullOrWhiteSpace(locale.Identifier.Code))
                .ToList();
        }

        private static Locale SelectPreferredLocale(
            string localeCode,
            DarkPatternLocalizationConfig config,
            Locale registeredLocale,
            IReadOnlyList<Locale> assetLocales)
        {
            Locale canonicalAsset = assetLocales.FirstOrDefault(locale =>
                string.Equals(GetLocaleAssetPath(locale), GetCanonicalLocaleAssetPath(localeCode, config), StringComparison.OrdinalIgnoreCase));
            if (canonicalAsset != null)
            {
                return canonicalAsset;
            }

            return registeredLocale ?? assetLocales.FirstOrDefault();
        }

        private static void RegisterLocaleIfMissing(Locale locale, Locale registeredLocale, List<string> messages)
        {
            if (locale == null)
            {
                return;
            }

            if (registeredLocale == locale)
            {
                return;
            }

            if (registeredLocale != null)
            {
                messages.Add($"Locale '{locale.Identifier.Code}': WARNING: using '{GetLocaleAssetPath(locale)}', but Unity also has registered locale '{GetLocaleAssetPath(registeredLocale)}'. Remove duplicate locale assets to avoid Unity ignoring one locale.");
                return;
            }

            LocalizationEditorSettings.AddLocale(locale);
            messages.Add($"Registered existing locale '{locale.Identifier.Code}' from {GetLocaleAssetPath(locale)}.");
        }

        private static void ReportDuplicateLocaleAssets(DarkPatternLocalizationConfig config, List<string> messages)
        {
            foreach (IGrouping<string, Locale> group in FindAllLocaleAssets(config)
                         .GroupBy(locale => locale.Identifier.Code, StringComparer.OrdinalIgnoreCase))
            {
                List<Locale> duplicates = group
                    .OrderBy(locale => GetLocalePreferenceRank(group.Key, config, locale))
                    .ThenBy(locale => GetLocaleAssetPath(locale), StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (duplicates.Count <= 1)
                {
                    continue;
                }

                string preferredPath = GetLocaleAssetPath(duplicates[0]);
                string duplicatePaths = string.Join(", ", duplicates.Select(GetLocaleAssetPath));
                messages.Add($"Locale '{group.Key}': WARNING: duplicate locale assets share this Id ({duplicatePaths}). Reusing '{preferredPath}'; delete suffixed duplicates to stop Unity ignoring a locale.");
            }
        }

        private static int GetLocalePreferenceRank(string localeCode, DarkPatternLocalizationConfig config, Locale locale)
        {
            string path = GetLocaleAssetPath(locale);
            if (string.Equals(path, GetCanonicalLocaleAssetPath(localeCode, config), StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            return 1;
        }

        private static string GetCanonicalLocaleAssetPath(string localeCode, DarkPatternLocalizationConfig config)
        {
            return NormalizeAssetPath(Path.Combine(config.LocaleAssetFolder, $"{localeCode}.asset"));
        }

        private static string GetLocaleAssetPath(Locale locale)
        {
            return NormalizeAssetPath(locale == null ? string.Empty : AssetDatabase.GetAssetPath(locale));
        }

        private static string NormalizeAssetPath(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Trim().Replace('\\', '/');
        }

        private static Locale CreateEditorLocale(string localeCode, DarkPatternLocalizationConfig config)
        {
            if (string.Equals(localeCode, config.PseudoLocaleCode, StringComparison.OrdinalIgnoreCase))
            {
                PseudoLocale pseudoLocale = PseudoLocale.CreatePseudoLocale();
                pseudoLocale.Identifier = new LocaleIdentifier(localeCode);
                pseudoLocale.LocaleName = "Pseudo";
                pseudoLocale.name = localeCode;
                return pseudoLocale;
            }

            return Locale.CreateLocale(localeCode);
        }

        private static StringTableCollection EnsureStringTableCollection(string tableName, IList<Locale> locales, DarkPatternLocalizationConfig config, List<string> messages)
        {
            if (string.IsNullOrWhiteSpace(tableName))
            {
                messages.Add("JSON import: ERROR: table name is empty.");
                return null;
            }

            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(tableName);
            if (collection != null)
            {
                return collection;
            }

            EnsureDirectory(config.StringTableAssetFolder);
            collection = LocalizationEditorSettings.CreateStringTableCollection(tableName.Trim(), config.StringTableAssetFolder, locales);
            messages.Add($"Created String Table Collection '{tableName}'.");
            return collection;
        }

        private static StringTable EnsureTable(StringTableCollection collection, Locale locale, List<string> messages)
        {
            StringTable table = collection.GetTable(locale.Identifier) as StringTable;
            if (table != null)
            {
                return table;
            }

            table = collection.AddNewTable(locale.Identifier) as StringTable;
            if (table == null)
            {
                messages.Add($"{collection.TableCollectionName}: ERROR: failed to create table for locale '{locale.Identifier.Code}'.");
                return null;
            }

            messages.Add($"Created table '{collection.TableCollectionName}' for locale '{locale.Identifier.Code}'.");
            return table;
        }

        private static StringTableEntry GetOrCreateEntry(StringTable table, LocalizationJsonEntry jsonEntry, string value)
        {
            StringTableEntry existingEntry = table.GetEntry(jsonEntry.Key);
            if (existingEntry != null)
            {
                return existingEntry;
            }

            if (jsonEntry.Id > 0)
            {
                SharedTableData.SharedTableEntry sharedEntry = table.SharedData.GetEntry(jsonEntry.Id);
                if (sharedEntry == null)
                {
                    table.SharedData.AddKey(jsonEntry.Key, jsonEntry.Id);
                }
                else if (!string.Equals(sharedEntry.Key, jsonEntry.Key, StringComparison.Ordinal))
                {
                    return table.AddEntry(jsonEntry.Key, value);
                }

                return table.AddEntry(jsonEntry.Id, value);
            }

            return table.AddEntry(jsonEntry.Key, value);
        }

        private static void ValidateDocument(LocalizationJsonDocument document, string path, List<string> messages)
        {
            if (string.IsNullOrWhiteSpace(document.Table))
            {
                messages.Add($"{path}: ERROR: missing table name.");
            }

            if (document.Locales == null || document.Locales.Count == 0)
            {
                messages.Add($"{path}: ERROR: no locales listed.");
            }

            if (document.Entries == null || document.Entries.Count == 0)
            {
                messages.Add($"{path}: ERROR: no entries listed.");
                return;
            }

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LocalizationJsonEntry entry in document.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Key))
                {
                    messages.Add($"{path}: ERROR: entry with empty key.");
                    continue;
                }

                if (!seenKeys.Add(entry.Key))
                {
                    messages.Add($"{path}: ERROR: duplicate key '{entry.Key}'.");
                }

                foreach (string locale in document.Locales ?? Enumerable.Empty<string>())
                {
                    if (entry.Values == null || !entry.Values.ContainsKey(locale))
                    {
                        messages.Add($"{path}: WARNING: '{entry.Key}' missing locale '{locale}'.");
                    }
                }

                ValidatePlaceholders(path, entry, messages);
                ValidateMaxLength(path, entry, messages);
                ValidateItemBaseNameDoesNotIncludeGeneratedStableSuffix(path, document, entry, messages);
            }
        }

        private static void ValidateSceneItemsAgainstJson(
            string scenePath,
            LocalizationJsonDocument itemsDocument,
            DarkPatternLocalizationConfig config,
            List<string> messages)
        {
            if (!File.Exists(scenePath))
            {
                messages.Add($"{scenePath}: WARNING: scene file not found; skipped scene localization sync validation.");
                return;
            }

            var entriesByKey = (itemsDocument.Entries ?? new List<LocalizationJsonEntry>())
                .Where(entry => entry != null && !string.IsNullOrWhiteSpace(entry.Key))
                .GroupBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

            string sceneText = File.ReadAllText(scenePath);
            int checkedProductCount = 0;
            var legacyOverrides = new List<string>();

            foreach (SerializedSceneItemText itemText in ExtractSerializedSceneItems(sceneText))
            {
                if (!string.IsNullOrWhiteSpace(itemText.LegacyNameOverride))
                {
                    string label = string.IsNullOrWhiteSpace(itemText.ProductId)
                        ? itemText.LegacyNameOverride
                        : $"{itemText.ProductId}: '{itemText.LegacyNameOverride}'";
                    legacyOverrides.Add(label);
                }

                if (string.IsNullOrWhiteSpace(itemText.ProductId))
                {
                    continue;
                }

                checkedProductCount++;
                string key = $"item.{DarkPatternLocalizationService.NormalizeKeyToken(itemText.ProductId)}.name";
                if (!entriesByKey.TryGetValue(key, out LocalizationJsonEntry entry))
                {
                    messages.Add($"{scenePath}: ERROR: productId '{itemText.ProductId}' is missing localization key '{key}' in {itemsDocument.Table}.");
                    continue;
                }

                ValidateRequiredItemLocale(scenePath, itemText.ProductId, key, entry, config.DefaultLocaleCode, messages);
                ValidateRequiredItemLocale(scenePath, itemText.ProductId, key, entry, "zh-Hans", messages);
            }

            if (checkedProductCount == 0)
            {
                messages.Add($"{scenePath}: WARNING: no scene Item productId values were found.");
            }

            if (legacyOverrides.Count > 0)
            {
                string samples = string.Join(", ", legacyOverrides.Take(8));
                string suffix = legacyOverrides.Count > 8 ? ", ..." : string.Empty;
                messages.Add($"{scenePath}: WARNING: {legacyOverrides.Count} legacy Item.priceTagNameOverride value(s) are serialized but hidden and ignored. Samples: {samples}{suffix}");
            }
        }

        private static IEnumerable<SerializedSceneItemText> ExtractSerializedSceneItems(string sceneText)
        {
            if (string.IsNullOrEmpty(sceneText))
            {
                yield break;
            }

            foreach (Match match in SerializedItemBlockRegex.Matches(sceneText))
            {
                string block = match.Groups["block"].Value;
                yield return new SerializedSceneItemText(
                    ReadSerializedLineValue(block, "productId"),
                    ReadSerializedLineValue(block, "priceTagNameOverride"));
            }
        }

        private static string ReadSerializedLineValue(string block, string fieldName)
        {
            if (string.IsNullOrEmpty(block))
            {
                return string.Empty;
            }

            Match match = Regex.Match(
                block,
                @"^[ \t]*" + Regex.Escape(fieldName) + @":[ \t]*(?<value>[^\r\n]*)\r?$",
                RegexOptions.Multiline);
            return match.Success ? match.Groups["value"].Value.Trim().Trim('"') : string.Empty;
        }

        private static void ValidateRequiredItemLocale(
            string scenePath,
            string productId,
            string key,
            LocalizationJsonEntry entry,
            string localeCode,
            List<string> messages)
        {
            if (entry.Values == null || !entry.Values.TryGetValue(localeCode, out string value) || string.IsNullOrWhiteSpace(value))
            {
                messages.Add($"{scenePath}: ERROR: productId '{productId}' key '{key}' has no '{localeCode}' item display name.");
                return;
            }

            if (StableGeneratedSuffixRegex.IsMatch(value))
            {
                messages.Add($"{scenePath}: ERROR: productId '{productId}' key '{key}' locale '{localeCode}' includes a generated stable suffix in '{value}'. Keep item base names suffix-free.");
            }
        }

        private static void ValidateItemBaseNameDoesNotIncludeGeneratedStableSuffix(
            string path,
            LocalizationJsonDocument document,
            LocalizationJsonEntry entry,
            List<string> messages)
        {
            if (!string.Equals(document.Table, "darkpattern_items", StringComparison.OrdinalIgnoreCase) ||
                entry.Values == null ||
                string.IsNullOrWhiteSpace(entry.Key) ||
                !entry.Key.StartsWith("item.", StringComparison.OrdinalIgnoreCase) ||
                !entry.Key.EndsWith(".name", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            foreach (KeyValuePair<string, string> localeValue in entry.Values)
            {
                if (!string.IsNullOrEmpty(localeValue.Value) && StableGeneratedSuffixRegex.IsMatch(localeValue.Value))
                {
                    messages.Add($"{path}: ERROR: '{entry.Key}' locale '{localeValue.Key}' contains generated stable suffix in '{localeValue.Value}'. Keep item base names suffix-free.");
                }
            }
        }

        private static void ValidatePlaceholders(string path, LocalizationJsonEntry entry, List<string> messages)
        {
            var expected = new HashSet<string>(entry.Placeholders ?? new List<string>(), StringComparer.Ordinal);
            if (expected.Count == 0 || entry.Values == null)
            {
                return;
            }

            foreach (KeyValuePair<string, string> localeValue in entry.Values)
            {
                var actual = new HashSet<string>(ExtractPlaceholders(localeValue.Value), StringComparer.Ordinal);
                List<string> unexpected = actual
                    .Where(placeholder => !expected.Contains(placeholder))
                    .OrderBy(placeholder => placeholder, StringComparer.Ordinal)
                    .ToList();
                if (unexpected.Count > 0)
                {
                    messages.Add($"{path}: ERROR: '{entry.Key}' locale '{localeValue.Key}' uses undeclared placeholder(s) {string.Join(", ", unexpected)}. Declared {string.Join(", ", expected)}.");
                }
            }
        }

        private static void ValidateMaxLength(string path, LocalizationJsonEntry entry, List<string> messages)
        {
            if (entry.MaxLength <= 0 || entry.Values == null)
            {
                return;
            }

            foreach (KeyValuePair<string, string> localeValue in entry.Values)
            {
                if ((localeValue.Value?.Length ?? 0) > entry.MaxLength)
                {
                    messages.Add($"{path}: WARNING: '{entry.Key}' locale '{localeValue.Key}' is longer than maxLength {entry.MaxLength}.");
                }
            }
        }

        private static LocalizationJsonDocument ReadDocument(string path, List<string> messages)
        {
            try
            {
                string json = File.ReadAllText(path);
                LocalizationJsonDocument document = JsonConvert.DeserializeObject<LocalizationJsonDocument>(json);
                if (document == null)
                {
                    messages.Add($"{path}: ERROR: file did not deserialize to a localization document.");
                }

                document?.Normalize();
                return document;
            }
            catch (Exception exception)
            {
                messages.Add($"{path}: ERROR: {exception.Message}");
                return null;
            }
        }

        private static void WriteDocument(string path, LocalizationJsonDocument document)
        {
            EnsureDirectory(Path.GetDirectoryName(path));
            string json = JsonConvert.SerializeObject(document, Formatting.Indented);
            File.WriteAllText(path, json);
        }

        private static IEnumerable<string> EnumerateJsonFiles(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                return Enumerable.Empty<string>();
            }

            return Directory.GetFiles(folder, "*.json", SearchOption.TopDirectoryOnly)
                .Where(path => !path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static List<string> ExtractPlaceholders(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return new List<string>();
            }

            return PlaceholderRegex.Matches(value)
                .Cast<Match>()
                .Select(match => match.Value)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(match => match, StringComparer.Ordinal)
                .ToList();
        }

        private static bool ShouldUseSmartString(IEnumerable<string> placeholders)
        {
            return placeholders != null && placeholders.Any(placeholder => NumericPlaceholderRegex.IsMatch(placeholder));
        }

        private static bool HasError(IEnumerable<string> messages)
        {
            return messages != null &&
                   messages.Any(message => message.IndexOf("ERROR:", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string GetComment(StringTableEntry entry)
        {
            Comment comment = entry?.MetadataEntries?.OfType<Comment>().FirstOrDefault();
            return comment?.CommentText ?? string.Empty;
        }

        private static void AddOrReplaceComment(StringTableEntry entry, string commentText)
        {
            if (entry == null || string.IsNullOrWhiteSpace(commentText))
            {
                return;
            }

            Comment existing = entry.MetadataEntries?.OfType<Comment>().FirstOrDefault();
            if (existing != null)
            {
                existing.CommentText = commentText.Trim();
                return;
            }

            entry.AddMetadata(new Comment { CommentText = commentText.Trim() });
        }

        private static DarkPatternLocalizationConfig LoadConfigAsset()
        {
            string[] guids = AssetDatabase.FindAssets($"t:{nameof(DarkPatternLocalizationConfig)}");
            if (guids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                DarkPatternLocalizationConfig existing = AssetDatabase.LoadAssetAtPath<DarkPatternLocalizationConfig>(path);
                if (existing != null)
                {
                    return existing;
                }
            }

            EnsureDirectory("Assets/Resources");
            string assetPath = $"Assets/Resources/{DarkPatternLocalizationConfig.ResourceName}.asset";
            var config = ScriptableObject.CreateInstance<DarkPatternLocalizationConfig>();
            AssetDatabase.CreateAsset(config, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return config;
        }

        private static void EnsureDirectory(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || Directory.Exists(folder))
            {
                return;
            }

            Directory.CreateDirectory(folder);
        }

        private sealed class SerializedSceneItemText
        {
            public SerializedSceneItemText(string productId, string legacyNameOverride)
            {
                ProductId = string.IsNullOrWhiteSpace(productId) ? string.Empty : productId.Trim();
                LegacyNameOverride = string.IsNullOrWhiteSpace(legacyNameOverride) ? string.Empty : legacyNameOverride.Trim();
            }

            public string ProductId { get; }
            public string LegacyNameOverride { get; }
        }

        private static void ReportMessages(string title, IReadOnlyList<string> messages)
        {
            string body = string.Join("\n", messages);
            bool hasError = HasError(messages);

            if (hasError)
            {
                Debug.LogError($"{title}\n{body}");
            }
            else
            {
                Debug.Log($"{title}\n{body}");
            }
        }
    }

    [InitializeOnLoad]
    internal static class DarkPatternLocalizationSceneSyncGuard
    {
        static DarkPatternLocalizationSceneSyncGuard()
        {
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode || Application.isBatchMode)
            {
                return;
            }

            IReadOnlyList<string> messages = DarkPatternLocalizationJsonTool.ValidateSceneLocalizationSync();
            List<string> errors = messages
                .Where(message => message.IndexOf("ERROR:", StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();
            if (errors.Count == 0)
            {
                return;
            }

            EditorApplication.isPlaying = false;
            Debug.LogError("Blocked Play Mode because scene localization is out of sync.\n" + string.Join("\n", errors));
        }
    }

    [Serializable]
    public sealed class LocalizationJsonDocument
    {
        [JsonProperty("table")] public string Table = string.Empty;
        [JsonProperty("sourceLocale")] public string SourceLocale = "en";
        [JsonProperty("locales")] public List<string> Locales = new List<string>();
        [JsonProperty("entries")] public List<LocalizationJsonEntry> Entries = new List<LocalizationJsonEntry>();

        public void Normalize()
        {
            Table = string.IsNullOrWhiteSpace(Table) ? string.Empty : Table.Trim();
            SourceLocale = string.IsNullOrWhiteSpace(SourceLocale) ? "en" : SourceLocale.Trim();
            Locales = Locales?
                .Where(locale => !string.IsNullOrWhiteSpace(locale))
                .Select(locale => locale.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<string>();
            Entries ??= new List<LocalizationJsonEntry>();

            foreach (LocalizationJsonEntry entry in Entries)
            {
                entry?.Normalize();
            }
        }
    }

    [Serializable]
    public sealed class LocalizationJsonEntry
    {
        [JsonProperty("key")] public string Key = string.Empty;
        [JsonProperty("id")] public long Id;
        [JsonProperty("context")] public string Context = string.Empty;
        [JsonProperty("maxLength")] public int MaxLength;
        [JsonProperty("placeholders")] public List<string> Placeholders = new List<string>();
        [JsonProperty("values")] public Dictionary<string, string> Values = new Dictionary<string, string>();

        public void Normalize()
        {
            Key = string.IsNullOrWhiteSpace(Key) ? string.Empty : Key.Trim();
            Context = string.IsNullOrWhiteSpace(Context) ? string.Empty : Context.Trim();
            MaxLength = Mathf.Max(0, MaxLength);
            Placeholders = Placeholders?
                .Where(placeholder => !string.IsNullOrWhiteSpace(placeholder))
                .Select(placeholder => placeholder.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList() ?? new List<string>();
            Values = Values?
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Key))
                .ToDictionary(pair => pair.Key.Trim(), pair => pair.Value ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
