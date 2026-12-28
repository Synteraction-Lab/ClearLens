using System.Collections.Generic;
using System.Reflection;
using DarkPattern.Scenarios;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class ControlPanelFilterTestScenario : StatefulScenarioBehaviour<ControlPanelFilterTestScenario.TestState>
{
    public enum TestState
    {
        Off,
        Visible,
        Hidden
    }

    public override void Run(ScenarioContext context, bool previewOnly)
    {
    }
}

public class ControlPanelPlaybackTestScenario : StatefulScenarioBehaviour<ControlPanelPlaybackTestScenario.TestState>
{
    public enum TestState
    {
        Off,
        Active
    }

    public int RunCount { get; private set; }

    public override void Run(ScenarioContext context, bool previewOnly)
    {
        RunCount++;
    }
}

public class DarkPatternControlPanelStateFilteringTests : EnglishLocaleTestBase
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
    public void GetControlPanelStates_FiltersHiddenStatesFromSharedBase()
    {
        var scenario = new GameObject("Scenario").AddComponent<ControlPanelFilterTestScenario>();
        SetHiddenControlPanelStates(scenario, 2);

        string[] states = InvokeGetControlPanelStates((IScenarioStateful)scenario);

        CollectionAssert.AreEqual(new[] { "Off", "Visible" }, states);
        CollectionAssert.AreEqual(new[] { "Off", "Visible", "Hidden" }, ((IScenarioStateful)scenario).AvailableStates);
    }

    [Test]
    public void ApplySelectedState_DoesNotOverrideHiddenCurrentStateWithoutExplicitSelection()
    {
        var scenario = new GameObject("Scenario").AddComponent<ControlPanelFilterTestScenario>();
        SetHiddenControlPanelStates(scenario, 2);
        scenario.SetState("Hidden");

        var window = ScriptableObject.CreateInstance<DarkPatternControlPanel>();
        InvokeApplySelectedState(window, scenario, scenario);

        Assert.That(((IScenarioStateful)scenario).CurrentState, Is.EqualTo("Hidden"));
        Object.DestroyImmediate(window);
    }

    [Test]
    public void ApplySelectedState_AppliesExplicitVisibleSelection()
    {
        var scenario = new GameObject("Scenario").AddComponent<ControlPanelFilterTestScenario>();
        SetHiddenControlPanelStates(scenario, 2);
        scenario.SetState("Hidden");

        var window = ScriptableObject.CreateInstance<DarkPatternControlPanel>();
        GetStateSelections(window)[scenario] = "Visible";

        InvokeApplySelectedState(window, scenario, scenario);

        Assert.That(((IScenarioStateful)scenario).CurrentState, Is.EqualTo("Visible"));
        Object.DestroyImmediate(window);
    }

    [Test]
    public void RunScenario_DeactivatesOtherMutuallyExclusiveScenarios()
    {
        var first = new GameObject("First").AddComponent<ControlPanelPlaybackTestScenario>();
        var second = new GameObject("Second").AddComponent<ControlPanelPlaybackTestScenario>();
        SetPlaybackMode(first, ScenarioPlaybackMode.MutuallyExclusive);
        SetPlaybackMode(second, ScenarioPlaybackMode.MutuallyExclusive);

        var window = ScriptableObject.CreateInstance<DarkPatternControlPanel>();
        GetStateSelections(window)[first] = "Active";
        GetStateSelections(window)[second] = "Active";

        InvokeRunScenario(window, first, previewOnly: false);
        InvokeRunScenario(window, second, previewOnly: false);

        Assert.That(first.RunCount, Is.EqualTo(2), "First scenario should rerun in its inactive state when replaced.");
        Assert.That(((IScenarioStateful)first).CurrentState, Is.EqualTo("Off"));
        Assert.That(second.RunCount, Is.EqualTo(1));
        Assert.That(((IScenarioStateful)second).CurrentState, Is.EqualTo("Active"));

        Object.DestroyImmediate(window);
    }

    [Test]
    public void RunScenario_LeavesConcurrentScenariosRunningWhenMutuallyExclusiveStarts()
    {
        var concurrent = new GameObject("Concurrent").AddComponent<ControlPanelPlaybackTestScenario>();
        var exclusive = new GameObject("Exclusive").AddComponent<ControlPanelPlaybackTestScenario>();
        SetPlaybackMode(concurrent, ScenarioPlaybackMode.Concurrent);
        SetPlaybackMode(exclusive, ScenarioPlaybackMode.MutuallyExclusive);

        var window = ScriptableObject.CreateInstance<DarkPatternControlPanel>();
        GetStateSelections(window)[concurrent] = "Active";
        GetStateSelections(window)[exclusive] = "Active";

        InvokeRunScenario(window, concurrent, previewOnly: false);
        InvokeRunScenario(window, exclusive, previewOnly: false);

        Assert.That(concurrent.RunCount, Is.EqualTo(1));
        Assert.That(((IScenarioStateful)concurrent).CurrentState, Is.EqualTo("Active"));
        Assert.That(exclusive.RunCount, Is.EqualTo(1));
        Assert.That(((IScenarioStateful)exclusive).CurrentState, Is.EqualTo("Active"));

        Object.DestroyImmediate(window);
    }

    [Test]
    public void RunScenario_SyncsDisplayedStateToCurrentRuntimeState()
    {
        var scenario = new GameObject("Scenario").AddComponent<ControlPanelPlaybackTestScenario>();
        SetPlaybackMode(scenario, ScenarioPlaybackMode.MutuallyExclusive);

        var window = ScriptableObject.CreateInstance<DarkPatternControlPanel>();
        GetStateSelections(window)[scenario] = "Active";

        InvokeRunScenario(window, scenario, previewOnly: false);

        Assert.That(GetStateSelections(window)[scenario], Is.EqualTo("Active"));

        scenario.Deactivate(new ScenarioContext(null, null, null));
        InvokeSyncScenarioStateSelection(window, scenario);

        Assert.That(GetStateSelections(window)[scenario], Is.EqualTo("Off"));

        Object.DestroyImmediate(window);
    }

    [Test]
    public void PrepareForPlayStartRun_UsesOverridePlayStartState()
    {
        var scenario = new GameObject("Scenario").AddComponent<ControlPanelPlaybackTestScenario>();
        scenario.SetState("Active");
        SetPlayStartStateOverride(scenario, enabled: true, stateIndex: 0);

        InvokePrepareForPlayStartRun(scenario);

        Assert.That(((IScenarioStateful)scenario).CurrentState, Is.EqualTo("Off"));
    }

    [Test]
    public void TeleportScenario_DoesNotRunScenarioOrChangeSelectionOutsidePlayMode()
    {
        var scenario = new GameObject("Scenario").AddComponent<ControlPanelPlaybackTestScenario>();
        scenario.SetState("Off");

        var window = ScriptableObject.CreateInstance<DarkPatternControlPanel>();
        GetStateSelections(window)[scenario] = "Active";

        LogAssert.Expect(LogType.Warning, "Teleport is only available in Play mode.");
        InvokeTeleportScenario(window, scenario);

        Assert.That(scenario.RunCount, Is.EqualTo(0));
        Assert.That(((IScenarioStateful)scenario).CurrentState, Is.EqualTo("Off"));
        Assert.That(GetStateSelections(window)[scenario], Is.EqualTo("Active"));

        Object.DestroyImmediate(window);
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

    private static void SetPlaybackMode(Object target, ScenarioPlaybackMode mode)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty("playbackMode");
        property.enumValueIndex = (int)mode;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetPlayStartStateOverride(Object target, bool enabled, int stateIndex)
    {
        var serializedObject = new SerializedObject(target);
        serializedObject.FindProperty("overridePlayStartState").boolValue = enabled;
        serializedObject.FindProperty("playStartState").enumValueIndex = stateIndex;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static string[] InvokeGetControlPanelStates(IScenarioStateful stateful)
    {
        return (string[])typeof(DarkPatternControlPanel)
            .GetMethod("GetControlPanelStates", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { stateful });
    }

    private static void InvokeApplySelectedState(DarkPatternControlPanel window, ScenarioBehaviour key, ScenarioBehaviour target)
    {
        typeof(DarkPatternControlPanel)
            .GetMethod("ApplySelectedState", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(window, new object[] { key, target });
    }

    private static void InvokeRunScenario(DarkPatternControlPanel window, ScenarioBehaviour scenario, bool previewOnly)
    {
        typeof(DarkPatternControlPanel)
            .GetMethod("RunScenario", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(window, new object[] { scenario, previewOnly });
    }

    private static void InvokeTeleportScenario(DarkPatternControlPanel window, ScenarioBehaviour scenario)
    {
        typeof(DarkPatternControlPanel)
            .GetMethod("TeleportScenario", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(window, new object[] { scenario });
    }

    private static void InvokeSyncScenarioStateSelection(DarkPatternControlPanel window, ScenarioBehaviour scenario)
    {
        typeof(DarkPatternControlPanel)
            .GetMethod("SyncScenarioStateSelection", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(window, new object[] { scenario });
    }

    private static void InvokePrepareForPlayStartRun(ScenarioBehaviour scenario)
    {
        typeof(ScenarioBehaviour)
            .GetMethod("PrepareForPlayStartRun", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(scenario, null);
    }

    private static Dictionary<ScenarioBehaviour, string> GetStateSelections(DarkPatternControlPanel window)
    {
        return (Dictionary<ScenarioBehaviour, string>)typeof(DarkPatternControlPanel)
            .GetField("_stateSelections", BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(window);
    }
}
