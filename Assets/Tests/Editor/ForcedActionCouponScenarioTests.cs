using System.Collections.Generic;
using System.Reflection;
using DarkPattern.Localization;
using DarkPattern.Scenarios;
using DarkPattern.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class ForcedActionCouponScenarioTests : EnglishLocaleTestBase
{
    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [TearDown]
    public void TearDown()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [Test]
    public void AvailableStates_ExposeTooltipStates()
    {
        var scenario = new GameObject("Scenario").AddComponent<ForcedActionCouponScenario>();
        var stateful = (IScenarioStateful)scenario;

        CollectionAssert.AreEqual(
            new[]
            {
                "Off",
                "HighlightFootnote",
                "HighlightFootnoteAndVoice",
                "TooltipOnly",
                "ProximityHighlightFootnote",
                "ProximityHighlightFootnoteAndVoice",
                "ProximityTooltipOnly"
            },
            stateful.AvailableStates);
    }

    [Test]
    public void TooltipOnly_RunShowsCouponRequirementTooltip()
    {
        var tooltipManager = CreateTooltipManager();
        var target = new GameObject("juice_Item");
        var item = target.AddComponent<Item>();
        var binding = target.AddComponent<ScenarioStateBinding>();
        var scenario = new GameObject("Scenario").AddComponent<ForcedActionCouponScenario>();
        var footnoteRoot = new GameObject("FootnoteRoot");

        footnoteRoot.SetActive(false);
        SetPrivateField(item, "stablePriceTagId", 1);

        scenario.SetState("TooltipOnly");
        SetPrivateField(scenario, "targetBindings", new List<ScenarioStateBinding> { binding });
        SetPrivateField(scenario, "footnoteRoot", footnoteRoot);
        SetPrivateField(scenario, "tooltipTitle", "Digital coupon required");
        SetPrivateField(scenario, "tooltipBody", "You need a digital coupon to get this discount.");

        var context = new ScenarioContext(null, tooltipManager, null);
        scenario.Run(context, previewOnly: false);

        Assert.That(GetPrivateBool(tooltipManager, "_isVisible"), Is.True);
        // The title is localized: the string table entry (scenario.forced_action_coupon_scenario.tooltip_title)
        // takes precedence over the serialized fallback, exactly as in the study build.
        string expectedTitle = DarkPatternLocalizationService.GetScenarioString(scenario, "tooltipTitle", "Digital coupon required");
        Assert.That(GetPrivateTmpText(tooltipManager, "_titleText"), Is.EqualTo(expectedTitle));
        // The body is localized the same way; the en table entry replaces the "{0}" template.
        string expectedBody = DarkPatternLocalizationService.GetScenarioString(
            scenario,
            "tooltipBodyWithProduct",
            "You need a digital coupon to get this discount for {0}.",
            item.GetTooltipDisplayName(preferCustomTitle: false));
        Assert.That(GetPrivateTmpText(tooltipManager, "_descriptionText"), Is.EqualTo(expectedBody));
        Assert.That(expectedBody, Is.Not.Empty);
        Assert.That(footnoteRoot.activeSelf, Is.False);
    }

    [Test]
    public void ResolveLocalizedAudioClip_ZhHans_ReturnsChineseClip()
    {
        AssertResolvedClipForLocale("zh-Hans", expectChineseClip: true);
    }

    [Test]
    public void ResolveLocalizedAudioClip_English_ReturnsDefaultClip()
    {
        AssertResolvedClipForLocale("en", expectChineseClip: false);
    }

    [Test]
    public void ResolveLocalizedAudioClip_PseudoLocale_ReturnsDefaultClip()
    {
        AssertResolvedClipForLocale("qps-ploc", expectChineseClip: false);
    }

    [Test]
    public void ResolveLocalizedAudioClip_ZhHansWithoutChineseClip_FallsBackToDefaultClip()
    {
        string previousLocale = DarkPatternLocalizationService.SelectedLocaleCode;
        if (!DarkPatternLocalizationService.SetLocale("zh-Hans", persist: false))
        {
            Assert.Inconclusive("zh-Hans locale is not available in the Unity Localization settings.");
        }

        try
        {
            var scenario = new GameObject("Scenario").AddComponent<ForcedActionCouponScenario>();
            var englishClip = AudioClip.Create("EnglishCouponVoice", 1, 1, 44100, false);

            SetPrivateField(scenario, "audioClip", englishClip);
            SetPrivateField(scenario, "chineseAudioClip", null);

            Assert.That(ResolveLocalizedAudioClip(scenario), Is.SameAs(englishClip));
        }
        finally
        {
            DarkPatternLocalizationService.SetLocale(previousLocale, persist: false);
        }
    }

    private static TooltipManager CreateTooltipManager()
    {
        // EditMode does not run TooltipManager.Awake, so no prefab is instantiated and no
        // "No tooltip prefab assigned" error is logged; the text fields are wired directly below.
        var manager = new GameObject("TooltipManager").AddComponent<TooltipManager>();
        var title = new GameObject("TitleText").AddComponent<TextMeshProUGUI>();
        var description = new GameObject("DescriptionText").AddComponent<TextMeshProUGUI>();

        SetPrivateField(manager, "_titleText", title);
        SetPrivateField(manager, "_descriptionText", description);
        return manager;
    }

    private static void AssertResolvedClipForLocale(string localeCode, bool expectChineseClip)
    {
        string previousLocale = DarkPatternLocalizationService.SelectedLocaleCode;
        if (!DarkPatternLocalizationService.SetLocale(localeCode, persist: false))
        {
            Assert.Inconclusive($"{localeCode} locale is not available in the Unity Localization settings.");
        }

        try
        {
            var scenario = new GameObject("Scenario").AddComponent<ForcedActionCouponScenario>();
            var englishClip = AudioClip.Create("EnglishCouponVoice", 1, 1, 44100, false);
            var chineseClip = AudioClip.Create("ChineseCouponVoice", 1, 1, 44100, false);

            SetPrivateField(scenario, "audioClip", englishClip);
            SetPrivateField(scenario, "chineseAudioClip", chineseClip);

            Assert.That(ResolveLocalizedAudioClip(scenario), Is.SameAs(expectChineseClip ? chineseClip : englishClip));
        }
        finally
        {
            DarkPatternLocalizationService.SetLocale(previousLocale, persist: false);
        }
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        target.GetType()
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(target, value);
    }

    private static bool GetPrivateBool(object target, string fieldName)
    {
        return (bool)target.GetType()
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(target);
    }

    private static string GetPrivateTmpText(object target, string fieldName)
    {
        var text = (TextMeshProUGUI)target.GetType()
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(target);
        return text.text;
    }

    private static AudioClip ResolveLocalizedAudioClip(ForcedActionCouponScenario scenario)
    {
        return (AudioClip)typeof(ForcedActionCouponScenario)
            .GetMethod("ResolveLocalizedAudioClip", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(scenario, null);
    }
}
