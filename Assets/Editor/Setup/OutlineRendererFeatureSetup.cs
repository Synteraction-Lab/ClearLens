// Adds Easy Performant Outline's renderer feature to the project's URP renderer when that package is installed.
//
// The package is optional and cannot be shipped with this repository. Shipping the renderer with the feature already
// in its list leaves an empty entry for everyone without the package. URP then fails while preparing a player build:
// the localization content is left out and unused shader variants are not stripped. So the list ships without the
// entry, and this script adds it when the package is there.
//
// Like ModernSupermarketPatches, this uses no other assembly, so it finds the feature by name and edits the renderer
// through SerializedObject.

using System;
using UnityEditor;
using UnityEngine;

namespace DarkPattern.Setup
{
    public static class OutlineRendererFeatureSetup
    {
        private const string RendererPath = "Assets/Settings/New Universal Render Pipeline Asset_Renderer.asset";
        private const string FeatureTypeName = "EPOOutline.URPOutlineFeature, EPOURP";

        [InitializeOnLoadMethod]
        private static void ScheduleSetup()
        {
            // Without the package there is nothing to do, so most sessions stop here.
            if (Type.GetType(FeatureTypeName) != null) EditorApplication.delayCall += SetUpWhenReady;
        }

        private static void SetUpWhenReady()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += SetUpWhenReady;
                return;
            }

            AddFeatureIfMissing();
        }

        [MenuItem("DarkPattern/Setup/Set Up Easy Performant Outline", priority = 20)]
        public static void SetUp()
        {
            if (Type.GetType(FeatureTypeName) == null)
            {
                Debug.Log("[DarkPattern] Easy Performant Outline is not installed. The built-in outlines are used.");
            }
            else if (!AddFeatureIfMissing())
            {
                Debug.Log("[DarkPattern] Easy Performant Outline is already set up.");
            }
        }

        private static bool AddFeatureIfMissing()
        {
            var featureType = Type.GetType(FeatureTypeName);
            var renderer = AssetDatabase.LoadMainAssetAtPath(RendererPath);
            if (featureType == null || !renderer)
            {
                if (!renderer) Debug.LogError($"[DarkPattern] URP renderer not found at {RendererPath}.");
                return false;
            }

            var serialized = new SerializedObject(renderer);
            var features = serialized.FindProperty("m_RendererFeatures");
            var featureIds = serialized.FindProperty("m_RendererFeatureMap");

            for (int i = 0; i < features.arraySize; i++)
            {
                if (featureType.IsInstanceOfType(features.GetArrayElementAtIndex(i).objectReferenceValue)) return false;
            }

            var feature = ScriptableObject.CreateInstance(featureType);
            feature.name = "EPO Feature";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

            // URP keeps each feature's local file ID in a second list, in the same order.
            int index = features.arraySize++;
            features.GetArrayElementAtIndex(index).objectReferenceValue = feature;
            featureIds.arraySize = features.arraySize;
            featureIds.GetArrayElementAtIndex(index).longValue = localId;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssetIfDirty(renderer);
            Debug.Log($"[DarkPattern] Added the Easy Performant Outline feature to {RendererPath}.");
            return true;
        }
    }
}
