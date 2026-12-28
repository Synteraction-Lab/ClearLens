using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace DarkPattern.Localization.Editor
{
    public static class DarkPatternFontSetupTool
    {
        private const string MenuRoot = "DarkPattern/Localization/";
        private const string FontSourceFolder = "Assets/Font";
        private const string TmpFontAssetFolder = "Assets/TextMesh Pro/Resources/Fonts & Materials";
        private const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        private const string LiberationSansPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string LiberationSansFallbackPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset";
        private const string LocalizationExternalFolder = "Assets/LocalizationExternal";

        [MenuItem(MenuRoot + "Setup TMP Chinese Font")]
        public static void SetupTmpChineseFont()
        {
            var messages = new List<string>();

            Font sourceFont = FindChineseSourceFont(messages);
            if (sourceFont == null)
            {
                Report("Setup TMP Chinese Font", messages);
                return;
            }

            TMP_FontAsset chineseFontAsset = GetOrCreateTmpFontAsset(sourceFont, messages);
            if (chineseFontAsset == null)
            {
                Report("Setup TMP Chinese Font", messages);
                return;
            }

            ConfigureDynamicFallbackFont(chineseFontAsset);
            RepairTmpFontAssetSubAssets(chineseFontAsset, messages, rebuildGlyphsWhenBroken: true);
            AddFallbackToTmpSettings(chineseFontAsset, messages);
            AddFallbackToFontAsset(LiberationSansPath, chineseFontAsset, messages);
            AddFallbackToFontAsset(LiberationSansFallbackPath, chineseFontAsset, messages);
            PreloadLocalizedGlyphs(chineseFontAsset, messages);

            EditorUtility.SetDirty(chineseFontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report("Setup TMP Chinese Font", messages);
        }

        [MenuItem(MenuRoot + "Repair TMP Chinese Font Asset")]
        public static void RepairTmpChineseFontAsset()
        {
            var messages = new List<string>();
            TMP_FontAsset fallback = FindChineseTmpFontAsset();
            if (fallback == null)
            {
                messages.Add("ERROR: No NotoSansSC/SourceHan TMP font asset found. Run DarkPattern/Localization/Setup TMP Chinese Font first.");
                Report("Repair TMP Chinese Font Asset", messages);
                return;
            }

            ConfigureDynamicFallbackFont(fallback);
            RepairTmpFontAssetSubAssets(fallback, messages, rebuildGlyphsWhenBroken: true);
            PreloadLocalizedGlyphs(fallback, messages);

            EditorUtility.SetDirty(fallback);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report("Repair TMP Chinese Font Asset", messages);
        }

        [MenuItem(MenuRoot + "Validate TMP Localized Glyphs")]
        public static void ValidateTmpLocalizedGlyphs()
        {
            var messages = new List<string>();
            TMP_FontAsset fallback = FindChineseTmpFontAsset();
            if (fallback == null)
            {
                messages.Add("ERROR: No NotoSansSC/SourceHan TMP font asset found. Run DarkPattern/Localization/Setup TMP Chinese Font first.");
                Report("Validate TMP Localized Glyphs", messages);
                return;
            }

            ConfigureDynamicFallbackFont(fallback);
            RepairTmpFontAssetSubAssets(fallback, messages, rebuildGlyphsWhenBroken: true);

            string localizedCharacters = CollectLocalizedCharacters(messages);
            if (string.IsNullOrEmpty(localizedCharacters))
            {
                messages.Add("No localized characters found in Assets/LocalizationExternal.");
                Report("Validate TMP Localized Glyphs", messages);
                return;
            }

            string missingCharacters = EnsureCharacters(fallback, localizedCharacters);
            if (!string.IsNullOrEmpty(missingCharacters))
            {
                messages.Add($"ERROR: TMP fallback '{fallback.name}' is missing {missingCharacters.Length} localized character(s): {missingCharacters}");
            }
            else
            {
                messages.Add($"OK: TMP fallback '{fallback.name}' can render all localized JSON characters.");
            }

            EditorUtility.SetDirty(fallback);
            AssetDatabase.SaveAssets();
            Report("Validate TMP Localized Glyphs", messages);
        }

        private static Font FindChineseSourceFont(List<string> messages)
        {
            string[] candidates = AssetDatabase.FindAssets("t:Font", new[] { FontSourceFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
                               path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(path => Path.GetFileNameWithoutExtension(path).IndexOf("NotoSansSC", StringComparison.OrdinalIgnoreCase) >= 0)
                .ThenByDescending(path => Path.GetFileNameWithoutExtension(path).IndexOf("SourceHanSansSC", StringComparison.OrdinalIgnoreCase) >= 0)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (string path in candidates)
            {
                Font font = AssetDatabase.LoadAssetAtPath<Font>(path);
                if (font != null)
                {
                    messages.Add($"Using source font '{path}'.");
                    return font;
                }
            }

            messages.Add($"ERROR: No .ttf/.otf font found under {FontSourceFolder}.");
            return null;
        }

        private static TMP_FontAsset GetOrCreateTmpFontAsset(Font sourceFont, List<string> messages)
        {
            TMP_FontAsset existing = FindChineseTmpFontAsset();
            if (existing != null)
            {
                messages.Add($"Using existing TMP font asset '{AssetDatabase.GetAssetPath(existing)}'.");
                return existing;
            }

            if (!Directory.Exists(TmpFontAssetFolder))
            {
                Directory.CreateDirectory(TmpFontAssetFolder);
            }

            string assetName = $"{sourceFont.name} SDF";
            string assetPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(TmpFontAssetFolder, $"{assetName}.asset"));
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                90,
                9,
                GlyphRenderMode.SDFAA,
                2048,
                2048,
                AtlasPopulationMode.Dynamic,
                true);
            if (fontAsset == null)
            {
                messages.Add($"ERROR: Failed to create TMP font asset from '{AssetDatabase.GetAssetPath(sourceFont)}'.");
                return null;
            }

            fontAsset.name = assetName;
            ConfigureDynamicFallbackFont(fontAsset);
            AssetDatabase.CreateAsset(fontAsset, assetPath);
            RepairTmpFontAssetSubAssets(fontAsset, messages, rebuildGlyphsWhenBroken: false);
            messages.Add($"Created TMP font asset '{assetPath}'.");
            return fontAsset;
        }

        private static TMP_FontAsset FindChineseTmpFontAsset()
        {
            return AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { TmpFontAssetFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path =>
                {
                    string fileName = Path.GetFileNameWithoutExtension(path);
                    return fileName.IndexOf("NotoSansSC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           fileName.IndexOf("Noto Sans SC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           fileName.IndexOf("SourceHanSansSC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           fileName.IndexOf("Source Han Sans SC", StringComparison.OrdinalIgnoreCase) >= 0;
                })
                .Select(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>)
                .FirstOrDefault(asset => asset != null);
        }

        private static void ConfigureDynamicFallbackFont(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null)
            {
                return;
            }

            fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            fontAsset.isMultiAtlasTexturesEnabled = true;
            SetSerializedInt(fontAsset, "m_AtlasWidth", 2048);
            SetSerializedInt(fontAsset, "m_AtlasHeight", 2048);
            SetSerializedBool(fontAsset, "m_ClearDynamicDataOnBuild", false);
        }

        private static void RepairTmpFontAssetSubAssets(TMP_FontAsset fontAsset, List<string> messages, bool rebuildGlyphsWhenBroken)
        {
            if (fontAsset == null)
            {
                return;
            }

            bool atlasWasBroken = EnsurePrimaryAtlasTexture(fontAsset, messages);
            bool materialWasBroken = EnsurePrimaryMaterial(fontAsset, messages);
            ApplyMaterialAtlasSettings(fontAsset);

            if (rebuildGlyphsWhenBroken && atlasWasBroken)
            {
                fontAsset.ClearFontAssetData(setAtlasSizeToZero: false);
                ApplyMaterialAtlasSettings(fontAsset);
                messages.Add($"Rebuilt atlas data for '{fontAsset.name}' because the primary atlas texture reference was missing.");
            }

            fontAsset.ReadFontAssetDefinition();
            EditorUtility.SetDirty(fontAsset);

            if (materialWasBroken)
            {
                messages.Add($"Repaired TMP material reference for '{fontAsset.name}'.");
            }
        }

        private static bool EnsurePrimaryAtlasTexture(TMP_FontAsset fontAsset, List<string> messages)
        {
            Texture2D[] existingTextures = fontAsset.atlasTextures;
            var liveTextures = existingTextures == null
                ? new List<Texture2D>()
                : existingTextures.Where(texture => texture != null).ToList();

            bool primaryWasMissing = existingTextures == null || existingTextures.Length == 0 || existingTextures[0] == null;
            Texture2D primaryTexture = primaryWasMissing ? liveTextures.FirstOrDefault() : existingTextures[0];
            if (primaryTexture == null)
            {
                primaryTexture = CreateAtlasTexture(fontAsset);
                liveTextures.Insert(0, primaryTexture);
                primaryWasMissing = true;
            }

            AddSubAssetIfNeeded(primaryTexture, fontAsset);
            primaryTexture.name = string.IsNullOrEmpty(primaryTexture.name)
                ? $"{fontAsset.name} Atlas"
                : primaryTexture.name;

            var repairedTextures = new List<Texture2D> { primaryTexture };
            foreach (Texture2D texture in liveTextures)
            {
                if (texture == null || texture == primaryTexture || repairedTextures.Contains(texture))
                {
                    continue;
                }

                AddSubAssetIfNeeded(texture, fontAsset);
                repairedTextures.Add(texture);
            }

            bool atlasReferencesChanged = primaryWasMissing || existingTextures == null || repairedTextures.Count != existingTextures.Length;
            if (atlasReferencesChanged)
            {
                fontAsset.atlasTextures = repairedTextures.ToArray();
                EditorUtility.SetDirty(fontAsset);
                messages.Add($"Repaired atlas texture references for '{fontAsset.name}'.");
            }

            return atlasReferencesChanged;
        }

        private static Texture2D CreateAtlasTexture(TMP_FontAsset fontAsset)
        {
            var texture = new Texture2D(1, 1, TextureFormat.Alpha8, false)
            {
                name = $"{fontAsset.name} Atlas",
                hideFlags = HideFlags.None
            };
            return texture;
        }

        private static bool EnsurePrimaryMaterial(TMP_FontAsset fontAsset, List<string> messages)
        {
            Material material = fontAsset.material;
            bool materialWasMissing = material == null;
            if (materialWasMissing)
            {
                Shader shader = Shader.Find("TextMeshPro/Distance Field") ?? Shader.Find("TextMeshPro/Mobile/Distance Field");
                if (shader == null)
                {
                    messages.Add($"ERROR: Could not find a TextMeshPro distance-field shader for '{fontAsset.name}'.");
                    return false;
                }

                material = new Material(shader)
                {
                    name = $"{fontAsset.name} Material",
                    hideFlags = HideFlags.None
                };
                fontAsset.material = material;
            }

            AddSubAssetIfNeeded(material, fontAsset);
            EditorUtility.SetDirty(material);
            EditorUtility.SetDirty(fontAsset);
            return materialWasMissing;
        }

        private static void ApplyMaterialAtlasSettings(TMP_FontAsset fontAsset)
        {
            Material material = fontAsset.material;
            Texture2D atlasTexture = fontAsset.atlasTextures != null && fontAsset.atlasTextures.Length > 0
                ? fontAsset.atlasTextures[0]
                : null;
            if (material == null || atlasTexture == null)
            {
                return;
            }

            ShaderUtilities.GetShaderPropertyIDs();
            material.SetTexture(ShaderUtilities.ID_MainTex, atlasTexture);
            material.SetFloat(ShaderUtilities.ID_TextureWidth, fontAsset.atlasWidth);
            material.SetFloat(ShaderUtilities.ID_TextureHeight, fontAsset.atlasHeight);

            if (material.HasProperty(ShaderUtilities.ID_GradientScale))
            {
                material.SetFloat(ShaderUtilities.ID_GradientScale, fontAsset.atlasPadding + 1);
            }

            if (material.HasProperty(ShaderUtilities.ID_WeightNormal))
            {
                material.SetFloat(ShaderUtilities.ID_WeightNormal, fontAsset.normalStyle);
            }

            if (material.HasProperty(ShaderUtilities.ID_WeightBold))
            {
                material.SetFloat(ShaderUtilities.ID_WeightBold, fontAsset.boldStyle);
            }

            EditorUtility.SetDirty(material);
        }

        private static bool AddSubAssetIfNeeded(UnityEngine.Object child, UnityEngine.Object parent)
        {
            if (child == null || parent == null)
            {
                return false;
            }

            string childPath = AssetDatabase.GetAssetPath(child);
            if (!string.IsNullOrEmpty(childPath))
            {
                return false;
            }

            AssetDatabase.AddObjectToAsset(child, parent);
            return true;
        }

        private static void AddFallbackToTmpSettings(TMP_FontAsset fallback, List<string> messages)
        {
            TMP_Settings settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(TmpSettingsPath);
            if (settings == null)
            {
                messages.Add($"ERROR: TMP Settings asset not found at '{TmpSettingsPath}'.");
                return;
            }

            if (AddObjectReferenceToArray(settings, "m_fallbackFontAssets", fallback))
            {
                messages.Add($"Added '{fallback.name}' to TMP global fallback fonts.");
            }
            else
            {
                messages.Add($"TMP global fallback fonts already include '{fallback.name}'.");
            }
        }

        private static void AddFallbackToFontAsset(string fontAssetPath, TMP_FontAsset fallback, List<string> messages)
        {
            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontAssetPath);
            if (fontAsset == null)
            {
                messages.Add($"Skipped missing TMP font asset '{fontAssetPath}'.");
                return;
            }

            if (AddObjectReferenceToArray(fontAsset, "fallbackFontAssets", fallback))
            {
                messages.Add($"Added '{fallback.name}' as fallback for '{fontAsset.name}'.");
            }
            else
            {
                messages.Add($"'{fontAsset.name}' already includes fallback '{fallback.name}'.");
            }
        }

        private static bool AddObjectReferenceToArray(UnityEngine.Object owner, string propertyName, UnityEngine.Object value)
        {
            var serializedObject = new SerializedObject(owner);
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property == null || !property.isArray)
            {
                return false;
            }

            for (int i = 0; i < property.arraySize; i++)
            {
                if (property.GetArrayElementAtIndex(i).objectReferenceValue == value)
                {
                    return false;
                }
            }

            int index = property.arraySize;
            property.InsertArrayElementAtIndex(index);
            property.GetArrayElementAtIndex(index).objectReferenceValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(owner);
            return true;
        }

        private static void PreloadLocalizedGlyphs(TMP_FontAsset fontAsset, List<string> messages)
        {
            string characters = CollectLocalizedCharacters(messages);
            if (string.IsNullOrEmpty(characters))
            {
                return;
            }

            string missingCharacters = EnsureCharacters(fontAsset, characters);
            if (!string.IsNullOrEmpty(missingCharacters))
            {
                messages.Add($"WARNING: '{fontAsset.name}' could not add {missingCharacters.Length} localized character(s): {missingCharacters}");
                return;
            }

            messages.Add($"Preloaded {characters.Length} unique localized character(s) into '{fontAsset.name}'.");
        }

        private static string EnsureCharacters(TMP_FontAsset fontAsset, string characters)
        {
            if (fontAsset == null || string.IsNullOrEmpty(characters))
            {
                return string.Empty;
            }

            var missingCharacters = new SortedSet<char>();
            foreach (char character in characters)
            {
                if (fontAsset.HasCharacter(character, searchFallbacks: false, tryAddCharacter: true))
                {
                    continue;
                }

                missingCharacters.Add(character);
            }

            return new string(missingCharacters.ToArray());
        }

        private static void SetSerializedInt(UnityEngine.Object owner, string propertyName, int value)
        {
            var serializedObject = new SerializedObject(owner);
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property == null || property.propertyType != SerializedPropertyType.Integer)
            {
                return;
            }

            property.intValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(owner);
        }

        private static void SetSerializedBool(UnityEngine.Object owner, string propertyName, bool value)
        {
            var serializedObject = new SerializedObject(owner);
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property == null || property.propertyType != SerializedPropertyType.Boolean)
            {
                return;
            }

            property.boolValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(owner);
        }

        private static string CollectLocalizedCharacters(List<string> messages)
        {
            if (!Directory.Exists(LocalizationExternalFolder))
            {
                messages.Add($"WARNING: Localization folder '{LocalizationExternalFolder}' does not exist.");
                return string.Empty;
            }

            var characters = new SortedSet<char>();
            foreach (string path in Directory.GetFiles(LocalizationExternalFolder, "*.json", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    JObject document = JObject.Parse(File.ReadAllText(path));
                    foreach (JToken valueToken in document.SelectTokens("$.entries[*].values.*"))
                    {
                        string value = valueToken.Type == JTokenType.String ? valueToken.Value<string>() : string.Empty;
                        if (string.IsNullOrEmpty(value))
                        {
                            continue;
                        }

                        foreach (char character in value)
                        {
                            if (!char.IsControl(character) && !char.IsWhiteSpace(character))
                            {
                                characters.Add(character);
                            }
                        }
                    }
                }
                catch (Exception exception)
                {
                    messages.Add($"WARNING: Could not read localized glyphs from '{path}': {exception.Message}");
                }
            }

            return new string(characters.ToArray());
        }

        private static void Report(string title, IReadOnlyList<string> messages)
        {
            string body = messages == null || messages.Count == 0
                ? "Done."
                : string.Join("\n", messages);
            Debug.Log($"DarkPattern {title}:\n{body}");
            EditorUtility.DisplayDialog(title, body, "OK");
        }
    }
}
