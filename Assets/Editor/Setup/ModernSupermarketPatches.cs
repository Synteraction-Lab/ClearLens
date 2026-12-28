// Re-applies the few hand edits the study made to Modern Supermarket (v1.1) materials.
//
// We cannot redistribute the Modern Supermarket asset pack, so researchers import it themselves. A fresh import
// differs from the study build in exactly four materials; this menu restores those values. Every other difference
// between a fresh import and the study build is Unity's own automatic material upgrade and needs no action.
//
// This file lives in its own editor assembly (DarkPattern.Setup.Editor) with no dependencies, so the menu is
// available even while the rest of the project does not compile yet.

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DarkPattern.Setup
{
    public static class ModernSupermarketPatches
    {
        private const string Root = "Assets/ModernSupermarket/Models/Props/Products/";

        private abstract class Patch
        {
            public string MaterialPath;
            public abstract bool IsApplied(Material m);
            public abstract void Apply(Material m);
            public abstract string Describe();
        }

        private sealed class ColorPatch : Patch
        {
            public string Property;
            public Color Value;
            public override bool IsApplied(Material m) => m.HasColor(Property) && m.GetColor(Property) == Value;
            public override void Apply(Material m) => m.SetColor(Property, Value);
            public override string Describe() => $"{Property} = {Value}";
        }

        private sealed class FloatPatch : Patch
        {
            public string Property;
            public float Value;
            public override bool IsApplied(Material m) => m.HasFloat(Property) && Mathf.Approximately(m.GetFloat(Property), Value);
            public override void Apply(Material m) => m.SetFloat(Property, Value);
            public override string Describe() => $"{Property} = {Value}";
        }

        private sealed class RenderQueuePatch : Patch
        {
            public int Value;
            public override bool IsApplied(Material m) => m.renderQueue == Value;
            public override void Apply(Material m) => m.renderQueue = Value;
            public override string Describe() => $"renderQueue = {Value}";
        }

        private static readonly Color Black = new Color(0f, 0f, 0f, 1f);

        private static IEnumerable<Patch> Patches()
        {
            const string liquidPink = Root + "WineBottle_2b6kjh/Textures/Materials/WineBottle_fdde0u_LiquidPink.mat";
            const string liquidGreen = Root + "WineBottle_2b6kjh/Textures/Materials/WineBottle_fdde0u_LiquidGreen.mat";
            const string beerLabel = Root + "Beer_lryra7/Textures/Materials/BeerBottle_fdde0u_Label.mat";
            const string sweetJarLabel = Root + "SweetJar_lpbii4/Textures/Materials/SweetJar_lpbii4_Label.mat";

            // Wine liquids darkened (the original colours are kept in Assets/Materials/VendorOverrides/*_Original.mat).
            yield return new ColorPatch { MaterialPath = liquidPink, Property = "_Color", Value = Black };
            yield return new ColorPatch { MaterialPath = liquidGreen, Property = "_Color", Value = Black };
            yield return new ColorPatch { MaterialPath = liquidGreen, Property = "_Color1", Value = Black };
            yield return new FloatPatch { MaterialPath = liquidGreen, Property = "_RefractionIndex", Value = 0.58f };

            // Labels drawn after the bottle glass (fixes labels disappearing behind refractive glass).
            yield return new RenderQueuePatch { MaterialPath = beerLabel, Value = 3000 };
            yield return new RenderQueuePatch { MaterialPath = sweetJarLabel, Value = 3000 };
        }

        [MenuItem("DarkPattern/Setup/Apply Modern Supermarket Patches", priority = 0)]
        public static void ApplyPatches()
        {
            Run(apply: true);
        }

        [MenuItem("DarkPattern/Setup/Check Modern Supermarket Patches", priority = 1)]
        public static void CheckPatches()
        {
            Run(apply: false);
        }

        private static void Run(bool apply)
        {
            int applied = 0, alreadyOk = 0, pending = 0, missing = 0;
            var log = new System.Text.StringBuilder();

            foreach (var patch in Patches())
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(patch.MaterialPath);
                if (!material)
                {
                    missing++;
                    log.AppendLine($"  MISSING  {patch.MaterialPath}");
                    continue;
                }

                if (patch.IsApplied(material))
                {
                    alreadyOk++;
                    log.AppendLine($"  ok       {material.name}: {patch.Describe()}");
                    continue;
                }

                if (apply)
                {
                    Undo.RecordObject(material, "Apply Modern Supermarket Patches");
                    patch.Apply(material);
                    EditorUtility.SetDirty(material);
                    applied++;
                    log.AppendLine($"  APPLIED  {material.name}: {patch.Describe()}");
                }
                else
                {
                    pending++;
                    log.AppendLine($"  PENDING  {material.name}: {patch.Describe()}");
                }
            }

            if (applied > 0) AssetDatabase.SaveAssets();

            string summary = apply
                ? $"[DarkPattern] Modern Supermarket patches: {applied} applied, {alreadyOk} already applied, {missing} missing."
                : $"[DarkPattern] Modern Supermarket patches: {alreadyOk} applied, {pending} pending, {missing} missing.";

            if (missing > 0)
            {
                Debug.LogError(summary + " Import 'Modern Supermarket' v1.1 into Assets/ModernSupermarket first (see README).\n" + log);
            }
            else
            {
                Debug.Log(summary + "\n" + log);
            }
        }
    }
}
