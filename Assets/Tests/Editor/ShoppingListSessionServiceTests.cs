using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DarkPattern.Localization;
using DarkPattern.Shopping;
using DarkPattern.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ShoppingListSessionServiceTests : EnglishLocaleTestBase
{
    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [TearDown]
    public void TearDown()
    {
        DisableEnabledDisplays();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [Test]
    public void SetActiveList_ChangesListAndForcesVisibility()
    {
        ShoppingListSessionService session = CreateSession();
        ShoppingListDefinition preList = new ShoppingListDefinition(ShoppingListId.PreList, "Pre List", new[]
        {
            new ShoppingListEntry("Apples", "1 bag")
        });
        ShoppingListDefinition listA = new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("Milk", "2")
        });
        ShoppingListDefinition listB = new ShoppingListDefinition(ShoppingListId.ListB, "List B", new[]
        {
            new ShoppingListEntry("Eggs", "1 box")
        });

        session.SetDefinition(ShoppingListId.PreList, preList);
        session.SetDefinition(ShoppingListId.ListA, listA);
        session.SetDefinition(ShoppingListId.ListB, listB);
        session.SetVisible(false);

        session.SetActiveList(ShoppingListId.ListB, forceVisible: true);

        Assert.That(session.ActiveListId, Is.EqualTo(ShoppingListId.ListB));
        Assert.That(session.IsPanelVisible, Is.True);
        Assert.That(session.ActiveList.ValidEntryCount, Is.EqualTo(1));
    }

    [Test]
    public void ValidationMessages_ReportMissingAmountAndDuplicateItems()
    {
        ShoppingListSessionService session = CreateSession();
        Item sharedItem = CreateItem("Milk_A");
        ShoppingListDefinition preList = new ShoppingListDefinition(ShoppingListId.PreList, "Pre List");
        ShoppingListDefinition listA = new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("Milk", "2", sharedItem),
            CreateEntryWithBlankAmount()
        });
        ShoppingListDefinition listB = new ShoppingListDefinition(ShoppingListId.ListB, "List B");

        session.SetDefinition(ShoppingListId.PreList, preList);
        session.SetDefinition(ShoppingListId.ListA, listA);
        session.SetDefinition(ShoppingListId.ListB, listB);

        var messages = session.GetValidationMessages();

        Assert.That(messages, Has.Some.Contains("Pre List has no valid shopping items"));
        Assert.That(messages, Has.Some.Contains("missing its amount"));
        Assert.That(messages, Has.Some.Contains("missing its item name"));
        Assert.That(messages, Has.Some.Contains("List B has no valid shopping items"));
    }

    [Test]
    public void ShoppingListDisplay_BuildsCompactLayoutAndUsesItemAmountOnly()
    {
        ShoppingListSessionService session = CreateSession();
        session.SetDefinition(ShoppingListId.PreList, new ShoppingListDefinition(ShoppingListId.PreList, "Pre List"));
        ShoppingListDefinition listA = new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("Milk", "2"),
            new ShoppingListEntry("Eggs", "1 box")
        });
        session.SetDefinition(ShoppingListId.ListA, listA);
        session.SetDefinition(ShoppingListId.ListB, new ShoppingListDefinition(ShoppingListId.ListB, "List B"));

        GameObject displayObject = new GameObject("ShoppingListDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        ShoppingListDisplay display = AddEnabledDisplay<ShoppingListDisplay>(displayObject);
        display.SetVisible(true);

        RectTransform rowsRoot = FindShoppingListRows(displayObject);
        TMP_Text firstItemText = FindRowText(displayObject, 0, "ItemText");
        TMP_Text firstAmountText = FindRowText(displayObject, 0, "AmountText");
        TMP_Text secondItemText = FindRowText(displayObject, 1, "ItemText");
        TMP_Text secondAmountText = FindRowText(displayObject, 1, "AmountText");
        RectTransform firstRow = FindShoppingListRow(displayObject, 0);
        RectTransform secondRow = FindShoppingListRow(displayObject, 1);

        Assert.That(display.IsVisible, Is.True);
        Assert.That(rowsRoot, Is.Not.Null);
        Assert.That(firstItemText.text, Is.EqualTo("Milk"));
        Assert.That(firstAmountText.text, Is.EqualTo("2"));
        Assert.That(secondItemText.text, Is.EqualTo("Eggs"));
        Assert.That(secondItemText.text, Does.Not.Contain("List A"));
        Assert.That(secondItemText.text, Does.Not.Contain("Qty"));
        Assert.That(secondAmountText.text, Is.EqualTo("1 box"));
        Assert.That(secondAmountText.text, Does.Not.Contain("$"));
        Assert.That(firstItemText.transform.parent, Is.EqualTo(firstAmountText.transform.parent));
        Assert.That(secondItemText.transform.parent, Is.EqualTo(secondAmountText.transform.parent));
        Assert.That(secondRow.anchoredPosition.y, Is.LessThan(firstRow.anchoredPosition.y));
        Assert.That(firstRow.rect.height, Is.GreaterThan(0f));
        Assert.That(secondRow.rect.height, Is.EqualTo(firstRow.rect.height).Within(0.001f));
    }

    [Test]
    public void ShoppingListDisplay_PairsChineseLabelsAndAmountsInSharedRows()
    {
        ShoppingListSessionService session = CreateSession();
        session.SetDefinition(ShoppingListId.PreList, new ShoppingListDefinition(ShoppingListId.PreList, "Pre List"));
        ShoppingListDefinition listA = new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("啤酒", "2"),
            new ShoppingListEntry("早餐（谷物/面包）", "1")
        });
        session.SetDefinition(ShoppingListId.ListA, listA);
        session.SetDefinition(ShoppingListId.ListB, new ShoppingListDefinition(ShoppingListId.ListB, "List B"));

        GameObject displayObject = new GameObject("ShoppingListDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        ShoppingListDisplay display = AddEnabledDisplay<ShoppingListDisplay>(displayObject);
        display.SetVisible(true);

        TMP_Text firstItemText = FindRowText(displayObject, 0, "ItemText");
        TMP_Text firstAmountText = FindRowText(displayObject, 0, "AmountText");
        TMP_Text secondItemText = FindRowText(displayObject, 1, "ItemText");
        TMP_Text secondAmountText = FindRowText(displayObject, 1, "AmountText");

        Assert.That(firstItemText.text, Is.EqualTo("啤酒"));
        Assert.That(firstAmountText.text, Is.EqualTo("2"));
        Assert.That(secondItemText.text, Is.EqualTo("早餐（谷物/面包）"));
        Assert.That(secondAmountText.text, Is.EqualTo("1"));
        Assert.That(firstItemText.transform.parent, Is.EqualTo(firstAmountText.transform.parent));
        Assert.That(secondItemText.transform.parent, Is.EqualTo(secondAmountText.transform.parent));
    }

    [Test]
    public void ShoppingListDisplay_LongItemNamesStayOnSingleLineAndTrim()
    {
        ShoppingListSessionService session = CreateSession();
        session.SetDefinition(ShoppingListId.PreList, new ShoppingListDefinition(ShoppingListId.PreList, "Pre List"));
        ShoppingListDefinition listA = new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("Decoration (vase/painting/toy) with extra descriptive suffix", "1")
        });
        session.SetDefinition(ShoppingListId.ListA, listA);
        session.SetDefinition(ShoppingListId.ListB, new ShoppingListDefinition(ShoppingListId.ListB, "List B"));
        session.SetActiveList(ShoppingListId.ListA, forceVisible: false);

        GameObject displayObject = new GameObject("ShoppingListDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        ShoppingListDisplay display = AddEnabledDisplay<ShoppingListDisplay>(displayObject);
        display.SetVisible(true);

        TMP_Text itemText = FindRowText(displayObject, 0, "ItemText");
        TMP_Text amountText = FindRowText(displayObject, 0, "AmountText");

        Assert.That(itemText, Is.Not.Null);
        Assert.That(amountText, Is.Not.Null);
        Assert.That(itemText.text, Does.StartWith("Decoration (vase/painting/toy)"));
        Assert.That(itemText.text, Does.EndWith("..."));
        Assert.That(itemText.text.Length, Is.LessThanOrEqualTo(42));
        Assert.That(itemText.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap));
        Assert.That(amountText.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap));
    }

    [Test]
    public void ShoppingListDisplay_EmptyListShowsMessageWithoutRows()
    {
        ShoppingListSessionService session = CreateSession();
        session.SetDefinition(ShoppingListId.PreList, new ShoppingListDefinition(ShoppingListId.PreList, "Pre List"));
        session.SetDefinition(ShoppingListId.ListA, new ShoppingListDefinition(ShoppingListId.ListA, "List A"));
        session.SetDefinition(ShoppingListId.ListB, new ShoppingListDefinition(ShoppingListId.ListB, "List B"));
        session.SetActiveList(ShoppingListId.ListA, forceVisible: false);

        GameObject displayObject = new GameObject("ShoppingListDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        ShoppingListDisplay display = AddEnabledDisplay<ShoppingListDisplay>(displayObject);
        display.SetVisible(true);

        TMP_Text emptyText = displayObject.transform.Find("GeneratedShoppingListPanel/Content/EmptyMessage")?.GetComponent<TMP_Text>();
        RectTransform rowsRoot = FindShoppingListRows(displayObject);

        Assert.That(emptyText, Is.Not.Null);
        Assert.That(emptyText.gameObject.activeSelf, Is.True);
        Assert.That(emptyText.text, Is.Not.Empty);
        Assert.That(rowsRoot, Is.Not.Null);
        Assert.That(rowsRoot.Cast<Transform>().Count(child => child.gameObject.activeSelf), Is.EqualTo(0));
    }

    [Test]
    public void ShoppingListDisplay_FollowsViewerWhileVisible()
    {
        ShoppingListSessionService session = CreateSession();
        session.SetDefinition(ShoppingListId.PreList, new ShoppingListDefinition(ShoppingListId.PreList, "Pre List"));
        session.SetDefinition(ShoppingListId.ListA, new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("Milk", "2")
        }));
        session.SetDefinition(ShoppingListId.ListB, new ShoppingListDefinition(ShoppingListId.ListB, "List B"));

        GameObject viewerObject = new GameObject("Viewer");
        viewerObject.transform.position = new Vector3(1f, 2f, 3f);
        viewerObject.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

        GameObject displayObject = new GameObject("ShoppingListDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        ShoppingListDisplay display = AddEnabledDisplay<ShoppingListDisplay>(displayObject, d =>
        {
            SetPrivateField(d, "viewerAnchor", viewerObject.transform);
            SetPrivateField(d, "centerInView", false);
        });
        display.SetVisible(true);

        Vector3 expected = ExpectedOffCentrePosition(viewerObject.transform, GetPrivateField<Vector3>(display, "viewerOffset"));
        Assert.That(Vector3.Distance(displayObject.transform.position, expected), Is.LessThan(0.001f));

        viewerObject.transform.position = new Vector3(2f, 2f, 4f);

        InvokePrivateMethod(display, "LateUpdate");

        expected = ExpectedOffCentrePosition(viewerObject.transform, GetPrivateField<Vector3>(display, "viewerOffset"));
        Assert.That(Vector3.Distance(displayObject.transform.position, expected), Is.LessThan(0.001f));
    }

    [Test]
    public void ShoppingListDisplay_CenteredView_UsesCameraForwardAndRemainsUpright()
    {
        ShoppingListSessionService session = CreateSession();
        session.SetDefinition(ShoppingListId.PreList, new ShoppingListDefinition(ShoppingListId.PreList, "Pre List"));
        session.SetDefinition(ShoppingListId.ListA, new ShoppingListDefinition(ShoppingListId.ListA, "List A", new[]
        {
            new ShoppingListEntry("Milk", "2")
        }));
        session.SetDefinition(ShoppingListId.ListB, new ShoppingListDefinition(ShoppingListId.ListB, "List B"));

        GameObject viewerObject = new GameObject("Viewer");
        viewerObject.transform.position = new Vector3(1f, 2f, 3f);
        viewerObject.transform.rotation = Quaternion.Euler(20f, 35f, -9f);

        GameObject displayObject = new GameObject("ShoppingListDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        ShoppingListDisplay display = AddEnabledDisplay<ShoppingListDisplay>(displayObject, d =>
        {
            SetPrivateField(d, "viewerAnchor", viewerObject.transform);
            SetPrivateField(d, "centerInView", true);
        });
        display.SetVisible(true);

        Vector3 projectedForward = Vector3.ProjectOnPlane(viewerObject.transform.forward, Vector3.up).normalized;
        Vector3 expectedPosition = viewerObject.transform.position + (Vector3.up * -0.02f) + (projectedForward * 0.68f);
        Assert.That(displayObject.transform.position.x, Is.EqualTo(expectedPosition.x).Within(0.001f));
        Assert.That(displayObject.transform.position.y, Is.EqualTo(expectedPosition.y).Within(0.001f));
        Assert.That(displayObject.transform.position.z, Is.EqualTo(expectedPosition.z).Within(0.001f));
        Assert.That(Vector3.Angle(displayObject.transform.up, Vector3.up), Is.LessThan(0.1f));

        viewerObject.transform.position = new Vector3(3f, 2.5f, 4f);
        viewerObject.transform.rotation = Quaternion.Euler(-15f, 120f, 8f);
        InvokePrivateMethod(display, "LateUpdate");

        projectedForward = Vector3.ProjectOnPlane(viewerObject.transform.forward, Vector3.up).normalized;
        expectedPosition = viewerObject.transform.position + (Vector3.up * -0.02f) + (projectedForward * 0.68f);
        Assert.That(displayObject.transform.position.x, Is.EqualTo(expectedPosition.x).Within(0.001f));
        Assert.That(displayObject.transform.position.y, Is.EqualTo(expectedPosition.y).Within(0.001f));
        Assert.That(displayObject.transform.position.z, Is.EqualTo(expectedPosition.z).Within(0.001f));
        Assert.That(Vector3.Angle(displayObject.transform.up, Vector3.up), Is.LessThan(0.1f));
    }

    [Test]
    public void SetDefinition_AllowsSelectingPreList()
    {
        ShoppingListSessionService session = CreateSession();
        ShoppingListDefinition preList = new ShoppingListDefinition(ShoppingListId.PreList, "Pre List", new[]
        {
            new ShoppingListEntry("Bread", "1")
        });

        session.SetDefinition(ShoppingListId.PreList, preList);
        session.SetActiveList(ShoppingListId.PreList, forceVisible: false);

        Assert.That(session.ActiveListId, Is.EqualTo(ShoppingListId.PreList));
        Assert.That(session.ActiveList.DisplayName, Is.EqualTo("Pre List"));
        Assert.That(session.ActiveList.ValidEntryCount, Is.EqualTo(1));
    }

    [Test]
    public void MainSceneShoppingListLabels_HaveLocalizationEntries()
    {
        string scenePath = Path.Combine(Application.dataPath, "Main.unity");
        string systemJsonPath = Path.Combine(Application.dataPath, "LocalizationExternal/darkpattern_system.json");
        string sceneText = File.ReadAllText(scenePath);
        string systemJson = File.ReadAllText(systemJsonPath);
        Match shoppingListBlock = Regex.Match(
            sceneText,
            @"m_EditorClassIdentifier: Assembly-CSharp::DarkPattern\.Shopping\.ShoppingListSessionService(?<block>.*?)(?:\n--- !u!)",
            RegexOptions.Singleline);

        Assert.That(shoppingListBlock.Success, Is.True, "Main.unity should contain ShoppingListSessionService.");

        List<string> labels = Regex.Matches(shoppingListBlock.Groups["block"].Value, @"^\s*itemName:\s*(?<label>.+?)\s*$", RegexOptions.Multiline)
            .Cast<Match>()
            .Select(match => match.Groups["label"].Value.Trim())
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct()
            .ToList();

        Assert.That(labels, Is.Not.Empty);

        foreach (string label in labels)
        {
            string key = DarkPatternLocalizationService.BuildShoppingListEntryKey(label);
            Assert.That(systemJson, Does.Contain($"\"key\": \"{key}\""), $"Missing localization key for Main.unity shopping-list label '{label}'.");
        }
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

    private static ShoppingListSessionService CreateSession()
    {
        ShoppingListSessionService session = new GameObject("ShoppingListSession").AddComponent<ShoppingListSessionService>();
        SetPrivateField(session, "autoGenerateFallbackListsWhenEmpty", false);
        return session;
    }

    private static Item CreateItem(string name)
    {
        return new GameObject(name).AddComponent<Item>();
    }

    private static RectTransform FindShoppingListRows(GameObject displayObject)
    {
        return displayObject.transform.Find("GeneratedShoppingListPanel/Content/Rows") as RectTransform;
    }

    private static TMP_Text FindRowText(GameObject displayObject, int rowIndex, string textName)
    {
        return displayObject.transform.Find($"GeneratedShoppingListPanel/Content/Rows/Row{rowIndex + 1:00}/{textName}")?.GetComponent<TMP_Text>();
    }

    private static RectTransform FindShoppingListRow(GameObject displayObject, int rowIndex)
    {
        return displayObject.transform.Find($"GeneratedShoppingListPanel/Content/Rows/Row{rowIndex + 1:00}") as RectTransform;
    }

    private static ShoppingListEntry CreateEntryWithBlankAmount()
    {
        var entry = new ShoppingListEntry("", "");
        SetPrivateField(entry, "amountLabel", string.Empty);
        return entry;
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
