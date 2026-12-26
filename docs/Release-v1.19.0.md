## Gear filters by item level and rarity

- **Show** now explicitly hides matching gear below **Min. ilvl**. An ilvl 80 Storm Dagger stays hidden when your minimum is 82, even if your base filter would show it.
- Check **Normal**, **Magic** and **Rare** independently. Give each rarity its own tier cutoff, hide it or leave it to the base filter. Unique items stay with the base filter.
- **OR show** lets high tiers through regardless of level or rarity. For example, choose **Show**, set **Min. ilvl** to **82**, keep Normal and Magic checked, uncheck Rare and set **OR show** to **T3+**. A Rare ilvl 80 T3 drop will still show.

After updating, click **Apply & reload** once with chat closed to regenerate your existing rules. You can keep your saved minimum. [See the full example](https://github.com/PyNoki/Poe2-Overlay/blob/main/docs/Guide.md#choose-rarities-and-a-minimum-item-level).
