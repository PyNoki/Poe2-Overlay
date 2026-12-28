# Poe2 Overlay

[**Download the Windows installer**](https://github.com/PyNoki/Poe2-Overlay/releases/latest/download/Poe2Overlay-Setup.exe) · [Release notes](https://github.com/PyNoki/Poe2-Overlay/releases/latest) · [User guide](docs/Guide.md) · [Report an issue](https://github.com/PyNoki/Poe2-Overlay/issues)

Poe2 Overlay is a Windows companion for Path of Exile 2. Compare visible loot, stash stacks and rewards, check prices, save vendor searches and track infusions and Frenzy Charges while playing.

## Get started

1. Download and run **Poe2Overlay-Setup.exe**. Choose **Launch Poe2 Overlay** when setup finishes or open it from the Start menu. Setup installs for your Windows account.
2. Use PoE2 in **Windowed** or **Windowed Fullscreen** with the English keyboard and mouse interface. Confirm your league under **Price check**.
3. With PoE2 focused, press **F6** over a pile of visible loot, an open stash or a reward grid. Check the results under **Rewards**.

For [stash values](docs/Guide.md#stash-values), press **F6** on each visible page. The scanner supports Currency, Delirium, Breach Catalysts, Abyss, Ritual Omens, Essence and uncut Gems. On the Augments tab, scan **Runes**, **Kalguuran Runes**, **Soul Cores** and **Idols** separately. Hover a stack marked for verification and press **Ctrl+C** to check its identity and count.

Click the icon above your flasks and choose **[Loot filter](docs/Guide.md#loot-filter)**. Pick a base filter, find an item and choose **Show**, **Hide** or **Use base**. Preview labels, choose alerts and click **Apply**. In PoE2, refresh **Options → Game → Item Filter** and select **Poe2 Overlay** once. The editor keeps your original filter intact.

To edit a visible drop, choose **[Pick loot](docs/Guide.md#pick-loot-from-the-screen)** on the wheel. Click a highlighted label to open that item, then try **Divine**, **Exalted** or **Chaos** to copy the orb's style and alert. **On screen** lists the other recognized items from the same snapshot. The game keeps running while you pick.

Use **Variants** under the preview to choose **Plain**, **Superior** or **Exceptional** gear in any combination. They share one style per base. For example, pick **Superior Knight Armour**, choose **Show** and uncheck **Plain** to keep Superior and Exceptional drops. [How quality and sockets work](docs/Guide.md#choose-gear-variants).

**Protect uniques** is on by default. To give unique drops their own look or sound, choose a base under **Gear** or **Pick loot**, switch to **[Uniques](docs/Guide.md#style-unique-drops)** and apply a preset. Unique rules take priority over the gear rule for that base.

**Share an editable filter** from **Loot filter → Manage… → Export profile…**. Send just the `.poe2profile` file. Your friend chooses **Manage… → Import profile… → Import & apply**. The overlay adds the profile, its base filter, item rules, linked presets and sounds, and backs up any copied filter automatically. [Share a full profile](docs/Guide.md#share-a-full-profile)

Choose **Browse all…** for 20 label colors and 8 full styles. To share individual styles or restore a preset backup, use **Export presets…** and **Load presets…**. Both commands are also under **Manage…**. [Share presets](docs/Guide.md#share-or-restore-loot-presets)

To hide lower tiers of a base, pick it and choose **Gear rules → Hide below T3**. Higher tiers follow the base filter unless you choose **Show** or give them a style. For different thresholds by rarity, choose **Show**, set **Default ilvl** and customize the minimum level and tier under **Normal**, **Magic** and **Rare**. **OR show → T3+** lets Tier 3 and higher through even for unchecked rarities. Choose **Any ilvl**, **Quiet below** or **Min ilvl** beside the tier to control what happens below the minimum. See the [Storm Dagger example](docs/Guide.md#choose-rarities-and-a-minimum-item-level).

Choose **Import MP3…** beside **Play** to copy a local MP3 or WAV into the PoE2 filter folder. Changing the alert or volume plays a short preview. Click **Play** to hear it again.

Save a style with **+ Save preset**. Choose it under **Browse all… → My presets** to link more items. Click **Edit** beside the name to change the style or sound for all linked items across profiles. **Apply** writes the selected profile to the game filter. [How linked presets work](docs/Guide.md#save-and-reuse-loot-presets)

**Manage… → Edit linked rules…** lets you set a minimum item level for gear linked to one or more presets in the current profile. Choose **Select linked** to edit other conditions together in **My rules**. [Bulk edits and tier exceptions](docs/Guide.md#edit-rules-linked-to-a-preset)

The editor shows both the file it saves and the filter selected in PoE2. If they differ, select **Poe2 Overlay** in the game, then click **Refresh** in the editor. With chat closed, use **Apply & reload** from the wheel to write the file, return to PoE2 and send `/reloaditemfilter` once using the clipboard. **Apply** alone leaves chat and the clipboard untouched.

Use 64-bit Windows 10 or 11 with .NET Framework 4.8 or later. Text scans need Windows English OCR. If text recognition is unavailable, add the English (United States) language features in Windows Settings. Market prices and update checks need internet access.

Open **[Master Crafter](docs/Guide.md#master-crafter)** from the overlay or tray. Copy a finished item in game with **Ctrl+C**, press **Ctrl+V** in the overlay, then choose **Plan a copy**. Adjust the target tiers and start with a blank white base or a blue starter. Choose **Custom craft** to enter your own modifiers. Set your league in **Price check** for current currency quotes. Costs default to Divine Orbs when a rate is available.

**Starting base** compares the blank base with Magic items you could buy. Confirm only the rolls your item already has. Follow **Progression** one action at a time. Copy the updated item in game and press **Ctrl+V** in the dashboard or overlay after each roll. Exact matches record the displayed action. Type a modifier or tier to select it manually. Check the targets and currency timeline or use **Continue craft** to pick up the last attempt.

If you only need one more prefix or suffix, [check whether you can cycle that modifier](docs/Guide.md#cycling-one-prefix-or-suffix). Open **Custom craft → Worked examples** to try a [+3 Projectile Skills amulet with 45+ Spirit](docs/CraftingFieldNotes.md#spirit-amulet) or [+2 Projectile Skills gloves](docs/CraftingFieldNotes.md#projectile-gloves). The [field notes](docs/CraftingFieldNotes.md) cover the sword walkthrough and twelve crafting cases.

The installer is unsigned, so Windows may show an unknown publisher warning. Each [release](https://github.com/PyNoki/Poe2-Overlay/releases) includes a SHA-256 checksum for its installer.

| Shortcut | Action |
| --- | --- |
| **F6** or **Ctrl+Alt+F6** | Check visible [loot](docs/Guide.md#ground-loot), [stash](docs/Guide.md#stash-values), [vendor offers](docs/Guide.md#vendor-prices), [Ritual](docs/Guide.md#ritual-rewards) or [Expedition](docs/Guide.md#expedition-rewards) |
| **Ctrl+C** over a scanned slot | Verify a stack or item while stash, vendor or Ritual prices are visible |
| **F5** or **Ctrl+Alt+F5** | Find the vendor search box and open [saved filters](docs/Guide.md#vendor-filters) |
| **Space** during an enabled [Chat Seller](docs/Guide.md#chat-seller) rotation | Paste a draft, then press again to send after checking the text |
| **Ctrl+Space** during a Chat Seller rotation | Pause to use Space in game. Press again to resume at the same channel and step. |
| **Ctrl+Space** with a linked trade tab | Arm or disarm the [trade panel](docs/Guide.md#trade-browser). Chat Seller has priority during a rotation. |
| **Ctrl+Alt+V** | Open vendor presets directly |
| **Ctrl+C**, then **Ctrl+Alt+P** | [Check the price](docs/Guide.md#price-checks) of the hovered item |
| **Ctrl+V** in the overlay | Paste into **Master Crafter** or the active **Price check** tab. Editable fields retain ordinary paste. |

Open **[Hotkeys](docs/Guide.md#game-shortcuts)** to change the default keys for vendor filters, Chat Seller, stash and reward scans, or slot verification. **Pause / resume** has its own binding. To troubleshoot, repeat the issue with PoE2 focused, then open **[Debug Log](docs/Guide.md#debug-log) → Copy log** before exiting.

The optional **Trade browser** panel needs a [compatible browser integration](docs/TradeLink.md) in one open trade tab. Enable **Hotkeys → Trade browser → Enable local browser link**, link the tab in the browser and return to PoE2. Use **Arm** and **Start live** independently without switching windows. The installer includes the Windows controls only. The separate Trade Tiers script below does not provide this link.

Click the **eye** at the right of the trade bar to hide it. Click the **Poe2 Overlay icon** above your flasks and choose **Show Trade** or **Hide Trade** on the wheel. The overlay remembers your choice. The link, trade shortcut, Arm and Live Search keep working while the bar is hidden.

To pause the trade controls, uncheck **Show in-game trade panel** under the link setting. This removes the bar and the Trade option, closes the local connection and releases the trade shortcut. **Loot filter** stays on the wheel. Check the box again to resume with the same key. The browser keeps its own Arm and Live Search states.

For live tracking, enable **Infusions → Show buff rings in PoE2** and check the buffs you want. Ice, Lightning, Fire and Frenzy Charges each have their own switch and stack limit. The **Sand timer** turns red for the final five seconds. Under **Resources**, track Tear Through Reality charges, Shroud readiness, Rage or a calibrated Glory skill. The violet **TEAR** counter appears on the left in split mode and hides at zero. See the [tracking guide](docs/Guide.md#infusion-rings) for setup and limitations.

See the [full guide](docs/Guide.md) for price favorites, Chat Seller and fallback shortcuts. Check results before trading. Text recognition can miss items and market estimates can be stale.

## PoE2 Trade Tiers for Tampermonkey

[Install the separate userscript](https://raw.githubusercontent.com/PyNoki/Poe2-Overlay/main/Userscripts/PoE2-Trade-Tiers.user.js) with Tampermonkey, then refresh the English PoE2 trade page. It runs independently of the Windows overlay. Add a numeric **Stat Filter** and click **Tier** beside Min and Max. Pick an item category or base on the site first to narrow the choices, or choose a matching equipment or affix group in the dropdown.

The picker and bulk controls default to **Tier or better**, which fills the matching threshold and clears the opposite bound. The second option, **Exact tier**, fills both bounds. Reopen the picker for **Undo** or **Clear range**, or type directly in the fields. Press Search yourself when ready. The script bundles its data and makes no requests.

When you open a price-check link or saved search, the picker reads the restored filters and highlights matching tiers without changing any values. **T6** on a Min of 14 means that 14 falls within T6. Higher rolls can also pass. **T1/T2** means those tiers overlap, and **≈T1** marks a threshold between damage tiers where the nearest qualifying average is T1. Hover for details. The original item's exact affix cannot always be recovered from a search threshold.

Use **Make all T1** or select **Other tier** above the rows to update **This group**. Switch to **All groups** for a whole search. Choose **Equipment** if blank rows need a range. Existing row choices take precedence. Filters with incompatible equipment, unresolved affixes or missing tiers stay unchanged, as do disabled and hidden rows, Count totals and weights. **Undo bulk** restores the last batch while keeping later edits.

New filters get a picker as you add them, including rows in a **Count** group. Disabled filters let you preview tiers. Enable the filter to apply a range. If a known stat has no matching range for your selected equipment, the picker labels the other equipment that supports it. For weapon speed, choose **Attack Speed (Local)**.

These are numeric presets. For added damage the site filters by average damage, so a one-handed sword roll of `(88–101) to (133–154)` gives `110.5–127.5`. An adjacent tier or a combined stat can also satisfy a range. Unknown filters and group totals retain their usual controls. See the [test and rebuild instructions](docs/Testing.md#poe2-trade-tiers).

## Settings and updates

Open **Settings** in the app or from its system tray menu. Closing the window keeps the overlay running by default. Double-click the tray icon to reopen it or right-click and choose **Exit** to quit.

- Automatic checks run at startup and every six hours while the app is open. A newer stable GitHub release with an installer triggers a tray notice and an update link in the window.
- Turn off automatic checks at any time. **Check for updates** works on demand. The app only downloads an installer when you choose **Update now**.
- In **Settings**, choose **Update now** when a new version is available. You can cancel the download. The overlay verifies the installer and asks Windows to open it. If Windows prompts you, review the download before continuing. The overlay exits for setup, then reopens to **Settings**.
- **Upgrading from v1.0.0 or v1.1.0?** These versions need one manual upgrade. [Download the installer](https://github.com/PyNoki/Poe2-Overlay/releases/latest/download/Poe2Overlay-Setup.exe), choose **Exit** from the overlay's tray menu and run setup. You can skip intermediate releases.
- If an update fails, choose **Check for updates** and retry. **View releases on GitHub** is always available for a manual upgrade.
- Preferences live in `%LOCALAPPDATA%\Poe2Overlay\settings.xml` and survive upgrades and uninstall. **Open settings folder** shows the file after your first saved change.

### Moving from Shop Desk

Exit the previous version from the tray. On first launch, Poe2 Overlay imports `PoE2ShopDesk.settings.xml` if it is beside `Poe2Overlay.exe` and no new profile exists. For a separate installation, use **Open settings folder**, exit the overlay and copy your old XML there as `settings.xml`. Back up any existing profile first. To reuse a previous local loot filter, select it as the base in **Loot filter**.

## Data and controls

- Editing and applying loot filters work offline. The editor reads local filters, cached PoE2 subscriptions and the game's selected and last successfully loaded filters. Drafts live in `%LOCALAPPDATA%\Poe2Overlay\loot-editor.json`. Applying a profile writes `Poe2 Overlay.filter` in your PoE2 filter folder and keeps the previous version as a backup. The editor never edits the game configuration or the source filter.
- Numbered alert previews download from [FilterBlade](https://www.filterblade.xyz/?game=Poe2) on first use and are cached in `%LOCALAPPDATA%\Poe2Overlay\AlertPreviews`. The request identifies the alert number. Your filter, item names and custom sound files stay on your PC.
- **Pick loot** reads the visible PoE2 window once per request with Windows English OCR. It keeps the image in memory only for the selection and recognition work. Only matching catalog entries remain in the editor. Picking an item sends no clicks or keystrokes to PoE2.
- The wheel does not capture the screen. Live buff tracking starts off on new profiles. When enabled, selected buffs share one local capture of the first two rows per check. Selecting only resources skips the buff rows and reads just the chosen Rage bar and skill slots for Shroud, Tear Through Reality or calibrated Glory. Readers on the same slot share a capture. Glory calibration saves a grid of average colours in your settings.
- While PoE2 has focus, the overlay can intercept the selected function keys and Chat Seller shortcuts. Pausing a rotation releases the paste and send key while keeping the resume shortcut available. The scan backup checks the selected scan key, modifiers and, during Ritual verification, Ctrl+C. The overlay never records typed text. It compares Windows elevation for the verified game and overlay to diagnose input failures.
- Item checks use copied item text. If Windows reports neither a shortcut nor a clipboard owner, the overlay can check a fresh change while PoE2 has focus and the pointer stays over a known uncertain stash stack or a highlighted, uncertain Ritual reward. Vendor presets and Chat Seller can replace clipboard contents.
- Price lookups send league and item queries to market providers. Expedition can request trade listings for missing gem prices. The [guide](docs/Guide.md#reward-controls-and-prices) covers providers, timing and controls.
- Master Crafter writes its local dashboard and price snapshot to `%LOCALAPPDATA%\Poe2Overlay\MasterCrafter.html`. **Plan a copy** includes item text up to any trade note in that local file. Opening **Custom craft** from the overlay replaces the file without an item. Craft planning does not send pasted text to pricing services. Saved comparisons use browser storage. The official trade link opens a base search for the selected league. Modifier odds use [Craft of Exile](https://beta.craftofexile.com/?game=poe2) data, [PoE2DB socket effects](https://poe2db.tw/Socket-bound_Augments) and [community weight estimates](https://poe2db.tw/us/weightings).
- The dashboard loads currency icons © Grinding Gear Games from `web.poecdn.com` using fixed PoE2 image paths from [POE2 Scout](https://api.poe2scout.com/swagger/index.html). The CDN can see which images are requested. Requests omit the referring page and pasted text. The installer contains the image paths and original offline illustrations.
- After opening the planner, each explicit roll paste into Master Crafter replaces the last message in the adjacent `MasterCrafter.Roll.html`. The latest dashboard checks this local file while visible. It ignores messages older than ten minutes. Closing the overlay normally, clearing the item or starting a new session clears the message. **Continue craft** uses local browser storage for the latest parsed selections, values and roll history per league and dataset. Use **Forget** on the resume banner to remove it.
- **Debug Log** keeps the latest 400 events in memory. You choose whether to copy or save the text. It excludes screenshots, clipboard contents, chat messages, file paths and account names.
- Chat Seller only starts when you start a rotation. It can send keyboard input to the focused game. Optional whisper alerts read the game’s local `Client.txt`. Keep your settings file private since it can contain a sale message and local file paths.
- The optional trade link listens on `127.0.0.1:47831` only while enabled. One compatible local tab reports its armed state, live status and timer. The overlay can request arm, disarm, start and stop. No listing details, search text, browser credentials or game input are needed by the link.
- The updater requests public release metadata from GitHub using the app name and version. It sends no settings, screenshots or game credentials. When you choose to update, it checks the selected version, installer size and SHA-256 digest against GitHub's release data. The installer is unsigned.

This is an unofficial community project. Review [Grinding Gear Games’ developer policy](https://www.pathofexile.com/developer/docs/index#policy) before using third-party tools.

## Build and release

On Windows x64, run these commands from the repository root in PowerShell. The build uses the .NET Framework compiler and Windows metadata. The offline tests and crafting data generator use Node.js 18 or newer. Only the packaging step requires [Inno Setup 6.7.4](https://jrsoftware.org/inno-setup/downloads).

```powershell
.\Build.ps1
.\Tests\RunTests.ps1
.\Installer\BuildInstaller.ps1
```

The outputs are `Poe2Overlay.exe` and `dist\Poe2Overlay-Setup.exe`. See [testing notes](docs/Testing.md) for optional screenshot and keyboard tests.

To publish a release, update `AppInfo.Version` in [src/AppInfo.cs](src/AppInfo.cs) and optionally add release notes in `docs/Release-vX.Y.Z.md`. Commit the changes, push `main` and push the matching tag, for example `v1.1.0`. The [Windows workflow](.github/workflows/windows.yml) verifies the version, runs the tests, checks installation and removal, then publishes the tested installer and checksum. Regular commits do not trigger update notices.

Released under the [GNU General Public License v3](LICENSE).
