// Interpret the actual item after a roll. A stopped branch is the end of
// one priced attempt. Only an immutable blocker proves the base is lost.
const CraftRecovery = (() => {
  'use strict';

  function after(Crafter,pool,spec,row) {
    const next=structuredClone(spec);
    const flags=['fractures','crafted','protected','desecrated'];
    for (const key of flags) next[key]??=[];
    if (row.remove) {
      next.mods=next.mods.filter(id=>id!==row.remove);
      if (next.rolls) delete next.rolls[row.remove];
      for (const key of flags) next[key]=next[key].filter(id=>id!==row.remove);
    }
    if (row.add) {
      next.mods.push(row.add);
      if (Number.isFinite(row.roll)) (next.rolls??={})[row.add]=row.roll;
      if (row.fracture) next.fractures.push(row.add);
      if (row.crafted) next.crafted.push(row.add);
      if (row.desecrated) next.desecrated.push(row.add);
      if (row.crafted && row.remove && !row.cycle) next.usedPerfect=true;
    }
    next.rarity=row.rarity;
    next.suggested=false;
    next.now=null;
    // A miss on an ordinary roll allows one new recovery decision. Once
    // a rescue has been tried, another needs an explicit opt-in.
    next.repair=spec.repair!==false && !(row.remove && !row.crafted && !row.cycle);
    return next;
  }

  function assess(C,pool,spec,plan) {
    const result=(kind,title,reason)=>({kind,title,reason});
    if (!plan || plan.error) return result('error','Check the item',plan?.error || 'Wait for the current plan.');
    if (plan.complete) return result('complete','Target met','All requested tiers are present. Stop crafting.');
    if (plan.ready) return result('well','Ready for the Well','The base is prepared. Keep the reserved slot free and check the reveal costs below.');
    const best=plan.actions?.[0];
    if (!plan.stop && best?.p && !plan.obstacle)
      return result('playable','Continue','Use the next action once, then select the actual result.');
    if (plan.stop && plan.profit && best?.p)
      return result('sell','Sell now','The best priced plan earns no more on average than selling this item. Recheck your sale values before spending.');

    const active=spec.augments?C.withAugments(pool,spec.augments):pool;
    const index=new Map(C.allMods(active).map(m=>[m.id,m]));
    const held=spec.mods.map(id=>index.get(id));
    const goals=spec.targets.map(id=>index.get(id));
    const matches=(m,t)=>C.matches(spec,m,t);
    const need=goals.filter(t=>!held.some(m=>matches(m,t)));
    const label=m=>m.weight?'T'+m.tier+' '+m.name:m.text.replace(/\n/g,' and ');
    const sides=['prefix','suffix'], caps=C.caps(pool,spec.base,'Rare');
    function conflict(mods) {
      for (const t of need) {
        const blocker=mods.find(m=>C.prevents(m,t));
        if (blocker) return label(blocker)+' blocks '+label(t)+(t.id===spec.well?' at the Well':'')+'.';
      }
      // Even after removing every disposable affix, each target needs its
      // own slot. Count only additional keepers, never a met target twice.
      for (const [i,side] of sides.entries()) {
        const extra=mods.filter(m=>m.side===side && !goals.some(t=>matches(m,t)));
        const required=goals.filter(t=>t.side===side).length;
        if (extra.length+required>caps[i])
          return 'Keeping '+extra.map(label).join(' and ')+' leaves too few '+side+' slots for your targets.';
      }
      return '';
    }
    const fractured=held.filter(m=>spec.fractures?.includes(m.id));
    const permanent=conflict(fractured);
    if (permanent)
      return result('brick','Brick for this target',permanent+' The fracture is permanent. Restart on another base or change the target.');
    const obstacle=conflict(held) || plan.obstacle || '';
    if (!plan.stop && best?.p)
      return result('rescue','Recovery available',obstacle+' Review what the rescue can remove before spending.');

    const locked=conflict(held.filter(m=>spec.fractures?.includes(m.id) || spec.protected?.includes(m.id)));
    if (locked)
      return result('protected','Protected modifier in the way',locked+' Review the Protect boxes or use a different base.');
    if (plan.obstacle && spec.repair===false)
      return result('blocked','Recovery paused',obstacle+' Compare one rescue attempt before deciding whether to restart.');
    const missing=plan.missing?.length && (plan.profit || spec.limit!=null);
    if (plan.overLimit || missing)
      return result('budget','Check costs before rolling',
        [obstacle,'No priced route qualifies.',missing?'Check missing currency prices.':'',plan.overLimit?'Some steps exceed the cap.':''].filter(Boolean).join(' '));
    if (plan.guarded)
      return result('protected','No safe route found',
        [obstacle,'Protection excluded risky actions. Keep your locks and try a different base, or review which rolls you can lose.'].filter(Boolean).join(' '));
    return result('blocked','No supported route',
      (obstacle || plan.why || 'The current plan cannot finish.')+' Pause and compare a different starter or target.');
  }

  return {assess,after};
})();
if (typeof module!=='undefined') module.exports = CraftRecovery;
