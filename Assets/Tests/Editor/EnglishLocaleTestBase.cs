using System;
using DarkPattern.Localization;
using NUnit.Framework;

/// <summary>
/// Unity Localization picks the editor's startup locale from the operating system (SystemLocaleSelector), so tests
/// that assert English strings would fail on machines with a non-English system language. Fixtures deriving from this
/// class run every test with "en" selected; tests that need another locale switch to it inside the test body.
/// </summary>
public abstract class EnglishLocaleTestBase
{
    private const string TestLocaleCode = "en";
    private string _previousLocaleCode;

    [SetUp]
    public void SelectEnglishLocale()
    {
        _previousLocaleCode = DarkPatternLocalizationService.SelectedLocaleCode;
        if (!string.Equals(_previousLocaleCode, TestLocaleCode, StringComparison.OrdinalIgnoreCase))
        {
            DarkPatternLocalizationService.SetLocale(TestLocaleCode, persist: false);
        }
    }

    [TearDown]
    public void RestorePreviousLocale()
    {
        if (!string.IsNullOrEmpty(_previousLocaleCode)
            && !string.Equals(DarkPatternLocalizationService.SelectedLocaleCode, _previousLocaleCode, StringComparison.OrdinalIgnoreCase))
        {
            DarkPatternLocalizationService.SetLocale(_previousLocaleCode, persist: false);
        }
    }
}
