using DarkPattern.UI;
using DarkPattern.UI.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class PriceTagIdentityUtilityTests : EnglishLocaleTestBase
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
    public void RefreshAllLoadedItems_AssignsIdsPerCanonicalGroup()
    {
        Item firstBeer = CreateBoundItem("Beer_A");
        Item secondBeer = CreateBoundItem("Beer_B");
        Item milk = CreateBoundItem("Milk_A");

        PriceTagIdentityUtility.RefreshAllLoadedItems();

        Assert.That(firstBeer.StablePriceTagId, Is.EqualTo(1));
        Assert.That(secondBeer.StablePriceTagId, Is.EqualTo(2));
        Assert.That(milk.StablePriceTagId, Is.EqualTo(1));
        Assert.That(firstBeer.StablePriceTagAssignedBaseName, Is.EqualTo("Beer"));
        Assert.That(milk.StablePriceTagAssignedBaseName, Is.EqualTo("Milk"));
    }

    [Test]
    public void RefreshAllLoadedItems_AssignsMachineReadableProductIds()
    {
        Item firstBeer = CreateBoundItem("Beer_A");
        Item secondBeer = CreateBoundItem("Beer_B");
        Item milk = CreateBoundItem("Milk_A");

        PriceTagIdentityUtility.RefreshAllLoadedItems();

        Assert.That(firstBeer.ProductId, Is.EqualTo("beer-001"));
        Assert.That(secondBeer.ProductId, Is.EqualTo("beer-002"));
        Assert.That(milk.ProductId, Is.EqualTo("milk-001"));
    }

    [Test]
    public void RefreshAllLoadedItems_IgnoresLegacyNameOverridesWhenAssigningIds()
    {
        Item firstBeer = CreateBoundItem("Beer_A");
        Item secondBeer = CreateBoundItem("Beer_B");

        PriceTagIdentityUtility.RefreshAllLoadedItems();
        Assert.That(firstBeer.StablePriceTagId, Is.EqualTo(1));
        Assert.That(secondBeer.StablePriceTagId, Is.EqualTo(2));

        SetSerializedString(firstBeer, "priceTagNameOverride", "Wine");
        PriceTagIdentityUtility.RefreshVisibleLabels();

        Assert.That(firstBeer.StablePriceTagId, Is.EqualTo(1));
        Assert.That(firstBeer.StablePriceTagAssignedBaseName, Is.EqualTo("Beer"));

        PriceTagIdentityUtility.RefreshAllLoadedItems();

        Assert.That(firstBeer.StablePriceTagAssignedBaseName, Is.EqualTo("Beer"));
        Assert.That(firstBeer.StablePriceTagId, Is.EqualTo(1));
        Assert.That(secondBeer.StablePriceTagAssignedBaseName, Is.EqualTo("Beer"));
        Assert.That(secondBeer.StablePriceTagId, Is.EqualTo(2));

        Item thirdBeer = CreateBoundItem("Beer_C");
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        Assert.That(secondBeer.StablePriceTagId, Is.EqualTo(2));
        Assert.That(thirdBeer.StablePriceTagAssignedBaseName, Is.EqualTo("Beer"));
        Assert.That(thirdBeer.StablePriceTagId, Is.EqualTo(3));
    }

    [Test]
    public void BoundPriceTags_UseCanonicalItemBaseName()
    {
        Item beer = CreateBoundItem("BeerShelf_A");
        PriceTag priceTag = CreatePriceTag("BeerTag", beer);

        SetSerializedBool(priceTag, "useClassName", false);
        SetSerializedString(priceTag, "displayNameOverride", "Manual Beer Label");

        Assert.That(priceTag.GetRequestedBaseDisplayName(), Is.EqualTo("BeerShelf"));
    }

    [Test]
    public void UnboundPriceTags_KeepManualOverrides()
    {
        PriceTag priceTag = CreatePriceTag("ManualTag", null);
        SetSerializedString(priceTag, "displayNameOverride", "Manual Beer Label");

        Assert.That(priceTag.GetRequestedBaseDisplayName(), Is.EqualTo("Manual Beer Label"));
    }

    [Test]
    public void ItemTooltipDisplayName_UsesResolvedVisiblePriceTagName()
    {
        Item firstChips = CreateBoundItem("Chips_A");
        Item secondChips = CreateBoundItem("Chips_B");

        PriceTagIdentityUtility.RefreshAllLoadedItems();
        PriceTag.RefreshAllVisibleTags();

        Assert.That(firstChips.GetTooltipDisplayName(preferCustomTitle: false), Is.EqualTo("Chips #1"));
        Assert.That(secondChips.GetTooltipDisplayName(preferCustomTitle: false), Is.EqualTo("Chips #2"));
    }

    [Test]
    public void LegacyNameOverrides_DoNotCreateCollisionTokenLabels()
    {
        Item firstBread = CreateBoundItem("Bread_A");
        Item secondBread = CreateBoundItem("Bread_B");
        SetSerializedString(firstBread, "priceTagNameOverride", "Bread #1");
        SetSerializedString(secondBread, "priceTagNameOverride", "Bread #2");
        SetSerializedInt(firstBread, "stablePriceTagId", 1);
        SetSerializedInt(secondBread, "stablePriceTagId", 1);

        PriceTag.RefreshAllVisibleTags();

        Assert.That(firstBread.GetTooltipDisplayName(preferCustomTitle: false), Is.EqualTo("Bread #1"));
        Assert.That(secondBread.GetTooltipDisplayName(preferCustomTitle: false), Is.EqualTo("Bread #2"));
    }

    private static Item CreateBoundItem(string objectName)
    {
        GameObject itemObject = new GameObject(objectName);
        Item item = itemObject.AddComponent<Item>();
        CreatePriceTag($"PriceTag_{objectName}", item);
        return item;
    }

    private static PriceTag CreatePriceTag(string objectName, Item item)
    {
        GameObject priceTagObject = new GameObject(objectName);
        PriceTag priceTag = priceTagObject.AddComponent<PriceTag>();
        if (item != null)
        {
            priceTag.SetItem(item);
        }

        return priceTag;
    }

    private static void SetSerializedString(Object target, string fieldName, string value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.stringValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetSerializedBool(Object target, string fieldName, bool value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.boolValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetSerializedInt(Object target, string fieldName, int value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(fieldName);
        property.intValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }
}
