# Additional tests and reference data

## PoE2 Trade Tiers

The standalone Tampermonkey script uses the equipment, bases, English modifier lines and tier ranks from the same pinned `src/Resources/CraftData.json` as Master Crafter. Edit `Tools/TradeTiers` and increment the userscript version in `build.mjs` when publishing changes. Run the following from the repository root with Node 18 or newer.

```powershell
node Tools/TradeTiers/lookup.test.cjs
node Tools/TradeTiers/build.mjs
node Tools/TradeTiers/build.mjs --check
```

Open `Tools/TradeTiers/fixture.html` locally to try the controls. Append `#test` to its file URL for automatic checks covering new rows, replacing the search panel, COUNT, weights, local and global modifiers, base selection, manual edits and Undo. Keep the base selector and advanced filters in sibling search bars, as on the trade site. Adding Cold and Lightning to COUNT after setting Fire must produce two new pickers without another input event. To verify matching against local copies of the English trade metadata, pass paths to the stats and filters JSON files as two extra arguments to `lookup.test.cjs`. Neither file is required at runtime.

On an English PoE2 trade page, choose One-Handed Sword and add **#% increased Attack Speed (Local)**. The first tab, **Tier or better**, should be active. Selecting T1+ should set the minimum to 26 and leave the maximum blank. Switch to the second tab, **Exact tier**, and select T1 to set 26–28.

Add Fire, Cold and Lightning damage to a Count group with a minimum of 1. **Make all T1** should default to **Tier or better** and set only the minimums to 110.5, 91 and 101.5. Choose **Exact tier** in the bulk controls and repeat to set 110.5–127.5, 91–102 and 101.5–123 respectively, keeping Count at 1. Select T2 in **Other tier**, manually edit Cold, then **Undo bulk**. Only Fire and Lightning should revert. Switch to **All groups** and **Tier or better** and verify local speed also updates. Check that manual edits persist and that the script never submits a search.

## Master Crafter

To update the PoE2 currency image paths, save a current [POE2 Scout](https://api.poe2scout.com/swagger/index.html) response from `/poe2/Leagues/{league}/Items` outside the tracked files. Run `node Tools/BuildCraftIcons.mjs .build/scoutArt.json --check` against that file. Omit `--check` to regenerate the catalogue. Only exact planner currencies with valid PoE2 currency image paths are accepted. The generator stores no prices or image files.

Filter **Currency prices** for Orb of Transmutation. Check the game icon on all three rows, II for Greater and III for Perfect. Check both icons on an omen and orb step in **Progression** and the **Currency timeline**. In a fresh browser profile with the CDN blocked, confirm illustrations and prices remain usable.

Normal builds embed the pinned JSON, scripts and styles. Node.js 18+ is needed for development checks. The Node tests exercise table weights, conditional socket modifiers, asymmetric spell blocking, hit and follow-up probabilities, economic stopping, target imports, tier controls, and Divine Orb conversions as quotes expire. The C# tests verify feed freshness, conversion, snapshot escaping and packaging.

```powershell
.\Build.ps1 -CraftTest
.\Tests\CraftTest.exe --preview
node Tests/CraftImport.js
node Tests/CraftTest.js
node Tests/CraftVerification.js
node Tests/CraftPrices.js
node Tests/CraftStrategy.js
node Tests/CraftBlockers.js
node Tests/CraftDouble.js
node Tests/CraftStarters.js
node Tests/CraftRecovery.js
node Tests/CraftProgress.js
node Tests/CraftWorkshop.js
node Tests/CraftProjectiles.js
node Tests/CraftAmulet.js
node Tests/CraftCycles.js
```

Open `dist\MasterCrafter.html` in a recent desktop browser. Use `.\Tests\CraftTest.exe --market` for a preview with current trade league prices. Choose the last-prefix worked example, record a success and undo it. Verify the rescue example changes when the weak hybrid is marked fractured. Test the overlay toolbar at minimum width and reopen with an offline connection.

Open **Crafting guide** and expand the side omen table. In the early Battle example, turn off **Protect target tiers** and compare the undirected essence’s 2/3 loss risk with Dextral Crystallisation under **Analysis**. In the robe example check the immediate and full-route odds, then plan the last stat at the Well. **Paste current item** must reject an unrelated base and retain the targets on a valid paste. Check that manual protection follows a tier edit and clears on a restart. The two-suffix example should show both single and paired costs, including unpriced and capped cases.

For Wrapped Sandals compare white, single and paired starts. Check that switching to Magic leaves the starter empty. With a white base, use **Paste rolled item** to review a wrong-level roll, then a matching T1 movement roll. Only confirmation should advance this manual flow. Undo it, choose a blue pair and check both affixes. For the blocked Imperial Sword, check that Whittling wins an equal-odds tie with a mark when protection is on. Record a bad permanent mark under Analysis. Confirm that another base clears the history only after confirmation and retains the targets.

Type part of a base, affix name and tier in the corresponding selectors. Check arrow keys, Enter and Escape. Start the six-target boots example on white. Press **Ctrl+V** with a matching movement roll, then repeat the paste. Expect one charge. Send the next roll via the overlay with **Profit** open in the visible dashboard. Verify the same six goals, two recorded steps and a revised estimate. Reload, select **Continue craft**, then undo just the second roll.

In the six-modifier Altar Robe fixture in `Tests/CraftTest.js`, confirm +44 Spirit imports as T5 Marchioness’ and the crafted and fractured flags stay separate. Select Spirit under **Well of Souls finish**. Check that the example reserves a prefix and skips the directional omen with three suffixes. Try a miss and reset, a hit, then undo. Check that Well-only modifiers never appear in an ordinary orb’s roll table.

Check the three **amulet** examples under **Worked examples**. The Magic +3 starter should offer guidance on adding life and filling two suffixes. On the unmarked Rare, verify that the two Auric Gold marks are placed before reforging. The prepared example should use Sinistral Necromancy and a Preserved Collarbone. With **45+ Spirit** enabled, try T2 rolls of 44 and 45. Only 45 should complete the Spirit target. Undo and try T1. Check that an ordinary tier-only target still accepts 44.

Compare the amulet prefix cycle with the glove suffix cycle. The gloves should use Dextral Necromancy and a Preserved Rib. Try a custom Rare in another supported pool from `Tests/CraftCycles.js`. Remove a fracture, protect the disposable affix or introduce a conflicting group. Each should prevent the cycle. Restore both fractures, record a miss and a compatible reset as separate steps, then undo the reset. The revealed miss and the cost of that reveal should remain.

Use manual currency prices and change the number of cycles. Verify the budget equals the count times the sum of the omen, bone and reset costs. The timeline should include only actual recorded charges. Check the per-step limit and the comparison with **Finished** minus **Sell now**. A missing quote must never count as a free reset.

Paste a copied English rare item in Master Crafter and choose **Plan a copy**. Check that the white base starts empty and its first roll is Transmutation. The copied tiers belong in **Target modifiers**. Switch to blue and paste a Magic starter of the same base. Verify the target stays intact. Change a tier and check the route. For a new custom craft, select level 75 Titan Mitts and search for projectile skills. Only Kolr’s Hunt should unlock the projectile skill tier. Check Divine costs with live and manual rates. Try the Price check handoff, invalid clipboard text and ordinary paste in a vendor editor.

The [dataset generator](../Tools/BuildCraftData.mjs) reads versioned Craft of Exile data as JSON, validates pinned hashes, separates each socket-bound pool from natural affixes and maps deterministic essence operations. `node Tools/BuildCraftData.mjs --check` fetches and verifies the snapshot. For offline builds pass `--cache <folder>` with the original data.json and english.json files. Review changed patch, labels, item rules, weight origins and hashes before changing pins. Regenerate without `--check`, recheck example IDs and independent reference sums, and run the full suite before distributing.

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
