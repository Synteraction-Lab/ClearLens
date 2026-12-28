using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DarkPattern.Localization;
using DarkPattern.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DarkPattern.Cart
{
    internal static class CartMoney
    {
        public static float Round(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0f;
            }

            decimal rounded = Math.Round((decimal)Mathf.Max(0f, value), 2, MidpointRounding.AwayFromZero);
            return (float)rounded;
        }

        public static string Format(float value)
        {
            return Round(value).ToString("0.00", CultureInfo.InvariantCulture);
        }
    }

    public interface ICartPromotionProvider
    {
        IEnumerable<CartPromotionRule> GetCartPromotionRules();
    }

    public enum CartPromotionKind
    {
        None,
        BuyOneGetSecondPercentOff,
        BundleTotalPrice,
        BuyTwoGetThirdPercentOff
    }

    [Serializable]
    public sealed class CartPromotionRule
    {
        [SerializeField] private CartPromotionKind kind = CartPromotionKind.None;
        [SerializeField] private Item sourceItem;
        [SerializeField] private string productId = string.Empty;
        [SerializeField] private string promotionId = string.Empty;
        [SerializeField] private string description = string.Empty;
        [SerializeField] private float secondItemDiscountRate = 0f;
        [SerializeField] private int bundleQuantity = 1;
        [SerializeField] private float bundleTotalPrice = 0f;

        public CartPromotionRule()
        {
        }

        private CartPromotionRule(
            CartPromotionKind kind,
            Item sourceItem,
            string productId,
            string promotionId,
            string description,
            float secondItemDiscountRate,
            int bundleQuantity,
            float bundleTotalPrice)
        {
            this.kind = kind;
            this.sourceItem = sourceItem;
            this.productId = NormalizeText(productId);
            this.promotionId = NormalizeText(promotionId);
            this.description = NormalizeText(description);
            this.secondItemDiscountRate = Mathf.Clamp01(secondItemDiscountRate);
            this.bundleQuantity = Mathf.Max(1, bundleQuantity);
            this.bundleTotalPrice = CartMoney.Round(bundleTotalPrice);
        }

        public CartPromotionKind Kind => kind;
        public Item SourceItem => sourceItem;
        public string ProductId => productId ?? string.Empty;
        public string PromotionId => promotionId ?? string.Empty;
        public string Description => description ?? string.Empty;
        // The discounted item is the second or the third, depending on the kind. The field keeps its original name so saved data loads.
        public float LastItemDiscountRate => Mathf.Clamp01(secondItemDiscountRate);
        public int BundleQuantity => Mathf.Max(1, bundleQuantity);
        public float BundleTotalPrice => CartMoney.Round(bundleTotalPrice);
        public bool IsActive => kind != CartPromotionKind.None;

        public static CartPromotionRule None()
        {
            return new CartPromotionRule();
        }

        public static CartPromotionRule BuyOneGetSecondPercentOff(
            Item sourceItem,
            string promotionId,
            string description,
            float secondItemDiscountRate = 0.5f)
        {
            return new CartPromotionRule(
                CartPromotionKind.BuyOneGetSecondPercentOff,
                sourceItem,
                sourceItem != null ? sourceItem.ProductId : string.Empty,
                promotionId,
                description,
                secondItemDiscountRate,
                1,
                0f);
        }

        public static CartPromotionRule BuyTwoGetThirdPercentOff(
            Item sourceItem,
            string promotionId,
            string description,
            float thirdItemDiscountRate = 0.5f)
        {
            return new CartPromotionRule(
                CartPromotionKind.BuyTwoGetThirdPercentOff,
                sourceItem,
                sourceItem != null ? sourceItem.ProductId : string.Empty,
                promotionId,
                description,
                thirdItemDiscountRate,
                1,
                0f);
        }

        public static CartPromotionRule ForBundleTotalPrice(
            Item sourceItem,
            string promotionId,
            string description,
            int bundleQuantity,
            float bundleTotalPrice)
        {
            return new CartPromotionRule(
                CartPromotionKind.BundleTotalPrice,
                sourceItem,
                sourceItem != null ? sourceItem.ProductId : string.Empty,
                promotionId,
                description,
                0f,
                bundleQuantity,
                bundleTotalPrice);
        }

        public static CartPromotionRule CopyOrNone(CartPromotionRule rule)
        {
            if (rule == null || !rule.IsActive)
            {
                return None();
            }

            return new CartPromotionRule(
                rule.kind,
                rule.sourceItem,
                rule.productId,
                rule.promotionId,
                rule.description,
                rule.secondItemDiscountRate,
                rule.bundleQuantity,
                rule.bundleTotalPrice);
        }

        public bool AppliesTo(Item item)
        {
            if (item == null)
            {
                return false;
            }

            if (sourceItem == item)
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(ProductId) &&
                   string.Equals(ProductId, item.ProductId, StringComparison.OrdinalIgnoreCase);
        }

        public float CalculateLineTotal(int quantity, float unitPrice)
        {
            int safeQuantity = Mathf.Max(0, quantity);
            float safeUnitPrice = Mathf.Max(0f, unitPrice);

            if (safeQuantity == 0 || safeUnitPrice <= 0f)
            {
                return 0f;
            }

            switch (kind)
            {
                case CartPromotionKind.BuyOneGetSecondPercentOff:
                case CartPromotionKind.BuyTwoGetThirdPercentOff:
                    int offerQuantity = kind == CartPromotionKind.BuyTwoGetThirdPercentOff ? 3 : 2;
                    int completeOffers = safeQuantity / offerQuantity;
                    int fullPriceUnits = safeQuantity % offerQuantity;
                    float discountedUnitPrice = safeUnitPrice * (1f - LastItemDiscountRate);
                    float offerTotal = CartMoney.Round(((offerQuantity - 1) * safeUnitPrice) + discountedUnitPrice);
                    return CartMoney.Round((completeOffers * offerTotal) + (fullPriceUnits * safeUnitPrice));
                case CartPromotionKind.BundleTotalPrice:
                    int completeBundles = safeQuantity / BundleQuantity;
                    int remainingUnits = safeQuantity % BundleQuantity;
                    return CartMoney.Round((completeBundles * BundleTotalPrice) + (remainingUnits * safeUnitPrice));
                default:
                    return CartMoney.Round(safeQuantity * safeUnitPrice);
            }
        }

        private static string NormalizeText(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }
    }

    [Serializable]
    public sealed class CartCatalogEntry
    {
        [SerializeField] private Item sourceItem;
        [SerializeField] private string productId;
        [SerializeField] private string displayName;
        [SerializeField] private string canonicalDisplayName;
        [SerializeField] private float unitPrice;
        [SerializeField] private float originalUnitPrice;
        [SerializeField] private CartPromotionRule promotionRule;

        public CartCatalogEntry(Item sourceItem, string productId, string displayName, float unitPrice, float originalUnitPrice)
            : this(sourceItem, productId, displayName, displayName, unitPrice, originalUnitPrice)
        {
        }

        public CartCatalogEntry(Item sourceItem, string productId, string displayName, string canonicalDisplayName, float unitPrice, float originalUnitPrice)
            : this(sourceItem, productId, displayName, canonicalDisplayName, unitPrice, originalUnitPrice, null)
        {
        }

        public CartCatalogEntry(Item sourceItem, string productId, string displayName, float unitPrice, float originalUnitPrice, CartPromotionRule promotionRule)
            : this(sourceItem, productId, displayName, displayName, unitPrice, originalUnitPrice, promotionRule)
        {
        }

        public CartCatalogEntry(
            Item sourceItem,
            string productId,
            string displayName,
            string canonicalDisplayName,
            float unitPrice,
            float originalUnitPrice,
            CartPromotionRule promotionRule)
        {
            this.sourceItem = sourceItem;
            this.productId = NormalizeText(productId);
            this.displayName = string.IsNullOrWhiteSpace(displayName) ? "Item" : displayName.Trim();
            this.canonicalDisplayName = string.IsNullOrWhiteSpace(canonicalDisplayName) ? this.displayName : canonicalDisplayName.Trim();
            this.unitPrice = CartMoney.Round(unitPrice);
            this.originalUnitPrice = CartMoney.Round(originalUnitPrice);
            this.promotionRule = CartPromotionRule.CopyOrNone(promotionRule);
        }

        public Item SourceItem => sourceItem;
        public string ProductId => productId ?? string.Empty;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName)
            ? DarkPatternLocalizationService.GetSystemString(DarkPatternLocalizationKeys.System.ItemFallback, "Item")
            : displayName;
        public string CanonicalDisplayName => string.IsNullOrWhiteSpace(canonicalDisplayName)
            ? string.IsNullOrWhiteSpace(displayName) ? "Item" : displayName
            : canonicalDisplayName;
        public float UnitPrice => unitPrice;
        public float OriginalUnitPrice => originalUnitPrice;
        public CartPromotionRule PromotionRule => CartPromotionRule.CopyOrNone(promotionRule);
        public bool HasPromotionRule => promotionRule != null && promotionRule.IsActive;
        public bool HasProductId => !string.IsNullOrWhiteSpace(ProductId);

        public float CalculateLineTotal(int quantity)
        {
            return PromotionRule.CalculateLineTotal(quantity, UnitPrice);
        }

        private static string NormalizeText(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }
    }

    [Serializable]
    public sealed class CartLineSnapshot
    {
        [SerializeField] private Item sourceItem;
        [SerializeField] private string productId;
        [SerializeField] private string displayName;
        [SerializeField] private string canonicalDisplayName;
        [SerializeField] private int quantity;
        [SerializeField] private float unitPrice;
        [SerializeField] private float originalUnitPrice;
        [SerializeField] private CartPromotionRule promotionRule;

        public CartLineSnapshot(CartCatalogEntry entry, int quantity)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            sourceItem = entry.SourceItem;
            productId = string.IsNullOrWhiteSpace(entry.ProductId) ? string.Empty : entry.ProductId.Trim();
            displayName = string.IsNullOrWhiteSpace(entry.DisplayName) ? "Item" : entry.DisplayName.Trim();
            canonicalDisplayName = string.IsNullOrWhiteSpace(entry.CanonicalDisplayName) ? displayName : entry.CanonicalDisplayName.Trim();
            this.quantity = Mathf.Max(0, quantity);
            unitPrice = CartMoney.Round(entry.UnitPrice);
            originalUnitPrice = CartMoney.Round(entry.OriginalUnitPrice);
            promotionRule = CartPromotionRule.CopyOrNone(entry.PromotionRule);
        }

        public CartLineSnapshot(Item sourceItem, string productId, string displayName, int quantity, float unitPrice, float originalUnitPrice)
            : this(sourceItem, productId, displayName, displayName, quantity, unitPrice, originalUnitPrice)
        {
        }

        public CartLineSnapshot(Item sourceItem, string productId, string displayName, string canonicalDisplayName, int quantity, float unitPrice, float originalUnitPrice)
            : this(sourceItem, productId, displayName, canonicalDisplayName, quantity, unitPrice, originalUnitPrice, null)
        {
        }

        public CartLineSnapshot(
            Item sourceItem,
            string productId,
            string displayName,
            string canonicalDisplayName,
            int quantity,
            float unitPrice,
            float originalUnitPrice,
            CartPromotionRule promotionRule)
        {
            this.sourceItem = sourceItem;
            this.productId = string.IsNullOrWhiteSpace(productId) ? string.Empty : productId.Trim();
            this.displayName = string.IsNullOrWhiteSpace(displayName) ? "Item" : displayName.Trim();
            this.canonicalDisplayName = string.IsNullOrWhiteSpace(canonicalDisplayName) ? this.displayName : canonicalDisplayName.Trim();
            this.quantity = Mathf.Max(0, quantity);
            this.unitPrice = CartMoney.Round(unitPrice);
            this.originalUnitPrice = CartMoney.Round(originalUnitPrice);
            this.promotionRule = CartPromotionRule.CopyOrNone(promotionRule);
        }

        public Item SourceItem => sourceItem;
        public string ProductId => productId ?? string.Empty;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName)
            ? DarkPatternLocalizationService.GetSystemString(DarkPatternLocalizationKeys.System.ItemFallback, "Item")
            : displayName;
        public string CanonicalDisplayName => string.IsNullOrWhiteSpace(canonicalDisplayName)
            ? string.IsNullOrWhiteSpace(displayName) ? "Item" : displayName
            : canonicalDisplayName;
        public int Quantity => quantity;
        public float UnitPrice => unitPrice;
        public float OriginalUnitPrice => originalUnitPrice;
        public CartPromotionRule PromotionRule => CartPromotionRule.CopyOrNone(promotionRule);
        public bool HasPromotionRule => promotionRule != null && promotionRule.IsActive;
        public float LineTotal => PromotionRule.CalculateLineTotal(quantity, unitPrice);
        public bool HasProductId => !string.IsNullOrWhiteSpace(ProductId);

        public void SetQuantity(int value)
        {
            quantity = Mathf.Max(0, value);
        }

        public void BindSourceItem(Item item)
        {
            sourceItem = item;
        }

        public void BindCatalogEntry(CartCatalogEntry entry, bool updateDisplaySnapshot = false)
        {
            if (entry == null)
            {
                return;
            }

            sourceItem = entry.SourceItem;
            promotionRule = CartPromotionRule.CopyOrNone(entry.PromotionRule);
            if (!updateDisplaySnapshot)
            {
                return;
            }

            displayName = string.IsNullOrWhiteSpace(entry.DisplayName) ? DisplayName : entry.DisplayName.Trim();
            canonicalDisplayName = string.IsNullOrWhiteSpace(entry.CanonicalDisplayName)
                ? CanonicalDisplayName
                : entry.CanonicalDisplayName.Trim();
        }
    }

    [Serializable]
    public sealed class CartExportLine
    {
        public string productId = string.Empty;
        public string displayName = string.Empty;
        public string localizedDisplayName = string.Empty;
        public string canonicalDisplayName = string.Empty;
        public int quantity;
        public float unitPrice;
        public float originalUnitPrice;
        public float lineTotal;
    }

    [Serializable]
    public sealed class CartExportSnapshot
    {
        public string participantId = string.Empty;
        public string sceneName = string.Empty;
        public string capturedAtUtc = string.Empty;
        public string localeCode = string.Empty;
        public float total;
        public int totalQuantity;
        public List<CartExportLine> items = new List<CartExportLine>();
    }

    [Serializable]
    public sealed class CartSessionSnapshotLine
    {
        public string productId = string.Empty;
        public string displayName = string.Empty;
        public string canonicalDisplayName = string.Empty;
        public int quantity;
        public float unitPrice;
        public float originalUnitPrice;
        public float lineTotal;
    }

    [Serializable]
    public sealed class CartSessionSnapshot
    {
        public string autosaveId = string.Empty;
        public string participantId = string.Empty;
        public string sceneName = string.Empty;
        public string savedAtUtc = string.Empty;
        public string localeCode = string.Empty;
        public float total;
        public List<CartSessionSnapshotLine> items = new List<CartSessionSnapshotLine>();
    }

    public sealed class CartAutosaveSummary
    {
        public CartAutosaveSummary(string autosaveId, string participantId, string sceneName, string savedAtUtc, int itemCount, float total)
        {
            AutosaveId = string.IsNullOrWhiteSpace(autosaveId) ? string.Empty : autosaveId.Trim();
            ParticipantId = string.IsNullOrWhiteSpace(participantId) ? string.Empty : participantId.Trim();
            SceneName = string.IsNullOrWhiteSpace(sceneName) ? string.Empty : sceneName.Trim();
            SavedAtUtc = string.IsNullOrWhiteSpace(savedAtUtc) ? string.Empty : savedAtUtc.Trim();
            ItemCount = Mathf.Max(0, itemCount);
            Total = CartMoney.Round(total);
        }

        public string AutosaveId { get; }
        public string ParticipantId { get; }
        public string SceneName { get; }
        public string SavedAtUtc { get; }
        public int ItemCount { get; }
        public float Total { get; }
    }

    public enum CartSessionChangeReason
    {
        Unknown,
        CatalogRefreshed,
        ParticipantChanged,
        QuantityIncreased,
        QuantityChanged,
        QuantityRemoved,
        CartCleared,
        SessionRestored
    }

    public sealed class CartExportValidationResult
    {
        private readonly List<string> _errors = new List<string>();

        public IReadOnlyList<string> Errors => _errors;
        public bool IsValid => _errors.Count == 0;

        public void AddError(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            _errors.Add(message.Trim());
        }
    }

    public static class CartJsonUtility
    {
        public static string ToJson<T>(T payload, bool prettyPrint = true)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            return JsonUtility.ToJson(payload, prettyPrint);
        }

        public static string ToJson(CartExportSnapshot snapshot, bool prettyPrint = true)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            return CartExportJsonWriter.ToJson(snapshot, prettyPrint);
        }

        public static T FromJson<T>(string json) where T : new()
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new T();
            }

            return JsonUtility.FromJson<T>(json) ?? new T();
        }

        public static CartExportSnapshot FromJson(string json)
        {
            return FromJson<CartExportSnapshot>(json);
        }
    }

    internal static class CartExportJsonWriter
    {
        public static string ToJson(CartExportSnapshot snapshot, bool prettyPrint)
        {
            var builder = new StringBuilder();
            string newline = prettyPrint ? "\n" : string.Empty;

            builder.Append('{');
            builder.Append(newline);
            AppendStringProperty(builder, "participantId", snapshot.participantId, 1, prettyPrint, comma: true);
            AppendStringProperty(builder, "sceneName", snapshot.sceneName, 1, prettyPrint, comma: true);
            AppendStringProperty(builder, "capturedAtUtc", snapshot.capturedAtUtc, 1, prettyPrint, comma: true);
            AppendStringProperty(builder, "localeCode", snapshot.localeCode, 1, prettyPrint, comma: true);
            AppendMoneyProperty(builder, "total", snapshot.total, 1, prettyPrint, comma: true);
            AppendIntProperty(builder, "totalQuantity", snapshot.totalQuantity, 1, prettyPrint, comma: true);
            AppendItems(builder, snapshot.items, prettyPrint);
            builder.Append(newline);
            builder.Append('}');

            return builder.ToString();
        }

        private static void AppendItems(StringBuilder builder, List<CartExportLine> items, bool prettyPrint)
        {
            string newline = prettyPrint ? "\n" : string.Empty;
            AppendIndent(builder, 1, prettyPrint);
            AppendEscapedString(builder, "items");
            AppendNameSeparator(builder, prettyPrint);
            builder.Append('[');

            if (items != null && items.Count > 0)
            {
                builder.Append(newline);
                for (int i = 0; i < items.Count; i++)
                {
                    AppendItem(builder, items[i], 2, prettyPrint);
                    if (i < items.Count - 1)
                    {
                        builder.Append(',');
                    }

                    builder.Append(newline);
                }

                AppendIndent(builder, 1, prettyPrint);
            }

            builder.Append(']');
        }

        private static void AppendItem(StringBuilder builder, CartExportLine item, int indent, bool prettyPrint)
        {
            string newline = prettyPrint ? "\n" : string.Empty;
            AppendIndent(builder, indent, prettyPrint);
            builder.Append('{');
            builder.Append(newline);
            AppendStringProperty(builder, "productId", item?.productId, indent + 1, prettyPrint, comma: true);
            AppendStringProperty(builder, "displayName", item?.displayName, indent + 1, prettyPrint, comma: true);
            AppendStringProperty(builder, "localizedDisplayName", item?.localizedDisplayName, indent + 1, prettyPrint, comma: true);
            AppendStringProperty(builder, "canonicalDisplayName", item?.canonicalDisplayName, indent + 1, prettyPrint, comma: true);
            AppendIntProperty(builder, "quantity", item?.quantity ?? 0, indent + 1, prettyPrint, comma: true);
            AppendMoneyProperty(builder, "unitPrice", item?.unitPrice ?? 0f, indent + 1, prettyPrint, comma: true);
            AppendMoneyProperty(builder, "originalUnitPrice", item?.originalUnitPrice ?? 0f, indent + 1, prettyPrint, comma: true);
            AppendMoneyProperty(builder, "lineTotal", item?.lineTotal ?? 0f, indent + 1, prettyPrint, comma: false);
            builder.Append(newline);
            AppendIndent(builder, indent, prettyPrint);
            builder.Append('}');
        }

        private static void AppendStringProperty(StringBuilder builder, string name, string value, int indent, bool prettyPrint, bool comma)
        {
            AppendPropertyName(builder, name, indent, prettyPrint);
            AppendEscapedString(builder, value ?? string.Empty);
            AppendPropertyEnd(builder, prettyPrint, comma);
        }

        private static void AppendIntProperty(StringBuilder builder, string name, int value, int indent, bool prettyPrint, bool comma)
        {
            AppendPropertyName(builder, name, indent, prettyPrint);
            builder.Append(Mathf.Max(0, value).ToString(CultureInfo.InvariantCulture));
            AppendPropertyEnd(builder, prettyPrint, comma);
        }

        private static void AppendMoneyProperty(StringBuilder builder, string name, float value, int indent, bool prettyPrint, bool comma)
        {
            AppendPropertyName(builder, name, indent, prettyPrint);
            builder.Append(CartMoney.Format(value));
            AppendPropertyEnd(builder, prettyPrint, comma);
        }

        private static void AppendPropertyName(StringBuilder builder, string name, int indent, bool prettyPrint)
        {
            AppendIndent(builder, indent, prettyPrint);
            AppendEscapedString(builder, name);
            AppendNameSeparator(builder, prettyPrint);
        }

        private static void AppendNameSeparator(StringBuilder builder, bool prettyPrint)
        {
            builder.Append(prettyPrint ? ": " : ":");
        }

        private static void AppendPropertyEnd(StringBuilder builder, bool prettyPrint, bool comma)
        {
            if (comma)
            {
                builder.Append(',');
            }

            if (prettyPrint)
            {
                builder.Append('\n');
            }
        }

        private static void AppendIndent(StringBuilder builder, int indent, bool prettyPrint)
        {
            if (!prettyPrint)
            {
                return;
            }

            builder.Append(' ', Mathf.Max(0, indent) * 4);
        }

        private static void AppendEscapedString(StringBuilder builder, string value)
        {
            builder.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                foreach (char character in value)
                {
                    switch (character)
                    {
                        case '\\':
                            builder.Append("\\\\");
                            break;
                        case '"':
                            builder.Append("\\\"");
                            break;
                        case '\n':
                            builder.Append("\\n");
                            break;
                        case '\r':
                            builder.Append("\\r");
                            break;
                        case '\t':
                            builder.Append("\\t");
                            break;
                        default:
                            builder.Append(character);
                            break;
                    }
                }
            }

            builder.Append('"');
        }
    }

    public static class CartAutosaveStore
    {
        private const int MaxAutosavesPerScene = 10;
        private const string DirectoryName = "CartAutosaves";

        public static string RootDirectoryOverride { get; set; }

        private static string RootDirectoryPath =>
            string.IsNullOrWhiteSpace(RootDirectoryOverride)
                ? Path.Combine(Application.persistentDataPath, DirectoryName)
                : RootDirectoryOverride;

        public static void Save(CartSessionSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (string.IsNullOrWhiteSpace(snapshot.autosaveId))
            {
                throw new ArgumentException("Autosave snapshot must include an autosaveId.", nameof(snapshot));
            }

            EnsureRootDirectory();
            WriteAtomically(GetAutosavePath(snapshot.autosaveId), CartJsonUtility.ToJson(snapshot, prettyPrint: true));

            try
            {
                PruneSceneAutosaves(snapshot.sceneName);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // The autosave itself was written; failing to prune old files must not fail the save.
                Debug.LogWarning($"[CartAutosaveStore] Could not prune old autosaves: {exception.Message}");
            }
        }

        // Write to a temporary file first, then swap it in, so a crash mid-write never leaves a truncated autosave.
        private static void WriteAtomically(string path, string contents)
        {
            string temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, contents);
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
        }

        public static IReadOnlyList<CartAutosaveSummary> List(string sceneName)
        {
            if (!Directory.Exists(RootDirectoryPath))
            {
                return Array.Empty<CartAutosaveSummary>();
            }

            return Directory.GetFiles(RootDirectoryPath, "*.json", SearchOption.TopDirectoryOnly)
                .Select(LoadSummaryFromPath)
                .Where(summary => summary != null &&
                                  string.Equals(summary.SceneName, sceneName ?? string.Empty, StringComparison.Ordinal))
                .OrderByDescending(summary => ParseSavedAt(summary.SavedAtUtc))
                .ThenByDescending(summary => summary.AutosaveId, StringComparer.Ordinal)
                .ToArray();
        }

        public static CartSessionSnapshot Load(string autosaveId)
        {
            if (string.IsNullOrWhiteSpace(autosaveId))
            {
                return null;
            }

            string autosavePath = GetAutosavePath(autosaveId);
            if (!File.Exists(autosavePath))
            {
                return null;
            }

            CartSessionSnapshot snapshot = TryReadSnapshot(autosavePath);
            if (snapshot == null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(snapshot.autosaveId))
            {
                snapshot.autosaveId = autosaveId.Trim();
            }

            return snapshot;
        }

        public static void Delete(string autosaveId)
        {
            if (string.IsNullOrWhiteSpace(autosaveId))
            {
                return;
            }

            string autosavePath = GetAutosavePath(autosaveId);
            if (File.Exists(autosavePath))
            {
                File.Delete(autosavePath);
            }
        }

        private static CartAutosaveSummary LoadSummaryFromPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            CartSessionSnapshot snapshot = TryReadSnapshot(path);
            if (snapshot == null)
            {
                return null;
            }

            string autosaveId = !string.IsNullOrWhiteSpace(snapshot.autosaveId)
                ? snapshot.autosaveId
                : Path.GetFileNameWithoutExtension(path);

            if (string.IsNullOrWhiteSpace(autosaveId))
            {
                return null;
            }

            int itemCount = snapshot.items?.Count(line => line != null && line.quantity > 0) ?? 0;
            return new CartAutosaveSummary(
                autosaveId,
                snapshot.participantId,
                snapshot.sceneName,
                snapshot.savedAtUtc,
                itemCount,
                snapshot.total);
        }

        // Returns null for files that cannot be read or parsed (e.g. truncated by a crash), so one bad file
        // never hides the other autosaves or breaks saving.
        private static CartSessionSnapshot TryReadSnapshot(string path)
        {
            try
            {
                return CartJsonUtility.FromJson<CartSessionSnapshot>(File.ReadAllText(path));
            }
            catch (Exception exception) when (exception is ArgumentException || exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[CartAutosaveStore] Skipping unreadable autosave '{Path.GetFileName(path)}': {exception.Message}");
                return null;
            }
        }

        private static void PruneSceneAutosaves(string sceneName)
        {
            IReadOnlyList<CartAutosaveSummary> autosaves = List(sceneName);
            for (int i = MaxAutosavesPerScene; i < autosaves.Count; i++)
            {
                Delete(autosaves[i].AutosaveId);
            }
        }

        private static void EnsureRootDirectory()
        {
            Directory.CreateDirectory(RootDirectoryPath);
        }

        private static string GetAutosavePath(string autosaveId)
        {
            string sanitizedId = SanitizeAutosaveId(autosaveId);
            return Path.Combine(RootDirectoryPath, $"{sanitizedId}.json");
        }

        private static string SanitizeAutosaveId(string autosaveId)
        {
            if (string.IsNullOrWhiteSpace(autosaveId))
            {
                return Guid.NewGuid().ToString("N");
            }

            char[] invalidCharacters = Path.GetInvalidFileNameChars();
            char[] characters = autosaveId.Trim().ToCharArray();
            for (int i = 0; i < characters.Length; i++)
            {
                if (invalidCharacters.Contains(characters[i]) || char.IsWhiteSpace(characters[i]))
                {
                    characters[i] = '-';
                }
            }

            string sanitized = new string(characters).Trim('-');
            return string.IsNullOrWhiteSpace(sanitized) ? Guid.NewGuid().ToString("N") : sanitized;
        }

        private static DateTime ParseSavedAt(string savedAtUtc)
        {
            return DateTime.TryParse(savedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed)
                ? parsed
                : DateTime.MinValue;
        }
    }

    public static class CartCatalogBuilder
    {
        public static List<CartCatalogEntry> BuildFromVisibleScenePriceTags()
        {
            IReadOnlyList<PriceTag.ResolvedVisiblePriceTag> visibleTags = PriceTag.RefreshAllVisibleTagsAndGetResolvedBoundTags();
            var entriesByItem = new Dictionary<Item, CartCatalogEntry>();
            var promotionRulesByItem = BuildPromotionRulesByItem();

            foreach (PriceTag.ResolvedVisiblePriceTag resolvedTag in visibleTags)
            {
                PriceTag priceTag = resolvedTag.PriceTag;
                Item item = resolvedTag.BoundItem;
                if (priceTag == null || item == null || entriesByItem.ContainsKey(item))
                {
                    continue;
                }

                entriesByItem[item] = new CartCatalogEntry(
                    item,
                    item.ProductId,
                    ResolveDisplayName(item, priceTag, resolvedTag.DisplayName),
                    ResolveCanonicalDisplayName(item, priceTag),
                    // Billing stays anchored to the item's pricing, not any cosmetic price-tag override.
                    item.DiscountedPrice,
                    item.OriginalPrice,
                    promotionRulesByItem.TryGetValue(item, out CartPromotionRule promotionRule) ? promotionRule : null);
            }

            return entriesByItem.Values
                .OrderBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.SourceItem != null ? GetHierarchyPath(entry.SourceItem.transform) : string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static Dictionary<Item, CartPromotionRule> BuildPromotionRulesByItem()
        {
            var rulesByItem = new Dictionary<Item, CartPromotionRule>();
            MonoBehaviour[] behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(IsActivePromotionProviderBehaviour)
                .OrderBy(behaviour => GetHierarchyPath(behaviour.transform), StringComparer.OrdinalIgnoreCase)
                .ThenBy(behaviour => behaviour.GetInstanceID())
                .ToArray();

            foreach (MonoBehaviour behaviour in behaviours)
            {
                if (behaviour is not ICartPromotionProvider provider)
                {
                    continue;
                }

                IEnumerable<CartPromotionRule> rules = provider.GetCartPromotionRules();
                if (rules == null)
                {
                    continue;
                }

                foreach (CartPromotionRule rule in rules)
                {
                    if (rule == null || !rule.IsActive || rule.SourceItem == null || rulesByItem.ContainsKey(rule.SourceItem))
                    {
                        continue;
                    }

                    rulesByItem[rule.SourceItem] = CartPromotionRule.CopyOrNone(rule);
                }
            }

            return rulesByItem;
        }

        private static bool IsActivePromotionProviderBehaviour(MonoBehaviour behaviour)
        {
            return behaviour != null &&
                   behaviour is ICartPromotionProvider &&
                   behaviour.enabled &&
                   behaviour.gameObject.activeInHierarchy &&
                   behaviour.gameObject.scene.IsValid();
        }

        private static string ResolveDisplayName(Item item, PriceTag priceTag, string resolvedDisplayName)
        {
            if (!string.IsNullOrWhiteSpace(resolvedDisplayName))
            {
                return resolvedDisplayName.Trim();
            }

            if (priceTag != null)
            {
                string visibleDisplayName = priceTag.GetVisibleDisplayName();
                if (!string.IsNullOrWhiteSpace(visibleDisplayName))
                {
                    return visibleDisplayName.Trim();
                }
            }

            if (item != null)
            {
                string canonicalName = item.GetCanonicalPriceTagBaseName();
                if (!string.IsNullOrWhiteSpace(canonicalName))
                {
                    return canonicalName.Trim();
                }
            }

            return "Item";
        }

        private static string ResolveCanonicalDisplayName(Item item, PriceTag priceTag)
        {
            if (item != null)
            {
                string canonicalName = item.GetCanonicalPriceTagBaseName();
                if (!string.IsNullOrWhiteSpace(canonicalName))
                {
                    return canonicalName.Trim();
                }
            }

            if (priceTag != null)
            {
                string visibleDisplayName = priceTag.GetVisibleDisplayName();
                if (!string.IsNullOrWhiteSpace(visibleDisplayName))
                {
                    return visibleDisplayName.Trim();
                }
            }

            return "Item";
        }

        private static string GetHierarchyPath(Transform current)
        {
            string path = current.name;
            while (current.parent != null)
            {
                current = current.parent;
                path = $"{current.name}/{path}";
            }

            return $"{current.gameObject.scene.path}/{path}";
        }
    }

    [DefaultExecutionOrder(-4000)]
    public class CartSessionService : MonoBehaviour
    {
        private const float AutosaveDebounceSeconds = 0.75f;
        private const float AutosaveRetrySeconds = 5f;
        private const string RuntimeObjectName = "[Cart Session]";
        private static readonly Regex StableSuffixRegex = new Regex(@"#\s*(\d+)\b", RegexOptions.Compiled);

        private static CartSessionService _instance;

        [SerializeField] private string participantId = string.Empty;
        [SerializeField] private List<CartCatalogEntry> catalogEntries = new List<CartCatalogEntry>();
        [SerializeField] private List<CartLineSnapshot> cartLines = new List<CartLineSnapshot>();
        [SerializeField] private string currentAutosaveId = string.Empty;
        [SerializeField] private float total;

        private bool _autosaveDirty;
        private float _autosaveDueTime = float.PositiveInfinity;

        public static CartSessionService Instance => _instance;

        public event Action Changed;
        public event Action<CartSessionChangeReason> ChangedWithReason;

        public string ParticipantId => string.IsNullOrWhiteSpace(participantId) ? string.Empty : participantId.Trim();
        public IReadOnlyList<CartCatalogEntry> CatalogEntries => catalogEntries;
        public IReadOnlyList<CartLineSnapshot> CartLines => cartLines;
        public string CurrentAutosaveId => string.IsNullOrWhiteSpace(currentAutosaveId) ? string.Empty : currentAutosaveId.Trim();
        public float Total => total;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            GetOrCreateRuntimeInstance();
        }

        public static CartSessionService GetOrCreateRuntimeInstance()
        {
            if (_instance != null)
            {
                return _instance;
            }

            CartSessionService existingInstance = UnityEngine.Object.FindObjectsByType<CartSessionService>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            if (existingInstance != null)
            {
                _instance = existingInstance;
                return existingInstance;
            }

            if (!Application.isPlaying)
            {
                return null;
            }

            GameObject runtimeObject = new GameObject(RuntimeObjectName);
            DontDestroyOnLoad(runtimeObject);
            _instance = runtimeObject.AddComponent<CartSessionService>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
            DarkPatternLocalizationService.LocaleChanged += HandleLocaleChanged;
            RefreshCatalog();
        }

        private void OnDestroy()
        {
            if (_instance != this)
            {
                return;
            }

            SceneManager.sceneLoaded -= HandleSceneLoaded;
            DarkPatternLocalizationService.LocaleChanged -= HandleLocaleChanged;
            _instance = null;
        }

        private void Update()
        {
            if (!_autosaveDirty || Time.unscaledTime < _autosaveDueTime)
            {
                return;
            }

            FlushAutosave();
        }

        public void RefreshCatalog()
        {
            catalogEntries = CartCatalogBuilder.BuildFromVisibleScenePriceTags();
            RebindCartLinesToCatalog();
            RecalculateTotal();
            NotifyChanged(CartSessionChangeReason.CatalogRefreshed);
        }

        public void SetParticipantId(string value)
        {
            string normalizedValue = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
            if (string.Equals(participantId, normalizedValue, StringComparison.Ordinal))
            {
                return;
            }

            participantId = normalizedValue;
            NotifyChanged(CartSessionChangeReason.ParticipantChanged);
        }

        public int GetQuantity(Item sourceItem)
        {
            CartLineSnapshot line = cartLines.FirstOrDefault(currentLine => currentLine != null && currentLine.SourceItem == sourceItem);
            return line?.Quantity ?? 0;
        }

        public int GetQuantity(CartCatalogEntry entry)
        {
            if (entry == null)
            {
                return 0;
            }

            int index = FindMatchingLineIndex(entry.SourceItem, entry.ProductId);
            return index >= 0 ? cartLines[index].Quantity : 0;
        }

        public void AdjustQuantity(CartCatalogEntry entry, int delta)
        {
            if (entry == null)
            {
                return;
            }

            SetQuantity(entry, GetQuantity(entry) + delta);
        }

        public void SetQuantity(CartCatalogEntry entry, int quantity)
        {
            if (entry == null || entry.SourceItem == null)
            {
                return;
            }

            quantity = Mathf.Max(0, quantity);
            int existingIndex = FindMatchingLineIndex(entry.SourceItem, entry.ProductId);
            int previousQuantity = existingIndex >= 0 ? cartLines[existingIndex].Quantity : 0;

            if (quantity == 0)
            {
                if (existingIndex < 0)
                {
                    return;
                }

                cartLines.RemoveAt(existingIndex);
                RecalculateTotal();
                NotifyChanged(CartSessionChangeReason.QuantityRemoved);
                return;
            }

            if (existingIndex >= 0)
            {
                cartLines[existingIndex].BindCatalogEntry(entry);
                cartLines[existingIndex].SetQuantity(quantity);
            }
            else
            {
                cartLines.Add(new CartLineSnapshot(entry, quantity));
            }

            RecalculateTotal();
            NotifyChanged(quantity > previousQuantity
                ? CartSessionChangeReason.QuantityIncreased
                : CartSessionChangeReason.QuantityChanged);
        }

        public void ClearCart()
        {
            if (cartLines.Count == 0)
            {
                return;
            }

            cartLines.Clear();
            RecalculateTotal();
            NotifyChanged(CartSessionChangeReason.CartCleared);
        }

        public void RemoveLine(Item sourceItem)
        {
            if (sourceItem == null)
            {
                return;
            }

            int existingIndex = cartLines.FindIndex(line => line != null && line.SourceItem == sourceItem);
            if (existingIndex < 0)
            {
                return;
            }

            cartLines.RemoveAt(existingIndex);
            RecalculateTotal();
            NotifyChanged(CartSessionChangeReason.QuantityRemoved);
        }

        public void RemoveLine(CartLineSnapshot line)
        {
            if (line == null)
            {
                return;
            }

            int existingIndex = cartLines.FindIndex(currentLine => currentLine == line);
            if (existingIndex < 0 && !string.IsNullOrWhiteSpace(line.ProductId))
            {
                existingIndex = FindMatchingLineIndex(line.SourceItem, line.ProductId);
            }

            if (existingIndex < 0)
            {
                return;
            }

            cartLines.RemoveAt(existingIndex);
            RecalculateTotal();
            NotifyChanged(CartSessionChangeReason.QuantityRemoved);
        }

        public CartExportValidationResult ValidateForExport()
        {
            var validationResult = new CartExportValidationResult();

            if (string.IsNullOrWhiteSpace(ParticipantId))
            {
                validationResult.AddError("Participant ID is required before export.");
            }

            foreach (CartLineSnapshot line in cartLines.Where(line => line != null && line.Quantity > 0))
            {
                if (!line.HasProductId)
                {
                    validationResult.AddError($"'{line.DisplayName}' is missing a product ID.");
                }
            }

            return validationResult;
        }

        public CartExportSnapshot CreateExportSnapshot()
        {
            List<CartLineSnapshot> exportedLines = cartLines
                .Where(line => line != null && line.Quantity > 0)
                .ToList();

            return new CartExportSnapshot
            {
                participantId = ParticipantId,
                sceneName = SceneManager.GetActiveScene().name,
                capturedAtUtc = DateTime.UtcNow.ToString("O"),
                localeCode = DarkPatternLocalizationService.SelectedLocaleCode,
                total = CartMoney.Round(total),
                totalQuantity = exportedLines.Sum(line => line.Quantity),
                items = exportedLines
                    .Select(line => new CartExportLine
                    {
                        productId = line.ProductId,
                        displayName = ResolveExportDisplayName(line),
                        localizedDisplayName = line.DisplayName,
                        canonicalDisplayName = line.CanonicalDisplayName,
                        quantity = line.Quantity,
                        unitPrice = CartMoney.Round(line.UnitPrice),
                        originalUnitPrice = CartMoney.Round(line.OriginalUnitPrice),
                        lineTotal = line.LineTotal
                    })
                    .ToList()
            };
        }

        private static string ResolveExportDisplayName(CartLineSnapshot line)
        {
            if (line == null)
            {
                return "Item";
            }

            string englishBaseName = ResolveExportEnglishBaseName(line);
            if (TryExtractStableSuffix(line.DisplayName, out int visibleSuffix) &&
                !TryExtractStableSuffix(englishBaseName, out _))
            {
                return $"{englishBaseName} #{visibleSuffix}";
            }

            return englishBaseName;
        }

        private static string ResolveExportEnglishBaseName(CartLineSnapshot line)
        {
            string fallback = !string.IsNullOrWhiteSpace(line.CanonicalDisplayName)
                ? line.CanonicalDisplayName.Trim()
                : !string.IsNullOrWhiteSpace(line.DisplayName)
                    ? line.DisplayName.Trim()
                    : "Item";

            if (line.SourceItem != null)
            {
                string itemFallback = line.SourceItem.GetCanonicalPriceTagBaseName();
                if (!string.IsNullOrWhiteSpace(itemFallback))
                {
                    fallback = itemFallback.Trim();
                }

                string itemName = DarkPatternLocalizationService.GetItemDisplayNameForLocale(
                    line.SourceItem,
                    fallback,
                    DarkPatternLocalizationService.DefaultLocaleCode);
                return string.IsNullOrWhiteSpace(itemName) ? fallback : itemName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(line.ProductId))
            {
                string key = $"item.{DarkPatternLocalizationService.NormalizeKeyToken(line.ProductId)}.name";
                string itemName = DarkPatternLocalizationService.GetStringForLocale(
                    DarkPatternLocalizationService.ItemsTableName,
                    key,
                    fallback,
                    DarkPatternLocalizationService.DefaultLocaleCode);
                return string.IsNullOrWhiteSpace(itemName) ? fallback : itemName.Trim();
            }

            return fallback;
        }

        private static bool TryExtractStableSuffix(string displayName, out int stableSuffix)
        {
            stableSuffix = 0;
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return false;
            }

            Match match = StableSuffixRegex.Match(displayName);
            return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out stableSuffix);
        }

        public string CreateExportJson(bool prettyPrint = true)
        {
            return CartJsonUtility.ToJson(CreateExportSnapshot(), prettyPrint);
        }

        public CartSessionSnapshot CreateSessionSnapshot()
        {
            return new CartSessionSnapshot
            {
                autosaveId = CurrentAutosaveId,
                participantId = ParticipantId,
                sceneName = SceneManager.GetActiveScene().name,
                savedAtUtc = DateTime.UtcNow.ToString("O"),
                localeCode = DarkPatternLocalizationService.SelectedLocaleCode,
                total = CartMoney.Round(total),
                items = cartLines
                    .Where(line => line != null && line.Quantity > 0)
                    .Select(line => new CartSessionSnapshotLine
                    {
                        productId = line.ProductId,
                        displayName = line.DisplayName,
                        canonicalDisplayName = line.CanonicalDisplayName,
                        quantity = line.Quantity,
                        unitPrice = CartMoney.Round(line.UnitPrice),
                        originalUnitPrice = CartMoney.Round(line.OriginalUnitPrice),
                        lineTotal = line.LineTotal
                    })
                    .ToList()
            };
        }

        public void RestoreSessionSnapshot(CartSessionSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            participantId = string.IsNullOrWhiteSpace(snapshot.participantId) ? string.Empty : snapshot.participantId.Trim();
            currentAutosaveId = string.IsNullOrWhiteSpace(snapshot.autosaveId) ? Guid.NewGuid().ToString("N") : snapshot.autosaveId.Trim();
            cartLines = BuildCartLinesFromSnapshot(snapshot);
            RecalculateTotal();
            NotifyChanged(CartSessionChangeReason.SessionRestored);
        }

        public void ClearCurrentAutosave()
        {
            if (!string.IsNullOrWhiteSpace(CurrentAutosaveId))
            {
                CartAutosaveStore.Delete(CurrentAutosaveId);
            }

            currentAutosaveId = string.Empty;
            _autosaveDirty = false;
            _autosaveDueTime = float.PositiveInfinity;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RefreshCatalog();
            CartDisplay.EnsureRuntimeDisplay();
        }

        private void HandleLocaleChanged()
        {
            RefreshCatalog();
        }

        private void RecalculateTotal()
        {
            total = CartMoney.Round(cartLines
                .Where(line => line != null && line.Quantity > 0)
                .Sum(line => line.LineTotal));
        }

        private void NotifyChanged(CartSessionChangeReason reason = CartSessionChangeReason.Unknown)
        {
            ScheduleAutosave();
            Changed?.Invoke();
            ChangedWithReason?.Invoke(reason);
        }

        private void RebindCartLinesToCatalog()
        {
            foreach (CartLineSnapshot line in cartLines.Where(line => line != null && line.Quantity > 0 && !string.IsNullOrWhiteSpace(line.ProductId)))
            {
                CartCatalogEntry matchingEntry = catalogEntries.FirstOrDefault(entry =>
                    entry != null &&
                    !string.IsNullOrWhiteSpace(entry.ProductId) &&
                    string.Equals(entry.ProductId, line.ProductId, StringComparison.OrdinalIgnoreCase));

                if (matchingEntry != null)
                {
                    line.BindCatalogEntry(matchingEntry, updateDisplaySnapshot: true);
                }
            }
        }

        private List<CartLineSnapshot> BuildCartLinesFromSnapshot(CartSessionSnapshot snapshot)
        {
            if (snapshot?.items == null)
            {
                return new List<CartLineSnapshot>();
            }

            var restoredLines = new List<CartLineSnapshot>();
            foreach (CartSessionSnapshotLine savedLine in snapshot.items.Where(line => line != null && line.quantity > 0))
            {
                CartCatalogEntry matchingEntry = catalogEntries.FirstOrDefault(entry =>
                    entry != null &&
                    !string.IsNullOrWhiteSpace(entry.ProductId) &&
                    string.Equals(entry.ProductId, savedLine.productId ?? string.Empty, StringComparison.OrdinalIgnoreCase));

                restoredLines.Add(new CartLineSnapshot(
                    matchingEntry?.SourceItem,
                    savedLine.productId,
                    savedLine.displayName,
                    string.IsNullOrWhiteSpace(savedLine.canonicalDisplayName) ? savedLine.displayName : savedLine.canonicalDisplayName,
                    savedLine.quantity,
                    savedLine.unitPrice,
                    savedLine.originalUnitPrice,
                    matchingEntry?.PromotionRule));
            }

            return restoredLines;
        }

        private int FindMatchingLineIndex(Item sourceItem, string productId)
        {
            return cartLines.FindIndex(line =>
                line != null &&
                (MatchesProductId(line.ProductId, productId) ||
                 (sourceItem != null && line.SourceItem == sourceItem)));
        }

        private void ScheduleAutosave()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (!HasRecoverableData())
            {
                ClearCurrentAutosave();
                return;
            }

            if (string.IsNullOrWhiteSpace(currentAutosaveId))
            {
                currentAutosaveId = Guid.NewGuid().ToString("N");
            }

            _autosaveDirty = true;
            _autosaveDueTime = Time.unscaledTime + AutosaveDebounceSeconds;
        }

        private bool HasRecoverableData()
        {
            return cartLines.Any(line => line != null && line.Quantity > 0);
        }

        private void FlushAutosave()
        {
            if (!HasRecoverableData())
            {
                ClearCurrentAutosave();
                return;
            }

            if (string.IsNullOrWhiteSpace(currentAutosaveId))
            {
                currentAutosaveId = Guid.NewGuid().ToString("N");
            }

            CartSessionSnapshot snapshot = CreateSessionSnapshot();
            snapshot.autosaveId = currentAutosaveId;
            try
            {
                CartAutosaveStore.Save(snapshot);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // Keep the data marked dirty and retry later instead of every frame.
                Debug.LogWarning($"[CartSessionService] Autosave failed, retrying in {AutosaveRetrySeconds:0}s: {exception.Message}");
                _autosaveDueTime = Time.unscaledTime + AutosaveRetrySeconds;
                return;
            }

            _autosaveDirty = false;
            _autosaveDueTime = float.PositiveInfinity;
        }

        private static bool MatchesProductId(string left, string right)
        {
            return !string.IsNullOrWhiteSpace(left) &&
                   !string.IsNullOrWhiteSpace(right) &&
                   string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
