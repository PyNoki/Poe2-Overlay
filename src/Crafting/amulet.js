// Manual preparation around the solver's single actions. Neither stacked
// omens nor a double reforge have a modelled outcome distribution.
const AmuletWorkshop = (() => {
  'use strict';
  const projectile='951', t2='1210', t1='1211';
  const body='Greater Essence of the Body', gold='Auric Gold', bone='Preserved Collarbone';
  const dextral='Omen of Dextral Exaltation', greater='Greater Exalted Orb';
  const catalysts='<a href="https://poe2db.tw/us/Catalysts" target="_blank" rel="noopener">Adaptive Catalyst</a>';

  function advice(ctx) {
    const {spec,pool,index,plan,C,prices={},amount,htmlMod}=ctx;
    if (!plan || plan.error || spec?.locked || pool?.name!=='Amulets' ||
        !(spec.targets.includes(projectile) || spec.mods.includes(projectile))) return '';
    const goal=index.get(spec.targets.find(id=>id===t1 || id===t2));
    if (!goal || !index.has(projectile) || spec.level<index.get(projectile).level) return '';
    const held=spec.mods.map(id=>index.get(id)), targets=spec.targets.map(id=>index.get(id));
    if (held.includes(undefined) || targets.includes(undefined)) return '';
    const prefixes=held.filter(m=>m.side==='prefix'), suffixes=held.filter(m=>m.side==='suffix');
    const fractured=m=>spec.fractures?.includes(m.id);
    const crafted=m=>C.essenceOnly(m) || spec.crafted?.includes(m.id);
    const marked=m=>m.abyss || spec.desecrated?.includes(m.id);
    const spirit=prefixes.find(m=>m.family===goal.family);
    const need45=C.spiritCutoff(spec,goal);
    const aim=goal.id===t1?'T1 Spirit':need45?'45+ Spirit':'T2 or better Spirit';
    // A natural hit is still valuable if the player reserved a Well source.
    const hit=spirit && C.matches({...spec,well:null},spirit,goal);
    const standard=C.caps(pool,spec.base,'Rare').every(n=>n===3);
    // Hand off only when actual prefix fractures put the next decision in
    // the cycle. A locked low Spirit roll blocks the craft permanently.
    if (standard && spec.rarity==='Rare' && prefixes.filter(fractured).length>=2 &&
        (!spirit || !fractured(spirit) && !hit)) return '';
    const hasPlus=spec.mods.includes(projectile);
    const suffixGoals=targets.filter(m=>m.side==='suffix');
    const missing=suffixGoals.filter(t=>!suffixes.some(m=>C.meets(m,t)));
    const sync=label=>' <button class="text" id="gloveFracture">'+label+'</button>';
    function review(name) {
      if (plan.stop) return '';
      const i=plan.actions?.findIndex(a=>a.name===name && a.p>0);
      return i>=0 && i!==ctx.view?
        ` <button class="text" id="gloveAction" data-choice="${i}">Review ${name}</button>`:'';
    }
    function quote(items,count=1) {
      const fee=items.every(n=>Number.isFinite(prices[n]) && prices[n]>0)?
        items.reduce((sum,n)=>sum+prices[n],0):null;
      const total=fee==null?null:fee*count;
      const limit=spec.limit!=null && (fee==null || fee>spec.limit);
      const sale=total!=null && Number.isFinite(spec.now) && Number.isFinite(spec.win) &&
        total>=spec.win-spec.now;
      return (total==null?'Unpriced':amount(total))+
        (limit?' · Check step limit':sale?' · Stop, this alone uses the added sale value':'');
    }
    function stage() {
      if (hasPlus && hit) {
        if (spec.well===goal.id && !marked(spirit))
          return 'Keep the natural Spirit hit. Clear the reserved Well source if the number alone is enough.';
        return 'Keep +3 and '+aim+'. Stop rolling Spirit. '+
          (!plan.complete?'Review any remaining targets. ':'')+
          'For attributes, reapply '+catalysts+' after crafting ('+quote(['Adaptive Catalyst'])+' each). Compare the same base, Spirit value, total attributes and resistances. Discount stale asking prices.';
      }
      if (!standard) return 'This route needs three prefix and three suffix slots. Compare an ordinary amulet before investing.';
      if (spirit?.id===t2 && need45 && !Number.isFinite(spec.rolls?.[t2]))
        return 'Check the Spirit value before spending. T2 spans 43–46. Confirm at least 45 or paste the actual roll.';
      if (spirit && !hit && fractured(spirit))
        return 'The fractured Spirit roll blocks a higher one. Change the target or compare another base.';
      if (suffixes.some(m=>crafted(m) || marked(m)) || suffixGoals.some(m=>C.essenceOnly(m) || m.abyss))
        return 'Stop before marking. Keep all three suffixes natural. A crafted suffix can occupy the reset slot and a desecrated suffix blocks the Collarbone.';
      if (spec.well && spec.well!==goal.id || targets.some(m=>m.abyss))
        return 'Another target needs the Well slot. Reserve it for Spirit before trying this route.';
      if (held.some(fractured)) return 'An existing fracture prevents new Forgemarks. Check any marks already applied or find an unfractured base.';
      if (!hasPlus) {
        if (suffixes.some(m=>C.prevents(m,index.get(projectile))) || suffixes.length===3)
          return 'The +3 Projectile Skills suffix is blocked. Check recovery or buy a clean base before preparing the prefixes.';
        return 'Start with natural +3 Projectile Skills on an uncorrupted, unfractured amulet. Compare a Rare with two useful natural suffixes against a Magic +3 base. Price the implicit separately, especially on Gold Amulets. The +4 crafted route cannot use this reset.'+
          (spec.rarity==='Magic' && prefixes.length?review('Perfect Orb of Augmentation'):
            spec.rarity==='Normal'?review('Perfect Orb of Transmutation'):'');
      }
      if (spec.rarity==='Magic') {
        const life=index.get(pool.essences.find(r=>r.name===body)?.id);
        if (!life || prefixes.some(m=>C.prevents(m,life)) || held.some(crafted))
          return 'Keep +3. Check a Regal upgrade before filling the suffixes. The Life group or crafted slot can block the Body essence.';
        return 'Keep +3. Greater Essence of the Body adds a Life prefix and leaves two suffixes open on the Rare. Treat the crafted Life roll as expendable. Cost · '+
          quote([body])+review(body);
      }
      if (missing.length>3-suffixes.length || missing.some(t=>suffixes.some(m=>C.prevents(m,t))))
        return 'Check the other suffixes first. A requested tier is blocked. Compare another Rare with +3 and both useful natural suffixes before paying for marks.';
      if (suffixes.length<3) {
        const pair=suffixes.length===1, force=prefixes.length<3;
        const single=(force?dextral+' + ':'')+greater;
        if (!pair) return 'One suffix remains. Skip the double roll. '+(force?'Dextral Exaltation steers a single Exalt to the suffix.':'Full prefixes already force a suffix.')+
          review(single);
        const omens=['Omen of Catalysing Exaltation','Omen of Greater Exaltation',...(force?[dextral]:[])];
        return 'Two suffixes open. For a manual double roll, use '+catalysts+' ('+quote(['Adaptive Catalyst'])+' each) for attributes or a matching elemental catalyst for resistance. '+
          'Activate the omens before applying the orb. Catalyst quality is consumed and the result is random.'+
          '<br><b>'+omens.join(' + ')+'</b>. Including omens, before catalysts · Greater Exalted Orb (level 35 floor) '+quote([...omens,greater])+
          ' · Perfect Exalted Orb (50) '+quote([...omens,'Perfect Exalted Orb'])+'.'+
          sync('Check both rolls')+' Single roll ·'+ (review(single) || ' check the regular plan.');
      }
      if (prefixes.length<3) {
        if (spirit || prefixes.some(marked))
          return 'An existing Spirit group or desecration blocks a fresh Collarbone attempt. Check recovery or fill the open prefix and reassess before marking.'+review(greater);
        return 'Confirm both companion suffixes are worth keeping. Full suffixes force a prefix. One optional Preserved Collarbone costs '+
          quote([bone])+'. Skip Abyssal Echoes for this early try. Keep '+aim+' or record the actual miss before preparing two marks.'+
          (plan.ready?' Choose one reveal below.':sync('Check the early reveal'));
      }
      if (prefixes.some(m=>spec.protected?.includes(m.id)) || targets.some(t=>t.id!==goal.id && t.side==='prefix'))
        return 'Keep the protected or requested prefix. Two marks replace two prefixes and a later cycle replaces the third. Compare another base.';
      // Leave the disposable family present while both marks reforge.
      // Only the matching group is blocked (flat Mana and % Mana differ).
      const spare=prefixes.filter(m=>!crafted(m) && !marked(m));
      const keep=spare.find(m=>m.groups.includes('IncreasedMana')) || spare[0];
      if (!keep) return 'Verify a disposable natural prefix before marking. The last prefix must be available for the Spirit cycle.';
      const replace=prefixes.filter(m=>m!==keep);
      return '<b>Manual reforge · 2 × Auric Gold · '+quote([gold],2)+'</b>. Confirm +3 and both companion suffixes. Leave '+htmlMod(keep)+
        ' in place to block that family during reforging. The cycle can replace it later.'+
        '<br>Check both expendable prefixes in game. Place one mark on each <b>before</b> using the Reforging Bench. Both results fracture permanently.'+
        '<div class="summary">'+replace.map(m=>'<span>'+htmlMod(m)+'</span>').join('')+'</div>'+
        sync('Check the two fractured prefixes');
    }
    const protect=hasPlus && !hit && !spec.targets.includes(projectile) && !spec.protected?.includes(projectile)?
      '<small>Protect +3 or add it to your targets before using a recovery.</small>':'';
    return '<section><div class="eyebrow">Amulet · +3 Projectile Skills · '+aim+'</div><div class="copyNote">'+stage()+'</div>'+protect+'</section>';
  }
  return {advice};
})();
if (typeof module!=='undefined') module.exports=AmuletWorkshop;
