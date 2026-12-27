# Combine Items 1.1.0

Combine inventory items into one new item using Silverpine’s NPC generation system. Open the player Actions menu or radial wheel to start. No NPC, workbench or recipe pack is required.

[Download Combine Items](https://github.com/Silverpine-Modding/Silverpine-Saelac-CombineItems/releases/latest) · By Saelac and ChatGPT

Requires Silverpine 1.7.3, BepInEx 5, [Modding Tools 1.15.1 or later](https://github.com/Silverpine-Modding/Silverpine-Saelac-Modding-Tools/releases/latest) and a model loaded through Silverpine.

## Play

1. Open **Actions** in the inventory or open the player radial wheel. Choose **Combine Items**.
2. Select at least two items. Each row represents one copy. Click a selected row again to remove it from the recipe. Unequip gear before using it. Sticky items, hidden items, house keys and shed keys are excluded.
3. Choose **Preview**. Silverpine sends the ingredients to its configured model. This can take several requests and use API quota. The prompt includes item names, counts, descriptions, quality, enchantments and details an NPC could see, including letter contents.
4. Choose **Regenerate** to try again with the same items. Each attempt runs the full generation process and can use more API quota. The new preview replaces the old one only after a successful attempt. The model may return a similar or identical result.
5. **Combine** consumes just the selected copies and puts the displayed result in your inventory. **Cancel** or the close-menu key keeps the ingredients. An inference request already in progress can still finish after cancellation.

You can close the inventory before pressing Preview without making any requests. A failed generation or a change in inventory that prevents the exchange leaves the remaining ingredients in place.

## How it works

Both menus draw the same player ability list. Harmony adds the action there. Modding Tools supplies the inventory button template, preview overlay, text and buttons. The plugin uses Silverpine's own multi-select picker and adds no conversation action.

Silverpine 1.7.3's debug `CustomItemGenerator` returns null. This plugin uses the working NPC gift path with a private, inactive recipe context. The NPC inventory stays empty and existing characters and their conversations are untouched.

- Silverpine generates the name. Exact and plural matches take priority. Otherwise `NPCFunction_GiveItem.FindBestMatch` picks a category and compares candidates in batches. The game's generation blacklist applies. Currency and personal keys are excluded.
- The item library supplies the appearance and behavior. `NPCFunction_GiveItem.ModifyItem` handles letters, equipment quality and conditional enchantments. The usual description and custom lore rules apply. Materials and placeable objects keep their library identity.
- For the food redirect, the plugin follows the `NPCFunction_ServeFood` steps for meal data, sprite choice, hunger, sanity, well-fed status and shelf life. It defers the inventory change until confirmation.

The result uses normal game item serialization. Items based on another mod's templates may still need that mod.

## Install or remove

With Silverpine closed, extract the release ZIP beside `Silverpine.exe`. The DLL belongs at `BepInEx/plugins/CombineItems/CombineItems.dll`. To uninstall, remove that folder with the game closed.

## Development

Build with `dotnet build CombineItems.csproj -c Release`. Set `SilverpineGameDir` if the game is outside the usual workspace layout.

For integration tests, place this repository and [AcaciaUnlocked](https://github.com/Silverpine-Modding/Silverpine-Saelac-AcaciaUnlocked) in sibling folders named `CombineItems` and `AcaciaUnlocked` under `Plugin Development` in the game directory. Run `./Tests/Run.ps1` from this repository in PowerShell. The tests use AcaciaUnlocked’s isolation preloader, a temporary game copy and scripted model replies. Use `-Screenshots` to exercise the renderer and capture the UI.

The optional `-WithMods` pass also requires the installed DLLs for Custom Item Loader, Additional Equipment Slots, Companion Party, Show Item, Custom Rumors and Monster Dialogue. The release excludes the test plugin and preloader.
