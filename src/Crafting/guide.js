// The guide is available offline. All markup and link labels below are static.
const CraftGuide = {
  html() {
    const link=(url,label)=>`<a href="${url}" target="_blank" rel="noopener">${label}</a>`;
    const db=(page,label)=>link('https://poe2db.tw/us/'+page,label);
    const sources=(...links)=>`<p class="copyNote">${links.join(' · ')}</p>`;
    return `<div class="craftGuide">
      <p class="eyebrow">Path of Exile 2 · 1.0</p>
      <p>Open a topic for the next decision. The guide works offline. Reference links open in your browser.</p>

      <details open>
        <summary>Start a craft or copy a finished item</summary>
        <ol>
          <li><b>Set a target.</b> Paste a finished item with Ctrl+V. Keep the stats you need and choose the lowest tier you would accept. T2 accepts T2 or T1. Use Ctrl+Alt+C in game to separate hybrid affixes.</li>
          <li><b>Choose your starting item.</b> Starting base compares white with the best single modifier and prefix / suffix pair from your targets. The purchase is separate. Confirm a blue start only if your item matches the listed tiers and has no extra rolls. Otherwise paste your actual item.</li>
          <li><b>Protect the keepers.</b> Include every essential affix in the targets. A planner lock excludes risky actions from consideration. Only an in-game effect such as a fracture can protect a roll in game.</li>
          <li><b>Take one action.</b> Follow Progression. Copy the updated item with Ctrl+C and press Ctrl+V here or in the overlay. An exact match records the shown step immediately. Check the last roll and use Undo if needed. For manual entry, type a stat, affix or tier and press Enter.</li>
          <li><b>Check the target list.</b> Can roll marks tiers available this step. Blocked identifies obstacles. Check recovery options before spending. A permanent fracture can brick the target.</li>
          <li><b>Check the orb grade.</b> When grades share the same game image, II marks Greater and III marks Perfect. Read the full name beside the icon. Offline illustrations can look different.</li>
          <li><b>Follow the currency timeline.</b> Recorded steps show actual entries. Later steps illustrate one way to succeed. Their costs and example rolls change when you record a different result. Continue craft restores the latest attempt on this device.</li>
        </ol>
        <p>Magic gear usually holds one prefix and one suffix. Rare gear usually holds three of each. Some rings change those limits. Count a hybrid with two stat lines as one affix. Implicits and socket bonuses use no ordinary affix slots.</p>
        ${sources(db('Item_Rarity','Rarity limits'),db('Rings','Special rings'),db('Modifiers','Modifier tables'))}
      </details>

      <details>
        <summary>Choose a currency and grade</summary>
        <div class="scroll"><table>
          <thead><tr><th>Starting item</th><th>Next move</th><th>When to use it</th></tr></thead>
          <tbody>
            <tr><td>White</td><td>Transmutation</td><td>Roll one Magic affix. Price a restart before chasing the second.</td></tr>
            <tr><td>Blue, one affix</td><td>Augmentation</td><td>Fill the other side. Skip it if you need that slot later.</td></tr>
            <tr><td>Blue</td><td>Regal or compatible essence</td><td>Go Rare. Regal adds a random affix. An essence fixes the added tier and uses a crafted slot.</td></tr>
            <tr><td>Rare, open slot</td><td>Exalted Orb</td><td>Add a roll while keeping existing affixes.</td></tr>
          </tbody>
        </table></div>
        <p><b>Greater and Perfect</b> filter out lower-level rolls. The respective minimum modifier levels are 44 and 70 for Transmutation or Augmentation, 35 and 50 for Regal, Exalted or Chaos. Your item level must meet the minimum. If a whole family would disappear, the model keeps its best eligible tier.</p>
        <p>Compare the price increase with the chance gained. A Perfect orb can still miss the stat you want.</p>
        ${sources(db('Currency','Currency effects'),db('Minimum_Modifier_Level','Level exception'),db('Essence','Essence tiers'))}
      </details>

      <details>
        <summary>Choose a side with Sinistral and Dextral omens</summary>
        <p><b>Sinistral means prefix. Dextral means suffix.</b> Activate the omen in your inventory before the matching action. For example, Omen of Sinistral Exaltation directs the next Exalted Orb to a prefix.</p>
        <div class="scroll"><table>
          <thead><tr><th>Omen pair</th><th>Use with</th><th>What the chosen side controls</th></tr></thead>
          <tbody>
            <tr><td>Exaltation</td><td>Exalted Orb</td><td>Addition. Save the omen if the opposite side is full.</td></tr>
            <tr><td>Annulment</td><td>Orb of Annulment</td><td>Removal. Count every removable affix on that side.</td></tr>
            <tr><td>Erasure</td><td>Chaos Orb</td><td>Removal only. The replacement rolls into an eligible opening.</td></tr>
            <tr><td>Crystallisation</td><td>Perfect or Corrupted Essence, Alloy</td><td>Removal. The added stat has its own side. The planner covers compatible Perfect Essences.</td></tr>
            <tr><td>Necromancy</td><td>Desecration bone</td><td>Addition. Keep a slot open on that side.</td></tr>
          </tbody>
        </table></div>
        <p><b>Legacy pairs.</b> Sinistral and Dextral Coronation steered a Regal addition. The Alchemy pair maximised one side. Both pairs stopped dropping in 0.3. Homogenising Coronation and Exaltation stopped dropping in 0.4. Enable those only if owned. The planner approximates a match by any shared explicit tag.</p>
        <p><b>Greater Exaltation</b> adds two rolls. When two ordinary targets remain on the same side, compare a paired roll with stopping after a bad first single. The comparison is separate from the main route. Catalysing Exaltation spends catalyst quality to favour a type and requires manual planning.</p>
        ${sources(db('Omen','Omen effects'),db('Version_0.3.0','0.3 changes'),db('Version_0.4.0','0.4 changes'),db('Version_1.0.0','1.0 changes'))}
      </details>

      <details>
        <summary>Block unwanted modifiers · sword example</summary>
        <p>A modifier group prevents another roll in that group. A tag such as Physical can belong to several compatible groups. Flat physical damage, increased physical damage and hybrid physical damage with accuracy can occupy all three sword prefixes.</p>
        <p><b>Try an item level 82 Imperial Sword.</b> Start with Merciless, Flaring, of War, of Celebration and of the Titan. Leave socket-bound augments off. Aim for the hybrid Emperor’s or better. The full suffix side already forces a prefix.</p>
        <p>Emperor’s and Dictator’s contribute 300 combined weight. Divide by the eligible weight after blocking. In the bundled data, an ordinary Exalt gives 300 / 34,620 ≈ <b>0.87%</b>. Greater gives <b>1.91%</b> and Perfect gives <b>2.99%</b>.</p>
        <p><b>After a miss</b> check resale first. A low hybrid blocks all better hybrid tiers. If it is fractured, restart this target on another sword. Otherwise compare removal with buying a better starter.</p>
        <p>These weights are community estimates. Game files do not disclose the server weights.</p>
        <p><b>Only one stat matters on a side?</b> Try the “block two suffixes” example. Keep the finished prefixes, leave a disposable suffix to block its family and apply both marks to the other two suffixes before reforging. The two new suffixes fracture permanently. Paste the result and check for a hit or a blocked group.</p>
        <p>On eligible six-affix Rares this also works in reverse. With two real fractures on the target side, use Sinistral Necromancy for a prefix or Dextral for a suffix before the displayed bone. Replace a revealed miss with a compatible same-side alloy or Perfect Essence. Confirm each swap and stop when the stat hits. Set your own cycle budget under Progression.</p>
        ${sources(link('https://mobalytics.gg/poe-2/guides/crafting-basics-part-1','Hybrid affixes'),db('One_Hand_Swords','Sword pool'),link('https://beta.craftofexile.com/?game=poe2','Craft of Exile'),db('weightings','Weight estimates'))}
      </details>

      <details>
        <summary>Craft +2 Projectile Skills gloves · premium or budget</summary>
        <p>Try item level 82 Blacksteel Gauntlets with <b>Kolr’s Hunt</b> socketed. +2 needs level 65. T1 flat attack damage, projectile speed and projectile damage need 75. Level 82 allows top elemental resistances.</p>
        <p><b>Premium · get +2 first.</b> Compare Chaos on a Rare with Perfect Augmentation and Annulment on a Magic base. With just a Magic prefix, the Perfect Augmentation estimate here is 500/23,450 for +2. Once you have +2, use Sinistral Annulment to clear a bad prefix, then Perfect Augmentation for a T1 flat, speed or damage prefix.</p>
        <p>Add rarity with Greater Essence of Opulence and try Dextral Exaltation for resistance. Check rolls before fracturing. The lone prefix is a 1 in 4 hit with four equally likely candidates. If it locks and the suffixes are good, Perfect Exalt, then use a Rib for the last prefix. Abyssal Echoes offers another set of choices. Light with Annulment clears a miss while preserving the other prefixes. Price Runeforging for Ward separately.</p>
        <p><b>Budget · finish prefixes first.</b> Start Magic with a T1 flat, projectile speed or projectile damage prefix and a useful suffix. Add a compatible suffix with Essence of the Infinite or Opulence, then Dextral Exaltation with a Greater Exalted Orb. Keep an early +2.</p>
        <p>Put Incurable Hides on both disposable suffixes before fracturing. Verify four eligible modifiers. A prefix fracture is ideal. If a useful suffix locks, check whether Dextral Necromancy with a Rib can replace one mark before reforging the other. If a mark locks, pause and revalue. After reforging, verify the actual fractures. Try Chaos on a disposable roll and Perfect Exalt for a prefix. Stop at useful tiers such as T2 speed and T3 flat before risking them again.</p>
        <p><b>Cycle the last suffix only.</b> Require three finished prefixes, two fractured suffixes and a disposable third suffix. Check for a blocked skill group, another desecration or a missing crafted slot. A planner lock offers no in-game protection.</p>
        <ol>
          <li>Use Omen of Dextral Necromancy with a Preserved Rib. Reveal at the Well of Souls. Stop on +2.</li>
          <li>On a miss, replace only the revealed suffix using the cheapest compatible suffix craft. Compare Perfect Essence of Grounding and Perfect Essence of Opulence with the listed alloys. Verify all six affixes and both suffix fractures again before repeating.</li>
        </ol>
        <p>The workshop budgeted <b>60 × 4 Chaos = 240 Chaos</b> for cycling. Reveal odds are unknown. Use current omen, Rib and reset prices. Stop if the upgrade adds less value than the projected spend or buying a finished pair is cheaper.</p>
        ${sources(db('Gloves','Glove tiers'),db('Forgemarks','Hides'),db('Fractured_Modifiers','Fractures'),db('Desecrated_Modifiers','Well of Souls'))}
      </details>

      <details>
        <summary>Craft a +3 Projectile Skills amulet with 45+ Spirit</summary>
        <p><b>Read the number.</b> T2 Spirit spans 43–46. Only 45–46 and all of T1 (47–50) meet this explicit target. Check implicit Spirit separately.</p>
        <ol>
          <li><b>Buy the suffixes.</b> Look for an uncorrupted, unfractured Rare amulet with ordinary slots. Natural +3 needs item level 75. Choose two useful suffixes such as Intelligence and resistance. Skip crafted or desecrated suffixes and +4 setups that need the crafted slot.</li>
          <li><b>Or roll two suffixes.</b> A compatible Greater Essence of the Body adds life and makes a Magic +3 base Rare. With two free suffixes, the workshop uses Adaptive Catalyst for attributes, then Catalysing, Greater and Dextral Exaltation with a Greater or Perfect Exalted Orb. Check this combination manually. It consumes quality and both rolls can miss.</li>
          <li><b>Try the opening first.</b> With suffixes full, a free prefix and no blocker or desecration, try a Preserved Collarbone. Stop on 45+. Otherwise put Auric Gold on two disposable prefixes before reforging. Remove crafted life in the process. Leaving flat Mana in the third slot blocks that family. Check both permanent rolls. A low fractured Spirit roll blocks the upgrade.</li>
          <li><b>Cycle one prefix.</b> Require three finished suffixes, two fractured prefixes and a disposable third prefix. Use Sinistral Necromancy with a Preserved Collarbone. If the loose prefix already holds a revealed miss, reset it first. Compare Runic Alloy, Sovereign Alloy and Perfect Essence of Enhancement. Avoid Essence of the Breach because it fractures the new prefix.</li>
        </ol>
        <p>Budget 20–25 reveals as a workshop example for T2 or better. Reaching 45+ may take longer. Use current costs and include the base, two marks and final catalyst quality. Check recent listings with the same base, +3, at least 45 Spirit and comparable attributes and resistances. Discount stale asking prices.</p>
        <p><b>Other equipment.</b> The same check works on either side. Fill every slot and leave one removable modifier on the side you want to change. Confirm that the Well can offer your target and a compatible craft can reset that side. Check group conflicts, crafted slots and existing desecrations. Use Sinistral for prefixes and Dextral for suffixes. Planner locks cannot substitute for fractures.</p>
        ${sources(db('Amulets','Amulet bases'),db('Forgemarks','Auric Gold'),db('Omen','Omens'),db('Runic_Alloy','Runic Alloy'),db('Sovereign_Alloy','Sovereign Alloy'),db('Perfect_Essence_of_Enhancement','Enhancement'))}
      </details>

      <details>
        <summary>Use a Perfect Essence early or save it</summary>
        <p>On a compatible Rare, a Perfect Essence removes a modifier and supplies a specific craft. Check for conflicting groups and a free crafted slot. Most items allow one crafted modifier. A socketed Astrid’s Creativity allows a second.</p>
        <p><b>Early.</b> Suppose your one-hand sword has two valuable prefixes and one disposable suffix. With a free crafted slot and no skill-level conflict, Dextral Crystallisation isolates that suffix for Perfect Essence of Battle. You gain +2 to all Attack Skills and keep the prefixes.</p>
        <p><b>Late.</b> If all three suffixes are occupied, the planner assumes this suffix craft removes a suffix automatically. With three removable suffixes and one keeper, the estimated loss risk is 1 in 3. A side omen cannot single out the disposable roll.</p>
        <p>Check socket-bound augments before spending. Kolr’s Hunt opens Marksman rolls on gloves, changing the pool. A socket-bound augment is permanent. Include its cost when comparing bases.</p>
        ${sources(db('Crafted_Modifiers','Crafted limit'),db('One_Hand_Swords','Battle on swords'),db('Socket-bound_Augments','Socket-bound effects'),link('https://mobalytics.gg/poe-2/guides/paintmasters-essence-farm','Full-side removal'))}
      </details>

      <details>
        <summary>Reserve a Well of Souls roll or block temporarily</summary>
        <ol>
          <li><b>Leave an opening.</b> A full Rare loses a random modifier on desecration. Use a Jawbone for a weapon or quiver, a Rib for armour and a Collarbone for jewellery. Gnawed caps at item level 64. Ancient has a level 40 modifier floor. Preserved is the standard choice.</li>
          <li><b>Choose a side.</b> Add the appropriate Necromancy omen if both sides are open. Reveal at the Well of Souls. Omen of Abyssal Echoes allows one reroll of the choices.</li>
          <li><b>Keep or reset.</b> Only one desecration can remain in an ordinary craft. Omen of Light with an Orb of Annulment removes the desecrated line. Price the reset and a fresh bone before retrying.</li>
        </ol>
        <p><b>Temporary block.</b> If the Well offers an unwanted high-weight family, taking it can exclude that family from the next Exalt. Keep room for the actual target. Compare the conditional improvement against the cost of later removing the blocker. Wait if it consumes your last useful slot.</p>
        <p><b>Manual options.</b> For weapons or jewellery, the Sovereign, Liege and Blackblooded omens guarantee a random Ulaman, Amanamu or Kurgal modifier respectively. Putrefaction replaces the item’s modifiers and corrupts it.</p>
        <div class="notice">The planner can estimate reaching the Well and compare outcomes after a specified reveal. Reveal weights are unknown. Reaching the Well alone never guarantees a finish.</div>
        ${sources(db('Desecrated_Modifiers','Bones and Abyss omens'),db('Omen','Omen effects'))}
      </details>

      <details>
        <summary>Rescue one bad roll</summary>
        <ul>
          <li><b>Annulment</b> frees a slot. With one removable prefix and a fractured prefix, Sinistral Annulment isolates the removable one. Check that it is the unwanted roll.</li>
          <li><b>Chaos</b> removes and redraws. Whittling aims at the lowest modifier level. Check the level that unlocks each affix, including your keepers. A high-tier stat can unlock early. The planner requires a unique lowest eligible level.</li>
          <li><b>Forgemark</b> replaces a chosen affix with a mark. The Reforging Bench turns it into a permanent fracture. The planner estimates one mark assuming a same-side reroll. A bad result can permanently block the target.</li>
        </ul>
        <p>The planner checks one rescue on a blocked start. Reprice the actual result before another try. A stop means the current plan has ended. Check whether another build would buy the item.</p>
        ${sources(db('Omen','Whittling and Annulment'),link('https://mobalytics.gg/poe-2/guides/isolation-crafting','Isolating a removal'),db('Forgemarks','Forgemark rules'))}
      </details>

      <details>
        <summary>Check permanent changes and manual methods</summary>
        <ul>
          <li><b>Fracturing Orb.</b> In 1.0 a Rare needs at least four fracturable modifiers. Desecrated affixes cannot fracture. Count eligible rolls before risking a valuable base.</li>
          <li><b>Multiple marks.</b> Apply all intended Forgemarks before reforging. An existing fracture prevents new marks. Upgrading Forgemarks in Acts 1–2 raise one tier on items up to level 35. A single Bloodmark can replace a chosen suffix for an exclusive Bloodforged outcome.</li>
          <li><b>Recombination.</b> Compare the displayed odds for two same-class donor items. Failure destroys both. Budget both donors and the Expedition cost.</li>
          <li><b>Finishing.</b> A Divine Orb rerolls numeric values within tiers. A Vaal Orb changes the item unpredictably and corrupts it. Finish ordinary crafting first.</li>
        </ul>
        <p>Handle these operations manually. Recheck the item in game before relying on any new plan.</p>
        ${sources(db('Version_1.0.0','1.0 fracture changes'),db('Forgemarks','Upgrading marks'),db('Bloodmarks','Bloodmarks'),db('Recombinator','Recombination'),db('Currency','Divine and Vaal Orbs'))}
      </details>

      <details>
        <summary>Compare profit with selling now</summary>
        <p>Use comparable listings for the same base, sockets, quality and important rolls. Discount optimistic asking prices. Enter a realistic sale today, a finished sale and a conservative exit after failure.</p>
        <p><b>Expected gain</b> = finish chance × finished sale + miss chance × failed exit − mean spend − sell now.</p>
        <p>For the sword above, assume 10 ex to sell now, 5 ex after failure, 1,000 ex finished and 20 ex for the Perfect Exalt. That gives about <b>+4.79 ex</b> on average with a <b>97.01% chance to miss</b>. If the same sword sells now for 20 ex, the gain falls to <b>−5.21 ex</b>. Sell it.</p>
        <p>Mean spend includes early stops. Average currency per finish assumes identical repeated starts and excludes base costs and resale. The step limit applies separately to each action. Set your own total loss limit and reprice valuable partial hits.</p>
      </details>
    </div>`;
  }
};
if (typeof module!=='undefined') module.exports=CraftGuide;
