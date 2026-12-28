using System.Reflection;
using DarkPattern.Scenarios;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public class EmotionalManipulationScenarioTests : EnglishLocaleTestBase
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
    public void AvailableStates_ExposeCombinedDimAndHighlightState()
    {
        var scenario = new GameObject("Scenario").AddComponent<EmotionalManipulationScenario>();
        var stateful = (IScenarioStateful)scenario;

        CollectionAssert.AreEqual(
            new[]
            {
                "Default",
                "DimCanvas",
                "DimButton",
                "MatchButtonColors",
                "HighlightSecondaryButton",
                "PlayAudioOnly",
                "DimCanvasAndHighlightSecondaryButton"
            },
            stateful.AvailableStates);
    }

    [Test]
    public void DimCanvasAndHighlightSecondaryButton_RunAppliesBothEffects()
    {
        var canvasRoot = new GameObject("DialogCanvas", typeof(RectTransform));
        var canvas = canvasRoot.AddComponent<Canvas>();
        var canvasGroup = canvasRoot.AddComponent<CanvasGroup>();

        var primaryButton = CreateButton("PrimaryButton", canvasRoot.transform);
        var secondaryButton = CreateButton("SecondaryButton", canvasRoot.transform);
        int originalSecondarySiblingIndex = secondaryButton.transform.GetSiblingIndex();

        var scenario = new GameObject("Scenario").AddComponent<EmotionalManipulationScenario>();
        SetPrivateField(scenario, "canvas", canvas);
        SetPrivateField(scenario, "canvasGroup", canvasGroup);
        SetPrivateField(scenario, "primaryButton", primaryButton);
        SetPrivateField(scenario, "secondaryButton", secondaryButton);
        // Fades are coroutines, which do not advance in EditMode tests: make them instant to check the end state.
        SetPrivateField(scenario, "canvasFadeInDuration", 0f);
        SetPrivateField(scenario, "highlightFadeInDuration", 0f);

        scenario.SetState("DimCanvasAndHighlightSecondaryButton");
        scenario.Run(new ScenarioContext(null, null, null), previewOnly: false);

        var overlayTransform = canvasRoot.transform.Find("EmotionalDimOverlay");
        Assert.That(overlayTransform, Is.Not.Null);
        var overlay = overlayTransform.GetComponent<Image>();
        Assert.That(overlay, Is.Not.Null);
        Assert.That(overlay.color, Is.EqualTo(new Color(0f, 0f, 0f, 0.45f)));
        Assert.That(secondaryButton.transform.GetSiblingIndex(), Is.GreaterThan(overlay.transform.GetSiblingIndex()));

        var outline = secondaryButton.GetComponent<Outline>();
        Assert.That(outline, Is.Not.Null);
        Assert.That(outline.enabled, Is.True);
        Assert.That(outline.effectColor, Is.EqualTo(new Color(1f, 0.2f, 0.2f, 1f)));
        Assert.That(outline.effectDistance, Is.EqualTo(new Vector2(2f, 2f)));

        scenario.SetState("Default");
        scenario.Run(new ScenarioContext(null, null, null), previewOnly: false);

        Assert.That(secondaryButton.transform.GetSiblingIndex(), Is.EqualTo(originalSecondarySiblingIndex));
        Assert.That(overlay.color, Is.EqualTo(Color.clear));
    }

    private static Button CreateButton(string name, Transform parent)
    {
        var buttonObject = new GameObject(name, typeof(RectTransform));
        buttonObject.transform.SetParent(parent, false);

        var image = buttonObject.AddComponent<Image>();
        var button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;

        return button;
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        target.GetType()
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(target, value);
    }
}
