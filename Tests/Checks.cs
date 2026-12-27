using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CombineItems.Tests;

[BepInPlugin("silverpine.combineitems.checks", "Combine Items checks", "1.1.0")]
[BepInDependency(Plugin.Id)]
public sealed class Checks : BaseUnityPlugin
{
    private static string report, scenario;
    private static bool rejectHammer, screenshots;
    private static readonly List<string> prompts = new();
    private static TaskCompletionSource<string> pending;

    private void Awake()
    {
        if (!File.Exists(Path.Combine(Paths.GameRootPath, "combine-items-test.instance"))) return;
        report = Path.Combine(Paths.GameRootPath, "checks.txt");
        if (Path.GetFullPath(Application.persistentDataPath) != Path.Combine(Paths.GameRootPath, "TestData"))
        {
            File.WriteAllText(report, "FAIL save isolation");
            Application.Quit(2);
            return;
        }
        var harmony = new Harmony("silverpine.combineitems.checks");
        HarmonyMethod Hook(string name) => new(typeof(Checks), name);
        harmony.Patch(AccessTools.Method(typeof(InferenceServerSetupHandler), "SetUp"), prefix: Hook(nameof(Skip)));
        harmony.Patch(AccessTools.Method(typeof(InferenceServerSetupHandler), "GenerateSimpleLowTemp"), prefix: Hook(nameof(Respond)));
        screenshots = File.Exists(Path.Combine(Paths.GameRootPath, "screenshots.instance"));
        if (!screenshots)
            foreach (var name in new[] { "GetBestPreview", "GetPreview", "GetRenderTexture" })
                harmony.Patch(AccessTools.Method(typeof(SpinningItemManager), name), prefix: Hook(nameof(Skip)));
        harmony.Patch(AccessTools.Method(typeof(InventoryUI), "Start"), postfix: Hook(nameof(Begin)));
        harmony.Patch(AccessTools.Method(typeof(Inventory), "TryAddItem"), prefix: Hook(nameof(Allow)));
    }

    private static bool Skip() => false;
    private static bool Allow(Item item) => !rejectHammer || item.name != "Hammer";
    private static bool Respond(List<string> dialog, string prefill, ref Task<string> __result)
    {
        string q = dialog.Single();
        prompts.Add(q);
        if (scenario == "delay") { __result = pending.Task; return false; }
        if (prefill == "Item Name: ") __result = Task.FromResult(scenario);
        else if (q.StartsWith("Categories:")) __result = Task.FromResult(scenario == "Orchard Cake" ? "Food" : "Weapon");
        else if (q.StartsWith("Items:")) __result = Task.FromResult(q.Contains("\nIron Sword\n") ? "Iron Sword" : q.Split('\n')[2]);
        else if (q.Contains("quality levels")) __result = Task.FromResult("{\"answer\":\"Very High Quality\"}");
        else if (q.Contains("name of the enchantment") || q.Contains("possible enchantments")) __result = Task.FromResult("{\"answer\":\"Warding\"}");
        else if (q.Contains("enchanted?")) __result = Task.FromResult("{\"answer\":\"yes\"}");
        else if (prefill == "Description: A ") __result = Task.FromResult("blade glints with flecks of silver.");
        else if (prefill == "Sender: ") __result = Task.FromResult("Rowan.");
        else if (prefill == "Contents: ") __result = Task.FromResult("A letter sealed in gold.");
        else if (q.Contains("meal_size")) __result = Task.FromResult("{\"food_name\":\"Orchard Cake\",\"food_description\":\"A fragrant cake.\",\"meal_size\":75,\"complexity\":40}");
        else if (q.StartsWith("Sprites:")) __result = Task.FromResult("Sweetroll");
        else if (q.Contains("edible at room temperature")) __result = Task.FromResult("4");
        else throw new Exception("Unexpected prompt " + q);
        return false;
    }

    private static void Begin() => ActionQueue.Instance.StartCoroutine(Guard(Run()));
    private static T Read<T>(object obj, string name) => (T)AccessTools.Field(obj.GetType(), name).GetValue(obj);
    private static void Record(string result) => File.AppendAllText(report, result + Environment.NewLine);
    private static void Check(bool ok, string test)
    {
        if (!ok) throw new Exception(test);
        Record("PASS " + test);
    }

    private static IEnumerator Guard(IEnumerator run)
    {
        float deadline = Time.realtimeSinceStartup + 75;
        while (true)
        {
            try
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException();
                if (!run.MoveNext()) break;
            }
            catch (Exception e)
            {
                Record("FAIL " + e);
                Application.Quit(1);
                yield break;
            }
            yield return run.Current;
        }
        Record("PASSED");
        Application.Quit();
    }

    private static void Snapshot(string name, Component subject)
    {
        var canvas = subject.GetComponentInParent<Canvas>().rootCanvas;
        string path = Path.Combine(Paths.GameRootPath, name);
        // The disposable player runs in batch mode. Capture just this UI canvas
        // on an isolated layer, restoring its original host before the next input.
        var camera = new GameObject("Temporary capture").AddComponent<Camera>();
        var rt = new RenderTexture(Screen.width, Screen.height, 24);
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var nodes = canvas.GetComponentsInChildren<Transform>(true);
        var layers = nodes.Select(n => n.gameObject.layer).ToArray();
        var mode = canvas.renderMode;
        var old = canvas.worldCamera;
        var distance = canvas.planeDistance;
        try
        {
            foreach (var node in nodes) node.gameObject.layer = 30;
            camera.cullingMask = 1 << 30;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.22f, .23f, .21f);
            camera.targetTexture = rt;
            camera.transform.position = new Vector3(0, 0, -2000);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 8;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path + ".png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            canvas.renderMode = mode;
            canvas.worldCamera = old;
            canvas.planeDistance = distance;
            for (int i = 0; i < nodes.Length; i++)
                if (nodes[i]) nodes[i].gameObject.layer = layers[i];
            camera.targetTexture = null;
            rt.Release();
            UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(image); UnityEngine.Object.Destroy(camera.gameObject);
        }
    }

    private static IEnumerator Run()
    {
        while (!MainMenuUI.Instance || !MainMenuUI.Instance.GetComponent<CanvasGroup>().interactable ||
               Read<List<string>>(MainMenuUI.Instance, "customContentErrors") != null) yield return null;
        foreach (var def in CustomContentDefinition_NPC.loaded.Values) def.enabled = false;
        Read<Button>(MainMenuUI.Instance, "newGameButton").onClick.Invoke();
        Read<TMP_InputField>(MainMenuUI.Instance, "nameInputField").text = "Rowan";
        Read<Button>(MainMenuUI.Instance, "finishButton").onClick.Invoke();
        while (MainMenuUI.Instance.IsOpen() || BlackScreen.Instance.IsActive()) yield return null;
        for (int i = 0; i < 15; i++) yield return null;
        if (DialogBox.Instance.isOpen) DialogBox.Instance.CloseBox();
        var ui = InventoryUI.Instance;
        var pause = PauseMenuManager.Instance;
        var player = Player.Instance;
        var pack = player.worldInventory.inventory;
        var npcRegistry = NeuralNPC.neuralNPCs.ToArray();
        var gold = pack.gold;
        var model = InferenceServerSetupHandler.Instance;
        model.modelLoaded = true;
        pack.allowEncumbered = true;
        Item Add(string name)
        {
            var item = ItemLibrary.GetItemByName(name, true);
            item.inventory = pack;
            pack.items.Add(item);
            return item;
        }
        var ore1 = Add("Iron Ore");
        var ore2 = Add("Iron Ore");
        var spare = Add("Iron Ore");
        var ring = Add("Gold Ring");
        ring.description = "Silver veins glimmer.";
        ring.SetQuality(Quality.Superior);
        ring.AddItemComponent(new ItemComponent_Enchantment(ItemComponent_Enchantment.EnchantmentType.Warding));
        var plank = Add("Plank");
        var nails = Add("Nails");
        var food1 = Add("Apple Strudel");
        var food2 = Add("Sweetroll");
        var worn = Add("Gold Ring");
        player.equippedItems[EquipmentSlotType.Ring] = worn;

        var ability = player.GetPlayerAbilities().Single(a => a.Name == "Combine Items");
        Check(ability.Icon && player.GetPlayerAbilities().Count(a => a.Name == ability.Name) == 1, "One action with icon");
        var wheel = RadialMenuUI.Instance;
        wheel.OpenAndDraw(player.GetPlayerAbilities().Select(a => new ListUIItem_Generic(a.Name, a.Icon, a.Suffix, a.Callback)).ToList());
        var entry = wheel.GetComponentsInChildren<TextMeshProUGUI>().Single(t => t.text == ability.Name);
        entry.transform.parent.Find("Background").GetComponent<Button>().onClick.Invoke();
        var use = Read<Button>(ui, "useButton");
        Button Row(Item i)
        {
            var row = Read<IList>(ui, "itemFieldInfos").Cast<object>().Single(r => Read<Item>(r, "item") == i);
            return Read<GameObject>(row, "itemFieldGameObject").GetComponent<Button>();
        }
        void Select(params Item[] items) { foreach (var item in items) Row(item).onClick.Invoke(); }
        GameObject Window() => GameObject.Find("Combine Items Canvas");
        Button Choice(string label) => Window().GetComponentsInChildren<Button>()
            .Single(b => b.GetComponentInChildren<TextMeshProUGUI>().text == label);
        bool Shows(string text) => Window().GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.text == text);
        void Preview(string name, params Item[] items)
        {
            scenario = name;
            prompts.Clear();
            ability.Callback();
            Select(items);
            use.onClick.Invoke();
        }
        Check(ui.open && pause.exclusiveMode && !use.interactable && !Row(worn).interactable, "Wheel opens picker, worn gear disabled");
        Select(ore1);
        Check(!use.interactable, "Cannot submit fewer than two copies");
        pause.Close();
        Check(!player.IsInputBlocked() && prompts.Count == 0, "Close picker without spending or generating");

        pause.Toggle();
        var abilities = pause.GetComponent<AbilityUI>();
        int tab = Array.IndexOf(Read<GameObject[]>(pause, "roots"), abilities.Root);
        Read<Button[]>(pause, "buttons")[tab].onClick.Invoke();
        var label = GenericListUI.Instance.GetComponentsInChildren<TextMeshProUGUI>().Single(t => t.text == ability.Name);
        label.GetComponentInParent<Button>().onClick.Invoke();
        Check(ui.open && pause.exclusiveMode, "Player Actions list opens picker");
        Select(ore1, ore2, ring, plank, plank);
        Check(use.interactable && use.GetComponentInChildren<TextMeshProUGUI>().text == "Preview (3)", "Deselecting keeps remaining rows confirmable");
        if (screenshots)
        {
            for (int i = 0; i < 6; i++) yield return null;
            Snapshot("picker", use);
        }
        scenario = "Hammer";
        int count = pack.items.Count;
        pack.maxItems = count;
        use.onClick.Invoke();
        yield return null;
        Check(Window() && Shows("Hammer") && Choice("Combine").interactable && pack.items.Count == count && player.IsInputBlocked(), "Preview without spending");
        var previewWindow = Window();
        var regenerate = Choice("Regenerate");
        var commit = Choice("Combine");
        var originalPack = pack.items.ToArray();
        int controls = Window().GetComponentsInChildren<Transform>(true).Length;
        pending = new TaskCompletionSource<string>();
        scenario = "delay";
        regenerate.onClick.Invoke();
        regenerate.onClick.Invoke();
        commit.onClick.Invoke();
        Check(prompts.Count == 2 && prompts.First() == prompts.Last() && Shows("Hammer") &&
            !regenerate.interactable && !commit.interactable && Choice("Cancel").interactable &&
            pack.items.SequenceEqual(originalPack), "Regenerate repeats the same recipe once and blocks overlapping requests and commits");
        scenario = "2x star blade";
        pending.SetResult(scenario);
        yield return null;
        Check(Window() == previewWindow && Shows("Star Blade") && !Shows("Hammer") && regenerate.interactable &&
            commit.interactable && controls == Window().GetComponentsInChildren<Transform>(true).Length &&
            pack.items.SequenceEqual(originalPack), "Replacement updates a single preview without spending or reopening the picker");
        if (screenshots)
        {
            Snapshot("preview", Choice("Combine"));
        }
        Check(prompts.First().Contains("Iron Ore x 2") && prompts.First().Contains("Superior Gold Ring of Warding") &&
            prompts.First().Contains("Silver veins glimmer.") && !prompts.First().Contains("Plank"), "Prompt uses selected copies, description and enchantment");
        Check(prompts.Any(q => q.StartsWith("Categories:")) && prompts.Any(q => q.StartsWith("Items:")) &&
            prompts.All(q => !q.Contains("Ritual Dagger")) &&
            prompts.Any(q => q.Contains("quality levels") && q.Contains("Star Blade") && !q.Contains("None is giving")), "Native matching, quality and recipe context");
        scenario = "";
        regenerate.onClick.Invoke();
        Check(Shows("Star Blade") && regenerate.interactable && commit.interactable && pack.items.SequenceEqual(originalPack),
            "Failed regeneration preserves the previous result and both actions");
        commit.onClick.Invoke();
        commit.onClick.Invoke();
        var sword = pack.items.Single(i => i.name == "Star Blade");
        Check(pack.items.Count == count - 2 && pack.ContainsItem(spare) && !pack.ContainsItem(ore1) &&
            !pack.ContainsItem(ore2) && !pack.ContainsItem(ring) && player.IsItemEquipped(worn) &&
            !player.IsInputBlocked() && pack.items.All(i => i == sword || originalPack.Contains(i)),
            "Only the last successful result is granted for the selected copies in a full inventory");
        Item saved = sword.DeepClone();
        Check(saved.GetItemComponent<ItemComponent_MeleeWeapon>().Quality == Quality.Superior &&
            saved.GetItemComponent<ItemComponent_Enchantment>().enchantmentType == ItemComponent_Enchantment.EnchantmentType.Warding &&
            saved.GetItemComponent<ItemComponent_CustomLore>() != null && saved.description == "A blade glints with flecks of silver." &&
            saved.GetItemComponent<ItemComponent_VendorItem>() == null, "Serialized weapon retains quality, magic and custom lore");
        yield return null;
        Preview("Hammer", plank, nails);
        Check(prompts.Count == 1, "Exact template keeps native description");
        scenario = "Moonlit Letter";
        Choice("Regenerate").onClick.Invoke();
        scenario = "Orchard Cake";
        Choice("Regenerate").onClick.Invoke();
        Check(Shows("Orchard Cake") && !Shows("Moonlit Letter") && prompts.Count(q => q == prompts.First()) == 3 &&
            Window().GetComponentsInChildren<Transform>(true).Length == controls, "Multiple rerolls reuse controls across tool, letter and food results");
        Choice("Cancel").onClick.Invoke();
        Check(pack.ContainsItem(plank) && pack.ContainsItem(nails) && !player.IsInputBlocked(), "Cancel preview keeps ingredients");
        Preview("Hammer", plank, nails);
        rejectHammer = true;
        Choice("Combine").onClick.Invoke();
        rejectHammer = false;
        Check(pack.ContainsItem(plank) && pack.ContainsItem(nails) && pack.items.Count == count - 2 && !player.IsInputBlocked(),
            "Inventory refusal restores both original copies");
        if (File.Exists(Path.Combine(Paths.PluginPath, "CustomItemLoader.dll")))
        {
            var compass = Add("Moonstone Compass");
            Preview("Hammer", compass, spare);
            Check(prompts.Single().Contains("Moonstone Compass") && prompts.Single().Contains("A needle of polished moonstone."),
                "Custom Item Loader ingredient name and description");
            Choice("Cancel").onClick.Invoke();
            Check(player.GetPlayerAbilities().Any(a => a.Name == "Tell Rumor") && player.GetPlayerAbilities().Count(a => a.Name == ability.Name) == 1,
                "Custom Rumors action coexists with Combine Items");
        }
        pending = new TaskCompletionSource<string>();
        Preview("delay", plank, nails);
        Check(!UtilityFunctions.GetGameObjectsWithComponent<ISerializableMonoBehavior>().Any(obj => obj.name == "Combine Items - recipe"),
            "The temporary crafting context is invisible to the save system");
        Choice("Cancel").onClick.Invoke();
        pending.SetResult("Iron Sword");
        yield return null;
        while (ActionQueue.Instance.turnBeingProcessed) yield return null;
        Check(!Window() && pack.ContainsItem(plank) && prompts.Count == 1 && !player.IsInputBlocked(), "Late model answer ignored after cancel");
        Preview("Hammer", plank, nails);
        pending = new TaskCompletionSource<string>();
        scenario = "delay";
        Choice("Regenerate").onClick.Invoke();
        Choice("Cancel").onClick.Invoke();
        Check(!Window() && !player.IsInputBlocked(), "Cancelling regeneration releases the input block immediately");
        pending.SetResult("Iron Sword");
        yield return null;
        // On the next frame the game may independently block input for a turn.
        while (ActionQueue.Instance.turnBeingProcessed) yield return null;
        Check(!Window() && pack.ContainsItem(plank) && pack.ContainsItem(nails) && prompts.Count == 2 && !player.IsInputBlocked(),
            "Cancel during regeneration discards a late result without spending");
        Preview("Hammer", plank, nails);
        SerializationManager.loadingSave = true;
        yield return null;
        yield return null;
        SerializationManager.loadingSave = false;
        Check(!Window() && pack.ContainsItem(plank) && !player.IsInputBlocked(), "Save transition invalidates preview and releases player input");
        Preview("", plank, nails);
        Check(!Window() && pack.ContainsItem(plank) && pack.ContainsItem(nails) && !player.IsInputBlocked(), "Failed inference preserves items and input");
        Preview("Hammer", plank, nails);
        pack.RemoveItem(nails);
        Choice("Combine").onClick.Invoke();
        Check(pack.ContainsItem(plank) && !player.IsInputBlocked(), "Missing ingredient aborts exchange");
        pack.TryAddItem(nails);
        Preview("Hammer", plank, nails);
        pack.RemoveItem(nails);
        Choice("Regenerate").onClick.Invoke();
        Check(!Window() && prompts.Count == 1 && pack.ContainsItem(plank) && !player.IsInputBlocked(),
            "Missing ingredient prevents a new inference request");
        pack.TryAddItem(nails);
        model.apiMode = true;
        Preview("Moonlit Letter", plank, nails);
        Choice("Combine").onClick.Invoke();
        var letter = pack.items.Single(i => i.name == "Moonlit Letter").DeepClone();
        Check(letter.GetItemComponent<ItemComponent_Letter>().GetNPCVisibleGiveItemString().Contains("Rowan and reads: \nA letter sealed in gold."), "Native letter sender and content survive serialization");
        Preview("Orchard Cake", food1, food2);
        Choice("Combine").onClick.Invoke();
        var food = pack.items.Single(i => i.name == "Orchard Cake").DeepClone();
        var edible = food.GetItemComponent<ItemComponent_Edible>();
        Check(food.itemCategory == ItemCategory.Food && food.spriteName == food2.spriteName &&
            Read<int>(edible, "hungerLoss") == 40 && Read<int>(edible, "sanityGain") == 11 && Read<bool>(edible, "wellFed") &&
            Read<int>(food.GetItemComponent<ItemComponent_Expirable>(), "turnsToExpire") == 11520,
            "Serve Food redirect, sprite, meal size, complexity and four-day expiration");
        yield return null;
        Check(NeuralNPC.neuralNPCs.SequenceEqual(npcRegistry) && !NeuralNPC.currentActiveDialogNeuralNPC && gold == pack.gold,
            "NPC registry, dialogue and gold unchanged");
        bool native = false;
        ui.StartMultiSelectionMode(i => true, list => native = list.Count == 1);
        Select(sword);
        Check(use.interactable && use.GetComponentInChildren<TextMeshProUGUI>().text == "Select", "Other inventory pickers unchanged");
        use.onClick.Invoke();
        Check(native && !player.IsInputBlocked(), "Other picker can still submit one item");
    }
}
