// Compare exactly two same-side Exalts of one grade. This is a separate
// two-roll policy, independent of the planner's adaptive continuation.
const DoubleExalt = (() => {
  'use strict';
  const grades = [['Exalted Orb',0],['Greater Exalted Orb',35],['Perfect Exalted Orb',50]];
  const weight = mods => mods.reduce((sum,m) => sum + m.weight,0);

  function compare(Crafter,pool,spec,plan,prices={}) {
    if (!pool?.weighted || spec.rarity!=='Rare' || spec.homogeneous || spec.well ||
        !plan || plan.error || plan.complete || plan.ready || plan.reveal || plan.obstacle ||
        Crafter.check(pool,spec)) return [];
    if (spec.augments) pool = Crafter.withAugments(pool,spec.augments);
    const index = new Map(Crafter.allMods(pool).map(m => [m.id,m]));
    const held = spec.mods.map(id => index.get(id));
    const targets = spec.targets.map(id => index.get(id));
    // Exalting cannot remove held affixes, including protected and fractured ones.
    const need = targets.filter(t => !held.some(m => Crafter.meets(m,t)));
    if (need.length!==2 || need[0].side!==need[1].side || targets.some(t => t.abyss) ||
        !need.every(t => (pool.nativeMods || pool.mods).some(m => m.id===t.id))) return [];
    const side = need[0].side, prefix = side==='prefix';
    const slots = Crafter.caps(pool,spec.base,'Rare').slice();
    for (const m of held) slots[m.side==='prefix'?0:1]--;
    if (slots[prefix?0:1]<2) return [];

    const natural = pool.mods.filter(m => m.level<=spec.level && m.weight>0);
    const best = new Map();
    for (const m of natural) best.set(m.family,Math.min(m.tier,best.get(m.family) ?? Infinity));
    const eligible = natural.filter(m => !held.some(h => Crafter.prevents(h,m)));
    const directional = prefix ? 'Omen of Sinistral Exaltation' : 'Omen of Dextral Exaltation';
    function fee(items) {
      let sum = 0;
      for (const item of items) {
        const amount = item==='Exalted Orb' ? 1 : prices[item];
        if (!Number.isFinite(amount) || amount<=0) return null;
        sum += amount;
      }
      return sum;
    }

    const rows = [];
    for (const [currency,floor] of grades) {
      if (floor>spec.level) continue;
      // A family entirely below the currency floor retains its best legal tier.
      const legal = eligible.filter(m => m.level>=floor || m.tier===best.get(m.family));
      const rolls = legal.filter(m => m.side===side);
      const opposite = slots[prefix?1:0] ? legal.filter(m => m.side!==side) : [];
      const singleItems = opposite.length ? [directional,currency] : [currency];
      const doubleItems = ['Omen of Greater Exaltation',...singleItems];
      const singleFee = fee(singleItems), doubleCost = fee(doubleItems);
      if (spec.limit!=null && (doubleCost==null || doubleCost>spec.limit)) continue;

      const total = weight(rolls);
      let p=0, firstHit=0, proceed=0, singleCost=singleFee, singleMax=singleFee;
      let canDouble = true;
      for (const first of rolls) {
        // The double must be able to add a second affix even on a miss.
        const next = rolls.filter(m => !Crafter.prevents(first,m));
        if (!next.length) {
          canDouble = false;
          break;
        }
        const hit = need.findIndex(t => Crafter.meets(first,t));
        if (hit<0) continue; // A second roll alone cannot finish both targets.
        const chance = first.weight / total;
        firstHit += chance;
        // Order matters. A hit blocks its family, overlapping groups and
        // potentially other families via wand/staff affinity restrictions.
        const winning = weight(next.filter(m => Crafter.meets(m,need[1-hit])));
        if (!winning) continue;
        p += chance * winning / weight(next);
        proceed += chance;
        if (singleFee!=null) {
          const secondFee = opposite.some(m => !Crafter.prevents(first,m)) ? singleFee : fee([currency]);
          singleCost += chance * secondFee;
          singleMax = Math.max(singleMax,singleFee+secondFee);
        }
      }
      if (!canDouble || !p) continue;
      // Double Exalt commits to both draws. Singles stop if the first roll
      // cannot lead to a finish on the next draw, even with extra slots open.
      rows.push({side,currency,doubleItems,singleItems,p,firstHit,earlyStop:Math.max(0,1-proceed),
        doubleCost,singleFee,singleCost,singleMax,saving:doubleCost==null ? null : singleCost-doubleCost});
    }
    return rows;
  }

  return {compare};
})();
if (typeof module!=='undefined') module.exports = DoubleExalt;
