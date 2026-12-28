using DarkPattern.UI;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Context provided to scenario logic so it can call into existing managers and helpers.
    /// </summary>
    public class ScenarioContext
    {
        public ItemManager ItemManager { get; }
        public TooltipManager TooltipManager { get; }
        public NavigationManager NavigationManager { get; }
        public ScenarioUtils Utils { get; }
        public Transform PlayerTransform { get; private set; }

        public ScenarioContext(ItemManager itemMgr, TooltipManager tooltipMgr, NavigationManager navMgr, Transform playerTransform = null)
        {
            ItemManager = itemMgr;
            TooltipManager = tooltipMgr;
            NavigationManager = navMgr;
            PlayerTransform = playerTransform;
            Utils = new ScenarioUtils(itemMgr, tooltipMgr, navMgr, playerTransform);
        }

        public void SetPlayerTransform(Transform player)
        {
            PlayerTransform = player;
            if (Utils != null) Utils.PlayerTransform = player;
        }
    }
}
