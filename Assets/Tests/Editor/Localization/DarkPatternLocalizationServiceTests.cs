using System.Linq;
using DarkPattern.Localization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.Localization.Tables;

public class DarkPatternLocalizationServiceTests : EnglishLocaleTestBase
{
    private const string Fallback = "fallback {0} {1}";

    // The study replaced the discount-summary template with a fixed sentence in every locale
    // (see scenario.discount_transparency_scenario.tooltip_summary_format in darkpattern_scenarios.json),
    // so these tests check that the zh-Hans table value is used and formatting leaves no placeholders,
    // rather than asserting a particular wording.

    [Test]
    public void GetScenarioString_WithNoArguments_ReturnsChineseTableValue()
    {
        string previousLocale = DarkPatternLocalizationService.SelectedLocaleCode;
        if (!DarkPatternLocalizationService.SetLocale("zh-Hans", persist: false))
        {
            Assert.Inconclusive("zh-Hans locale is not available in the Unity Localization settings.");
        }

        try
        {
            string value = DarkPatternLocalizationService.GetScenarioString(
                "DiscountTransparencyScenario",
                "tooltipSummaryFormat",
                Fallback);

            Assert.That(value, Is.Not.EqualTo(Fallback));
            Assert.That(value, Is.Not.Empty);
            Assert.That(value.Any(IsCjk), Is.True, $"Expected a Chinese string but got '{value}'.");
        }
        finally
        {
            DarkPatternLocalizationService.SetLocale(previousLocale, persist: false);
        }
    }

    [Test]
    public void GetScenarioString_WithArguments_LeavesNoPlaceholders()
    {
        string previousLocale = DarkPatternLocalizationService.SelectedLocaleCode;
        if (!DarkPatternLocalizationService.SetLocale("zh-Hans", persist: false))
        {
            Assert.Inconclusive("zh-Hans locale is not available in the Unity Localization settings.");
        }

        try
        {
            string value = DarkPatternLocalizationService.GetScenarioString(
                "DiscountTransparencyScenario",
                "tooltipSummaryFormat",
                Fallback,
                3,
                5,
                0.9f,
                0.5f,
                0.1f);

            Assert.That(value, Does.Not.Contain("fallback"));
            Assert.That(value.Any(IsCjk), Is.True, $"Expected a Chinese string but got '{value}'.");
            Assert.That(value, Does.Not.Contain("{"));
            Assert.That(value, Does.Not.Contain("}"));
        }
        finally
        {
            DarkPatternLocalizationService.SetLocale(previousLocale, persist: false);
        }
    }

    [Test]
    public void GetScenarioString_WithoutChineseTranslation_ReturnsEnglishTableValue()
    {
        const string key = "scenario.interaction_demo_scenario.summary_body";
        string english = LoadTable("darkpattern_scenarios", "en").GetEntry(key).Value;
        StringTableEntry chineseEntry = LoadTable("darkpattern_scenarios", "zh-Hans").GetEntry(key);
        string chinese = chineseEntry.Value;
        string previousLocale = DarkPatternLocalizationService.SelectedLocaleCode;
        if (!DarkPatternLocalizationService.SetLocale("zh-Hans", persist: false))
        {
            Assert.Inconclusive("zh-Hans locale is not available in the Unity Localization settings.");
        }

        try
        {
            // Removed in memory only; the table asset is not saved.
            chineseEntry.Value = string.Empty;
            string value = DarkPatternLocalizationService.GetScenarioString("InteractionDemoScenario", "summaryBody", Fallback);
            Assert.That(value, Is.EqualTo(english));
        }
        finally
        {
            chineseEntry.Value = chinese;
            DarkPatternLocalizationService.SetLocale(previousLocale, persist: false);
        }
    }

    [TestCase("darkpattern_scenarios")]
    [TestCase("darkpattern_items")]
    [TestCase("darkpattern_system")]
    public void StringTable_EveryKeyHasEnglishAndChineseText(string tableName)
    {
        StringTable english = LoadTable(tableName, "en");
        StringTable chinese = LoadTable(tableName, "zh-Hans");
        string[] missing = english.SharedData.Entries
            .Where(entry => string.IsNullOrWhiteSpace(english.GetEntry(entry.Id)?.Value) ||
                            string.IsNullOrWhiteSpace(chinese.GetEntry(entry.Id)?.Value))
            .Select(entry => entry.Key)
            .ToArray();

        Assert.That(missing, Is.Empty);
    }

    private static StringTable LoadTable(string tableName, string localeCode)
    {
        StringTable table = AssetDatabase.LoadAssetAtPath<StringTable>($"Assets/Localization/StringTables/{tableName}_{localeCode}.asset");
        Assert.That(table, Is.Not.Null, $"{tableName}_{localeCode}");
        return table;
    }

    private static bool IsCjk(char c)
    {
        return c >= '一' && c <= '鿿';
    }
}
