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
    private bool blocked, closed, generating;
    private Transform panel;
    private Button template, confirm, regenerate;
    private TextMeshProUGUI title, body, stats, caption;
    private Image icon;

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
        stats = Label("", -92, 34, 23, false);
        icon = new GameObject("Result", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        icon.transform.SetParent(panel, false);
        icon.preserveAspect = true;
        icon.enabled = false;
        Place(icon.transform, -295, 0, 108, 108);
        caption = Label("Your items stay in your inventory until you confirm.", -150, 54, 24, true);
        var cancel = ModUi.CloneButton(template, panel, "Cancel", Close);
        regenerate = ModUi.CloneButton(template, panel, "Regenerate", Generate);
        confirm = ModUi.CloneButton(template, panel, "Combine", Commit);
        Place(cancel.transform, -252, -230, 232, 66);
        Place(regenerate.transform, 0, -230, 232, 66);
        Place(confirm.transform, 252, -230, 232, 66);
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
        if (closed || generating) return;
        generating = true;
        confirm.interactable = regenerate.interactable = false;
        try
        {
            if (!CheckIngredients()) return;
            if (!InferenceServerSetupHandler.Instance || !InferenceServerSetupHandler.Instance.modelLoaded)
                throw new InvalidOperationException("No AI model is loaded.");

            // Keep the last successful preview intact until its replacement is ready.
            var progress = result == null ? body : caption;
            var item = await ItemGeneration.Generate(inputs, stage => progress.text = stage, cancellation.Token);
            if (closed || !this || !CheckIngredients()) return;
            ShowResult(item);
            result = item;
        }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception error)
        {
            if (closed || !this) return;
            Plugin.Log.LogError("Item generation failed. " + error);
            if (result != null)
            {
                caption.text = "Regeneration failed. Try again or combine the previous result.";
                return;
            }
            Close();
            Plugin.Notify("Could not generate an item. Your ingredients were kept.");
        }
        finally
        {
            generating = false;
            if (!closed && this) confirm.interactable = regenerate.interactable = result != null;
        }
    }

    private bool CheckIngredients()
    {
        if (Exchange.CanUse(player, inventory, inputs)) return true;
        Close();
        Plugin.Notify("The selected ingredients are no longer available.");
        return false;
    }

    private void ShowResult(Item item)
    {
        var quality = item.GetItemComponent<IQualityItemComponent>();
        var magic = item.GetItemComponent<ItemComponent_Enchantment>();
        string traits = (quality == null ? "" : quality.Quality + " ") + item.itemCategory;
        if (magic != null) traits += " of " + magic.enchantmentType;
        string details = item.GetItemComponent<ItemComponent_Letter>()?.GetNPCVisibleAdditionString() ?? item.description;
        var sprite = item.Sprite;
        int value = item.GetFinalValue();

        title.text = item.name;
        body.text = traits + (string.IsNullOrEmpty(details) ? "" : "\n" + details);
        icon.sprite = sprite;
        icon.enabled = sprite != null;
        Place(body.transform, sprite ? 65 : 0, 0, sprite ? 598 : 742, 134);
        stats.text = $"Value {value} gold      Bulk {item.bulk:0.##}";
        caption.text = $"Use these {inputs.Count} items to make {item.name}?";
    }

    private void Commit()
    {
        if (closed || generating || result == null || !confirm.interactable) return;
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
