// Conditional odds for one Exalt between a Well reveal and a targeted annul.
// A hidden line only occupies a slot. No probability is assigned to finding
// the proposed family, completing the craft or recovering the cost of a miss.
const CraftBlockers = (() => {
  'use strict';
  const exalt = /^(?:Greater |Perfect )?Exalted Orb$/;
  const singleOmen = /^Omen of (?:Sinistral|Dextral|Homogenising) Exaltation$/;

  function analyze(C, pool, spec, plan, prices = spec.prices || {}) {
    if (!plan || plan.error || spec.locked) return {wait:'Resolve the item warnings before using a bone.'};
    if (plan.complete || plan.ready) return {wait:'No further Exalt is needed. Save the Well for the finish.'};
    if (spec.rarity !== 'Rare') return {wait:'Wait until the item is Rare, then check the open slots again.'};
    if (!pool.weighted) return {wait:'There are no usable Exalt weights for this base.'};

    const byId = new Map(C.allMods(pool).map(m => [m.id,m]));
    const held = spec.mods.map(id => byId.get(id));
    const targets = spec.targets.map(id => byId.get(id));
    if (held.some(m => m.abyss || spec.desecrated?.includes(m.id)))
      return {wait:'The item already has a desecrated modifier. Keep it until you decide whether to replace it.'};
    if (plan.obstacle) return {wait:'Resolve the blocked target or full side before spending on a reveal.'};
    if (plan.stop) return {wait:plan.why || 'Check the cost and route before adding a blocker.'};

    const needed = targets.filter(t => !t.abyss && t.id !== spec.well &&
      !held.some(m => C.meets(m,t)));
    const slots = C.caps(pool,spec.base,'Rare').slice();
    const room = m => slots[+(m.side === 'suffix')];
    for (const m of held) slots[+(m.side === 'suffix')]--;
    // The blocker and the next desired roll must coexist on the same side.
    // The Well is free again after Light + Annul, including for a final target.
    if (!needed.some(t => room(t) >= 2))
      return {wait:'A temporary blocker needs two free slots on the target side. Save the last slot for the finish.'};

    const rates = {...prices,'Exalted Orb':1};
    const known = n => Number.isFinite(rates[n]) && rates[n] > 0;
    const cost = items => items.every(known) ? items.reduce((v,n) => v + rates[n],0) : null;
    const allowed = v => spec.limit == null || (v != null && v <= spec.limit);
    const hit = m => needed.some(t => C.meets(m,t));
    // Use the planner's current roll table. It already applies grade floors,
    // family exceptions, socket additions and any single directional omen.
    const draws = [];
    for (const a of plan.actions || []) {
      if (!exalt.test(a.items.at(-1)) || !(a.items.length === 1 ||
          a.items.length === 2 && singleOmen.test(a.items[0]))) continue;
      const fee = cost(a.items);
      if (!allowed(fee) || !a.rows.length || a.rows.some(r => r.remove || !(r.weight > 0))) continue;
      const rows = a.rows.map(r => ({m:byId.get(r.add),w:r.weight}));
      const total = rows.reduce((v,r) => v+r.w,0);
      const hitWeight = rows.reduce((v,r) => v + (hit(r.m) ? r.w : 0),0);
      draws.push({a,rows,total,hitWeight,before:hitWeight/total,fee});
    }
    const best = draws.reduce((b,d) => !b || d.before > b.before ? d : b,null);
    if (!best?.before) return {wait:'No available single Exalt can hit an outstanding target here.'};
    if (best.before >= 1) return {wait:'A direct Exalt already covers the next target. Skip the temporary reveal.'};

    // Only regular, base-native families are candidates. A representative id
    // identifies the family, and any tier of that family suffices. Never use
    // an exclusive, essence or socket-only affix as a proposed reveal.
    const candidates = new Map();
    for (const m of pool.nativeMods || pool.mods) {
      if (m.abyss || m.weight <= 0 || m.level > spec.level || room(m) < 2 ||
          held.some(h => C.prevents(h,m)) || targets.some(t => C.prevents(m,t))) continue;
      if (!candidates.has(m.family) || candidates.get(m.family).tier > m.tier) candidates.set(m.family,m);
    }
    let top = null, limited = false;
    for (const d of draws) {
      const {a,rows,total,hitWeight,before,fee} = d;
      if (!hitWeight || before >= 1) continue;
      const homogeneous = a.items[0] === 'Omen of Homogenising Exaltation';
      const plain = homogeneous && draws.find(x => x.a.items.length === 1 && x.a.items[0] === a.items[1]);
      if (homogeneous && !plain) continue;
      for (const block of candidates.values()) {
        if (!rows.some(r => r.m.side === block.side && hit(r.m)) ||
            !rows.some(r => r.m.family === block.family)) continue;
        // Extra tags can admit NEW unwanted rolls. Refilter the full same-grade
        // table, and skip tag-seeding strategies that change the target set.
        const tags = homogeneous && new Set([...held,block].flatMap(m => m.tags));
        let remaining = 0, kept = 0;
        for (const {m,w} of (plain || d).rows) {
          if (C.prevents(block,m) || (tags && !m.tags.some(t => tags.has(t)))) continue;
          remaining += w;
          if (hit(m)) kept += w;
        }
        if (kept !== hitWeight || !remaining) continue;
        const after = hitWeight/remaining;
        if (after <= best.before || (top && after < top.after)) continue;

        const well = C.wellOptions(pool,spec,block,held,rates);
        if (!well) continue;
        const setup = well.options.slice().sort((x,y) => (x.fee ?? Infinity)-(y.fee ?? Infinity))[0];
        if (!allowed(setup.fee) || !allowed(well.resetFee)) { limited = true; continue; }
        const extra = setup.fee == null || well.resetFee == null ? null : setup.fee + well.resetFee;
        const missing = [...new Set([...setup.items,...a.items,...well.reset].filter(n => !known(n)))];
        // Rank by immediate chance, then known outlay for one complete cycle.
        const cycle = (e,f) => e == null || f == null ? Infinity : e+f;
        if (top && after === top.after && cycle(top.extra,top.fee) <= cycle(extra,fee)) continue;
        top = {blocker:block.id,side:block.side,action:a.name,before,after,
          bestBefore:best.before,bestAction:best.a.name,total,remaining,hitWeight,
          setup:setup.items,setupFee:setup.fee,cleanup:well.reset,cleanupFee:well.resetFee,
          extra,fee,missing};
      }
    }
    return top || {wait:limited
      ? 'Check prices and the step limit for both the bone setup and Omen of Light plus Orb of Annulment.'
      : 'No temporary family improves on the best direct Exalt. Save the Well for a later slot.'};
  }
  return {analyze};
})();
if (typeof module !== 'undefined') module.exports = CraftBlockers;
