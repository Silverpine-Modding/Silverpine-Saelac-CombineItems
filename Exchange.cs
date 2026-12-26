using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CombineItems;

internal static class Exchange
{
    internal static bool IsCurrent(Player player, Inventory inventory) =>
        player && player == Player.Instance && !player.dead && !SerializationManager.loadingSave &&
        player.worldInventory && inventory != null && player.worldInventory.inventory == inventory &&
        (!MainMenuUI.Instance || !MainMenuUI.Instance.IsOpen());

    internal static bool Eligible(Item item) =>
        item != null && !item.name.Contains("HIDDEN_") && !Player.Instance.IsItemEquipped(item) &&
        item.GetItemComponent<ItemComponent_Sticky>() == null &&
        item.GetItemComponent<ItemComponent_Key>() == null &&
        item.GetItemComponent<ItemComponent_ShedKey>() == null;

    internal static bool CanUse(Player player, Inventory inventory, List<Item> inputs) =>
        IsCurrent(player, inventory) && inputs != null && inputs.Count >= 2 &&
        inputs.Distinct().Count() == inputs.Count &&
        inputs.All(i => Eligible(i) && i.inventory == inventory && inventory.ContainsItem(i));

    internal static bool Commit(Player player, Inventory inventory, List<Item> inputs, Item result)
    {
        if (!CanUse(player, inventory, inputs) || result == null || result.inventory != null ||
            result.GetItemComponent<ItemComponent_Gold>() != null) return false;

        // Capacity is evaluated after the selected copies leave, even in a full pack.
        if (inventory.items.Count - inputs.Count + 1 > inventory.maxItems ||
            (!inventory.allowEncumbered && inventory.items.Where(i => !inputs.Contains(i)).Sum(i => i.bulk)
                + result.bulk > inventory.maxBulk)) return false;

        try
        {
            inventory.RemoveItems(inputs);
            if (inventory.TryAddItem(result) && inventory.ContainsItem(result)) return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError("Could not complete the inventory exchange. " + ex);
        }

        // A modded inventory can still reject the item, or throw from a callback.
        // Restore the actual objects, including durability and per-instance components.
        if (inventory.ContainsItem(result))
        {
            try { inventory.RemoveItem(result); }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }
        foreach (var item in inputs.Where(i => !inventory.ContainsItem(i)))
        {
            try { inventory.TryAddItem(item); }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
            if (!inventory.ContainsItem(item))
            {
                inventory.items.Add(item);
                item.inventory = inventory;
                inventory.UpdateEncumbered();
            }
        }
        return false;
    }

    internal static void Announce(Player player, Item result)
    {
        if (AnimationHelper.Instance) AnimationHelper.Instance.SpawnItemFloatingText(result);
        if (result.itemSound == ItemSound.None || !AudioPlayer.Instance) return;
        var sound = Resources.Load<AudioClip>("SFX/ItemSounds/sound_item_" + result.itemSound.ToString().ToLowerInvariant());
        if (sound) AudioPlayer.Instance.PlayAudioAtPosition(sound, 1f, player.transform.GetVector2IntPosition());
    }
}
