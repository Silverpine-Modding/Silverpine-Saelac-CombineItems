using System;
using System.Collections.Generic;
using System.Threading;
using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CombineItems;

internal sealed class CombinationWindow : MonoBehaviour
{
    private static CombinationWindow current;
    internal static bool Active => current != null;

    private readonly CancellationTokenSource cancellation = new();
    private Player player;
    private Inventory inventory;
    private List<Item> inputs;
    private Item result;
    private bool blocked, closed;
    private Transform panel;
    private Button template, confirm, cancel;
    private TextMeshProUGUI title, body, caption;

    internal static void Open(Player player, Inventory inventory, List<Item> inputs)
    {
        ModOverlay overlay = null;
        try
        {
            overlay = ModUi.CreateOverlay(InventoryUI.Instance, "Combine Items", new Vector2(820, 610));
            var window = overlay.Root.AddComponent<CombinationWindow>();
            current = window;
            window.player = player;
            window.inventory = inventory;
            window.inputs = inputs;
            window.blocked = true;
            player.SetInputBlock(true);
            window.Draw(overlay);
            window.Generate();
        }
        catch (Exception error)
        {
            Plugin.Log.LogError(error);
            if (current) current.Close();
            else overlay?.Destroy();
            Plugin.Notify("Could not open the item preview.");
        }
    }

    private void Draw(ModOverlay overlay)
    {
        panel = overlay.Panel.transform;
        var background = overlay.Panel.GetComponent<Image>();
        if (background.sprite) background.color = new Color(.9f, .93f, 1f);
        template = ModUi.GetInventoryButtonTemplate(InventoryUI.Instance);
        var shade = new GameObject("Shade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        shade.transform.SetParent(transform, false);
        shade.transform.SetAsFirstSibling();
        shade.color = new Color(0, 0, 0, 0.68f);
        shade.rectTransform.anchorMin = Vector2.zero;
        shade.rectTransform.anchorMax = Vector2.one;
        shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;

        title = Label("Combine Items", 241, 64, 44, true);
        Label($"Ingredients ({inputs.Count})", 177, 34, 26, true);
        Label(ItemGeneration.Ingredients(inputs), 118, 84, 27, false);
        body = Label("", 0, 134, 30, false);
        caption = Label("Your items stay in your inventory until you confirm.", -150, 54, 24, true);
        cancel = ModUi.CloneButton(template, panel, "Cancel", Close);
        confirm = ModUi.CloneButton(template, panel, "Combine", Commit);
        Place(cancel.transform, 0, -230, 300, 66);
        Place(confirm.transform, 165, -230, 300, 66);
        confirm.gameObject.SetActive(false);
    }

    private TextMeshProUGUI Label(string text, float y, float height, float size, bool accent)
    {
        var label = ModUi.CloneTitle(template, panel, text);
        label.richText = false;
        label.color = accent ? new Color(1f, 0.82f, 0.49f) : Color.white;
        label.enableWordWrapping = true;
        label.enableAutoSizing = true;
        label.fontSizeMin = 19;
        label.fontSizeMax = size;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;
        Place(label.transform, 0, y, 742, height);
        return label;
    }

    private static void Place(Transform target, float x, float y, float w, float h)
    {
        var rect = (RectTransform)target;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(w, h);
        rect.localScale = Vector3.one;
    }

    private async void Generate()
    {
        try
        {
            var item = await ItemGeneration.Generate(inputs, stage => body.text = stage, cancellation.Token);
            if (closed || !this) return;
            if (!Exchange.CanUse(player, inventory, inputs)) { Close(); return; }

            result = item;
            title.text = item.name;
            var quality = item.GetItemComponent<IQualityItemComponent>();
            var magic = item.GetItemComponent<ItemComponent_Enchantment>();
            string traits = (quality == null ? "" : quality.Quality + " ") + item.itemCategory;
            if (magic != null) traits += " of " + magic.enchantmentType;
            string details = item.GetItemComponent<ItemComponent_Letter>()?.GetNPCVisibleAdditionString() ?? item.description;
            body.text = traits + (string.IsNullOrEmpty(details) ? "" : "\n" + details);
            var sprite = item.Sprite;
            if (sprite)
            {
                var icon = new GameObject("Result", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.transform.SetParent(panel, false);
                icon.preserveAspect = true;
                icon.sprite = sprite;
                Place(icon.transform, -295, 0, 108, 108);
                Place(body.transform, 65, 0, 598, 134);
            }
            Label($"Value {item.GetFinalValue()} gold      Bulk {item.bulk:0.##}", -92, 34, 23, false);
            caption.text = $"Use these {inputs.Count} items to make {item.name}?";
            Place(cancel.transform, -165, -230, 300, 66);
            confirm.gameObject.SetActive(true);
        }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception error)
        {
            if (closed || !this) return;
            Plugin.Log.LogError("Item generation failed. " + error);
            Close();
            Plugin.Notify("Could not generate an item. Your ingredients were kept.");
        }
    }

    private void Commit()
    {
        if (closed || result == null || !confirm.interactable) return;
        confirm.interactable = false;
        bool added = false;
        try { added = Exchange.Commit(player, inventory, inputs, result); }
        catch (Exception error) { Plugin.Log.LogError(error); }
        finally { Close(); }
        if (!added) Plugin.Notify("Check the ingredients and your inventory space. No item was created.");
        else Exchange.Announce(player, result);
    }

    private void Update()
    {
        if (!Exchange.IsCurrent(player, inventory) ||
            Input.GetKeyDown(KeyCode.Escape) || (SettingsUI.Instance && Input.GetKeyDown(SettingsUI.Instance.closeMenuKeyCode)))
            Close();
    }

    private void Close()
    {
        if (closed) return;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (closed) return;
        closed = true;
        if (current == this) current = null;
        cancellation.Cancel();
        cancellation.Dispose();
        if (blocked && player) player.SetInputBlock(false);
    }
}
