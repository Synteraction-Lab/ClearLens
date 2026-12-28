using System.Reflection;
using DarkPattern.Scenarios;
using DarkPattern.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class OnlinePriceAnnotationScenarioTests : EnglishLocaleTestBase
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
    public void AvailableStates_ExposeOnlySupportedStates()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var stateful = (IScenarioStateful)scenario;

        CollectionAssert.AreEqual(
            new[] { "Off", "OnlinePriceComparisonOnPress" },
            stateful.AvailableStates);
    }

    [Test]
    public void CurrentState_NormalizesLegacyNonOffValues()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var stateful = (IScenarioStateful)scenario;
        var serializedObject = new SerializedObject(scenario);
        var stateProperty = serializedObject.FindProperty("state");

        foreach (int legacyValue in new[] { 1, 2, 3, 4 })
        {
            stateProperty.intValue = legacyValue;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            ((ISerializationCallbackReceiver)scenario).OnAfterDeserialize();
            Assert.That(stateful.CurrentState, Is.EqualTo("OnlinePriceComparisonOnPress"));
        }

        stateProperty.intValue = 0;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
        ((ISerializationCallbackReceiver)scenario).OnAfterDeserialize();
        Assert.That(stateful.CurrentState, Is.EqualTo("Off"));
    }

    [Test]
    public void HiddenControlPanelStates_FilterDoesNotAffectScriptStateUsage()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var filter = (IScenarioControlPanelStateFilter)scenario;

        SetHiddenControlPanelStates(scenario, 1);
        scenario.SetState("OnlinePriceComparisonOnPress");

        CollectionAssert.AreEqual(new[] { "OnlinePriceComparisonOnPress" }, filter.HiddenControlPanelStates);
        Assert.That(((IScenarioStateful)scenario).CurrentState, Is.EqualTo("OnlinePriceComparisonOnPress"));
    }

    [Test]
    public void SetState_AcceptsLegacyDiscountStateAlias()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();

        scenario.SetState("OnlinePriceWithDiscountOnPress");

        Assert.That(((IScenarioStateful)scenario).CurrentState, Is.EqualTo("OnlinePriceComparisonOnPress"));
    }

    [Test]
    public void BuildTooltipBody_UsesExplicitItemPricingOverride()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var item = CreateItem("Beer_Item", originalPrice: 7f, discount: 0.29f);
        item.SetDiscountedPriceOverride(true, 5f);

        SetSerializedString(scenario, "onlineSourceLabel", "Amazon");
        SetItemOnlinePriceEntry(scenario, item, 4f, 0f);
        InvokePrivate(scenario, "RebuildPricingLookup");

        string priceOnly = InvokeBuildTooltipBody(scenario, item, includeComparison: false);
        string withComparison = InvokeBuildTooltipBody(scenario, item, includeComparison: true);

        Assert.That(priceOnly, Is.EqualTo("Amazon online price: $4.00"));
        Assert.That(withComparison, Is.EqualTo("Amazon online price: $4.00\nIn-store price is higher than Amazon online price."));
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void BuildTooltipBody_ShowsSameComparisonWhenStorePriceMatchesOnlinePrice()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var item = CreateItem("Chips_Item", originalPrice: 5f, discount: 0f);

        SetSerializedString(scenario, "onlineSourceLabel", "Amazon");
        SetItemOnlinePriceEntry(scenario, item, 5f, 0f);
        InvokePrivate(scenario, "RebuildPricingLookup");

        string withComparison = InvokeBuildTooltipBody(scenario, item, includeComparison: true);

        Assert.That(withComparison, Is.EqualTo("Amazon online price: $5.00\nSame as in-store price."));
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void BuildTooltipBody_ShowsStoreLowerComparisonWhenOnlinePriceIsHigher()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var item = CreateItem("Candy_Item", originalPrice: 3f, discount: 0f);

        SetSerializedString(scenario, "onlineSourceLabel", "Amazon");
        SetItemOnlinePriceEntry(scenario, item, 4f, 0f);
        InvokePrivate(scenario, "RebuildPricingLookup");

        string withComparison = InvokeBuildTooltipBody(scenario, item, includeComparison: true);

        Assert.That(withComparison, Is.EqualTo("Amazon online price: $4.00\nIn-store price is lower than Amazon online price."));
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void ItemTooltipDisplayName_IgnoresLegacyPriceTagNameOverrideByDefault()
    {
        var item = CreateItem("Beer_Item", originalPrice: 10f, discount: 0.1f);
        SetSerializedString(item, "priceTagNameOverride", "Craft Beer");

        Assert.That(item.GetTooltipDisplayName(preferCustomTitle: false), Is.EqualTo("Beer"));
        Assert.That(item.GetTooltipDisplayName(preferCustomTitle: true), Is.EqualTo("Beer"));
    }

    [Test]
    public void ItemTooltipDisplayName_CanPreferCustomTooltipTitle()
    {
        var item = CreateItem("Beer_Item", originalPrice: 10f, discount: 0.1f);
        item.customTooltipTitle = "Special Offer";
        SetSerializedString(item, "priceTagNameOverride", "Craft Beer");

        Assert.That(item.GetTooltipDisplayName(preferCustomTitle: true), Is.EqualTo("Special Offer"));
        Assert.That(item.GetTooltipDisplayName(preferCustomTitle: false), Is.EqualTo("Beer"));
    }

    [Test]
    public void ItemDiscountedPriceOverride_ReplacesPercentageDiscountAndDerivedDiscount()
    {
        var item = CreateItem("Coffee_Item", originalPrice: 10f, discount: 0.1f);

        item.SetDiscountedPriceOverride(true, 4f);

        Assert.That(item.DiscountedPrice, Is.EqualTo(4f).Within(0.001f));
        Assert.That(item.Discount, Is.EqualTo(0.6f).Within(0.001f));
        Assert.That(item.GetFormattedPrice(), Is.EqualTo("$4.00 (60% off, was $10.00)"));
    }

    [Test]
    public void BuildTooltipBody_FallsBackToGlobalFormulaAndWarnsOncePerItem()
    {
        var scenario = new GameObject("Scenario").AddComponent<OnlinePriceAnnotationScenario>();
        var item = CreateItem("Milk_Item", originalPrice: 10f, discount: 0.4f);

        SetSerializedString(scenario, "onlineSourceLabel", "Amazon");
        SetSerializedBool(scenario, "useDiscountedPrice", false);
        SetSerializedFloat(scenario, "onlineDiscountPercentage", 25f);
        InvokePrivate(scenario, "RebuildPricingLookup");

        LogAssert.Expect(LogType.Warning, "OnlinePriceAnnotationScenario: using fallback online pricing for item 'Milk_Item'.");

        string first = InvokeBuildTooltipBody(scenario, item, includeComparison: true);
        string second = InvokeBuildTooltipBody(scenario, item, includeComparison: true);

        Assert.That(first, Is.EqualTo("Amazon online price: $7.50\nIn-store price is higher than Amazon online price."));
        Assert.That(second, Is.EqualTo(first));
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void UnitPriceNormalization_UsesItemWeightWhenExplicitCompareItemsAreUnset()
    {
        var scenario = new GameObject("Scenario").AddComponent<UnitPriceNormalizationScenario>();
        var item = CreateItem("Pasta_Item", originalPrice: 8f, discount: 0.1f);

        SetSerializedFloat(item, "weightGrams", 750f);
        SetSerializedFloat(scenario, "fallbackWeightGrams", 500f);

        float resolvedWeight = InvokeResolveWeightForItem(scenario, item);

        Assert.That(resolvedWeight, Is.EqualTo(750f).Within(0.001f));
    }

    [Test]
    public void UnitPriceNormalization_ExplicitCompareWeightOverridesItemWeight()
    {
        var scenario = new GameObject("Scenario").AddComponent<UnitPriceNormalizationScenario>();
        var item = CreateItem("Pasta_Item", originalPrice: 8f, discount: 0.1f);

        SetSerializedFloat(item, "weightGrams", 750f);
        SetSerializedObjectReference(scenario, "compareItemA", item);
        SetSerializedFloat(scenario, "compareItemAWeightGrams", 900f);
        SetSerializedFloat(scenario, "fallbackWeightGrams", 500f);

        float resolvedWeight = InvokeResolveWeightForItem(scenario, item);

        Assert.That(resolvedWeight, Is.EqualTo(900f).Within(0.001f));
    }

    [Test]
    public void TooltipManager_ItemSelectionSuppressionPreventsHide()
    {
        var tooltipManager = new GameObject("TooltipManager").AddComponent<TooltipManager>();
        var item = CreateItem("Chips_Item", originalPrice: 8f, discount: 0.1f);

        SetPrivateBool(tooltipManager, "_isVisible", true);
        tooltipManager.SetItemSelectionHideSuppressed(item, true);
        LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("HideTooltipFromItemSelection suppressed for item 'Chips_Item'"));
        tooltipManager.HideTooltipFromItemSelection(item);

        Assert.That(GetPrivateBool(tooltipManager, "_isVisible"), Is.True);

        tooltipManager.SetItemSelectionHideSuppressed(item, false);
        LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("HideTooltip called"));
        tooltipManager.HideTooltipFromItemSelection(item);

        Assert.That(GetPrivateBool(tooltipManager, "_isVisible"), Is.False);
        LogAssert.NoUnexpectedReceived();
    }

    private static Item CreateItem(string name, float originalPrice, float discount)
    {
        var itemObject = new GameObject(name);
        var item = itemObject.AddComponent<Item>();
        item.SetPricing(originalPrice, discount);
        return item;
    }

    private static string InvokeBuildTooltipBody(OnlinePriceAnnotationScenario scenario, Item item, bool includeComparison)
    {
        return (string)typeof(OnlinePriceAnnotationScenario)
            .GetMethod("BuildTooltipBody", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(scenario, new object[] { item, includeComparison });
    }

    private static void InvokePrivate(OnlinePriceAnnotationScenario scenario, string methodName)
    {
        typeof(OnlinePriceAnnotationScenario)
            .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(scenario, null);
    }

    private static float InvokeResolveWeightForItem(UnitPriceNormalizationScenario scenario, Item item)
    {
        return (float)typeof(UnitPriceNormalizationScenario)
            .GetMethod("ResolveWeightForItem", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(scenario, new object[] { item });
    }

    private static void SetItemOnlinePriceEntry(OnlinePriceAnnotationScenario scenario, Item item, float onlinePrice, float onlineDiscountPercent)
    {
        var serializedObject = new SerializedObject(scenario);
        var entriesProperty = serializedObject.FindProperty("itemOnlinePrices");
        entriesProperty.arraySize = 1;

        var entryProperty = entriesProperty.GetArrayElementAtIndex(0);
        entryProperty.FindPropertyRelative("item").objectReferenceValue = item;
        entryProperty.FindPropertyRelative("onlinePrice").floatValue = onlinePrice;
        entryProperty.FindPropertyRelative("onlineDiscountPercent").floatValue = onlineDiscountPercent;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetSerializedString(Object target, string fieldName, string value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.stringValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetSerializedFloat(Object target, string fieldName, float value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.floatValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetSerializedBool(Object target, string fieldName, bool value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.boolValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetSerializedObjectReference(Object target, string fieldName, Object value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.objectReferenceValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetHiddenControlPanelStates(Object target, params int[] stateIndices)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty("hiddenControlPanelStates");
        property.arraySize = stateIndices.Length;
        for (int i = 0; i < stateIndices.Length; i++)
        {
            property.GetArrayElementAtIndex(i).enumValueIndex = stateIndices[i];
        }

        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static bool GetPrivateBool(object target, string fieldName)
    {
        return (bool)target.GetType()
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(target);
    }

    private static void SetPrivateBool(object target, string fieldName, bool value)
    {
        target.GetType()
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(target, value);
    }
}
