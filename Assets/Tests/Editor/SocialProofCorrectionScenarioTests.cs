using DarkPattern.Localization;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using DarkPattern.Scenarios;
using DarkPattern.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class SocialProofCorrectionScenarioTests : EnglishLocaleTestBase
{
    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        ScenarioSequenceRunner.StopAll();
    }

    [TearDown]
    public void TearDown()
    {
        ScenarioSequenceRunner.StopAll();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [Test]
    public void ProximityTooltip_UsesAdditionalItemsWhenBindingsAreUnset()
    {
        var tooltipManager = CreateTooltipManager();
        var player = new GameObject("Player");
        var itemObject = new GameObject("WineItem");
        var item = itemObject.AddComponent<Item>();
        var scenario = new GameObject("Scenario").AddComponent<SocialProofCorrectionScenario>();

        player.transform.position = Vector3.zero;
        itemObject.transform.position = new Vector3(1f, 0f, 0f);

        scenario.SetState("ProximityTooltip");
        SetPrivateField(scenario, "additionalItems", new List<Item> { item });
        SetPrivateField(scenario, "playerTransform", player.transform);
        SetPrivateField(scenario, "proximityShowDelay", 0f);
        SetPrivateField(scenario, "tooltipTitle", "Warning");
        SetPrivateField(scenario, "tooltipBody", "This is incorrect. Dave has no favorite wine.");

        // TooltipManager's own debug logs; anything else is still caught by NoUnexpectedReceived below.
        LogAssert.Expect(LogType.Log, new Regex(@"\[TooltipManager\] HideTooltip called"));
        LogAssert.Expect(LogType.Log, new Regex(@"\[TooltipManager\] ShowTooltip title="));
        LogAssert.Expect(LogType.Log, new Regex(@"\[TooltipManager\] Classic positioning"));

        var context = new ScenarioContext(null, tooltipManager, null);
        scenario.Run(context, previewOnly: false);

        InvokePrivate(
            scenario,
            "ProximityTickForItems",
            context,
            new List<Item> { item },
            0f);

        Assert.That(GetPrivateBool(tooltipManager, "_isVisible"), Is.True);
        // The title is localized: the string table entry (scenario.social_proof_correction_scenario.tooltip_title)
        // takes precedence over the serialized fallback, exactly as in the study build.
        string expectedTitle = DarkPatternLocalizationService.GetScenarioString(scenario, "tooltipTitle", "Warning");
        Assert.That(GetPrivateTmpText(tooltipManager, "_titleText"), Is.EqualTo(expectedTitle));
        Assert.That(expectedTitle, Is.Not.Empty);
        string expectedBody = DarkPatternLocalizationService.GetScenarioString(scenario, "tooltipBody", "This is incorrect. Dave has no favorite wine.");
        Assert.That(GetPrivateTmpText(tooltipManager, "_descriptionText"), Is.EqualTo(expectedBody));
        Assert.That(expectedBody, Is.Not.Empty);
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void ClearItemOverrides_DoesNotDimRegisteredItems()
    {
        var (manager, item) = CreateRegisteredItem();

        LogAssert.Expect(LogType.Warning, LegacyDimmingWarning("SetActiveCategories"));
        manager.SetActiveCategories(new int[0], dimOthers: true);
        manager.SetItemOverride(item, ItemManager.ItemVisualState.Highlight);

        manager.ClearItemOverrides();

        AssertItemNeutral(item);
    }

    [Test]
    public void SetItemOverride_None_ClearsWithoutDimming()
    {
        var (manager, item) = CreateRegisteredItem();

        LogAssert.Expect(LogType.Warning, LegacyDimmingWarning("SetActiveCategories"));
        manager.SetActiveCategories(new int[0], dimOthers: true);
        manager.SetItemOverride(item, ItemManager.ItemVisualState.Highlight);

        manager.SetItemOverride(item, ItemManager.ItemVisualState.None);

        AssertItemNeutral(item);
    }

    [Test]
    public void SetItemOverride_Dim_LogsWarningAndLeavesItemNeutral()
    {
        var (manager, item) = CreateRegisteredItem();

        LogAssert.Expect(LogType.Warning, LegacyDimmingWarning("SetItemOverride"));
        manager.SetItemOverride(item, ItemManager.ItemVisualState.Dim);

        AssertItemNeutral(item);
    }

    [Test]
    public void LegacyCategoryDimCalls_LogWarningsAndLeaveItemsNeutral()
    {
        var (manager, item) = CreateRegisteredItem();

        LogAssert.Expect(LogType.Warning, LegacyDimmingWarning("DimCategory"));
        manager.DimCategory(1);
        AssertItemNeutral(item);

        LogAssert.Expect(LogType.Warning, LegacyDimmingWarning("SetActiveCategories"));
        manager.SetActiveCategories(new int[0], dimOthers: true);
        AssertItemNeutral(item);
    }

    [Test]
    public void OffState_DoesNotDimRegisteredItems()
    {
        var (manager, item) = CreateRegisteredItem();
        var scenario = new GameObject("Scenario").AddComponent<SocialProofCorrectionScenario>();

        scenario.SetState("Off");
        scenario.Run(new ScenarioContext(manager, null, null), previewOnly: false);

        AssertItemNeutral(item);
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

    private static (ItemManager Manager, Item Item) CreateRegisteredItem()
    {
        var manager = new GameObject("ItemManager").AddComponent<ItemManager>();
        var itemObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        itemObject.name = "TestItem";
        var item = itemObject.AddComponent<Item>();
        item.EffectState = itemObject.AddComponent<VisualEffectState>();

        manager.Register(1, item);
        return (manager, item);
    }

    private static void AssertItemNeutral(Item item)
    {
        Assert.That(item.EffectState.dim, Is.EqualTo(0f));
        Assert.That(item.EffectState.highlight, Is.EqualTo(0f));
    }

    private static Regex LegacyDimmingWarning(string callerName)
    {
        return new Regex($"ItemManager\\.{callerName}: Legacy item material dimming is disabled");
    }

    private static void InvokePrivate(object target, string methodName, params object[] args)
    {
        target.GetType()
            .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(target, args);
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
}
