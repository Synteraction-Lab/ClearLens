using System.Reflection;
using DarkPattern.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

public class TooltipCardSizeTests
{
    private const string PrefabPath = "Assets/Prefabs/TooltipCanvas.prefab";
    private GameObject _root;
    private TooltipManager _manager;

    [SetUp]
    public void SetUp()
    {
        // EditMode does not run TooltipManager.Awake, so create the card from the real prefab here.
        _root = new GameObject("TooltipManager");
        _manager = _root.AddComponent<TooltipManager>();
        typeof(TooltipManager).GetField("tooltipPrefab", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(_manager, AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        typeof(TooltipManager).GetMethod("InstantiateTooltipUI", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(_manager, null);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_root);
    }

    [Test]
    public void ShowTooltip_GrowsForLongTextAndReturnsToPrefabSizeForShortText()
    {
        var panel = (RectTransform)_root.transform.Find("TooltipCanvas/BackgroundPanel");
        var description = panel.Find("DescriptionText").GetComponent<TextMeshProUGUI>();
        float prefabHeight = panel.sizeDelta.y;

        _manager.ShowTooltip("Title", string.Join(" ", System.Linq.Enumerable.Repeat("Long description text.", 20)), Vector3.forward);
        description.ForceMeshUpdate();
        Assert.That(panel.sizeDelta.y, Is.GreaterThan(prefabHeight));
        Assert.That(description.isTextTruncated, Is.False);

        _manager.ShowTooltip("Title", "Short.", Vector3.forward);
        Assert.That(panel.sizeDelta.y, Is.EqualTo(prefabHeight));
    }
}
