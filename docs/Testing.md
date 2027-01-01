# Additional tests and reference data

## Desktop layout

The offline suite renders every sidebar page at two sizes and exercises creating, editing and copying a vendor filter with an in-memory profile. To save previews locally, build with `.\Build.ps1 -SettingsTest` and run `.\Tests\SettingsTest.exe --preview`. Images go into `.build\Preview`. The test uses the starter settings and does not read your clipboard, start a scan or register game shortcuts.

## PoE2 Trade Tiers

The standalone Tampermonkey script uses equipment names, bases, English modifier lines and tier ranks from `Tools/TradeTiers/tiers.json`. Edit `Tools/TradeTiers` and increment the userscript version in `build.mjs` when publishing changes. Run the following from the repository root with Node 18 or newer.

```powershell
node Tools/TradeTiers/lookup.test.cjs
node Tools/TradeTiers/build.mjs
node Tools/TradeTiers/build.mjs --check
```

Open `Tools/TradeTiers/fixture.html` locally to try the controls. Append `#test` to its file URL for automatic checks covering new rows, replacing the search panel, COUNT, weights, local and global modifiers, base selection, manual edits and Undo. Keep the base selector and advanced filters in sibling search bars, as on the trade site. Adding Cold and Lightning to COUNT after setting Fire must produce two new pickers without another input event. To verify matching against local copies of the English trade metadata, pass paths to the stats and filters JSON files as two extra arguments to `lookup.test.cjs`. Neither file is required at runtime.

On an English PoE2 trade page, choose One-Handed Sword and add **#% increased Attack Speed (Local)**. The first tab, **Tier or better**, should be active. Selecting T1+ should set the minimum to 26 and leave the maximum blank. Switch to the second tab, **Exact tier**, and select T1 to set 26–28.

Add Fire, Cold and Lightning damage to a Count group with a minimum of 1. **Make all T1** should default to **Tier or better** and set only the minimums to 110.5, 91 and 101.5. Choose **Exact tier** in the bulk controls and repeat to set 110.5–127.5, 91–102 and 101.5–123 respectively, keeping Count at 1. Select T2 in **Other tier**, manually edit Cold, then **Undo bulk**. Only Fire and Lightning should revert. Switch to **All groups** and **Tier or better** and verify local speed also updates. Check that manual edits persist and that the script never submits a search.

The [data generator](../Tools/TradeTiers/build-data.mjs) reads pinned Craft of Exile sources and checks their hashes. It writes the tier records to `Tools/TradeTiers/tiers.json` and a separate base-to-family map for the loot filter to `src/Resources/GearFamilies.tsv`. The desktop app embeds only the map.

Run `node Tools/TradeTiers/build-data.mjs --check` to verify both files. For offline verification, add `--cache <folder>` with the original `data.json` and `english.json` files. Review the source changes before updating the pins. Omit `--check` to regenerate the data, then rebuild and test Trade Tiers and run the overlay tests.

## Overlay tests

Run `.\Tests\RunTests.ps1` from the root directory for the automated suite. The screenshot examples below use your own local captures. These images are optional and are excluded from the repository.

The settings tests cover shortcut conflicts, saved preferences, log retention, exception privacy and verification guards. The stash tests compare the original grid to the same grid with badges, a closed panel and a changed tab. The optional `--tabs` replay checks the same behavior on real panels.

Shortcut tests use simulated Windows keyboard packets, key states and message delivery. They exercise all selectable scan keys, short taps, disabled or unavailable keys, modifiers, repeated presses, focus changes, delayed messages and clock rollover. Check that a plain key with a missing shortcut message produces one scan and that an immediate Ctrl+Alt retry never produces a second scan.

The Hotkeys tests cover migration, rebinding F5 and Ctrl+Space, duplicate assignments, fixed shortcuts, saving and restoring defaults. Chat Seller tests simulate physical presses and chat actions separately. They check repeat suppression, switching windows, disabled input, late paste or Enter completion, and log privacy. The automated tests never send chat messages.

Check pause and resume with simulated drafts for both a channel join and a listing. During a pause, the step key should pass through to the game, and retry and skip should leave the channel unchanged. After resuming, the next step should paste the same line again. A draft prepared before the pause must never count as confirmed.

For a live check, start Chat Seller with Space enabled and switch back to PoE2 with chat closed. One tap should paste the join command without dodging. Hold Space and confirm it does not send. Switch out of PoE2, close any open draft in game with Esc, then verify the next press pastes again. After stopping the rotation Space should work normally. Repeat with separate plain keys for Chat Seller, vendor filters and stash scans. Check **Debug Log** for focus, capture and input results.

Slot verification tests simulate clipboard changes before and after a keyboard callback, including stale data, switched slots, other applications and duplicate signals. The Essence test verifies the stack count and subtotal after copying a previously unreadable item. The tests for copies without an owner cover exact tier matching, unknown slots, missing stack counts and previously verified rows.

For a live smoke test, set the scan key to F8 and verify key to F9. Try both F8 and Ctrl+Alt+F8 in separate scans. Wait for prices, hover a stack and press F9 once, then test native Ctrl+C. Change tabs during pricing and after results appear. Close the stash and confirm the badges and summary disappear. Check **Debug Log** for the registered keys, scan results and verification events. Restore your preferred keys afterward.

The offline update tests simulate GitHub responses, corrupt downloads, cancellations and installer launches. The Windows release workflow separately runs the installer on a clean runner. It checks that setup waits for the overlay to exit, reopens it on a user-initiated update and preserves the settings file.

For an offline Ritual check, run `.\Build.ps1 -RitualTest` and then `.\Tests\RitualTest.exe`. Pass a game screenshot as the first argument to print recognized positions, quantities and names. The build embeds `Ritual.idx`, which stores matching data and labels without prices or source images. To update the index, compile `Tools\BuildRitualIndex.cs` with `src\RitualIcons.cs` and references to System.Drawing and System.Web.Extensions. Its arguments are the Scout Items JSON file, the folder of PNG references named by item ID and the output index path.

To replay the nine-reward Favours reference and spent reroll, run `.\Tests\RitualTest.exe --favours <1449.png> <1142.png>`. This checks item positions, stack counts, pending and final badges across nine window sizes, plus an ultrawide reroll.

Ritual tests also cover Ctrl+C without a reported clipboard owner, a 2×3 sword split into five prompts, adjacent stacks, unrelated item text, tooltip coverage and closing the grid while labels remain on screen. To replay the cropped sword reference with a simulated copy and local quotes, run `.\Tests\RitualTest.exe --ritual-hover <sword.png>`. The reference captures are private and optional.

In the game, scan Favours with the regular key and again with Ctrl+Alt plus that key. Verify an uncertain reward with Ctrl+C. Check the log for a successful verification even when no quote exists. Close Favours both while prices are loading and after they appear. Confirm that the summary and all badges clear and stay gone. Open a new board and verify that a reroll still refreshes the results.

For an offline Expedition check, run `.\Build.ps1 -ExpeditionTest` and then `.\Tests\ExpeditionTest.exe`. This also tests page dismissal, simulated trade responses, level-specific pricing, caching, cancellation and rate limits. Pass a game screenshot as the first argument to see the recognized rewards. Additional arguments are the expected labels, one quoted string per revealed row. Use `--runeshapes <image.png>` for the first page with six level-20 choices, `--scrolled <image.png>` for the eleven-row scrolled page or `--wrapped <image.png>` for the two-line rune capture. Each checks multiple sizes. The wrapped test also checks different names, quantities and automatic recovery from obscured text.

After building the Expedition tests, run `.\Tests\ExpeditionTest.exe --idle` to check idle market traffic and cancellation with intercepted requests. This runs in a separate process without contacting any market provider.

For an offline buff check, run `.\Build.ps1 -InfusionTest` and then `.\Tests\InfusionTest.exe`. This tests ring layouts, saved settings, Frenzy counters, Sand countdowns, Rage bars and Glory icon matching with generated samples. To test a game screenshot, use `.\Tests\InfusionTest.exe .\sample.png 2 1 --fire 3 --frenzy 2 --sand 16` for two Ice, one Lightning, three Fire, two Frenzy Charges and 16 seconds of Sand. All three flags are optional. For a crop starting at the top of the client, add the original client height after the Lightning count. Include the full timer plate for `--sand`. The screenshot check reads the first two buff rows when available.

The infusion tests also check Shroud readiness, cooldown shading, tracker selection and badge spacing. To replay the original 351×173 ready skill bar and 98×82 cooldown crops, run `.\Tests\InfusionTest.exe --shroud-replay <ready.png> <cooldown.png>`. This checks both states at 19 display heights with small position shifts and rejects the other seven skill slots. Keep the captures local.

For Eclipse, run `.\Tests\InfusionTest.exe --eclipse-replay <ready.png> <dim.png>` with the local 74×88 ready and 72×75 unavailable crops. This checks both states at 19 heights with horizontal and vertical shifts.

For Verisium Remnants, run `.\Tests\InfusionTest.exe --verisium-replay <buff.png>` with the local 88×119 crop showing **0:14**. The replay checks both buff rows at 14 heights with three scaling methods. At 720p it also accepts the icon with unreadable digits. Offline tests cover expiry, interrupted readings and badge spacing alongside Sand, Shroud and Eclipse.

For Tear Through Reality, the offline tests cover the charge digits, including a thick zero, empty and missing slots, shared captures, settings, previews and left-side split layout. Run `.\Tests\InfusionTest.exe --tear-replay <one.png> <two.png> [zero.png] [secondZero.png]` with the local 276×93 one-charge and 264×99 two-charge crops. Optionally include either or both zero-charge captures (234×91 and 1551×799). This checks the counter at 20 display heights with small shifts and rejects neighbouring skills.

After building the infusion tests, use `.\Tests\InfusionTest.exe --sand-replay <sixteen.png> <five.png>` with the original 0:16 and 0:05 crops to check Sand across 18 display sizes, including moving icons and obscured timers.

Use `.\Tests\InfusionTest.exe --sand-rows <five.png> <thirteen.png>` with the two full reference captures to check a vertical shift, a simulated wrap to the second row and the return to the first row. This replay removes the screen share borders and tests 19 display sizes.

To check the Space shortcut locally, build the test with `.\Build.ps1 -SellerKeyboardTest`. Open `Tests\SellerKeyboardTest.exe` and click **Test Space in this window**. The test replaces the clipboard contents. Keep the window focused until it shows **PASS**. It checks the sequence from trade 2 to 3 and back to 2 in a local text box, with exactly one Ctrl+V per draft. No game is required.

## Additional reference screenshots

The included `GroundItems.tsv` is an English name and category list. It contains no prices. To replay an English ground loot screenshot, run `.\Build.ps1 -RitualTest` and use `.\Tests\RitualTest.exe --ground <screenshot>` with the reference five-stack pile.

To replay the three reference screenshots locally, build with `.\Build.ps1 -RitualTest` and run `.\Tests\RitualTest.exe --tabs <currency.png> <essence.png> <gems.png>`.

For the updated storage layouts, run `.\Tests\RitualTest.exe --storage <currency.png> <delirium.png> <catalysts.png> <abyss.png> <omens.png>`. Use full, unobscured pages with at least one recognizable stack apiece. Check the printed native slot names and quantities against each capture. The replay compares ten translated and scaled layouts to each original, prices each unit at one Exalted Orb for the subtotal check, and tests closing the panel and switching tabs. Keep screenshots local.

To replay the Augments pages, run `.\Tests\RitualTest.exe --augments <idols.png> <soul-cores.png> <kalguuran-runes.png>`. The same checks apply across all 11 sizes. Empty pages are valid and should return zero stacks. Check the last rune slot after the gap, the staggered Soul Core rows and the three Idols along the bottom.

To replay the seven-item vendor reference capture, build with `.\Build.ps1 -RitualTest` and run `.\Tests\RitualTest.exe --vendor <screenshot>`. Use `--zen <screenshot>` for the nine-item Moment of Zen capture.
