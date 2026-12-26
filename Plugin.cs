using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;

namespace CombineItems;

[BepInPlugin(Id, "Combine Items", "1.0.0")]
[BepInDependency("Saelac.Silverpine.ModdingTools", "1.15.1")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Id = "silverpine.combineitems";
    internal static ManualLogSource Log;

    private void Awake()
    {
        Log = Logger;
        // These hooks must outlive Silverpine's initial BepInEx host.
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    internal static void Notify(string message)
    {
        if (UpperNotificationUI.Instance) UpperNotificationUI.Instance.OneOff(message);
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.GetPlayerAbilities))]
internal sealed class CombineAbility : PlayerAbility
{
    public override string Name => "Combine Items";
    protected override string IconPath => "Sprites/Misc/sprite_ui_hammericon";

    // AbilityUI and RadialMenuUI share this list. The wheel pages after seven entries.
    private static void Postfix(List<PlayerAbility> __result)
    {
        if (__result.Any(a => a is CombineAbility)) return;
        int index = __result.FindIndex(a => a is PlayerAbility_Deconstruct);
        __result.Insert(index < 0 ? __result.Count : index + 1, new CombineAbility());
    }

    protected override void OnUse()
    {
        base.OnUse();
        var player = Player.Instance;
        var ui = InventoryUI.Instance;
        if (!ui || !Exchange.IsCurrent(player, player ? player.worldInventory?.inventory : null) ||
            player.IsInputBlocked() || CombinationWindow.Active) return;
        if (!InferenceServerSetupHandler.Instance || !InferenceServerSetupHandler.Instance.modelLoaded)
        {
            Plugin.Notify("Load an AI model to combine items.");
            return;
        }
        var inventory = player.worldInventory.inventory;
        if (inventory.items.Count(Exchange.Eligible) < 2)
        {
            Plugin.Notify("You need at least two unequipped items to combine.");
            return;
        }
        ui.StartMultiSelectionMode(Exchange.Eligible, new Selection(player, inventory).Preview);
    }
}

[HarmonyPatch(typeof(InventoryUI), "SetCurrentSelectedItem")]
internal sealed class Selection
{
    private readonly Player player;
    private readonly Inventory inventory;
    private bool submitted;

    internal Selection(Player player, Inventory inventory)
    {
        this.player = player;
        this.inventory = inventory;
    }

    internal void Preview(List<Item> items)
    {
        if (submitted || CombinationWindow.Active || !Exchange.CanUse(player, inventory, items)) return;
        submitted = true;
        // Silverpine reuses and clears the selection list for every picker.
        CombinationWindow.Open(player, inventory, new List<Item>(items));
    }

    // Deselecting a row normally removes the confirm listener. Keep a remaining
    // row focused, exclusively for a multi-select callback owned by this plugin.
    private static void Prefix(ref Item __0, InventoryUIMode ___currentMode,
        Action<List<Item>> ___multiSelectionCallback, List<Item> ___currentMultiSelectionItems)
    {
        if (__0 == null && ___currentMode == InventoryUIMode.SelectMulti &&
            ___multiSelectionCallback?.Target is Selection && ___currentMultiSelectionItems.Count != 0)
            __0 = ___currentMultiSelectionItems.Last();
    }

    private static void Postfix(InventoryUI __instance, InventoryUIMode ___currentMode,
        Action<List<Item>> ___multiSelectionCallback, List<Item> ___currentMultiSelectionItems)
    {
        if (___currentMode != InventoryUIMode.SelectMulti || !(___multiSelectionCallback?.Target is Selection)) return;
        var button = ModUi.GetInventoryButtonTemplate(__instance);
        int count = ___currentMultiSelectionItems.Count;
        button.interactable = count >= 2;
        button.GetComponentInChildren<TextMeshProUGUI>(true).text =
            count < 2 ? "Select 2+" : $"Preview ({count})";
    }
}
