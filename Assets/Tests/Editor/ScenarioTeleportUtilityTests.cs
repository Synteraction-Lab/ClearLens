using DarkPattern.Scenarios;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ScenarioTeleportUtilityTestScenario : ScenarioBehaviour
{
    public override void Run(ScenarioContext context, bool previewOnly)
    {
    }
}

public class ScenarioTeleportUtilityTests : EnglishLocaleTestBase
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
    public void TryTeleportToScenario_ProjectsAnchorToGroundAndPreservesHeadHeight()
    {
        CreateGround();

        Transform rigRoot = new GameObject("RigRoot").transform;
        rigRoot.position = new Vector3(-2f, 0f, 1f);
        rigRoot.rotation = Quaternion.Euler(0f, 25f, 0f);

        Transform trackingSpace = new GameObject("TrackingSpace").transform;
        trackingSpace.SetParent(rigRoot, false);

        Transform playerHead = new GameObject("CenterEyeAnchor").transform;
        playerHead.SetParent(trackingSpace, false);
        playerHead.localPosition = new Vector3(0.35f, 1.65f, -0.2f);

        var scenario = new GameObject("Scenario").AddComponent<ScenarioTeleportUtilityTestScenario>();
        scenario.transform.position = new Vector3(4.25f, 2.1f, -3.5f);
        scenario.transform.rotation = Quaternion.LookRotation(new Vector3(1f, 0f, 1f).normalized, Vector3.up);

        Vector3 originalHeadOffset = playerHead.position - rigRoot.position;

        bool teleported = ScenarioTeleportUtility.TryTeleportToScenario(
            scenario,
            new ScenarioContext(null, null, null, playerHead),
            out string failureReason);

        Assert.That(teleported, Is.True, failureReason);
        Assert.That(playerHead.position.x, Is.EqualTo(scenario.transform.position.x).Within(0.01f));
        Assert.That(playerHead.position.z, Is.EqualTo(scenario.transform.position.z).Within(0.01f));
        Assert.That(playerHead.position.y, Is.EqualTo(originalHeadOffset.y).Within(0.01f));

        Vector3 rigForward = Vector3.ProjectOnPlane(rigRoot.forward, Vector3.up).normalized;
        Vector3 expectedForward = Vector3.ProjectOnPlane(scenario.transform.forward, Vector3.up).normalized;
        Assert.That(Vector3.Dot(rigForward, expectedForward), Is.GreaterThan(0.999f));
    }

    [Test]
    public void TryTeleportToScenario_UsesOverrideAnchorWhenAssigned()
    {
        CreateGround();

        Transform rigRoot = new GameObject("RigRoot").transform;
        Transform trackingSpace = new GameObject("TrackingSpace").transform;
        trackingSpace.SetParent(rigRoot, false);

        Transform playerHead = new GameObject("CenterEyeAnchor").transform;
        playerHead.SetParent(trackingSpace, false);
        playerHead.localPosition = new Vector3(-0.15f, 1.55f, 0.25f);

        var scenario = new GameObject("Scenario").AddComponent<ScenarioTeleportUtilityTestScenario>();
        scenario.transform.position = new Vector3(1f, 2f, 1f);
        scenario.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);

        Transform overrideAnchor = new GameObject("OverrideAnchor").transform;
        overrideAnchor.position = new Vector3(-6f, 3f, 2.5f);
        overrideAnchor.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
        SetTeleportOverrideSpot(scenario, overrideAnchor);

        bool teleported = ScenarioTeleportUtility.TryTeleportToScenario(
            scenario,
            new ScenarioContext(null, null, null, playerHead),
            out string failureReason);

        Assert.That(teleported, Is.True, failureReason);
        Assert.That(playerHead.position.x, Is.EqualTo(overrideAnchor.position.x).Within(0.01f));
        Assert.That(playerHead.position.z, Is.EqualTo(overrideAnchor.position.z).Within(0.01f));

        Vector3 rigForward = Vector3.ProjectOnPlane(rigRoot.forward, Vector3.up).normalized;
        Vector3 expectedForward = Vector3.ProjectOnPlane(overrideAnchor.forward, Vector3.up).normalized;
        Assert.That(Vector3.Dot(rigForward, expectedForward), Is.GreaterThan(0.999f));
    }

    private static void CreateGround()
    {
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(3f, 1f, 3f); // 30 m x 30 m, covers every anchor used in these tests
        Physics.SyncTransforms(); // EditMode physics does not auto-sync transform changes
    }

    private static void SetTeleportOverrideSpot(ScenarioBehaviour scenario, Transform teleportOverrideSpot)
    {
        SerializedObject serializedObject = new SerializedObject(scenario);
        serializedObject.FindProperty("teleportOverrideSpot").objectReferenceValue = teleportOverrideSpot;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }
}
