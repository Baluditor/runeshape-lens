# Runeshape Lens

Runeshape Lens shows Exalted Orb prices and carry effects for Runeshape Combinations. It also rates Island Rumours in Path of Exile 2.

## Start playing

1. Save **[Runeshape-Lens.exe](https://github.com/Baluditor/runeshape-lens/releases/latest/download/Runeshape-Lens.exe)** somewhere easy to find, such as your desktop. If you already have the file, you can skip the download.
2. Double-click the file. Check your league in the top right, then minimize Lens.
3. In the English version of Path of Exile 2, open **Runeshape Combinations** or hover over an island until you see **Island Rumours**. Press **F10**. Press **Esc** to clear the labels.

Lens runs on 64-bit Windows 10 version 2004 or later and Windows 11 on Intel and AMD PCs. It includes .NET and an English text reader. You need internet access for current prices. The recipe book and island ratings work offline.

To see the last scan or get help, right-click the gold diamond by the clock. You can close Lens and replace the EXE to update it. Your league, shortcut and saved gem prices stay on your PC.

## Share a copy

Send the EXE directly to a friend. The GitHub download requires access to this private repository. Your friend can use the EXE without a GitHub account or the original price helper. This build has no publisher signature. Windows may show a [SmartScreen warning](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation). Share the original file and check that its SHA-256 matches the checksum on the [release page](https://github.com/Baluditor/runeshape-lens/releases/latest) if you have any doubt about the copy.

## Scan on demand

With Path of Exile 2 in front, press **F10** to take one snapshot. **Shift+F10** does the same thing. Holding the key down won't repeat the scan. Use the gold key button to change the shortcut.

Lens reads the game screen only when you press the shortcut. Hovering, scrolling and switching windows never trigger a capture. Use **Pause** in the tray menu to disable the shortcuts.

## Rate an Expedition

Hover over an island until the Uncharted Waters panel shows **Island Rumours**. Press **F10** for each island.

Lens puts a grade, map and effect beside each rumour in screen order. Green shading marks the highest confirmed grade when at least two rows match. A question mark means the handwriting was unclear. The logbook under **Consumes** has no effect on the ratings.

Double-click the gold diamond in the system tray to review a scan. Choose **All ratings** to browse the full list, or **Expeditions** from the price view. Search by rumour, map, effect, boss, saga or grade. Clear the search to return to the previous list. **Prices** switches back to item prices.

The app includes the 24 ratings from [the Expedition sheet](https://docs.google.com/spreadsheets/d/16YU8mSS7TdLPdmOunVjiPn_NrKVGfcnMkuMQDy8jgZA/edit?gid=0#gid=0) as of December 17, 2026. They work offline and do not sync with later edits. The grades reflect the author's preferences. The app keeps boss rumours and saga items separate. For example, Stardrinker gets an A and Uhtred's Saga gets a B+. When a named saga appears in Runeshape Combinations, its grade appears beside its market price.

## Price a list

1. Open **Runeshape-Lens.exe**. If the gold diamond is already in your system tray, the shortcut is ready.
2. Check the league in the top right. On first launch the app reads the old helper's league, if available. No calibration is needed.
3. In the game, open Runeshape Combinations and move any tooltip off the list. Press **F10** once and again after scrolling.

The labels show stack totals in Exalted Orbs. Green marks the highest total among current, exact matches. The overlay lets clicks through. A left or right click, scrolling, Esc or switching windows clears the labels. The labels also disappear after 20 seconds.

Double-click the gold diamond to review the last scan. Hover over a row to see the text the reader found. Use **Find a price** to search by name or enter a stack such as `6x Armourer's Scrap`. Clear the search to return to the last scan. Click the gold key button to change the shortcut.

Minimizing keeps the app in the system tray. Closing the window exits. Double-click the EXE to reopen it. Nothing starts automatically with Windows.

## See what a Verisium Remnant carries

Press **F10** with the whole reward list visible, including the gold frames around the runes. Beside each price, Lens shows which runes carry over to later explosions. The small gold numbers count slots from the left. For example, with slots 1 and 3 in gold, **3× Exalted Orb** carries **Adaptive** and **Soul**. These effects do not change the price or the green highlight.

Lens checks the frames in the same snapshot and looks up the [recipe and effects](https://poe2db.tw/us/Runeshape_Combinations) by reward and stack size. The descriptions summarize the effects. They do not predict empowered values. Hover over the row in the Lens window for details.

Unique Jewellery has no fixed price, so it can show carries alongside **No quote**. **Check rune** means Lens saw a gold frame but could not confirm the recipe. A cropped or obscured frame can leave a carry out of the list.

## Check skill and support gems

The game labels named gems with `Skill:` or `Support:` and usually leaves out the quantity. Lens counts a single gem when the name matches a recipe. The exchange feeds omit many of these gems.

In the Lens window, double-click a gem or select it and press Enter to open the official trade site. The search uses the selected league and covers all gem levels. Check the level and quality before comparing prices. You can also find a gem by typing its name in the search box.

Right-click a gem or press F2 in the list to record an asking price per gem. Use a value such as `1 regal`, `1 ex`, `2 chaos` or `1.5 div`. Lens labels these prices **Ask** and shows when you recorded them. They expire after 24 hours and require a manual update. Lens keeps them separate by league and by the level shown on the reward. A listing for a gem without a visible level won't appear on a level 20 reward. Only current exchange prices qualify for the green highlight.

## If prices are missing

- **No response to F10**. Check that the app is running and shows **Pause**. The shortcut works only with the game in front. If another program has the key, choose a different one. Use borderless or windowed mode.
- **No reward rows found**. Check the list is visible. Try **Open image**, drag a screenshot into the window or paste one with Ctrl+V. **Try example** reads a ten-row screenshot if the original helper's documentation is installed.
- **Check text** or **Check name**. Compare the label with the game. A question mark beside a name indicates an approximate match. If the quantity is unclear, the app shows only a unit price. It requires the exact type and level for an uncut gem.
- **No quote**. The item was recognized, but the selected league has no usable price for it. Check the price status at the bottom of the window. Hover over a warning for details.
- **Cached**. The last successful check is over an hour old. The app drops quotes after 24 hours. An Exalted Orb always counts as 1 ex.

## Data and scope

Lens looks for the rumour heading or the bottom edges of parchment strips before running OCR. It retries hard-to-read text on the same image using Windows OCR when available and a built-in English copy of Tesseract. A single scan can also read text without the row borders. Screenshots stay in memory. The app sends no inputs to the game.

The app requests the available leagues and five [poe.ninja exchange feeds](https://poe.ninja/docs/api). They cover currency, runes, Verisium, uncut gems and Expedition. Quotes are estimates. Lens checks hourly and stores settings, saved asks and separate league caches under `%LOCALAPPDATA%\Runeshape Lens`. It includes a [local copy of the recipes](recipes.json) from [PoE2DB](https://poe2db.tw/us/Runeshape_Combinations) to recognize rewards even during a price outage. Opening trade listings sends the gem name and league to the official trade site through your browser.

For Island Rumours, Lens finds the blue-grey heading on parchment and checks the handwriting at several sizes in the same snapshot. It needs the heading and rumour rows on screen. It works without the World label. Lens is independent of Grinding Gear Games.

## Build and test

Only developers need the following tools. To run the source on Windows with English OCR, install the .NET 10 SDK and run these commands from the project directory.

```powershell
dotnet run -c Release
dotnet run --project Checks -c Release
```

For a portable release, use PowerShell 7, CMake 3.31, Ninja and the x64 MinGW-w64 compiler distribution with its licences directory. The tested compiler was GCC 15.2 from MinGW-Builds. Keep the compiler's bin directory on PATH.

```powershell
.\Build-Portable.ps1
```

The script verifies the source downloads, builds the native reader and bundles the English model. It includes the .NET 10.0.16 runtime. Pass `-Runtime` with a newer .NET 10 patch version to update it. The script runs the EXE in a separate directory with an empty extraction cache, checks the reader on a generated label and checks the recipe and rating data. Only a passing build goes to `dist\Runeshape-Lens.exe`. Upload that file and `dist\SHA256SUMS.txt` as release assets.

Source builds use Windows OCR and the bundled reader when built. Without the bundle they can fall back to a local Tesseract installation. Test the built-in reader alone by adding `--bundled` to the screenshot checks. The `--verify-bundle` option on the EXE runs the offline check and returns exit code 0 on success. Use the tray menu to read third-party notices.

To run the screenshot checks with the original helper installed, use the commands below. The second command tests a separate off-screen window, the hotkey, focus and click-through behavior. It uses the local price cache. The last command checks the running Steam client's window title and size without capturing it.

```powershell
dotnet run --project Checks -c Release -- --examples --scales
dotnet run --project Checks -c Release -- --view "$env:LOCALAPPDATA\PoeAncientsPriceHelper\current\docs\calibrate.png"
dotnet run --project Checks -c Release -- --window
```

For another screenshot, pass its path after `-- --details`. Save the first screenshot from [issue 55](https://github.com/pedro-quiterio/PoeAncientsPriceHelper/issues/55) as `short.png` to check the two priced stacks, Unique Jewellery and the three slot 3 carries.

Use `--carry-panel --scales` with the four-row screenshot showing Unique Jewellery, Greater Jeweller's Orb, Cyclonic Alloy and 3× Exalted Orb. This checks both gold slots, stack prices and row positions at five sizes. Use `--gem-panel --scales` with the six-row gem screenshot to check slot 2.

Use `--island --scales` with the Wild roaming free, Unknown ruins and Sulphite! screenshot to check all three grades at five sizes. The original 1069 × 845 crop also exercises left, centre and right placement at 2560 × 1440, shorter lists and obscured text. Use `--view --preview` to test the dashboard and overlay while another instance holds F10.
