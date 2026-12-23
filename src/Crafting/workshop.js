// Conditional glove examples. Keep the recording's trial counts out of the
// finite solver, sale forecast and history of currencies actually spent.
const GloveWorkshop = (() => {
  'use strict';
  const projectile='17747';
  const augment='Perfect Orb of Augmentation', annul='Orb of Annulment';
  const attack=new Set(['PhysicalDamage','FireDamage','ColdDamage','LightningDamage','ProjectileDamage','ProjectileSpeed']);
  const premium=m=>m.side==='prefix' && m.weight>0 && m.tier===1 && m.groups.some(g=>attack.has(g));
  const useful=m=>m.groups.some(g=>/Resistance$/.test(g) || g==='ItemFoundRarityIncrease' || g==='AdditionalProjectileChance');

  function comparison({C,pool,spec,prices={},amount,pct},goal,prefix) {
    const cost=(count,...names)=>{
      const fees=names.map(n=>prices[n]);
      const known=fees.every(n=>Number.isFinite(n) && n>0);
      const over=spec.limit!=null && (!known || fees.some(n=>n>spec.limit));
      return (known?amount(count*fees.reduce((a,b)=>a+b,0)):'Unpriced')+
        (over?' <span class="gold">· Check step limit</span>':'');
    };
    let odds='';
    if (spec.level>=70 && pool.weighted) {
      // The same level-70 floor and best-eligible-tier exception as the
      // solver. Each illustration starts on a separate one-affix Magic base.
      const natural=pool.mods.filter(m=>m.level<=spec.level && m.weight>0);
      const best=new Map();
      for (const m of natural) best.set(m.family,Math.min(best.get(m.family)??Infinity,m.tier));
      const rolls=natural.filter(m=>m.level>=70 || m.tier===best.get(m.family));
      const weight=rows=>rows.reduce((v,m)=>v+m.weight,0);
      function chance(side,held,hit) {
        const choices=rolls.filter(m=>m.side===side && !C.prevents(held,m));
        const total=weight(choices), wanted=weight(choices.filter(hit));
        return total?wanted+' / '+total+' ('+pct(wanted/total)+')':'Unavailable';
      }
      const start=prefix || natural.find(m=>m.groups.includes('PhysicalDamage') && m.side==='prefix');
      if (start) odds='<p>Perfect Augmentation on Magic gloves with only '+(prefix?'this prefix':'a physical damage prefix')+
        ' gives <b>'+chance('suffix',start,m=>m.id===projectile)+'</b> for +2. With only +2, the chance of any T1 flat attack damage, projectile speed or projectile damage prefix is <b>'+
        chance('prefix',goal,premium)+'</b>. Your specific targets can be narrower.</p>';
    }
    return `<details><summary>Compare +2 starter costs and single-roll odds</summary>
      ${odds}<p>Workshop estimates for finding +2 exclude the base and finishing costs. Actual attempts vary.</p>
      <p>Rare · about 300 Chaos Orbs · <b>${cost(300,'Chaos Orb')}</b></p>
      ${spec.level>=70?`<p>Magic · about 50 pairs of Perfect Augmentation and Annulment · <b>${cost(50,augment,annul)}</b></p>`:
        '<p>Perfect Augmentation requires item level 70.</p>'}
      <small>These estimates stay outside the plan. Random removals can cost valuable rolls. Compare buying a Magic pair first.</small>
    </details>`;
  }

  function advice(ctx) {
    const {C,spec,pool,index,plan}=ctx;
    if (!plan || plan.error || plan.complete || spec?.locked || !pool?.name?.startsWith('Gloves (') ||
        !spec?.augments?.includes("Kolr's Hunt") || !spec.targets?.includes(projectile)) return '';
    const goal=index.get(projectile);
    if (!goal || spec.level<goal.level) return '';
    const held=spec.mods.map(id=>index.get(id)), targets=spec.targets.map(id=>index.get(id));
    if (held.includes(undefined) || targets.includes(undefined)) return '';
    const prefixes=held.filter(m=>m.side==='prefix'), suffixes=held.filter(m=>m.side==='suffix');
    const fractured=m=>spec.fractures?.includes(m.id);
    if (spec.rarity==='Rare' && suffixes.filter(fractured).length>=2) return '';
    const keeper=m=>fractured(m) || spec.protected?.includes(m.id) || targets.some(t=>C.meets(m,t));
    const hasPlus=spec.mods.includes(projectile), strong=prefixes.some(premium);
    const blocker=suffixes.find(m=>m.id!==projectile && C.prevents(m,goal));
    const prefix=prefixes[0];
    const crafted=held.filter(m=>C.essenceOnly(m) || spec.crafted?.includes(m.id));
    const marked=held.some(m=>m.abyss || spec.desecrated?.includes(m.id));
    function compareAction(name) {
      const i=plan.actions?.findIndex(a=>a.name===name && a.p>0);
      return i>=0 && i!==ctx.view?
        ` <button class="text" id="gloveAction" data-choice="${i}">Review ${name}</button>`:'';
    }
    function stage() {
      if (blocker) return (fractured(blocker)?'A fractured':'An existing')+
        ' skill-level suffix blocks +2. Check the shared group before spending. '+(keeper(blocker)?'Compare another base to keep that roll.':'Review recovery first.');
      if (hasPlus && spec.well===projectile && !spec.desecrated?.includes(projectile))
        return 'You already have +2. Clear the reserved Well source if a natural hit is enough.';
      if (plan.stop) return 'Pause here. Check the planner’s stop reason and compare another starter before spending.';
      if (plan.ready) return 'Keep the reserved slot open for the Well. Price the Rib and optional Abyssal Echoes before revealing.';
      if (spec.rarity==='Magic') {
        if (hasPlus && !prefix) return 'Keep +2. The open Magic prefix can roll flat attack damage, projectile speed or projectile damage.';
        if (hasPlus && !strong) {
          if (keeper(prefix) || spec.repair===false) return 'Keep +2 and the current prefix. Compare buying a stronger pair before upgrading to Rare.';
          const fees=[ctx.prices?.['Omen of Sinistral Annulment'],ctx.prices?.[annul]];
          if (spec.limit!=null && (fees.some(n=>!Number.isFinite(n) || n<=0) || fees[0]+fees[1]>spec.limit))
            return 'Keep +2. The targeted prefix removal is unpriced or over your step limit.';
          return 'For an unwanted prefix, Omen of Sinistral Annulment with an Orb of Annulment isolates it and keeps +2. Compare the cost of another Augmentation first.';
        }
        if (strong && !suffixes.length) return 'An Augmentation can hit +2. A resistance, rarity or extra projectile chance can also start the budget route.';
        if (hasPlus || strong && suffixes.some(useful)) {
          if (crafted.length>=(spec.astrid?2:1)) return 'The crafted slots are occupied. Check the starter before planning an essence upgrade.';
          const rarity=suffixes.some(m=>m.groups.includes('ItemFoundRarityIncrease'));
          return (hasPlus?'Keep this +2 pair. ':'Budget starter. Keep the strong prefix. ')+
            (rarity?
              'Rarity is already present. Compare a compatible resistance essence.':
              'Compare Greater Essence of Opulence for rarity with a compatible resistance essence.')+
            ' A suffix essence upgrades to Rare and leaves one suffix open.'+
            (rarity?'':compareAction('Greater Essence of Opulence'));
        }
      }
      if (spec.rarity==='Rare') {
        if (hasPlus && suffixes.length===3 && prefixes.length<3 && (held.some(fractured) || prefixes.length===2))
          return 'Full suffixes force a prefix on an Exalt. Keep +2 and compare the Perfect Exalted Orb with '+
            (marked?'the existing desecration. Keep protected rolls intact.':'a Rib for the last prefix at the Well.');
        if (held.some(fractured)) return 'An existing fracture prevents new Forgemarks. Verify any marks already applied and paste the actual result. The budget cycle needs two fractured suffixes.';
        if (strong && suffixes.length===3 && prefixes.length===1 && !marked) {
          if (!hasPlus && suffixes.filter(m=>!keeper(m)).length<2)
            return 'The budget setup needs two disposable suffixes for Hide marks. Keep protected rolls and compare another starter.';
          return '<b>Manual fracture checkpoint.</b> '+
            (hasPlus?'Check the prefix roll and resistances before locking values. ':
              'On the budget route, place two Incurable Hide marks on disposable suffixes before fracturing. Leave keepers untouched. ')+
            'Verify four fracturable lines. Hitting the prefix is 1 in 4 if equally likely. '+
            (hasPlus?'Recheck a miss before investing more.':'Check the fracture before reforging. Confirm two fractured suffixes before cycling.')+
            ' <button class="text" id="gloveFracture">Check the finished fracture or reforge</button>';
        }
        if ((hasPlus || strong) && suffixes.length===2 && prefixes.length<3 && !marked)
          return 'One suffix remains. The workshop pairs Omen of Dextral Exaltation with a '+(hasPlus?'Perfect':'Greater')+' Exalted Orb. '+(hasPlus?
            'Check the resistance roll before committing to a fracture.':'Keep an early +2. Otherwise recheck before marking any suffix.')+
            compareAction('Omen of Dextral Exaltation + '+(hasPlus?'Perfect':'Greater')+' Exalted Orb');
        if (hasPlus) return 'Keep +2. Prioritise flat attack damage and projectile speed or damage. Compare the actual rolls with your targets before committing to a finish.';
        return 'The budget finish needs three useful prefixes and two fractured suffixes. Reserve the last suffix for +2 and recheck every fracture.';
      }
      return 'Compare a Magic +2 starter with a strong attack prefix paired with a useful suffix. Item level 75 opens T1 flat attack damage, projectile speed and projectile damage. Level 82 opens top elemental resistances.';
    }
    return `<section><div class="eyebrow">+2 Projectile Skills · Workshop comparison</div>
      <p>${stage()}</p>${comparison(ctx,goal,spec.rarity==='Magic'?prefix:null)}</section>`;
  }
  return {advice};
})();
if (typeof module!=='undefined') module.exports=GloveWorkshop;
