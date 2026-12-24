// Starting conditions are alternatives the player can look for. They do
// not advance a live craft and never count the cost of acquiring the base.
const CraftStarters = (() => {
  'use strict';

  // Ignore roundoff from summing the same set of rolls in a different order.
  const betterOdds = (p,q) => p-q > Math.max(p,q)*1e-12;
  function better(a,b) {
    if (!a) return false;
    if (!b || betterOdds(a.p,b.p)) return true;
    if (betterOdds(b.p,a.p)) return false;
    if (a.risk!==b.risk) return a.risk < b.risk;
    if (a.mean!==b.mean) return (a.mean ?? Infinity) < (b.mean ?? Infinity);
    return a.mods.length < b.mods.length;
  }

  function compare(C,pool,spec,whitePlan) {
    const result={white:null,single:null,pair:null,best:null,minLevel:null,reveal:null,partial:false};
    if (!pool || !spec?.base || !spec.targets?.length)
      return {...result,error:'Choose a base and target tiers to compare starting items.'};
    const active=C.withAugments(pool,spec.augments || []);
    const source=new Map(C.allMods(active).map(m=>[m.id,m]));
    const targets=spec.targets.map(id=>source.get(id));
    if (targets.every(Boolean)) result.minLevel=Math.max(...targets.map(m=>m.level));
    // A fresh base has no item-specific locks, fractures or crafted slots
    // in use. Compare by chance even if the live item has a resale value.
    const start={...spec,rarity:'Normal',mods:[],rolls:{},desecrated:[],fractures:[],crafted:[],
      protected:[],usedPerfect:false,now:null,win:null,miss:null};
    const error=C.check(active,start);
    if (error) return {...result,error};
    result.reveal=C.wellTarget(start,source)?.id || null;

    function evaluate(mods,known) {
      let plan=known;
      if (!plan) {
        try { plan=C.solve(active,{...start,mods,rarity:mods.length?'Magic':'Normal'}); }
        catch (e) { plan={error:e.message}; }
      }
      if (plan.error) {
        result.partial=true;
        return null;
      }
      // A starter whose first action must remove one of the suggested
      // affixes is a poor shopping list, even if a rescue could work.
      if (plan.obstacle) return null;
      const done=!!(plan.complete || plan.ready);
      const a=plan.stop?null:plan.actions?.[0];
      return {mods,p:done?1:a?.p ?? 0,mean:done?0:a?.mean ?? null,max:done?0:a?.max ?? null,
        first:a?.name || '',ready:!!plan.ready,complete:!!plan.complete,risk:a?.risk ?? 0,
        dead:done?0:a?.dead ?? 1,why:plan.why || ''};
    }
    const reusable=spec.rarity==='Normal' && !spec.mods?.length && !spec.usedPerfect && !whitePlan?.profit;
    result.white=evaluate([],reusable?whitePlan:null);
    // Current data has one blocking signature per natural family. Show
    // its least demanding qualifying tier. Never seed an essence-only id,
    // a reserved reveal or an inactive socket modifier.
    const natural=active.mods.filter(m=>m.weight>0 && !m.abyss && m.level<=spec.level);
    const candidates=targets.filter(t=>t.id!==result.reveal).map(t=>
      natural.filter(m=>C.meets(m,t)).sort((a,b)=>b.tier-a.tier)[0]).filter(Boolean);
    const groups=[candidates.filter(m=>m.side==='prefix'),candidates.filter(m=>m.side==='suffix')];
    // The white solve already evaluates every possible first roll. A
    // strictly inferior continuation cannot win among legal blue starts.
    // A cap may exclude some rolls entirely, so still solve unknowns.
    const hints=new Map();
    if (reusable) for (const a of whitePlan?.actions || [])
      for (const r of a.rows) if (r.add && !r.remove && !r.crafted) hints.set(r.add,r.p);
    candidates.sort((a,b)=>(hints.get(b.id) ?? 0)-(hints.get(a.id) ?? 0));
    for (const m of candidates) {
      if (result.single && hints.has(m.id) && betterOdds(result.single.p,hints.get(m.id))) continue;
      const candidate=evaluate([m.id]);
      if (better(candidate,result.single)) result.single=candidate;
    }
    for (const prefix of groups[0]) for (const suffix of groups[1]) {
      // One-way restrictions allow the pair if obtained in the other order.
      if (C.prevents(prefix,suffix) && C.prevents(suffix,prefix)) continue;
      const candidate=evaluate([prefix.id,suffix.id]);
      if (better(candidate,result.pair)) result.pair=candidate;
    }
    for (const key of ['white','single','pair']) {
      if (result[key]?.p && better(result[key],result[result.best])) result.best=key;
    }
    return result;
  }
  return {compare};
})();
if (typeof module!=='undefined') module.exports = CraftStarters;
