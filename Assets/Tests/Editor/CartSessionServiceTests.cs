using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using DarkPattern.Cart;
using DarkPattern.Scenarios;
using DarkPattern.UI;
using DarkPattern.UI.Editor;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class CartSessionServiceTests : EnglishLocaleTestBase
{
    private string _autosaveDirectory;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        _autosaveDirectory = Path.Combine(Path.GetTempPath(), $"cart-autosave-tests-{Guid.NewGuid():N}");
        CartAutosaveStore.RootDirectoryOverride = _autosaveDirectory;
    }

    [TearDown]
    public void TearDown()
    {
        DisableEnabledDisplays();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CartAutosaveStore.RootDirectoryOverride = null;
        if (!string.IsNullOrWhiteSpace(_autosaveDirectory) && Directory.Exists(_autosaveDirectory))
        {
            Directory.Delete(_autosaveDirectory, recursive: true);
        }
    }

    [Test]
    public void BuildFromVisibleScenePriceTags_UsesResolvedLabelsAndVisibleItemsOnly()
    {
        Item firstBeer = CreateBoundItem("Beer_A", 5.5f, 0.2f);
        Item secondBeer = CreateBoundItem("Beer_B", 6.0f, 0f);
        Item hiddenMilk = CreateBoundItem("Milk_A", 3.1f, 0f);

        CreatePriceTag("Beer_DuplicateTag", firstBeer);
        Object.FindObjectsByType<PriceTag>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(priceTag => priceTag.BoundItem == hiddenMilk)
            .gameObject
            .SetActive(false);

        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var catalog = CartCatalogBuilder.BuildFromVisibleScenePriceTags();

        Assert.That(catalog.Count, Is.EqualTo(2));
        CollectionAssert.AreEqual(new[] { "Beer #1", "Beer #2" }, catalog.Select(entry => entry.DisplayName).ToArray());
        Assert.That(catalog[0].ProductId, Is.EqualTo("beer-001"));
        Assert.That(catalog[0].UnitPrice, Is.EqualTo(4.4f).Within(0.001f));
        Assert.That(catalog[1].ProductId, Is.EqualTo("beer-002"));
    }

    [Test]
    public void CartEntryAndLineDisplayNames_UseStoredSnapshotsWithoutResolvingVisibleTags()
    {
        Item beerItem = CreateBoundItem("Beer_A", 5.5f, 0.2f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        Assert.That(PriceTag.TryGetResolvedVisibleDisplayName(beerItem, out string resolvedName), Is.True);
        Assert.That(resolvedName, Is.Not.EqualTo("Snapshot Beer"));

        var entry = new CartCatalogEntry(beerItem, "beer-001", "Snapshot Beer", "Beer", 4.4f, 5.5f);
        var line = new CartLineSnapshot(beerItem, "beer-001", "Snapshot Beer", "Beer", 1, 4.4f, 5.5f);

        Assert.That(entry.DisplayName, Is.EqualTo("Snapshot Beer"));
        Assert.That(line.DisplayName, Is.EqualTo("Snapshot Beer"));
    }

    [Test]
    public void BindCatalogEntry_UpdatesDisplaySnapshotOnlyWhenRequested()
    {
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var line = new CartLineSnapshot(item, "beer-001", "Old Beer", "Old Canonical Beer", 1, 4.4f, 5.5f);
        var updatedEntry = new CartCatalogEntry(item, "beer-001", "Fresh Beer", "Fresh Canonical Beer", 4.4f, 5.5f);

        line.BindCatalogEntry(updatedEntry);

        Assert.That(line.DisplayName, Is.EqualTo("Old Beer"));
        Assert.That(line.CanonicalDisplayName, Is.EqualTo("Old Canonical Beer"));

        line.BindCatalogEntry(updatedEntry, updateDisplaySnapshot: true);

        Assert.That(line.DisplayName, Is.EqualTo("Fresh Beer"));
        Assert.That(line.CanonicalDisplayName, Is.EqualTo("Fresh Canonical Beer"));
    }

    [Test]
    public void SetQuantity_RecalculatesTotalsAndRemovesZeroQuantityLines()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "beer-001", "Beer #1", 4.4f, 5.5f);

        session.SetParticipantId("P017");
        session.SetQuantity(entry, 2);

        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].DisplayName, Is.EqualTo("Beer #1"));
        Assert.That(session.CartLines[0].Quantity, Is.EqualTo(2));
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(8.8f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(8.8f).Within(0.001f));

        session.SetQuantity(entry, 0);

        Assert.That(session.CartLines.Count, Is.EqualTo(0));
        Assert.That(session.Total, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void AdjustQuantity_IncrementsOneUnitWithoutDuplicatingLine()
    {
        var session = CreateSession();
        var item = new GameObject("Honey_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "honey-001", "Honey #1", 1.99f, 2.49f);

        session.AdjustQuantity(entry, 1);

        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].Quantity, Is.EqualTo(1));
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(1.99f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(1.99f).Within(0.001f));

        session.AdjustQuantity(entry, 1);

        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].Quantity, Is.EqualTo(2));
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(3.98f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(3.98f).Within(0.001f));

        CartExportSnapshot snapshot = session.CreateExportSnapshot();
        Assert.That(snapshot.totalQuantity, Is.EqualTo(2));
        Assert.That(snapshot.items.Count, Is.EqualTo(1));
        Assert.That(snapshot.items[0].quantity, Is.EqualTo(2));

        session.AdjustQuantity(entry, -3);

        Assert.That(session.CartLines.Count, Is.EqualTo(0));
        Assert.That(session.Total, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void SetQuantity_PreservesFirstAddedCartLineOrder()
    {
        var session = CreateSession();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var milkItem = new GameObject("Milk_A").AddComponent<Item>();
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 4.4f, 5.5f);
        var milkEntry = new CartCatalogEntry(milkItem, "milk-001", "Milk #1", 3.1f, 3.1f);

        session.SetQuantity(milkEntry, 1);
        session.SetQuantity(beerEntry, 2);

        CollectionAssert.AreEqual(new[] { "Milk #1", "Beer #1" }, session.CartLines.Select(line => line.DisplayName).ToArray());

        session.SetQuantity(milkEntry, 3);

        CollectionAssert.AreEqual(new[] { "Milk #1", "Beer #1" }, session.CartLines.Select(line => line.DisplayName).ToArray());
        Assert.That(session.CartLines[0].Quantity, Is.EqualTo(3));

        session.SetQuantity(milkEntry, 0);
        session.SetQuantity(milkEntry, 1);

        CollectionAssert.AreEqual(new[] { "Beer #1", "Milk #1" }, session.CartLines.Select(line => line.DisplayName).ToArray());
    }

    [Test]
    public void PriceTagDiscountOverride_ChangesShownTagPriceOnly()
    {
        Item item = CreateBoundItem("Beer_A", 5.5f, 0.2f);
        PriceTag priceTag = Object.FindObjectsByType<PriceTag>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(tag => tag.BoundItem == item);

        TextMeshProUGUI originalPriceText = new GameObject("OriginalPriceText", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        TextMeshProUGUI discountedPriceText = new GameObject("DiscountedPriceText", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        GameObject discountedSection = new GameObject("DiscountedSection");

        SetPrivateField(priceTag, "originalPriceText", originalPriceText);
        SetPrivateField(priceTag, "discountedPriceText", discountedPriceText);
        SetPrivateField(priceTag, "discountedSection", discountedSection);

        priceTag.SetShownDiscountedPriceOverride(true, 1.99f);

        List<CartCatalogEntry> catalog = CartCatalogBuilder.BuildFromVisibleScenePriceTags();
        CartCatalogEntry entry = catalog.Single();
        var session = CreateSession();
        session.SetQuantity(entry, 2);
        CartExportSnapshot snapshot = session.CreateExportSnapshot();

        Assert.That(originalPriceText.text, Is.EqualTo("$5.50"));
        Assert.That(discountedPriceText.text, Is.EqualTo("$1.99"));
        Assert.That(discountedPriceText.gameObject.activeSelf, Is.True);
        Assert.That(discountedSection.activeSelf, Is.True);
        Assert.That(entry.UnitPrice, Is.EqualTo(4.4f).Within(0.001f));
        Assert.That(session.CartLines[0].UnitPrice, Is.EqualTo(4.4f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(8.8f).Within(0.001f));
        Assert.That(snapshot.items[0].unitPrice, Is.EqualTo(4.4f).Within(0.001f));
        Assert.That(snapshot.total, Is.EqualTo(8.8f).Within(0.001f));
    }

    [Test]
    public void ItemDiscountedPriceOverride_UpdatesCatalogAndCartPricing()
    {
        Item item = CreateBoundItem("Beer_A", 5.5f, 0.2f);
        item.SetDiscountedPriceOverride(true, 1.99f);

        List<CartCatalogEntry> catalog = CartCatalogBuilder.BuildFromVisibleScenePriceTags();
        CartCatalogEntry entry = catalog.Single();
        var session = CreateSession();
        session.SetQuantity(entry, 2);
        CartExportSnapshot snapshot = session.CreateExportSnapshot();

        Assert.That(item.Discount, Is.EqualTo((5.5f - 1.99f) / 5.5f).Within(0.001f));
        Assert.That(entry.UnitPrice, Is.EqualTo(1.99f).Within(0.001f));
        Assert.That(session.CartLines[0].UnitPrice, Is.EqualTo(1.99f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(3.98f).Within(0.001f));
        Assert.That(snapshot.items[0].unitPrice, Is.EqualTo(1.99f).Within(0.001f));
        Assert.That(snapshot.total, Is.EqualTo(3.98f).Within(0.001f));
    }

    [Test]
    public void BogoPromotion_CalculatesSecondItemHalfOffLineTotals()
    {
        var session = CreateSession();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var promotionRule = CartPromotionRule.BuyOneGetSecondPercentOff(
            beerItem,
            "beer-001-bogo",
            "Buy 1, get 2nd at 50% off",
            0.5f);
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 3.99f, 3.99f, promotionRule);

        Assert.That(beerEntry.HasPromotionRule, Is.True);
        Assert.That(beerEntry.CalculateLineTotal(1), Is.EqualTo(3.99f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(2), Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(3), Is.EqualTo(9.98f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(4), Is.EqualTo(11.98f).Within(0.001f));

        session.SetQuantity(beerEntry, 4);

        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].HasPromotionRule, Is.True);
        Assert.That(session.CartLines[0].UnitPrice, Is.EqualTo(3.99f).Within(0.001f));
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(11.98f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(11.98f).Within(0.001f));
    }

    [Test]
    public void BuyTwoPromotion_CalculatesThirdItemHalfOffLineTotals()
    {
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var promotionRule = CartPromotionRule.BuyTwoGetThirdPercentOff(
            beerItem,
            "beer-001-buy-two",
            "Buy 2, get 3rd at 50% off",
            0.5f);
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 3.99f, 3.99f, promotionRule);

        Assert.That(beerEntry.CalculateLineTotal(1), Is.EqualTo(3.99f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(2), Is.EqualTo(7.98f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(3), Is.EqualTo(9.98f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(4), Is.EqualTo(13.97f).Within(0.001f));
        Assert.That(beerEntry.CalculateLineTotal(6), Is.EqualTo(19.96f).Within(0.001f));
    }

    [Test]
    public void SetOffer_SwitchesCartRuleAndDefaultsToBuyOneGetOne()
    {
        Item beerItem = CreateBoundItem("Beer_A", 3.99f, 0f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var scenario = new GameObject("Beer-B1G1-50%").AddComponent<ObstructionBogoDisclosureScenario>();
        SetPrivateField(scenario, "additionalItems", new List<Item> { beerItem });

        Assert.That(scenario.Offer, Is.EqualTo(ObstructionBogoDisclosureScenario.OfferType.BuyOneGetOne));
        Assert.That(scenario.GetCartPromotionRules().Single().CalculateLineTotal(2, 3.99f), Is.EqualTo(5.99f).Within(0.001f));

        scenario.SetOffer(ObstructionBogoDisclosureScenario.OfferType.BuyTwoGetOne);

        Assert.That(scenario.GetCartPromotionRules().Single().CalculateLineTotal(2, 3.99f), Is.EqualTo(7.98f).Within(0.001f));
        Assert.That(scenario.GetCartPromotionRules().Single().CalculateLineTotal(3, 3.99f), Is.EqualTo(9.98f).Within(0.001f));
    }

    [Test]
    public void BuildFromVisibleScenePriceTags_AttachesBogoPromotionFromScenarioProvider()
    {
        Item beerItem = CreateBoundItem("Beer_A", 3.99f, 0f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var scenario = new GameObject("Beer-B1G1-50%").AddComponent<ObstructionBogoDisclosureScenario>();
        SetPrivateField(scenario, "additionalItems", new List<Item> { beerItem });

        List<CartCatalogEntry> catalog = CartCatalogBuilder.BuildFromVisibleScenePriceTags();

        CartCatalogEntry beerEntry = catalog.Single(entry => entry.SourceItem == beerItem);
        Assert.That(beerEntry.ProductId, Is.EqualTo("beer-001"));
        Assert.That(beerEntry.HasPromotionRule, Is.True);
        Assert.That(beerEntry.CalculateLineTotal(2), Is.EqualTo(5.99f).Within(0.001f));
    }

    [Test]
    public void RefreshCatalog_RecalculatesTotalsAfterPromotionRebind()
    {
        Item beerItem = CreateBoundItem("Beer_A", 3.99f, 0f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var session = CreateSession();
        session.RefreshCatalog();

        CartCatalogEntry normalEntry = session.CatalogEntries.Single(entry => entry.SourceItem == beerItem);
        session.SetQuantity(normalEntry, 2);

        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(7.98f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(7.98f).Within(0.001f));

        var scenario = new GameObject("Beer-B1G1-50%").AddComponent<ObstructionBogoDisclosureScenario>();
        SetPrivateField(scenario, "additionalItems", new List<Item> { beerItem });

        session.RefreshCatalog();

        Assert.That(session.CartLines[0].HasPromotionRule, Is.True);
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(5.99f).Within(0.001f));

        CartExportSnapshot exportSnapshot = session.CreateExportSnapshot();
        CartSessionSnapshot sessionSnapshot = session.CreateSessionSnapshot();

        Assert.That(exportSnapshot.total, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(exportSnapshot.items[0].lineTotal, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(sessionSnapshot.total, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(sessionSnapshot.items[0].lineTotal, Is.EqualTo(5.99f).Within(0.001f));
    }

    [Test]
    public void BogoPromotion_ExportsDiscountedLineAndSessionTotals()
    {
        var session = CreateSession();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var promotionRule = CartPromotionRule.BuyOneGetSecondPercentOff(
            beerItem,
            "beer-001-bogo",
            "Buy 1, get 2nd at 50% off",
            0.5f);
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 3.99f, 3.99f, promotionRule);

        session.SetParticipantId("P017");
        session.SetQuantity(beerEntry, 2);

        CartExportSnapshot exportSnapshot = session.CreateExportSnapshot();
        CartSessionSnapshot sessionSnapshot = session.CreateSessionSnapshot();

        Assert.That(exportSnapshot.total, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(exportSnapshot.totalQuantity, Is.EqualTo(2));
        Assert.That(exportSnapshot.items[0].unitPrice, Is.EqualTo(3.99f).Within(0.001f));
        Assert.That(exportSnapshot.items[0].lineTotal, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(sessionSnapshot.total, Is.EqualTo(5.99f).Within(0.001f));
        Assert.That(sessionSnapshot.items[0].unitPrice, Is.EqualTo(3.99f).Within(0.001f));
        Assert.That(sessionSnapshot.items[0].lineTotal, Is.EqualTo(5.99f).Within(0.001f));
    }

    [Test]
    public void MultiBuyPromotion_CalculatesBundleLineTotals()
    {
        var session = CreateSession();
        var cerealItem = new GameObject("Cereal_A").AddComponent<Item>();
        var promotionRule = CartPromotionRule.ForBundleTotalPrice(
            cerealItem,
            "cereal-001-multibuy",
            "3 for $10.00",
            3,
            10f);
        var cerealEntry = new CartCatalogEntry(cerealItem, "cereal-001", "Cereal #1", 4f, 4f, promotionRule);

        Assert.That(cerealEntry.HasPromotionRule, Is.True);
        Assert.That(cerealEntry.CalculateLineTotal(2), Is.EqualTo(8f).Within(0.001f));
        Assert.That(cerealEntry.CalculateLineTotal(3), Is.EqualTo(10f).Within(0.001f));
        Assert.That(cerealEntry.CalculateLineTotal(4), Is.EqualTo(14f).Within(0.001f));
        Assert.That(cerealEntry.CalculateLineTotal(6), Is.EqualTo(20f).Within(0.001f));
        Assert.That(cerealEntry.CalculateLineTotal(7), Is.EqualTo(24f).Within(0.001f));

        session.SetQuantity(cerealEntry, 7);

        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].HasPromotionRule, Is.True);
        Assert.That(session.CartLines[0].UnitPrice, Is.EqualTo(4f).Within(0.001f));
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(24f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(24f).Within(0.001f));
    }

    [Test]
    public void BuildFromVisibleScenePriceTags_AttachesMultiBuyPromotionFromScenarioProvider()
    {
        Item cerealItem = CreateBoundItem("Cereal_A", 4f, 0f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var scenario = new GameObject("Cereal-MultiBuy").AddComponent<MultiBuyTruthCheckScenario>();
        SetPrivateField(scenario, "additionalItems", new List<Item> { cerealItem });
        SetPrivateField(scenario, "bundleQuantity", 3);
        SetPrivateField(scenario, "bundleTotalPrice", 10f);

        List<CartCatalogEntry> catalog = CartCatalogBuilder.BuildFromVisibleScenePriceTags();

        CartCatalogEntry cerealEntry = catalog.Single(entry => entry.SourceItem == cerealItem);
        Assert.That(cerealEntry.HasPromotionRule, Is.True);
        Assert.That(cerealEntry.CalculateLineTotal(2), Is.EqualTo(8f).Within(0.001f));
        Assert.That(cerealEntry.CalculateLineTotal(3), Is.EqualTo(10f).Within(0.001f));
        Assert.That(cerealEntry.CalculateLineTotal(4), Is.EqualTo(14f).Within(0.001f));
    }

    [Test]
    public void RefreshCatalog_RecalculatesTotalsAfterMultiBuyPromotionRebind()
    {
        Item cerealItem = CreateBoundItem("Cereal_A", 4f, 0f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var session = CreateSession();
        session.RefreshCatalog();

        CartCatalogEntry normalEntry = session.CatalogEntries.Single(entry => entry.SourceItem == cerealItem);
        session.SetQuantity(normalEntry, 4);

        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(16f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(16f).Within(0.001f));

        var scenario = new GameObject("Cereal-MultiBuy").AddComponent<MultiBuyTruthCheckScenario>();
        SetPrivateField(scenario, "additionalItems", new List<Item> { cerealItem });
        SetPrivateField(scenario, "bundleQuantity", 3);
        SetPrivateField(scenario, "bundleTotalPrice", 10f);

        session.RefreshCatalog();

        Assert.That(session.CartLines[0].HasPromotionRule, Is.True);
        Assert.That(session.CartLines[0].LineTotal, Is.EqualTo(14f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(14f).Within(0.001f));

        CartExportSnapshot exportSnapshot = session.CreateExportSnapshot();
        CartSessionSnapshot sessionSnapshot = session.CreateSessionSnapshot();

        Assert.That(exportSnapshot.total, Is.EqualTo(14f).Within(0.001f));
        Assert.That(exportSnapshot.items[0].lineTotal, Is.EqualTo(14f).Within(0.001f));
        Assert.That(sessionSnapshot.total, Is.EqualTo(14f).Within(0.001f));
        Assert.That(sessionSnapshot.items[0].lineTotal, Is.EqualTo(14f).Within(0.001f));
    }

    [Test]
    public void MultiBuyPromotion_ExportsDiscountedLineAndSessionTotals()
    {
        var session = CreateSession();
        var cerealItem = new GameObject("Cereal_A").AddComponent<Item>();
        var promotionRule = CartPromotionRule.ForBundleTotalPrice(
            cerealItem,
            "cereal-001-multibuy",
            "3 for $10.00",
            3,
            10f);
        var cerealEntry = new CartCatalogEntry(cerealItem, "cereal-001", "Cereal #1", 4f, 4f, promotionRule);

        session.SetParticipantId("P017");
        session.SetQuantity(cerealEntry, 7);

        CartExportSnapshot exportSnapshot = session.CreateExportSnapshot();
        CartSessionSnapshot sessionSnapshot = session.CreateSessionSnapshot();

        Assert.That(exportSnapshot.total, Is.EqualTo(24f).Within(0.001f));
        Assert.That(exportSnapshot.totalQuantity, Is.EqualTo(7));
        Assert.That(exportSnapshot.items[0].unitPrice, Is.EqualTo(4f).Within(0.001f));
        Assert.That(exportSnapshot.items[0].lineTotal, Is.EqualTo(24f).Within(0.001f));
        Assert.That(sessionSnapshot.total, Is.EqualTo(24f).Within(0.001f));
        Assert.That(sessionSnapshot.items[0].unitPrice, Is.EqualTo(4f).Within(0.001f));
        Assert.That(sessionSnapshot.items[0].lineTotal, Is.EqualTo(24f).Within(0.001f));
    }

    [Test]
    public void ValidateForExport_RequiresParticipantIdAndSelectedProductIds()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, string.Empty, "Beer #1", 4.4f, 5.5f);

        session.SetQuantity(entry, 1);

        CartExportValidationResult validation = session.ValidateForExport();

        Assert.That(validation.IsValid, Is.False);
        Assert.That(validation.Errors.Count, Is.EqualTo(2));
        Assert.That(validation.Errors[0], Does.Contain("Participant ID"));
        Assert.That(validation.Errors[1], Does.Contain("Beer #1"));
    }

    [Test]
    public void CreateExportJson_RoundTripsSnapshotData()
    {
        var session = CreateSession();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var milkItem = new GameObject("Milk_A").AddComponent<Item>();
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 4.4f, 5.5f);
        var milkEntry = new CartCatalogEntry(milkItem, "milk-001", "Milk #1", 3.1f, 3.1f);

        session.SetParticipantId("P017");
        session.SetQuantity(milkEntry, 1);
        session.SetQuantity(beerEntry, 2);

        string json = session.CreateExportJson(prettyPrint: true);
        CartExportSnapshot snapshot = CartJsonUtility.FromJson(json);

        Assert.That(json, Does.Contain("\"totalQuantity\""));
        Assert.That(snapshot.participantId, Is.EqualTo("P017"));
        Assert.That(snapshot.items.Count, Is.EqualTo(2));
        Assert.That(snapshot.total, Is.EqualTo(11.9f).Within(0.001f));
        Assert.That(snapshot.totalQuantity, Is.EqualTo(3));
        Assert.That(snapshot.items[0].displayName, Is.EqualTo("Milk #1"));
        Assert.That(snapshot.items[0].localizedDisplayName, Is.EqualTo("Milk #1"));
        Assert.That(snapshot.items[0].quantity, Is.EqualTo(1));
        Assert.That(snapshot.items[0].lineTotal, Is.EqualTo(3.1f).Within(0.001f));
        Assert.That(snapshot.items[1].productId, Is.EqualTo("beer-001"));
        Assert.That(snapshot.items[1].displayName, Is.EqualTo("Beer #1"));
        Assert.That(snapshot.items[1].localizedDisplayName, Is.EqualTo("Beer #1"));
        Assert.That(snapshot.items[1].lineTotal, Is.EqualTo(8.8f).Within(0.001f));
    }

    [Test]
    public void CreateExportSnapshot_UsesEnglishDisplayNamesWhenCartLinesAreLocalized()
    {
        var session = CreateSession();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var breadItem = new GameObject("Bread_A").AddComponent<Item>();
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "\u5564\u9152 #1", "Beer", 4.4f, 5.5f);
        var breadEntry = new CartCatalogEntry(breadItem, "bread-2-001", "\u9762\u5305 #2", "Bread", 8f, 8f);

        session.SetQuantity(beerEntry, 1);
        session.SetQuantity(breadEntry, 1);

        CartExportSnapshot snapshot = session.CreateExportSnapshot();

        Assert.That(session.CartLines[0].DisplayName, Is.EqualTo("\u5564\u9152 #1"));
        Assert.That(session.CartLines[1].DisplayName, Is.EqualTo("\u9762\u5305 #2"));
        Assert.That(snapshot.items[0].displayName, Is.EqualTo("Beer #1"));
        Assert.That(snapshot.items[0].localizedDisplayName, Is.EqualTo("\u5564\u9152 #1"));
        Assert.That(snapshot.items[0].canonicalDisplayName, Is.EqualTo("Beer"));
        Assert.That(snapshot.items[1].displayName, Is.EqualTo("Bread #2"));
        Assert.That(snapshot.items[1].localizedDisplayName, Is.EqualTo("\u9762\u5305 #2"));
        Assert.That(snapshot.items[1].canonicalDisplayName, Is.EqualTo("Bread"));
    }

    [Test]
    public void CreateExportJson_RoundsMoneyValuesAndTotalsToCents()
    {
        var session = CreateSession();
        var vaseItem = new GameObject("Vase_A").AddComponent<Item>();
        var honeyItem = new GameObject("Honey_A").AddComponent<Item>();
        var vaseEntry = new CartCatalogEntry(vaseItem, "vase-001", "Vase #1", 6.400000095f, 8.199999809f);
        var honeyEntry = new CartCatalogEntry(honeyItem, "honey-001", "Honey #1", 10.489999771f, 10.489999771f);

        session.SetParticipantId("P017");
        session.SetQuantity(vaseEntry, 3);
        session.SetQuantity(honeyEntry, 2);

        string json = session.CreateExportJson(prettyPrint: true);
        CartExportSnapshot snapshot = CartJsonUtility.FromJson(json);

        Assert.That(snapshot.totalQuantity, Is.EqualTo(5));
        Assert.That(snapshot.total, Is.EqualTo(40.18f).Within(0.001f));
        Assert.That(snapshot.items[0].unitPrice, Is.EqualTo(6.4f).Within(0.001f));
        Assert.That(snapshot.items[0].originalUnitPrice, Is.EqualTo(8.2f).Within(0.001f));
        Assert.That(snapshot.items[0].lineTotal, Is.EqualTo(19.2f).Within(0.001f));
        Assert.That(snapshot.items[1].unitPrice, Is.EqualTo(10.49f).Within(0.001f));
        Assert.That(snapshot.items[1].lineTotal, Is.EqualTo(20.98f).Within(0.001f));
        Assert.That(json, Does.Contain("\"total\": 40.18"));
        Assert.That(json, Does.Contain("\"unitPrice\": 6.40"));
        Assert.That(json, Does.Contain("\"originalUnitPrice\": 8.20"));
        Assert.That(json, Does.Contain("\"lineTotal\": 19.20"));
        Assert.That(json, Does.Not.Contain("6.400000"));
        Assert.That(json, Does.Not.Contain("10.489999"));
    }

    [Test]
    public void CreateSessionSnapshot_RoundTripsSnapshotData()
    {
        var session = CreateSession();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var milkItem = new GameObject("Milk_A").AddComponent<Item>();
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 4.4f, 5.5f);
        var milkEntry = new CartCatalogEntry(milkItem, "milk-001", "Milk #1", 3.1f, 3.1f);

        session.SetParticipantId("P017");
        session.SetQuantity(milkEntry, 1);
        session.SetQuantity(beerEntry, 2);

        CartSessionSnapshot snapshot = session.CreateSessionSnapshot();
        string json = CartJsonUtility.ToJson(snapshot, prettyPrint: true);
        CartSessionSnapshot roundTripped = CartJsonUtility.FromJson<CartSessionSnapshot>(json);

        Assert.That(roundTripped.participantId, Is.EqualTo("P017"));
        Assert.That(roundTripped.sceneName, Is.EqualTo(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name));
        Assert.That(roundTripped.items.Count, Is.EqualTo(2));
        Assert.That(roundTripped.total, Is.EqualTo(11.9f).Within(0.001f));
        Assert.That(roundTripped.items[0].displayName, Is.EqualTo("Milk #1"));
        Assert.That(roundTripped.items[0].lineTotal, Is.EqualTo(3.1f).Within(0.001f));
        Assert.That(roundTripped.items[1].displayName, Is.EqualTo("Beer #1"));
        Assert.That(roundTripped.items[1].lineTotal, Is.EqualTo(8.8f).Within(0.001f));
    }

    [Test]
    public void AutosaveList_SkipsUnreadableFileAndKeepsValidAutosaves()
    {
        CartAutosaveStore.Save(CreateAutosaveSnapshot("valid-autosave", 4.4f));
        WriteTruncatedAutosave("crashed-autosave");

        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Skipping unreadable autosave 'crashed-autosave.json'"));
        IReadOnlyList<CartAutosaveSummary> autosaves = CartAutosaveStore.List("Main");

        Assert.That(autosaves.Select(summary => summary.AutosaveId), Is.EqualTo(new[] { "valid-autosave" }));
    }

    [Test]
    public void AutosaveSave_SucceedsWhenAnotherAutosaveIsUnreadable()
    {
        WriteTruncatedAutosave("crashed-autosave");

        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Skipping unreadable autosave"));
        Assert.DoesNotThrow(() => CartAutosaveStore.Save(CreateAutosaveSnapshot("new-autosave", 8.8f)));

        CartSessionSnapshot loaded = CartAutosaveStore.Load("new-autosave");
        Assert.That(loaded, Is.Not.Null);
        Assert.That(loaded.total, Is.EqualTo(8.8f).Within(0.001f));
    }

    [Test]
    public void AutosaveSave_OverwritesExistingFileWithoutLeavingTemporaryFiles()
    {
        CartAutosaveStore.Save(CreateAutosaveSnapshot("same-autosave", 1f));
        CartAutosaveStore.Save(CreateAutosaveSnapshot("same-autosave", 2f));

        Assert.That(CartAutosaveStore.Load("same-autosave").total, Is.EqualTo(2f).Within(0.001f));
        Assert.That(Directory.GetFiles(_autosaveDirectory), Has.Length.EqualTo(1));
        Assert.That(Directory.GetFiles(_autosaveDirectory, "*.tmp"), Is.Empty);
    }

    [Test]
    public void AutosaveLoad_ReturnsNullForUnreadableFile()
    {
        WriteTruncatedAutosave("crashed-autosave");

        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Skipping unreadable autosave"));
        Assert.That(CartAutosaveStore.Load("crashed-autosave"), Is.Null);
    }

    private static CartSessionSnapshot CreateAutosaveSnapshot(string autosaveId, float total)
    {
        return new CartSessionSnapshot
        {
            autosaveId = autosaveId,
            participantId = "P001",
            sceneName = "Main",
            savedAtUtc = DateTime.UtcNow.ToString("O"),
            total = total,
            items = new List<CartSessionSnapshotLine>
            {
                new CartSessionSnapshotLine { productId = "beer-001", displayName = "Beer #1", quantity = 1, unitPrice = total, originalUnitPrice = total, lineTotal = total }
            }
        };
    }

    // Simulates a file cut off by a crash in the middle of a write.
    private void WriteTruncatedAutosave(string autosaveId)
    {
        Directory.CreateDirectory(_autosaveDirectory);
        File.WriteAllText(
            Path.Combine(_autosaveDirectory, autosaveId + ".json"),
            "{\n  \"autosaveId\": \"" + autosaveId + "\",\n  \"sceneName\": \"Main\",\n  \"items\": [ { \"productId\": \"bee");
    }

    [Test]
    public void RestoreSessionSnapshot_RebindsMatchingProductIdsAndPreservesValues()
    {
        Item currentBeer = CreateBoundItem("Beer_A", 5.5f, 0.2f);
        PriceTagIdentityUtility.RefreshAllLoadedItems();

        var session = CreateSession();
        session.RefreshCatalog();

        var snapshot = new CartSessionSnapshot
        {
            autosaveId = "autosave-001",
            participantId = "P017",
            sceneName = "Untitled",
            savedAtUtc = DateTime.UtcNow.ToString("O"),
            total = 8.8f,
            items = new List<CartSessionSnapshotLine>
            {
                new CartSessionSnapshotLine
                {
                    productId = "beer-001",
                    displayName = "Beer #1",
                    quantity = 2,
                    unitPrice = 4.4f,
                    originalUnitPrice = 5.5f,
                    lineTotal = 8.8f
                }
            }
        };

        session.RestoreSessionSnapshot(snapshot);

        Assert.That(session.ParticipantId, Is.EqualTo("P017"));
        Assert.That(session.CurrentAutosaveId, Is.EqualTo("autosave-001"));
        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].SourceItem, Is.SameAs(currentBeer));
        Assert.That(session.CartLines[0].ProductId, Is.EqualTo("beer-001"));
        Assert.That(session.CartLines[0].UnitPrice, Is.EqualTo(4.4f).Within(0.001f));
        Assert.That(session.Total, Is.EqualTo(8.8f).Within(0.001f));
        Assert.That(session.GetQuantity(session.CatalogEntries.Single()), Is.EqualTo(2));
    }

    [Test]
    public void RestoreSessionSnapshot_PreservesSavedCartLineOrder()
    {
        var session = CreateSession();
        session.RefreshCatalog();

        var snapshot = new CartSessionSnapshot
        {
            autosaveId = "autosave-ordered",
            participantId = "P017",
            sceneName = "Untitled",
            savedAtUtc = DateTime.UtcNow.ToString("O"),
            total = 11.9f,
            items = new List<CartSessionSnapshotLine>
            {
                new CartSessionSnapshotLine
                {
                    productId = "milk-001",
                    displayName = "Milk #1",
                    quantity = 1,
                    unitPrice = 3.1f,
                    originalUnitPrice = 3.1f,
                    lineTotal = 3.1f
                },
                new CartSessionSnapshotLine
                {
                    productId = "beer-001",
                    displayName = "Beer #1",
                    quantity = 2,
                    unitPrice = 4.4f,
                    originalUnitPrice = 5.5f,
                    lineTotal = 8.8f
                }
            }
        };

        session.RestoreSessionSnapshot(snapshot);

        CollectionAssert.AreEqual(new[] { "Milk #1", "Beer #1" }, session.CartLines.Select(line => line.DisplayName).ToArray());
        Assert.That(session.Total, Is.EqualTo(11.9f).Within(0.001f));
    }

    [Test]
    public void RestoreSessionSnapshot_PreservesOrphanedLinesWhenCatalogItemIsMissing()
    {
        var session = CreateSession();
        session.RefreshCatalog();

        var snapshot = new CartSessionSnapshot
        {
            autosaveId = "autosave-orphan",
            participantId = "P099",
            sceneName = "Untitled",
            savedAtUtc = DateTime.UtcNow.ToString("O"),
            total = 9.0f,
            items = new List<CartSessionSnapshotLine>
            {
                new CartSessionSnapshotLine
                {
                    productId = "ghost-001",
                    displayName = "Ghost Item",
                    quantity = 3,
                    unitPrice = 3.0f,
                    originalUnitPrice = 3.0f,
                    lineTotal = 9.0f
                }
            }
        };

        session.RestoreSessionSnapshot(snapshot);

        Assert.That(session.CartLines.Count, Is.EqualTo(1));
        Assert.That(session.CartLines[0].SourceItem, Is.Null);
        Assert.That(session.CartLines[0].DisplayName, Is.EqualTo("Ghost Item"));
        Assert.That(session.CartLines[0].Quantity, Is.EqualTo(3));
        Assert.That(session.Total, Is.EqualTo(9.0f).Within(0.001f));

        session.RemoveLine(session.CartLines[0]);

        Assert.That(session.CartLines.Count, Is.EqualTo(0));
        Assert.That(session.Total, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void Update_FlushesPendingAutosaveSnapshotToStore()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "beer-001", "Beer #1", 4.4f, 5.5f);

        session.SetParticipantId("P017");
        session.SetQuantity(entry, 2);

        SetPrivateField(session, "currentAutosaveId", "autosave-flush");
        SetPrivateField(session, "_autosaveDirty", true);
        SetPrivateField(session, "_autosaveDueTime", float.MinValue);
        InvokePrivateMethod(session, "Update");

        CartSessionSnapshot savedSnapshot = CartAutosaveStore.Load("autosave-flush");
        Assert.That(savedSnapshot, Is.Not.Null);
        Assert.That(savedSnapshot.participantId, Is.EqualTo("P017"));
        Assert.That(savedSnapshot.items.Count, Is.EqualTo(1));
        Assert.That(savedSnapshot.total, Is.EqualTo(8.8f).Within(0.001f));
    }

    [Test]
    public void Update_DoesNotKeepAutosaveForEmptySession()
    {
        var session = CreateSession();

        SetPrivateField(session, "currentAutosaveId", "autosave-empty");
        SetPrivateField(session, "_autosaveDirty", true);
        SetPrivateField(session, "_autosaveDueTime", float.MinValue);
        InvokePrivateMethod(session, "Update");

        Assert.That(session.CurrentAutosaveId, Is.Empty);
        Assert.That(CartAutosaveStore.Load("autosave-empty"), Is.Null);
    }

    [Test]
    public void CartAutosaveStore_ListsNewestFirstPrunesOverflowAndDeletesEntries()
    {
        for (int i = 0; i < 12; i++)
        {
            CartAutosaveStore.Save(new CartSessionSnapshot
            {
                autosaveId = $"autosave-{i:00}",
                participantId = $"P{i:000}",
                sceneName = "Untitled",
                savedAtUtc = DateTime.UtcNow.AddMinutes(i).ToString("O"),
                total = i,
                items = new List<CartSessionSnapshotLine>
                {
                    new CartSessionSnapshotLine
                    {
                        productId = $"item-{i:00}",
                        displayName = $"Item {i:00}",
                        quantity = 1,
                        unitPrice = i,
                        originalUnitPrice = i,
                        lineTotal = i
                    }
                }
            });
        }

        IReadOnlyList<CartAutosaveSummary> autosaves = CartAutosaveStore.List("Untitled");

        Assert.That(autosaves.Count, Is.EqualTo(10));
        Assert.That(autosaves[0].AutosaveId, Is.EqualTo("autosave-11"));
        Assert.That(autosaves[autosaves.Count - 1].AutosaveId, Is.EqualTo("autosave-02"));

        CartAutosaveStore.Delete("autosave-11");
        autosaves = CartAutosaveStore.List("Untitled");

        Assert.That(autosaves.Count, Is.EqualTo(9));
        Assert.That(autosaves.Any(summary => summary.AutosaveId == "autosave-11"), Is.False);
    }

    [Test]
    public void ClearCurrentAutosave_RemovesSavedRecoveryFile()
    {
        var session = CreateSession();
        var snapshot = new CartSessionSnapshot
        {
            autosaveId = "autosave-clear",
            participantId = "P017",
            sceneName = "Untitled",
            savedAtUtc = DateTime.UtcNow.ToString("O"),
            total = 8.8f,
            items = new List<CartSessionSnapshotLine>
            {
                new CartSessionSnapshotLine
                {
                    productId = "beer-001",
                    displayName = "Beer #1",
                    quantity = 2,
                    unitPrice = 4.4f,
                    originalUnitPrice = 5.5f,
                    lineTotal = 8.8f
                }
            }
        };

        CartAutosaveStore.Save(snapshot);
        session.RestoreSessionSnapshot(snapshot);

        Assert.That(CartAutosaveStore.Load("autosave-clear"), Is.Not.Null);

        session.ClearCurrentAutosave();

        Assert.That(session.CurrentAutosaveId, Is.Empty);
        Assert.That(CartAutosaveStore.Load("autosave-clear"), Is.Null);
    }

    [Test]
    public void CartDisplay_SetVisible_BuildsDefaultWorldSpaceLayout()
    {
        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);

        display.SetVisible(true);

        Assert.That(display.IsVisible, Is.True);
        Assert.That(displayObject.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
        Assert.That(displayObject.transform.Find("GeneratedCartPanel"), Is.Not.Null);
        Assert.That(displayObject.GetComponentsInChildren<TMP_Text>(true).Select(text => text.name), Does.Contain("LeftColumn"));
        Assert.That(displayObject.GetComponentsInChildren<TMP_Text>(true).Select(text => text.name), Does.Contain("RightColumn"));

        display.SetVisible(false);

        Assert.That(display.IsVisible, Is.False);
        Assert.That(displayObject.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0f));
    }

    [Test]
    public void CartDisplay_AutoShowsWhenNewItemIsAddedByDefault()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "beer-001", "Beer #1", 4.4f, 5.5f);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);

        Assert.That(display.IsVisible, Is.False);

        session.SetQuantity(entry, 1);

        Assert.That(display.IsVisible, Is.True);
        Assert.That(displayObject.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
    }

    [Test]
    public void CartDisplay_AutoShowsWhenExistingItemQuantityIncreases()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "beer-001", "Beer #1", 4.4f, 5.5f);
        session.SetQuantity(entry, 1);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);

        Assert.That(display.IsVisible, Is.False);

        session.SetQuantity(entry, 2);

        Assert.That(display.IsVisible, Is.True);
    }

    [Test]
    public void CartDisplay_CanDisableAutoShowWhenItemsAreAdded()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "beer-001", "Beer #1", 4.4f, 5.5f);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);
        SetPrivateField(display, "showWhenItemsAdded", false);

        session.SetQuantity(entry, 1);

        Assert.That(display.IsVisible, Is.False);
        Assert.That(displayObject.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0f));
    }

    [Test]
    public void CartDisplay_DoesNotAutoShowForNonAddCartChanges()
    {
        var session = CreateSession();
        var item = new GameObject("Beer_A").AddComponent<Item>();
        var entry = new CartCatalogEntry(item, "beer-001", "Beer #1", 4.4f, 5.5f);
        session.SetQuantity(entry, 2);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);

        session.SetParticipantId("P017");
        Assert.That(display.IsVisible, Is.False);

        session.SetQuantity(entry, 1);
        Assert.That(display.IsVisible, Is.False);

        session.SetQuantity(entry, 0);
        Assert.That(display.IsVisible, Is.False);
    }

    [Test]
    public void CartDisplay_ReflectsSessionValuesInFirstAddedOrder()
    {
        var session = CreateSession();
        var appleItem = new GameObject("Apple_A").AddComponent<Item>();
        var beerItem = new GameObject("Beer_A").AddComponent<Item>();
        var cerealItem = new GameObject("Cereal_A").AddComponent<Item>();
        var milkItem = new GameObject("Milk_A").AddComponent<Item>();
        var appleEntry = new CartCatalogEntry(appleItem, "apple-001", "Apple #1", 1.2f, 1.2f);
        var beerEntry = new CartCatalogEntry(beerItem, "beer-001", "Beer #1", 4.4f, 5.5f);
        var cerealEntry = new CartCatalogEntry(cerealItem, "cereal-001", "Cereal #1", 6.0f, 6.0f);
        var milkEntry = new CartCatalogEntry(milkItem, "milk-001", "Milk #1", 3.1f, 3.1f);

        session.SetParticipantId("P017");
        session.SetQuantity(milkEntry, 1);
        session.SetQuantity(beerEntry, 2);
        session.SetQuantity(appleEntry, 3);
        session.SetQuantity(cerealEntry, 1);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);
        display.SetVisible(true);

        TMP_Text participantText = displayObject.transform.Find("GeneratedCartPanel/Header/ParticipantBadge/ParticipantText")?.GetComponent<TMP_Text>();
        TMP_Text leftColumnText = displayObject.transform.Find("GeneratedCartPanel/ScrollViewport/ScrollContent/LeftColumn")?.GetComponent<TMP_Text>();
        TMP_Text rightColumnText = displayObject.transform.Find("GeneratedCartPanel/ScrollViewport/ScrollContent/RightColumn")?.GetComponent<TMP_Text>();
        TMP_Text totalText = displayObject.transform.Find("GeneratedCartPanel/Footer/TotalText")?.GetComponent<TMP_Text>();

        Assert.That(participantText, Is.Not.Null);
        Assert.That(leftColumnText, Is.Not.Null);
        Assert.That(rightColumnText, Is.Not.Null);
        Assert.That(totalText, Is.Not.Null);
        Assert.That(participantText.text, Does.Contain("P017"));
        Assert.That(leftColumnText.text, Does.Contain("Milk #1"));
        Assert.That(leftColumnText.text, Does.Contain("Apple #1"));
        Assert.That(rightColumnText.text, Does.Contain("Beer #1"));
        Assert.That(rightColumnText.text, Does.Contain("Cereal #1"));
        Assert.That(leftColumnText.text.IndexOf("Milk #1", StringComparison.Ordinal), Is.LessThan(leftColumnText.text.IndexOf("Apple #1", StringComparison.Ordinal)));
        Assert.That(rightColumnText.text.IndexOf("Beer #1", StringComparison.Ordinal), Is.LessThan(rightColumnText.text.IndexOf("Cereal #1", StringComparison.Ordinal)));
        Assert.That(totalText.text, Does.Contain("21.50"));
    }

    [Test]
    public void CartDisplay_FollowsViewerWhileVisible()
    {
        var viewerObject = new GameObject("Viewer");
        viewerObject.transform.position = new Vector3(1f, 2f, 3f);
        viewerObject.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);

        SetPrivateField(display, "viewerAnchor", viewerObject.transform);
        display.SetCenteredInView(false, snapNow: false);
        display.SetVisible(true);

        Vector3 expected = ExpectedOffCentrePosition(viewerObject.transform, GetPrivateField<Vector3>(display, "viewerOffset"));
        Assert.That(Vector3.Distance(displayObject.transform.position, expected), Is.LessThan(0.001f));

        viewerObject.transform.position = new Vector3(2f, 2f, 4f);

        InvokePrivateMethod(display, "LateUpdate");

        expected = ExpectedOffCentrePosition(viewerObject.transform, GetPrivateField<Vector3>(display, "viewerOffset"));
        Assert.That(Vector3.Distance(displayObject.transform.position, expected), Is.LessThan(0.001f));
    }

    [Test]
    public void CartDisplay_CenteredView_UsesCameraForwardAndRemainsUpright()
    {
        var viewerObject = new GameObject("Viewer");
        viewerObject.transform.position = new Vector3(1f, 2f, 3f);
        viewerObject.transform.rotation = Quaternion.Euler(25f, 40f, 12f);

        var displayObject = new GameObject("CartDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CartDisplay display = AddEnabledDisplay<CartDisplay>(displayObject);

        SetPrivateField(display, "viewerAnchor", viewerObject.transform);
        display.SetCenteredInView(true, snapNow: false);
        display.SetVisible(true);

        Vector3 projectedForward = Vector3.ProjectOnPlane(viewerObject.transform.forward, Vector3.up).normalized;
        Vector3 expectedPosition = viewerObject.transform.position + (Vector3.up * -0.08f) + (projectedForward * 0.68f);
        Assert.That(displayObject.transform.position.x, Is.EqualTo(expectedPosition.x).Within(0.001f));
        Assert.That(displayObject.transform.position.y, Is.EqualTo(expectedPosition.y).Within(0.001f));
        Assert.That(displayObject.transform.position.z, Is.EqualTo(expectedPosition.z).Within(0.001f));
        Assert.That(Vector3.Angle(displayObject.transform.up, Vector3.up), Is.LessThan(0.1f));

        viewerObject.transform.position = new Vector3(2f, 3f, 5f);
        viewerObject.transform.rotation = Quaternion.Euler(-20f, 110f, -10f);
        InvokePrivateMethod(display, "LateUpdate");

        projectedForward = Vector3.ProjectOnPlane(viewerObject.transform.forward, Vector3.up).normalized;
        expectedPosition = viewerObject.transform.position + (Vector3.up * -0.08f) + (projectedForward * 0.68f);
        Assert.That(displayObject.transform.position.x, Is.EqualTo(expectedPosition.x).Within(0.001f));
        Assert.That(displayObject.transform.position.y, Is.EqualTo(expectedPosition.y).Within(0.001f));
        Assert.That(displayObject.transform.position.z, Is.EqualTo(expectedPosition.z).Within(0.001f));
        Assert.That(Vector3.Angle(displayObject.transform.up, Vector3.up), Is.LessThan(0.1f));
    }

    // Unity does not run Awake/OnEnable/OnDisable for regular MonoBehaviours in EditMode tests,
    // so display components are enabled (subscribed to their session) and disabled explicitly.
    private readonly List<MonoBehaviour> _enabledDisplays = new List<MonoBehaviour>();

    // configureBeforeEnable sets serialized fields the way the scene's Inspector values would, before OnEnable runs.
    private T AddEnabledDisplay<T>(GameObject displayObject, System.Action<T> configureBeforeEnable = null) where T : MonoBehaviour
    {
        T display = displayObject.AddComponent<T>();
        configureBeforeEnable?.Invoke(display);
        InvokePrivateMethod(display, "OnEnable");
        _enabledDisplays.Add(display);
        return display;
    }

    private void DisableEnabledDisplays()
    {
        foreach (MonoBehaviour display in _enabledDisplays)
        {
            MethodInfo onDisable = display.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
            onDisable?.Invoke(display, null);
        }

        _enabledDisplays.Clear();
    }

    private static CartSessionService CreateSession()
    {
        return new GameObject("CartSession").AddComponent<CartSessionService>();
    }

    private static Item CreateBoundItem(string objectName, float originalPrice, float discount)
    {
        GameObject itemObject = new GameObject(objectName);
        Item item = itemObject.AddComponent<Item>();
        item.SetPricing(originalPrice, discount);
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

    private static Vector3 ExpectedOffCentrePosition(Transform viewer, Vector3 viewerOffset)
    {
        Vector3 forward = Vector3.ProjectOnPlane(viewer.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        return viewer.position + (right * viewerOffset.x) + (Vector3.up * viewerOffset.y) + (forward * viewerOffset.z);
    }

    private static T GetPrivateField<T>(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Expected field '{fieldName}' to exist.");
        return (T)field.GetValue(target);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Expected field '{fieldName}' to exist.");
        field.SetValue(target, value);
    }

    private static void InvokePrivateMethod(object target, string methodName)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"Expected method '{methodName}' to exist.");
        method.Invoke(target, null);
    }
}
