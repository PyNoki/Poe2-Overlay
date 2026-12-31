# Poe2 Overlay user guide

[Installation and settings](../README.md) · [Loot filter](#loot-filter) · [Ground loot](#ground-loot) · [Infusions](#infusion-rings) · [Price checks](#price-checks) · [Master Crafter](#master-crafter) · [Chat Seller](#chat-seller)

## Loot filter

Click the Poe2 Overlay icon above your flasks and choose **Loot filter**. You can also open the editor from the main window or the system tray. It works without a trade link or price feed.

### Set up the filter

1. Choose a **Base filter**. The editor looks for your current local filter or a subscription already cached by PoE2. **Standalone** shows everything your rules leave unmatched. Use **Refresh** to pick up new files.
2. Press **Ctrl+F** to search. You can also copy an item in game with **Ctrl+C**, open the editor and use **Paste item** or **Ctrl+V** to look for its base. The catalog uses English item names. **Gear** lets you narrow the list to a specific equipment type.
3. Select an item. **Show** gives matching drops your label and alerts. **Hide** hides them and suppresses their drop sound. **Use base** removes the override. Other drops follow the underlying filter. Check **My rules** to see what you changed.
4. Click **Apply** or press **Ctrl+S**. In PoE2, open **Options → Game → Item Filter**, refresh the list and select **Poe2 Overlay** once. You can return to your previous filter here at any time.

### Pick loot from the screen

1. With the drops visible and your character somewhere safe, open the wheel above the flasks and choose **Pick loot**. You can also use **Pick loot** at the top of the in-game editor. The picker shows a still image of the game area. **PoE2 keeps running.**
2. Hover over a highlighted name to check the match. Click the label itself to open that item in the editor. If a label is missing, drag a tight box around its full name, including any level or tier. **Rescan** takes a new snapshot. **Esc** or a right-click cancels the pick.
3. The **On screen** tab groups the recognized drops by item. **View list** opens this tab directly from the picker. Use **Ctrl** or **Shift** to select several items, then edit them together. You can start another scan with **Pick loot**.
4. Check the name and conditions before applying. A stack selects its currency. A gear label keeps its **Superior** or **Exceptional** prefix in the preview and opens the shared rule for that base. Pick the variants you want under the preview. Gem levels and waystone tiers have distinct entries. The picker does not infer exact quality, item level, quantity thresholds or a specific unique from the name. Picking alone leaves your rules unchanged.

The picker uses Windows English text recognition locally. It works with visible English names that match the catalog. Hidden labels, icons without names, overlapping text and uncommon fonts can prevent a match. Use **Editor** to search manually or **Paste item** for a copied item. Switching away from the picker or moving the game window cancels the scan. The picker saves no screenshots.

### Edit a drop

- To edit tablets, choose **All → Tablets** for normal, magic and rare drops or **Uniques → Tablets** for unique drops. The two rules are independent. For example, hide **Irradiated Tablet**, switch to **Uniques**, choose **Show** for **Unique Irradiated Tablet** and click **Apply**.
- To edit a trial key, click **Inscribed Ultimatum** or a Barya in **Pick loot**, or search under **All**. Each key has its own rule. Unique drops and quest items such as **Chimeral Inscribed Ultimatum** keep following your base filter.
- To hide small piles of gold, search for **Gold**, select **Hide**, set **Stack** to **Below** and enter the cutoff. Larger piles keep following the base filter. **At least** matches the chosen quantity and above.
- To highlight a crafting base, select **Gear**, choose the item, set its rarity and minimum item level, and pick a color preset. Gear rules cover normal, magic and rare items. Unique items remain under the base filter by default. Uncut gems and waystones have separate entries by level or tier.
- Click **Divine**, **Exalted** or **Chaos** to show the selected drops with the corresponding orb's label, beam, map icon and alert. These use supported settings from the selected base filter's style sample, with built-in presets when no sample is available. Your quantity, rarity and level conditions stay in place. **Classic**, **Gold**, **Frost** and **Violet** change only label colors and size. Use **Undo** to reverse a preset.
- Adjust the text, border, background, label size, beam and minimap icon. Changing appearance or sound switches the item to **Show**. The preview redraws immediately. **Base style sample** uses an example from an exact-name Show rule. The editor cannot simulate every condition, imported file or custom effect. **Inherited** uses a generic example when no suitable sample exists.
- Choose a numbered alert or **Import MP3…** to select an MP3 or WAV up to 16 MB. The editor copies it into the PoE2 filter folder and remembers the filename. If another sound has the same name, the editor reuses an identical copy or gives the new file a numbered name. You can move the original after import. Keep the copy in the filter folder.
- Changing the alert, adjusting its volume or choosing a currency preset with sound plays up to six seconds. **Play** repeats the preview. **No alert** clears it. **Mute drop sound** silences the ordinary impact while keeping your alert.
- The first preview of each numbered sound needs internet access to [FilterBlade](https://www.filterblade.xyz/?game=Poe2). Cached previews and custom files play locally. You can apply a filter even if a preview is unavailable.
- Hold **Ctrl** to select multiple rows or **Shift** for a range. **Select all** targets the current results. Style edits change the chosen setting across the selection. Select only gear or only stackable items to edit their common conditions. Review the count before hiding a group.

### Save and reuse loot presets

1. Select an item and click **Browse all…**. **Colors** offers 20 combinations of text, border, fill and size. **Full styles** adds 8 options that also set the beam, map icon and audio. For example, **Aurora** uses a cyan kite and Alert 3. **Silent** removes the beam, icon and alert and mutes the drop sound.
2. Choose a style or adjust the settings directly. Each **Text**, **Border** and **Fill** picker offers 16 extra colors. Click **+ Save preset**, give it a name and choose **Save**. Uncheck **Include beam, map icon and sound** to save just the label. Saving links the selected rules whose style matches the preview.
3. To link more items, select them and click the colored name in **Browse all… → My presets**. This switches the items to **Show** and keeps each item's conditions. **Undo** reverses the selection change. Items styled in earlier app versions need to be linked once this way.
4. Click **Edit** on a linked item or beside the preset in **My presets**. Adjust its colors, size, beam, icon and sound using the preview. **Use item style** copies the current preview into the editor. Check the linked count, then choose **Save changes**. All linked rules across profiles update together, including hidden ones. **Apply** writes the active profile to the game filter.

Changing a linked style directly on one item gives that item its own copy. Changing its conditions keeps the link. Label-only presets let you edit sounds and effects independently. Renaming a preset keeps its links. Deleting one leaves every linked item with its last style. Deleting a preset or cancelling a style change leaves any imported audio files in place.

### Edit rules linked to a preset

Open **Loot filter → Manage… → Edit linked rules…** or choose **Edit linked rules…** in **Browse all…**. Check one or more presets. The list shows how many rules use each preset in the active profile.

- To change minimum item level, enter **Default ilvl** and check how many rules will change. The editor keeps each rule's existing tier exception mode by default. Check **Require this ilvl for OR show tiers too** to enforce the level on those exceptions. Click **Set ilvl** with your chosen number. This changes shown gear only. Per-rarity overrides, unique rules, hidden rules and other profiles stay intact.
- For other edits, choose **Select linked**. Inspect the highlighted rows in **My rules**, then change their conditions together. This selection can include currencies, hidden items and unique rules. Changing a style directly can detach the affected rows from their preset.

**Undo** reverses one bulk edit. Use **Apply** or **Apply & reload** to update PoE2. New items linked later keep their own conditions.

**Shared T1 profile update in v1.29.1.** Open **Loot filter** after updating. The editor checks older profiles once, including older full profile imports. For the original 101 linked T1 bases, it lowers the default minimum from 82 to 81 on rules still set to show Exceptional or T5 gear with the minimum required for both. T2, unique rules and customized conditions stay intact. Choose **Apply & reload** to use the updated draft in the game. If you changed the set of linked bases, use **Edit linked rules…** to adjust that preset manually.

### Share a full profile

1. Select your profile in **Loot filter** and choose **Manage… → Export profile…**. Send the single `.poe2profile` file. The export includes your current draft, even if you haven't clicked **Apply**.
2. On the receiving PC, choose **Loot filter → Manage… → Import profile…** and open that file. **Import & apply** creates and selects a new editable profile, backs up any existing output and writes `Poe2 Overlay.filter`. A previously copied filter or backup is preserved under a separate `.saved.bak` name.
3. In PoE2, refresh **Options → Game → Item Filter** and select **Poe2 Overlay** once. If it’s already selected and you opened the editor from the wheel, you can close chat and choose **Import & reload** in step 2 to send `/reloaditemfilter` once.
4. Edit any item under **My rules** and use **Apply & reload** for later changes. To return to an older profile, choose it in the profile list and apply it.

The file includes item rules and their preset links, all saved presets, and MP3 or WAV alerts used by the rules, presets or base. The base is a local snapshot. It keeps its comments and works without the sender's subscription. Changes on the sender’s PC or to their online subscription do not sync automatically. Export again to share an update. Other profiles, game settings and file ownership records stay on each PC.

Matching names and identical styles reuse a preset. Future edits to that preset affect every linked item on the receiving PC. When styles differ the overlay keeps both and links imported rules to the correct one. Different recordings with the same name are kept separately. Importing again adds a new profile so you can keep local edits.

If an alert is missing, restore it or change the selection before exporting. Use MP3 or WAV files directly in the game's filter folder, up to 16 MB each and 32 MB total. Use a profile from someone you trust, since it decides which drops are hidden.

### Share or restore loot presets

Use a preset file to share styles on their own. For editable item rules and links, [share a full profile](#share-a-full-profile).

1. In **Loot filter → Browse all… → Export presets…**, leave everything checked for a backup or select just the styles you want to share. Use **+ Save preset** first for a style you haven't saved yet.
2. Leave **Include custom MP3 and WAV files** checked to package the selected alerts. Choose **Save file…** and give the `.poe2presets` file a name. The export contains only the selected presets and optional recordings. It excludes item rules, profiles, account settings and local paths.
3. On the receiving PC, open **Loot filter → Manage… → Load presets…**. Select the file, review the names and choose **Load presets**. You can also use **Browse all…** for either command. The **Manage…** menu works without an item selected.
4. For an older backup, choose **Older loot editor backups** in the file picker and open a copy of `loot-editor.json`. Only saved presets are read. A game filter alone cannot restore preset names or links.

**Matching names.** The default keeps both styles under different names and skips identical copies. To restore an earlier style in place, check **Update same-name presets and their linked items**. This keeps the local links and updates those items across profiles. Unselected and unrelated presets stay in place.

**Using the presets.** Choose items and click a style in **Browse all… → My presets** to link them. Loading presets doesn't recreate links in a shared game filter. **Apply** writes the current profile to the game filter. Sharing and loading work offline and never send files automatically.

**Sounds.** Included recordings go into the PoE2 filter folder. Existing recordings are reused if identical and kept under separate filenames if different. If an alert is missing, cancel to restore the file or continue without the missing alert. Each export supports up to 512 presets and 32 MB of recordings, with a 16 MB limit per alert.

For gear with **OR show**, choose **Quiet below** to keep lower-level tier exceptions visible with a plain label, without the alert, beam or map icon. The cutoff follows each rarity's minimum item level. For example, a T4 rare at ilvl 81 stays visible while the same base at the minimum of 82 gets the full crafting alert.

### Choose gear variants

Pick **Superior Knight Armour** or find **Knight Armour** under **Gear**. Choose **Show**, uncheck **Plain** and keep **Superior** and **Exceptional** checked. Choose a style and click **Apply & reload** with chat closed. To keep only Exceptional drops, uncheck **Superior** too.

| Variant | How the overlay matches Knight Armour |
| --- | --- |
| Plain | 0% quality and fewer than 3 sockets |
| Superior | 1–20% quality and fewer than 3 sockets |
| Exceptional | 21% or more quality, or 3 or more sockets at any quality |

PoE2 exposes [quality and socket count](https://www.pathofexile.com/item-filter/about) as separate conditions. The editor checks [Exceptional items](https://poe2db.tw/us/Quality) using either property. The extra socket threshold depends on the equipment family, such as three for body armours and two for gloves. Unknown families and gear without a known socket threshold use quality alone. Other sources of extra sockets, such as corruption, can also match.

All three variants start checked, including on older rules. They share the same style, effects and gear conditions. **Normal**, **Magic** and **Rare** control rarity separately. A Magic item can be Superior. **Show** hides unchecked variants for the selected rarities. **Hide** affects checked variants only and leaves the others to the base filter. **OR show** takes priority over variants and rarity for non-unique drops. Leave it **Off** for a strict variant selection.

To show only Exceptional or Tier 5 drops at item level 82 or higher, choose **Show**, select only **Exceptional**, keep all three rarities checked with **All tiers**, and set **Default ilvl** to **82**. Set **OR show** to **T5+** and choose **Min ilvl** beside it. A plain T5 and an untiered Exceptional both qualify at level 82. Both stay hidden at 81.

### Style unique drops

1. Choose **Uniques** and search for a base such as **Heavy Belt**. You can also select gear or tablets first and switch to **Uniques** to keep your selection. Pasting a copied unique with a recognized gear or tablet base opens its unique row.
2. Select **Unique Heavy Belt**. To use the same style on another base, search for **Belt** and Ctrl-click **Unique Utility Belt** as well.
3. Choose a preset to show the selected uniques. Choose **Browse all… → My presets** for a linked style. Editing the saved preset updates its linked items together.
4. Choose **Apply** or **Apply & reload**. Check **My rules** to see the ordinary and unique rules separately.

Each unique rule matches every unique with that exact base, including unidentified drops. Gear level, tier and variant limits do not affect it. **Hide** on the **Uniques** tab explicitly hides matching uniques. **Use base** removes only the unique override. Unique tablets then follow the base filter. Gear follows the protection setting below.

For tablets, search **All** by the full unique name or **Uniques** by part of the name. For example, **The Grand Project** and **Visions of Paradise** both open **Unique Irradiated Tablet**. Changing that rule affects every unique Irradiated Tablet. If **Pick loot** only sees the base name, switch to **Uniques** to edit the unique rule.

### Protect unique drops

**Protect uniques** is checked by default for each gear base. It applies when there is no separate unique rule. For example, choose **Sacred Focus** and click **Hide**. Unique Sacred Focus drops keep the visibility, styling and sounds from your base filter. If your base filter already hides one, this setting leaves it hidden.

Uncheck **Protect uniques** on Sacred Focus to let **Hide** include matching uniques on that base. The unique rule follows the selected variants, default item level and any shared tier cutoff. Individual Normal, Magic and Rare thresholds do not apply to uniques. **Show** and **OR show** always leave uniques to the base filter. A mixed checkbox means the selected bases have different protection settings. Bulk Hide preserves those settings until you change the checkbox.

### Choose rarities and a minimum item level

To show Normal and Magic Storm Daggers from item level 82 **or** any non-unique Storm Dagger from Tier 3, follow these steps.

1. Pick **Storm Dagger** and choose **Show**. Leave the top tier menu at **All tiers**.
2. Set **Default ilvl** to **82**. Check **Normal** and **Magic** and uncheck **Rare**. The Rare menu should read **Hide**. Click **↺** beside any custom minimum to follow the default again.
3. Set **OR show** to **T3+**. Check the preview for **Normal / Magic ilvl 82+ OR T3+**.

| Storm Dagger | Below T3, ilvl 80 | Below T3, ilvl 82 | T3 or higher, any ilvl |
| --- | --- | --- | --- |
| Normal or Magic | Hide | Show | Show |
| Rare | Hide | Hide | Show |
| Unique | Base filter | Base filter | Base filter |

**OR show** can override unchecked variants, **Hide** and **Use base** on an individual rarity. It never overrides unique items. The menu beside it controls when the exception applies.

| Setting | When a drop reaches the selected tier |
| --- | --- |
| **Any ilvl** | Show it with the full style at any level. |
| **Quiet below** | Show it with a plain label below the minimum and the full style at or above it. |
| **Min ilvl** | Apply the exception only at or above the rarity's minimum. Lower drops continue through the regular rule. |

To require both ilvl 82 and T3 on Rare items without allowing other variants or rarities through, keep **OR show** off and select **T3+** in the Rare menu instead.

The top tier menu reads **Per rarity** when your cutoffs differ. Choose a cutoff there to set every checked rarity together. Select **Use base** under one rarity to leave it to the base filter apart from any **OR show** exception.

To use separate levels, check the rarities you want and change **ilvl** under each tier menu. For example, set **Default ilvl** to **82**, leave Normal alone, set Magic to **80** and Rare to **85**. The two custom values turn mint green and stay fixed if you change the default. Click **↺** beside a value to restore the default for just that rarity. With **Min ilvl**, the tier exception uses those same three thresholds.

**Show** hides checked items below the minimum even if the underlying filter would show them. Set the minimum to **1** to accept all item levels.

With **Hide**, the tier menu determines how the item level works for each checked rarity.

- **All tiers** hides the selected variants at or above the chosen item level. Lower levels follow the base filter.
- **Hide below T2** through **Hide below T5** hides the selected variants if either the tier or the item level is too low. Normal and identified gear have no unidentified tier and are hidden by this cutoff. Items meeting both minimums follow the base filter.

Click **Apply & reload** with chat closed. You can also use **Manage → View generated filter** to inspect the rules before applying.

### Hide gear below a tier

For **Assassin Garb** with **Hide**, **Plain** and **Superior** checked, **Hide below T4**, **Default ilvl 82** and **OR show** off, an untiered drop is hidden at any level. A T4 drop at ilvl 81 is also hidden. A T4 drop at ilvl 82 follows the base filter. Leave **Exceptional** unchecked and **Protect uniques** on to keep those drops under the base filter.

For example, to see only Tier 4 and Tier 5 **Linen Belt** drops, choose **Show**, check all three rarities, set **Hide below T4** and leave **OR show** off. Lower tiers and belts without a tier stay hidden even if the base filter would show them. Unique belts still follow the base filter.

1. Choose **Pick loot** and click **Refined Trap (Tier 2)**, or search for **Refined Trap** under **Gear**.
2. Under **Gear rules**, change **All tiers** to **Hide below T3**. This hides matching drops below Tier 3. It uses the [unidentified item tier](https://www.pathofexile.com/item-filter/about) shown on the ground label. Leave **Default ilvl** at **1** and reset any custom levels to cover every item level.
3. Check the caption under the preview. **T3+ use base** leaves Tier 3 and higher to your base filter, which may hide some of them. To make those drops visible, choose **Show** or a preset like **Divine**. If you already had a Show rule, it stays in effect for T3 and higher. Choose **Hide** with the cutoff set to return higher tiers to the base filter.
4. Use **Apply** or **Apply & reload** to save. To remove the entire override later, select the item and choose **Use base**.

### Save and reload

**Undo** and **Redo** work within the current editing session and profile. **Esc** closes the editor and keeps your draft. **Manage** lets you create, duplicate, rename or remove a profile, inspect the generated text, or open the filter folder. Switching profiles changes the draft. Apply a profile to make it the contents of the shared output file.

The bottom of the editor shows **Saves to Poe2 Overlay.filter** and the **PoE2 filter** selected in the game. Hover over the filename for its full path or click it to open the folder. If the selection differs, the game reports a load failure or the editor cannot verify the selection, you can still **Apply**. To enable one-click reload, refresh **Options → Game → Item Filter** in PoE2, select **Poe2 Overlay**, then click **Refresh** in the editor.

With **Poe2 Overlay** already selected, close chat and open the editor from the wheel. **Apply & reload** saves the filter and waits for the same PoE2 window to take focus before closing the editor. It replaces the clipboard with [`/reloaditemfilter`](https://poe2db.tw/us/Commands) and sends that command once. Release held keys and keep focus on PoE2. You can pick the same item again and apply another change immediately. Check the game for errors and test on new drops.

If the game does not take focus, the editor shows what happened. Your changes are saved. You can click **Apply & reload** again without changing the item. If a reload is interrupted after chat opens, check chat and press **Esc** to discard any partial command before retrying. There is no automatic retry.

If Chat Seller is active, the game is running with higher permissions, or you opened the editor outside the game, use **Apply** and refresh in PoE2 instead.

Drafts are private to this Windows account. Each Apply reads the selected source again and puts your overrides first in `Documents\My Games\Path of Exile 2\Poe2 Overlay.filter`. The previous generated file becomes `Poe2 Overlay.filter.bak`. If the game filter or its backup was copied or edited outside the overlay, **Apply** offers to keep the existing files under new names before writing. **Cancel** leaves them alone. For an item unavailable after changing bases, return to its original base or remove that override with **Use base**.

## Master Crafter

1. Choose your league in **Price check**. Hover the finished item in PoE2 and press **Ctrl+C** or **Ctrl+Alt+C** for advanced text. Open **Master Crafter** from the overlay or tray menu and press **Ctrl+V**. Choose **Plan a copy**. If you pasted into **Price check**, choose **Master Crafter** there to transfer the item.
2. The browser opens with the copied base and its explicit modifier tiers as the target. You can also paste directly into the page. Plain text can merge stats, so check hybrids and resolve any unmatched lines. Use the tier dropdown on each modifier to adjust the lowest tier you’ll accept. T2 accepts T1 or T2. The planner aims for all the selected tiers together. It leaves exact numbers, implicits, fractures and corruption out of the target. Amulets have an optional [45+ Spirit check](#spirit-amulets). A mirrored or corrupted item can serve as a template.
3. For a manual build, use **Clear → Custom craft** in the overlay or **New custom craft** in the browser. Select the equipment, base and item level. Choose **Add target modifier** to search the eligible families and pick a tier. The separate **Perfect essence only** list appears when the base has supported special finishes. Worked examples are optional.
4. Open **Starting base**. Check the base name and item level. Compare the white base with a blue item that already has one target or a legal prefix and suffix pair. The planner evaluates those target combinations and highlights the best completion odds. These are conditional on already owning the item. Purchase cost and the chance of finding it are separate. **White base prices**, when available, compares other bases from the same modifier pool. Check implicit and defensive stats before switching.
   - With a blank item choose **Use blank base**.
   - If the blue item matches the displayed tiers exactly and has no other mods, choose **I have these exact mods**.
   - Otherwise choose **Paste my actual item** or **Enter a blue item**. Include every modifier, including unwanted rolls. Changing to blue never adds a suggested tier automatically.
5. Set **Socketed augment** only for runes you have on the starting base or will socket before rolling. A copy with an explicit rune effect selects it automatically. For example, Kolr’s Hunt enables Marksman modifiers on gloves, while Katla’s Gloom enables Decay. These change both available tiers and roll weights. Include the sockets and runes in your starting base value. **Routing options** controls Rare completion, the cost cap per action including omens, and one rescue attempt on a blocked start. Only enable Astrid’s Creativity if it is socketed.
6. Follow **Progression**. Check the name beside each icon. When orb grades share a game image, **II** marks Greater and **III** marks Perfect. Offline, the planner can use its own illustrations. Activate any shown omen first, then use the currency once. Copy the updated item with **Ctrl+C** and press **Ctrl+V** in the dashboard or the overlay’s Master Crafter tab. Exact matches record the displayed step automatically. Check the last roll and new direction. **Undo last roll** reverses the entry in the planner only. **Analysis** shows the full outcome table, alternatives and mod blocking. **Profit** holds your sale estimates.
7. Costs and values default to Divine Orbs when a current exchange rate exists. For offline use, set the Exalted Orbs per Divine Orb under **Currency prices**. Without a rate the dashboard uses ex. **Mean per attempt** includes branches that stop early. Average currency per finish divides that mean by the chance to finish, assuming independent attempts on identical bases. Both measures exclude base purchases and resale.
8. To compare profit, enter net **Sell now**, **Finished** and **Failed exit** values in the displayed unit. Use a conservative exit value for every abandoned branch. **Check trade** helps you search by base. Apply the target filters on the trade site. **Price from listings** accepts three or more prices such as `2 div, 650 ex, 730 ex`. Pick the median or 25th percentile and a resale discount. See the [worked sword calculation](CraftingFieldNotes.md).
9. **Save craft** stores comparisons in this browser by league and dataset. Values are stored in ex so display changes never relabel old amounts. Load a saved craft to reprice it. Reopen the dashboard from the overlay for fresh quotes. **Currency prices** shows timestamps and accepts manual overrides for this page session. The Normal base suggestion uses the matching POE2WAY item-level band and at least five listings. Rare combinations need your own comparable values.

The planner maximizes the chance of completion or expected profit over the supported actions. Profit is the weighted value of finishes and failed exits, less expected remaining currency costs and the price you could get now. The chance to beat selling accounts for each branch's actual cost. Break-even is the net sale required **for the displayed strategy**. Changing prices can make a different route preferable. Costs already paid are tracked separately. A maximum per step does not limit total spending.

The regular plan uses combined eligible prefix and suffix weights, uniform eligible removals and a same-side assumption for single Forgemarks. It covers natural rolls, selected essences, directional omens, removal of a confirmed temporary desecration and one blocked-start recovery. It compares using one Perfect Essence early or late. Modified-slot jewellery is supported as Rare only. Claws, flails and axes are reference-only. Legacy or altered modifier pools, above-level upgrades, extra slots outside the model, jewels, flasks, corruption and recombination are outside the plan. The workshop offers separate guidance on catalysts, multiple marks and repeated reveals. Their outcomes have no calculated probabilities. No action spends currency or interacts with the game.

### Protecting a craft in progress

**Target modifiers** stays visible during Progression. **Met** accepts the selected tier or better. **Can roll** means a viable outcome this step can hit the tier. **Needed** is still outstanding. **Blocked** includes the obstacle. Click the target counter to jump to the list or **Edit item & targets** to change the setup.

**Currency timeline** shows recorded spend, mean spend left for the current attempt and the cost of one possible successful sequence. The example assumes its displayed outcomes. Each new roll recalculates the rest. Unpriced changes stay unknown. Base acquisition is separate.

For **one roll**, keep your dashboard open. **Ctrl+V** records a unique, changed result matching the shown action and your item level, base, modifiers, rarity, socketed augments and flags. The item copy cannot prove which currency you spent. If you used another action, select it in **Analysis** first. Check the last roll before spending again. **Paste rolled item** opens a manual review. A duplicate paste cannot charge you twice. Record a same-tier reroll manually.

Use **Ctrl+Alt+C** in game when the ordinary copy omits modifier details. Review uncertain matches before recording. For manual entry, type a name, stat or tag into the modifier selector, then type the tier or range. Use the arrow keys and Enter to choose, or Escape to cancel. **Paste target** explicitly changes the goal.

Once launched, the overlay forwards its latest explicit roll paste to the latest dashboard. Keep that page visible to receive it and wait for each roll to register before pasting another. Messages expire after ten minutes. If the browser blocks the local handoff, paste directly in Progression.

**Continue craft** restores your latest attempt, including targets, modifiers and recorded steps, in the same browser, league and dataset when storage is available. Recheck current prices and the Sell now value. **Forget** clears this saved progress without affecting comparison snapshots.

For **multiple changes**, paste the updated item during Progression and check the proposed differences. A verified update can keep earlier steps and mark the new cost unknown. For a different starting item, **Paste current item** keeps the targets and clears step history and current and failed sale values. Recheck the item level, sockets, crafted flags and locks.

**Recovery available** means a new attempt could remove the blocker. Recheck the item's value before spending. The earlier estimate excludes this new attempt. **Recovery paused** lets you opt into checking another rescue. A cost limit, missing prices or protection can rule out routes even on a usable base. A **brick for this target** means an immutable fracture blocks a required family or leaves too few slots. **Choose another base** retains the targets and asks before clearing the attempt.

**Protect target tiers** starts on. If any outcome could remove an achieved target, the planner skips the entire action. Use **Protect** on a current affix to keep it even if you turn the general setting off. A planner lock never changes the in-game odds. Only mark **Fractured** on an actual fracture. **Target loss** in Compare actions measures the chance that at least one achieved tier is removed anywhere along that route, including later steps. A stop can also happen without losing a single target.

Open **Crafting guide** at the top of the dashboard. Try these worked examples to see how the decisions depend on your item.

- **Sword · early Perfect Essence of Battle** has two wanted prefixes and one disposable suffix. [Dextral Crystallisation](https://poe2db.tw/us/Omen) isolates the removal before adding more valuable suffixes. The added stat comes from the essence. Turn off protection to inspect the risk of using the essence alone.
- **Sword · two suffixes** compares [Greater Exaltation with a side omen](https://mobalytics.gg/poe-2/guides/omen-crafting) against individual Exalts of the same grade. Either order can win. Singles can stop after a bad first roll. This separate comparison assumes two rolls at most. Use **Paste current item** after the double.
- **Robe · temporary Life blocker** shows the next Perfect Exalt going from 1,000 / 18,000 to 1,000 / 12,000 for flat T1 Energy Shield if you reveal pure Life. With no spending limits or sale values, the chance across the modeled route changes from 10.74% to 11.95%, including a possible reset of the blocker. The setup comparison assumes that family appears on the first reveal. Never use those numbers as the chance of finding Life.
- **Sword · keep a blocker until the Well** starts with a revealed Dexterity suffix. It keeps suffixes full for the next Exalt. On a hybrid hit, remove Dexterity with Light and Annulment before the final suffix desecration. A miss can save you the cleanup cost if you stop.

### Cycling one prefix or suffix

Use this when a Rare item needs just one more stat and you can accept the other two rolls on that side. In **Progression**, paste the actual item with **Ctrl+Alt+C** in game and **Ctrl+V** in the dashboard. Include all your must-keep rolls in the targets. Check the fracture, crafted and desecrated flags against the item.

1. **Check the slots.** The cycle needs three prefixes and three suffixes. Finish the opposite side first. On the target side, two affixes must be fractured in game and the third must be disposable. If that slot is still open, consider [one ordinary Well reveal](#desecrated-targets-and-the-well-of-souls) first.
2. **Prepare the fractures.** Search for **block two suffixes** in Worked examples to practise on a sword. If the item has no fractures, choose the disposable modifier to leave in place as a blocker. Apply both Forgemarks to the other two rolls before reforging. The new modifiers are random and permanent. Paste the result and recheck the groups. An existing fracture prevents adding marks. A low fractured tier in the target group can end the craft.
3. **Review the cycle.** Check that the target can appear at the Well. A retained desecration, protected disposable roll, occupied crafted slot or missing compatible reset can block cycling. The method assumes a forced addition on a full item can replace only the remaining unfractured modifier on that side.
4. **Record one step at a time.** Activate Omen of Sinistral Necromancy for a prefix or Dextral Necromancy for a suffix. Use the displayed Preserved bone and record the chosen modifier at the Well. Stop on a hit. If the disposable roll is already a desecrated miss, reset it first with a compatible Perfect Essence or alloy on the same side. Record the reset separately. **Use regular plan** returns to the ordinary route.

Set the number of cycles to compare. A cycle budget includes one omen, bone and reset per attempt. A hit saves the last reset. Under **Profit**, compare that budget with **Finished** minus **Sell now**. Check **Currency prices** for missing quotes. The per-step cap applies separately to the reveal and reset. The timeline charges only recorded steps. Add the base, marks and other setup costs separately if starting from scratch.

The glove recording allowed 60 attempts for +2. The amulet recording estimated 20–25 for T2 Spirit or better. These counts illustrate spending at current prices. Well odds are unknown, and a minimum of 45 Spirit can take longer. Choose a total loss limit and compare buying the finished item.

### Spirit amulets

Search **Worked examples** for **amulet**. The three examples start at different points in the [Spirit workshop](CraftingFieldNotes.md#spirit-amulet).

- **Magic starter.** Keep natural +3 Projectile Skills. Compare Greater Essence of the Body with a Regal upgrade. The workshop prices a manual double suffix roll with catalysts and omens. Check both results before continuing.
- **Rare before marking.** Verify +3 and the two useful natural suffixes. Two Auric Gold marks replace unwanted prefixes. Leaving flat Mana in place blocks that family while reforging. Include any expendable crafted life among the rolls you replace.
- **Prepared cycle.** Check the two fractured prefixes. Compare the available prefix resets. A Preserved Collarbone with Sinistral Necromancy is the reveal step.

For your own amulet, select T2 Spirit and enable the **45+ Spirit** option. Confirm the actual T2 roll on your current item or paste it. A 43 or 44 misses. A 45, 46 or any T1 roll (47–50) qualifies. This check uses the explicit prefix. A Solar Amulet’s implicit Spirit is separate. The regular plan reserves a Well opportunity for the cutoff. If you already have a natural hit, leave the optional Well source unset to accept it.

### +2 Projectile Skills gloves

In **Custom craft → Worked examples**, search for **projectile**. Try **premium** to start with +2 and projectile speed, **budget starter** to start with speed and resistance, or **budget cycle** to practise the last suffix. All three examples use level 82 Blacksteel Gauntlets with Kolr’s Hunt. Selecting an example replaces the item shown in the dashboard.

For your own gloves, select Kolr’s Hunt and target +2 Projectile Skills. Include the other rolls you need. Use **Paste current item** with a detailed copy from **Ctrl+Alt+C**. Check every fracture. The [workshop notes](CraftingFieldNotes.md#projectile-gloves) cover the manual Forgemark and Fracturing Orb steps. Paste the actual result to continue. An update outside the recorded steps has an unknown cost.

For the [suffix cycle](#cycling-one-prefix-or-suffix), confirm that all three prefixes are worth keeping. The reveal uses Omen of Dextral Necromancy and a Preserved Rib. Compare the quoted Perfect Essences of Grounding and Opulence with other compatible suffix resets. Keep +2 and stop when offered.

### Desecrated targets and the Well of Souls

A copied **+44 to Spirit** with the name **Marchioness’** falls in the +43–46 range. This prefix requires item level 46 and ranks [T5 on body armour](https://poe2db.tw/us/Body_Armours_int) and [T2 on amulets](https://poe2db.tw/us/Amulets). It can roll naturally. If you need at least 44 Spirit, check the value within the tier or target a higher tier.

The default route matches the stats. To reproduce the desecration, choose the stat under **Well of Souls finish**. For an exclusive Abyss modifier, choose **Well of Souls only** in the modifier picker. These targets automatically reserve one open prefix or suffix on a Rare item.

1. Follow the plan until **Ready**. An item with a full set of modifiers risks losing one. A desecrated modifier cannot be fractured and must be removed before another desecration.
2. Check the [bone and omen rules](https://poe2db.tw/us/Desecrated_Modifiers). For Spirit on body armour use a Rib. If suffixes are full and a prefix is open, the bone already has to add a prefix. If both sides are open, use Omen of Sinistral Necromancy to force a prefix. Dextral forces a suffix.
3. For one extra set of choices, activate Omen of Abyssal Echoes before revealing at the Well. Select the actual modifier you took, even if it missed. Compare selling against the cost of removing it with **Omen of Light + Orb of Annulment**. If you already removed a miss before recording the reveal, record the combined reset once.

**Reach the Well** measures the chance of preparing that base. The reveal distribution is unknown. [Observed reveal data](https://craftgaz.com/guides/desecration/) is specific to the tested equipment and patch. The planner displays attempt and reset costs separately. Enter the prepared base’s sale value and finished value to see the break-even hit chance for repeated attempts. The regular plan excludes full-item desecration, special boss omens, Putrefaction and multi-desecration tricks. [Prefix and suffix cycles](#cycling-one-prefix-or-suffix) are separate full-item comparisons.

## Game shortcuts

Open **Hotkeys** in the overlay or tray. Changes save immediately. Each plain function key belongs to one action, including its Ctrl+Alt alternative. If a selection conflicts, the old bindings stay in place. **Restore defaults** resets the shortcuts, enables plain F6 and turns off the browser link. This guide uses the defaults.

- **Stash and rewards** changes the scan key and its Ctrl+Alt alternative together. For example, choosing **F8** enables **F8** and **Ctrl+Alt+F8**. Uncheck **Use F8 without Ctrl+Alt** to keep only the combination.
- **Verify slot** defaults to **Ctrl+C**. To use a single key, choose a different function key, such as **F9**. While stash, vendor or Ritual prices are visible, hover a slot and press it once. The overlay sends one Ctrl+C to the focused game and looks for fresh item text. You can still use Ctrl+C directly. The extra key is released when the results close.
- **Vendor filters** defaults to **F5**. You can use a different function key or a listed Ctrl+Alt combination. A plain function key also enables its Ctrl+Alt alternative. Rebinding vendor filters frees F5 for a different action.
- **Chat Seller** defaults to **Space**. Choose a free function key to keep Space available for dodge rolls. You can also select a listed Ctrl+Alt shortcut. The checkbox in Chat Seller follows the selected binding.
- **Pause / resume** defaults to **Ctrl+Space** during a [Chat Seller](#chat-seller) rotation. You can assign a free function key or a listed Ctrl+Alt shortcut independently of the paste and send key.

The function key lists cover **F1** through **F11**. With PoE2 focused the overlay can capture the configured plain keys directly. A registered stash scan also has a device and key-state backup. If two overlays use the same key, set one to a different binding.

## Trade browser

This optional panel needs a browser integration that supports the [local trade link](TradeLink.md). The trade website by itself and the Trade Tiers userscript do not supply it.

1. In **Hotkeys → Trade browser**, check **Enable local browser link**. Leave **Arm / disarm** on **Ctrl+Space**, pick another combination, or select **Off** for mouse controls only.
2. Open the search you want in your browser and choose **Link this tab** in the compatible integration. Allow access to the local app if the browser prompts you. Keep the tab open. To switch searches in another tab, unlink the first one.
3. Return to PoE2. The panel appears at the top center while the game has focus. **Arm / Disarm** changes the tab's armed state. **Start live / Stop live** controls Live Search separately. The linked tab decides whether arming should also start Live Search or disarming should stop it.

The panel shows the last state reported by the tab, including any cooldown or rate-limit pause. **Updating** means a request is waiting for confirmation. An unanswered request expires without a retry.

### Show or hide the trade bar

- Click the **eye** at the right end of the bar to hide it.
- Click the **Poe2 Overlay icon** above the flasks to open the wheel. Choose **Show Trade** or **Hide Trade**. The wheel stays open while you move between options. Click the center **×** to cancel immediately, or leave the wheel for about two thirds of a second.
- The overlay remembers the bar's visibility across restarts. The browser stays linked and your trade shortcut still works. Hiding the bar leaves Arm and Live Search unchanged.

If the Trade option disappears, check **Hotkeys** for connection status and **Debug Log** for trade events. Suspended or closed tabs stop reporting.

To pause the Windows trade controls, uncheck **Show in-game trade panel** directly below **Enable local browser link**. The overlay removes the bar and Trade option, closes the local listener and releases the trade shortcut. **Loot filter** remains available. Check the setting again to restore the bar and Trade option with the saved shortcut. Allow a few seconds for the tab to reconnect, or link it again if needed. Use **Disarm** and **Stop live** first if you want those off in the browser too.

If both features use Ctrl+Space, Chat Seller keeps that key during its entire rotation, including while paused. The trade buttons still work. Choose **Ctrl+Shift+Space** for the trade shortcut to use both at once.

## Debug Log

1. Open your currency tab in PoE2. Move the cursor off the stacks, focus the game and press **F6** once. If nothing happens, try **Ctrl+Alt+F6**. Release the keys and wait for the prices to appear. A second scan press cancels or closes the first one.
2. If a quantity needs checking, hover the item while the prices are still visible and press **Ctrl+C** or your verification key. Keep the pointer on that slot until you see a result. Prices expire after 15 seconds. Scan again if they disappear.
3. Open **Debug Log** in the app or from its tray menu. **Copy log** replaces the clipboard with the log. **Save as…** writes a text file. **Clear log** removes the events from memory. Reproduce the issue before copying, saving or exiting.

| What the log shows | What to try |
| --- | --- |
| No PoE2 focus or shortcut received | Bring the game forward. Check the shortcut registration entries, try the Ctrl+Alt combination or set a different key. |
| Only PoE2 is running as administrator | Restart PoE2 normally. Chat Seller pauses input while the game runs at a higher elevation. |
| Space armed for direct capture | Chat Seller recognized the foreground game. Tap Space with chat closed. Look for **Space captured directly** and then **Paste keys sent**. |
| Paste keys sent | The overlay requested the paste. Check the actual draft in PoE2 before pressing again. If the draft is missing, stop the rotation and review the **Seller** and **Input** entries. |
| Windows error 1409 | Another app registered this shortcut. Look for **direct capture active** to see whether the plain key is still available. Rebind one app if they conflict. |
| F6 captured directly | The plain scan key reached the overlay without needing a Ctrl+Alt combination. |
| F6 received via backup | The plain key worked. Wait for the results. A second press cancels or closes them. |
| F6 unavailable | The overlay could neither register nor directly capture the key. Check for conflicts or choose another key. |
| Ctrl+F6 is not bound | Hold **both Ctrl and Alt** when pressing F6 for the alternate scan. |
| No plain F6 shortcut received | If you tried F6, check for conflicts with other overlays or keyboard software. Keep using **Ctrl+Alt+F6** if the plain key never reaches the overlay. |
| F5 received | Use the stash scan shortcut. F5 opens vendor filters. |
| Capture failed or no supported stash detected | Use Windowed or Windowed Fullscreen. Keep the entire stash on one monitor and clear tooltips and search highlighting. |
| Stash detected with uncertain stacks | Increase the UI size or verify individual stacks. |
| Clipboard unchanged or unreadable | Release Alt, hover a stored item and try Ctrl+C again. Confirm that English item text is being copied. |
| Clipboard owner unknown | Keep the pointer still on the uncertain stack or green Ritual highlight. If the overlay cannot confirm the slot, try a **Verify slot** key. |
| Ritual item verified. No market estimate available. | The copy worked. Check the item's rolls and current listings under **Rewards**. |
| Ritual rewards changed, closed or obscured | The scanned grid is no longer visible. If it is still open, move the pointer off the rewards and scan again. |
| No slot copy detected before timeout | Choose **Hotkeys → Verify slot → F9**. Scan again, hover the item and tap F9 once. |
| Item verified and prices refreshed | The copy succeeded. Review the updated stack count and subtotal. |
| Market timeout or missing prices | Check your league, internet connection and whether the prices are stale. |

The **[Shortcuts]** lines show registration and which backup detected a missed press. The **[Shortcut]** line shows when the scan starts. While a scanned grid is visible, another check can pick up a missed Ctrl+C or a fresh copy from the game over the same slot. Look for **[Verify]** in the log.

If Windows reports neither the shortcut nor a clipboard owner, the overlay can still check fresh item text over certain slots. For uncertain stash stacks, the item name and tier must match a known slot or recognized icon and the copy must include a positive stack size. For Ritual rewards, the same green highlight must cover an uncertain reward on the scanned board. Copies attributed to other apps are ignored.

The latest 400 events stay in memory until you exit. Entries include local timestamps, app version, shortcut status, game and monitor dimensions, recognition counts, price service responses and error codes. The overlay never uploads this log. Review the text before sharing. It excludes screenshots, item text, clipboard contents, chat messages, account names and file paths.

## Ground loot

1. Choose the league in Poe2 Overlay. In PoE2, show item labels, close any open panels and stand still. Press **F6** once with the labels visible. The default fallback is **Ctrl+Alt+F6**.
2. Poe2 Overlay reads English labels locally and checks supported names against market prices. The card lists up to five of the highest fresh stack totals. Cyan highlights the highest value when at least two stacks have current prices. Open **Rewards** to review all matched stacks.
3. The subtotal covers matched stacks with fresh prices only. Gold appears separately. Purple **Inspect** markers flag visible Tier 4 and Tier 5 gear. A base name cannot establish rolls, so equipment contributes nothing to the subtotal.
4. Hidden drops, overlapping labels, very small text or custom filters can cause missed items or incorrect readings. Check stack counts and gem levels before acting. Press **F6** again or move to dismiss. Rescan when the pile changes. Poe2 Overlay never picks up loot.

## Stash values

Choose your league in Poe2 Overlay. Open a supported stash tab in the English keyboard and mouse interface. Clear search highlighting, keep the full panel visible and move the pointer off the items. Press **F6**. Custom tab names are fine.

| Tab | What the scanner includes |
| --- | --- |
| Currency | 37 fixed positions, including different orb tiers, and 14 flexible storage slots |
| Delirium | 29 slots for fragments and liquid emotions, including Ancient variants. The three middle crafting slots are excluded. |
| Breach → Catalysts | 29 slots for fragments, catalysts and refined catalysts. The separate Wombgifts page is unsupported. |
| Abyss | 21 slots for the invitation, bones and Abyss omens |
| Ritual | 33 slots for fragments and omens. The scanner ignores the small currency symbols on empty groups. |
| Essence | 82 fixed positions, including special essences, and four flexible slots |
| Gems | Visible uncut Skill, Spirit and Support Gems grouped by type and level |
| Augments → Runes | 67 storage slots on the first page |
| Augments → Kalguuran Runes | 61 slots on the second page, including the separate Aldur's Legacy slot at bottom right |
| Augments → Soul Cores | 48 slots on the third page, including Jiquani's and Atziri's Soul Cores |
| Augments → Idols | 32 slots on the fourth page, marked with a skull |

On **Augments**, select the page you want to price and press **F6**. Each scan replaces the previous page's estimate. The scanner uses both the icon and its position to tell apart Ancient Runes that share artwork. Dim outlines in empty slots do not count toward the total.

Prices on items cover the whole stack. The card shows the three highest values, the total in Exalted Orbs and a Divine equivalent when a current conversion is available. The scanner skips crafting and upgrade slots. Flexible slots require a recognizable item icon. A **Fresh subtotal** excludes stale quotes, missing prices and uncertain items. Small UI scales and tooltips can interfere with recognition.

Scan each page separately. A purple **?** or a verification key on a badge means the scanner needs confirmation of the item or quantity. Hover that stack and press the key shown on the summary card (default **Ctrl+C**). **No price** means the item was identified but the overlay has no usable quote for that exact item and tier. Check the league and the item under **Rewards** before trading.

On the **Gems** tab, group by level and keep at least two English **Level** headings visible. Each heading shows a subtotal for the complete rows in view under it, including rows that wrap. **Visible subtotal** covers only the scanned groups. It leaves out cut gems, hidden rows and groups whose heading is offscreen. Scroll and press **F6** again to replace the scan. Overlapping pages may contain the same gems.

While prices are visible, hover a stored item and press **Ctrl+C** or your verification key to check it or correct the quantity. Copied cut gems can be checked in trade. Open **Rewards** to review individual items, unit prices, sources and check times. Closing or changing tabs clears the on-screen prices. The overlay also checks that the scanned slots are still visible, so a large obstruction can dismiss prices. Rescan after changing tabs, moving items or upgrading them. Estimates can differ from actual sales.

## Vendor prices

1. Choose your league in **Price check**. Open **Buy or Sell**, clear the search field and move your pointer off the stock so the title, grid and search box stay visible. Press **F6** once. The scanner checks the full visible game window, including on ultrawide displays. **F5** still opens vendor filters.
2. Each recognized item gets a market estimate for the selected league. Cyan marks the highest fresh value when at least two are priced. The side card lists up to three fresh estimates. Gold outlines use the same threshold as Ritual. Vendor cost is excluded. Item rolls can change the resale price.
3. For a **Ctrl+C** badge, hover that item and press **Ctrl+C** while the overlay is visible. You can also verify an icon match or add a missed slot this way. Gear with unknown modifiers or special variants may need individual inspection. Poe2 Overlay leaves unsupported items out of the ranking.
4. Open **Rewards** to see the full list, grid positions, quote sources and check times. Select an item and use **Open trade** to compare listings in your browser. A vendor scan uses POE2 Scout and poe.ninja. It makes no automated requests to PoE2 Trade. Rescan after changing stock or pages.

Poe2 Overlay shows the item count while it fetches prices. If nothing appears, try **Ctrl+Alt+F6** with PoE2 focused. The **Rewards** tab shows the last shortcut state and scan time, including any cancellation or error. A table of previously priced items can still be present after a failed scan.

## Ritual rewards

1. Use the English keyboard and mouse interface in **Windowed** or **Windowed Fullscreen** mode. Rewards uses the current trade league by default. You can override it in **Price check** or **Price favorites**.
2. Keep the whole Ritual reward grid and Tribute header visible. Move your pointer off the rewards so a tooltip won't cover them. Press **F6** once or **Ctrl+Alt+F6** if another app uses F6. Poe2 Overlay searches the full game window and sizes badges to the detected grid. The Ritual card shows how many rewards it found while checking prices.
3. Cyan outlines mark the highest fresh stack value, including ties. Gold outlines mark additional stacks worth at least **5 ex** by default. Adjust this under **Rewards** or set it to **0** for the best only. The summary lists up to three highlights. Grid references start at A1 in the top left, with columns A–L and rows 1–10.
4. While prices are visible, hover a reward and press **Ctrl+C** or your **Verify slot** key. Keep the pointer still until the badge updates. If a weapon shows several prompts, copy it once while the whole item is highlighted green. The overlay combines the uncertain cells covered by that highlight. It never buys rewards or spends Tribute.
5. Clicking the active reroll button while the card is visible clears the previous badges, even if prices are still loading. Poe2 Overlay waits for two matching reads of a changed board, then refreshes prices. If the overlay has closed or the new board stays obscured, move the pointer aside and press **F6** again. Scanning also works with gray dice and zero rolls left.

Closing or moving the Favours panel clears its prices, even when the overlay misses the key or click. If a tooltip covers most of the grid, prices may also clear. Move the pointer away and scan again.

Prices compare total market value in Exalted Orbs. Totals of at least one Divine Orb display in Divines when the same feed supplies the conversion. The comparison requires two current values. It excludes stale quotes and uncertain items. Check individual Tribute costs and affordability in-game. A high market value alone does not establish value per Tribute.

The scanner uses local icon fingerprints and visible stack counts. It checks red and blue slots and groups dimmed equipment across cells. Shared artwork, obscured icons or unusual UI scaling may require manual checking. Unique estimates cover the ordinary item and cannot account for specific rolls. Copied rare, magic, unidentified, corrupted, mirrored and upgraded gear is left unpriced. Select the reward under **Rewards** to compare listings on official trade. Check high-value items before making your choice.

## Expedition rewards

1. Check your league in **Price check** or **Price favorites**. In PoE2, use the English keyboard and mouse interface in **Windowed** or **Windowed Fullscreen** mode.
2. Open **Runeshape Combinations** and press **F6** once. Keep the list still and clear of tooltips. Poe2 Overlay reads the name and count beside or below the rune symbols. Prices line up with the reward names beside the book. In a narrow window, prices move inside the rows to keep the names visible. The scanner skips clipped and **Undiscovered** rows. To check the next page, scroll and press **F6** again.
3. Poe2 Overlay automatically checks trade listings for recognized skill and support gems missing a fresh bulk price. **LV 20** uses that exact level. **ANY LV** compares all levels when the recipe doesn't specify one. **≈** marks an estimate from current asking prices. A Verisium pile shows the price per unit because the list omits the quantity.
4. Once the checks finish, cyan marks the highest fresh total in Exalted Orbs (ex). Equal winners show **TIE**. **TOP FRESH** or **FRESH TIE** means only some totals qualified. At least two current totals are needed. Stale quotes, single-seller estimates and prices without a stack size cannot win. You select the reward yourself.

The trade check samples up to ten of the cheapest available uncorrupted listings in the selected league, keeping the lowest ask per seller. It uses the second-lowest ask with three or more sellers and the lower ask with two. **1 ASK** is for reference only. The **Rewards** tab shows the source and check time. Actual sale prices may differ.

**Rewards → Use Trade for gems** is on by default. Turn it off to use bulk prices only. Missing gems then show **Trade off**, and **Open trade** remains available for a manual comparison.

Only a Runeshape scan can start automatic requests to PoE2 Trade. The overlay shows eligible cached estimates first and keeps them in memory for up to five minutes. If the same gem appears with and without a level, the overlay checks the unrestricted listings first. It calculates a separate exact-level estimate when at least three distinct sellers offer that level on the page. Otherwise it runs a separate level-filtered search.

Searches can start 2.2 seconds apart. The overlay sends one request at a time and reserves capacity for the browser by using at most half of each reported window, rounded down with a minimum of one request. The local maximum is two searches in ten seconds and seven per minute. **Waiting** counts down to the next request. Ten separate uncached searches can still take over a minute. A long wait or a rate-limit response stops remaining requests and marks them **Rate limit**. The app observes the server cooldown.

Closing or scrolling the list clears the badges and cancels pending searches. The overlay checks the visible lettering during and after pricing to catch missed clicks or keypresses. A large obstruction can also dismiss it. Switch away from PoE2 or press **Escape** or your scan shortcut to cancel manually.

## Reward controls and prices

Click away from the reroll button, press Escape or the shortcut again, or switch windows to dismiss the overlay. The 15-second display period begins after pricing finishes. Rescan after a purchase. Poe2 Overlay registers **Ctrl+Alt+F6** separately so you can use it even when **F6** is available. If two tools react to F6, change your [game shortcuts](#game-shortcuts).

### Support gems and other rewards

Open **Rewards** in Poe2 Overlay or the tray menu to review the last scan, quantities, prices, sources and local check times. Poe2 Overlay uses [POE2 Scout](https://api.poe2scout.com/swagger/index.html) and checks [poe.ninja](https://poe.ninja/docs/api) for missing or expired estimates. For unique Ritual charms, Poe2 Overlay prefers fresh poe.ninja charm listings and falls back to Scout. Other supported rewards include Omens, uniques, currency, some support gems, runes, alloys and flux. Manual prices from older versions are ignored.

- Amber **STALE** marks an old or unverified estimate. Its value is shown for reference in **Rewards** and excluded from the ranking. If a price expires while the overlay is open, the badge and ranking change automatically.
- **No quote** means the reward lacks a usable estimate. **No asks** means the listing check found no matching offers. **No rate** means a current conversion was unavailable. For optional verification, select a reward in **Rewards** and click **Open trade**.
- **Rechecking reward text** means Poe2 Overlay is taking one more look at the panel. It retries uncertain text locally at different sizes and contrast settings, then takes at most one additional capture before pricing. **Text unclear** means it could not read the reward reliably. That row stays out of the comparison. Check for a tooltip covering the item or a partially visible row.

Poe2 Overlay checks the feed's timestamp, reported age and expiry on each scan. The maximum age is 10 minutes. Earlier expiry, a failed refresh or an unverified timestamp makes the quote stale. Checking an unchanged feed version does not extend its age. **Checked** shows when Poe2 Overlay last received the quote. Providers update on their own schedules, so an individual trade may be older. Exalted Orbs have a fixed value of 1 ex each.

Poe2 Overlay reads the game window locally and discards the captured image. Bulk price requests use the league and item categories. A Runeshape listing check sends the league, gem name, level when shown and search filters to PoE2 Trade, then requests the returned listing IDs. The image stays on your computer. **Open trade** opens a separate search in your browser.

## Infusion rings

Open **Infusions** in Poe2 Overlay or its tray menu. Check **Show buff rings in PoE2** and select the buffs you want. Live tracking starts off on new profiles. Upgrades keep your saved switch and tracker choices, with all three elemental rings selected for profiles that previously tracked them together. Use **Windowed** or **Windowed Fullscreen** with the keyboard and mouse HUD.

- Cyan shows Ice (Cold), violet shows Lightning, orange shows Fire and green double chevrons show Frenzy Charges. Each lit segment represents one stack or charge. A lit diamond marks a full ring. Uncheck an element or Frenzy Charges to skip its detection and hide its ring. The number beside each checkbox sets its stack limit.
- The overlay appears beside your character when a tracked buff or resource is active. It lets clicks through and hides when everything is empty, you switch away or the vendor picker opens. **Hide individual empty rings** also hides empty badges.
- Use **Cycle stacks** to preview different counts. The default limits are four Ice, three Lightning, three Fire and three Frenzy Charges. Set each limit from 1 to 9 to match your build. If the detected count exceeds the limit, the ring expands.
- Drag **Transparency** to fade all rings and badges. At 0% they retain their original brightness. At 100% they disappear and scanning pauses. The setting saves when you release the slider.
- Adjust **Size**, **Horizontal offset** and **Vertical offset** to position the rings. Positive offsets move them outward and down. **Split rings across both sides** puts Ice and Frenzy on the left and Lightning and Fire on the right. **Reset layout** restores 0% transparency and keeps your limits and tracking preferences.

With live tracking on, the selected buffs share a single check of the top two rows about six times a second while PoE2 has focus. The overlay reads the visible counts and discards the pixels. A single stack can show a 1 or a silver rim. Hidden icons, different HUD layouts, scaling and colour changes can affect detection.

For resource tracking alone, uncheck Ice, Lightning, Fire, Frenzy Charges and Sand timer. This skips the top rows entirely. The overlay reads only the selected resources on the lower HUD. Clearing **Show buff rings in PoE2** stops all live buff and resource checks without changing your selections. The wheel, **Pick loot** and manual price checks remain available.

### Sand timer

**Infusions → Sand timer** is preselected for live tracking. It follows the gold swirl and the time directly below it on either buff row. The hourglass beside your character shows the remaining minutes and seconds, turns red at **0:05** and disappears when the buff ends. It works even if you have no infusions.

While the icon stays visible, the countdown uses the last readable time if the digits become obscured. It allows up to 1.6 seconds for a missing icon to reappear as buffs rearrange. The timer clears at expiry and double-checks an unexpectedly early **0:00**. Longer icon gaps appear in **Debug Log** under **Sand**. Use **Cycle stacks** to preview the normal and final five seconds. **Size**, offsets and **Transparency** apply to the timer and the rings together.

### Rage, Shroud, Tear Through Reality and Glory

**Infusions → Resources** offers four optional indicators. All start off. They need the default lower-right keyboard and mouse HUD visible.

- Enable **Track Rage** and set **Maximum Rage** to match your character. The red badge estimates Rage from the filled portion of the bar above the skill buttons. Its accuracy depends on the cap and visibility of the bar.
- Enable **Track Shroud readiness** and choose the slot that holds Shroud. The default is **Upper row · right**. Click **OK** and enable **Show buff rings in PoE2**. A mint **SHROUD** badge appears beside your character when the skill icon looks ready. It disappears on cooldown or if the icon is covered. No calibration is needed. The badge tracks readiness only. If you move the skill, update **Shroud skill position**.
- Enable **Track Tear Through Reality charges**. The default **Tear skill position** is **Upper row · middle**. With **Split rings across both sides** checked, a violet **TEAR 1** or **TEAR 2** badge appears on the left. Otherwise it joins the resources on the right. Its fill is half or full. It disappears at zero and when the icon or its number cannot be read. The counter reads the visible digits directly and needs no calibration. Use **Cycle stacks** to preview it.
- For Glory, put your skill in a visible slot. Enable **Track Glory readiness** and select its position, counting from the left on the chosen row. When the skill is ready, click **Learn ready icon**. The window hides. Return to PoE2 within five seconds and keep the pointer off the fully lit icon until the capture finishes.

The gold **GLORY** badge lights when that slot resembles the learned icon. It shows readiness only. A cooldown, animation, weapon swap or covered slot can affect the match. Learn the icon again if you change skills, move it or alter the HUD. The overlay saves 36 average colours locally and discards the image.

## Vendor filters

1. Open PoE2 in **Windowed** or **Windowed Fullscreen**. Open a vendor's **Buy or Sell** window or Ange's **Manage Shop** panel and press **F5**.
2. Poe2 Overlay takes one snapshot of the visible game window and opens the preset dropdown beside the search field. If the field cannot be located, the dropdown opens at the pointer. Choose **Campaign movement and spells** or another preset. A brief **Copied to clipboard** notice confirms the copy.
3. Focus the vendor search with **Ctrl+F** or a click, then press **Ctrl+V**.

Use the **Vendor filters** tab to add, change, or delete presets. The editor takes one line per preset and shows PoE2's 250-character limit. Add any quotes that belong to your search. The starter preset already includes the quotes and backslashes from your regex. [PoE2 regex guide](https://mobalytics.gg/poe-2/guides/regex)

### Purple outlines

- Turn on **Bright purple match outlines** and press **F5** after applying the filter. The picker reports the match count. Choose **Keep purple outlines** to close the picker while you look over the matches. Copying a preset also keeps the current outlines visible until you change the filter or leave the shop.
- Escape, a click outside the picker, and switching away dismiss the vendor overlay. It also expires after 15 seconds. Press **F5** again after changing pages or filters to see the updated matches.

The scan looks for either English keyboard-and-mouse shop layout. Windows text recognition runs locally and the snapshot is discarded after the scan. Use **Ctrl+Alt+V** to open presets directly, or enable **Show the preset button while PoE2 is active** in Poe2 Overlay.

If another tool also reacts to **F5**, choose **Hotkeys → Vendor filters** to assign a free function key. **Ctrl+Alt+V** always opens the preset menu directly when available.

## Price checks

Hover an item in PoE2 and press **Ctrl+C**, then **Ctrl+Alt+P**. You can also open the **Price check** tab and click **Read copied item**. The tab reads English PoE2 item text and shows the base, rarity, properties, and copied modifiers.

The default league follows the current softcore trade league. Choose a different league if needed. Matching currency, level-specific uncut gems, and supported uniques get POE2 Scout estimates when available. Stackable items show per-item and stack estimates. These are aggregate prices, so a unique's exact rolls can change its value. [POE2 Scout API](https://api.poe2scout.com/swagger/index.html)

Use **Open official trade** to compare base or unique listings. For rare items where the modifiers drive the price, **Shift+Alt+click** the original item in PoE2 to open the game's Market with its modifiers filled in. [PoE2 patch notes](https://www.pathofexile.com/forum/view-thread/3932540)

## Price favorites

Open **Price favorites** in Poe2 Overlay or from the system tray. Choose **Normal base** or **Currency**, select or type an item name, and click **Add favorite**. To add a Normal item or currency directly from PoE2, hover it, press **Ctrl+C**, and use **Add copied item**. The starter favorites are Normal Irradiated, Ritual, and Breach Tablets and a Normal Heavy Belt.

**Price check** checks the selected row. **Refresh all** checks your saved favorites, and **Load item list** downloads more names for the picker. Adding a new favorite checks that item if no lookup is in progress. Changing the league clears old prices. Leaving the tab, minimizing Poe2 Overlay or switching to another app cancels pending price checks. Poe2 Overlay makes no market requests at startup or while idle.

**Checked** shows when Poe2 Overlay retrieved the estimate. **STALE** marks expired estimates or a previous price kept after a failed refresh. Hover over the cell for details. The app updates this label locally without downloading prices.

Tablet prices use poe.ninja listings and currencies use its Currency Exchange estimates. Other Normal bases use POE2WAY's 14-day listing median for the first sufficiently sampled item-level band. Each provider publishes updates on its own schedule. **Open official trade** opens the exact base and rarity in the selected league so you can compare individual listings. [poe.ninja API](https://poe.ninja/docs/api) · [POE2WAY base prices](https://www.poe2way.com/market/bases)

## Chat Seller

Open **Chat Seller**, enter your sale message, and select a channel range. The default range is 1–20, with `/trade {channel}` as the command template.

1. Start the rotation and focus PoE2 with chat closed. Tap **Space** to open chat, clear the existing prefix, and paste the entire join command with Ctrl+V. Check the completed line in the game, then tap **Space** again for **Enter**.
2. Once you see the channel you want in PoE2, use the same two presses to paste and send the listing. Poe2 Overlay includes the trade prefix `$` and leaves the latest pasted line on the Windows clipboard. The next channel is ready as soon as you send the listing.
3. For a failed join, use **Retry join** (**Ctrl+Alt+J**) to queue the same join command again. **Skip channel** (**Ctrl+Alt+K**) advances to the next channel. Close any open draft before using Space again after a retry, skip, or focus change.
4. After you send the last listing or skip the last channel, the rotation returns to your first channel. Your next **Space** pastes its join command. Click **Stop** to end the loop.

**To pause**, press **Ctrl+Space** with PoE2 focused or click **Pause** in Chat Seller. Space returns to the game. Retry and skip are disabled. If a draft is still open in chat, close it with **Esc**.

**To resume**, press **Ctrl+Space** again or click **Resume**. The rotation keeps your channel and remembers whether you were joining or listing. Your next **Space** pastes a fresh draft. Check it before pressing Space again to send.

**Use Space in PoE2** reserves the key while the rotation is running and PoE2 is focused. Choose **Change hotkeys** to change either shortcut. Holding a key does not confirm a draft. Changing focus, switching clients or rebinding also clears confirmation. Close any open draft with **Esc** and start the current step again. [GGG macro rules](https://www.pathofexile.com/developer/docs/index#policy)

### Whisper sounds

**Extra whisper sound** in Chat Seller and the tray menu controls the overlay’s Windows chime. PoE2 keeps its own audio settings in every mode. Your choice is saved independently of the rotation.

| What you want | Extra whisper sound | Only when PoE2 is in the background |
| --- | --- | --- |
| PoE2’s own sound only | Off (default) | — |
| PoE2’s sound in game and a Windows chime when you switch away | On | On |
| An extra Windows chime for all incoming whispers | On | Off |

**Test chime** previews the Windows sound. The overlay reads new incoming whispers from `Client.txt` only while the extra sound is on. Turning it off stops monitoring. Turning it back on skips old whispers.

If the game is silent, check **Options → Sound → Chat Alerts Volume** and **Master Volume** in PoE2. With **Mute in Background** on, you can use the background-only chime while keeping other game audio quiet when you switch away.
