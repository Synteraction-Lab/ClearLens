using UnityEngine;

namespace DarkPattern.UI
{
    /// <summary>
    /// ScriptableObject for storing tooltip data for categories
    /// </summary>
    [CreateAssetMenu(fileName = "TooltipData", menuName = "DarkPattern/Tooltip Data", order = 1)]
    public class TooltipData : ScriptableObject
    {
        [Header("Category Identification")]
        [Tooltip("The category ID this tooltip is for")]
        public int categoryId;

        [Header("Tooltip Content")]
        [Tooltip("The title displayed in the tooltip")]
        public string title = "Category Name";

        [Tooltip("The description displayed in the tooltip")]
        [TextArea(2, 4)]
        public string description = "Category description...";

        [Tooltip("Override the vertical offset for this specific tooltip")]
        public float customVerticalOffset = 0f;

        [Tooltip("Custom display duration in seconds (0 = use default)")]
        public float customDisplayDuration = 0f;
    }
}