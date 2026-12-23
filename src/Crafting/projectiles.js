// A full-item Well loop is a separate, opt-in workshop. Never feed an
// assumed reveal distribution or a repeated reset into the finite solver.
const ProjectileCycle = (() => {
  'use strict';
  const goal='17747', reveal=['Omen of Dextral Necromancy','Preserved Rib'];
  const cost=(items,prices)=>items.every(k=>Number.isFinite(prices[k]) && prices[k]>0)
    ? items.reduce((sum,k)=>sum+prices[k],0) : null;

  // The context contains the active socket pool and its modifier index.
  function inspect({C,pool,index,spec,prices={},plan}) {
    if (!pool.name.startsWith('Gloves (') || !spec.augments.includes("Kolr's Hunt") ||
        !spec.targets.includes(goal) || !index.has(goal) || spec.rarity!=='Rare' ||
        plan?.complete || plan?.error || C.check(pool,spec)) return null;
    const target=index.get(goal);
    const held=spec.mods.map(id=>index.get(id));
    const suffixes=held.filter(m=>m.side==='suffix');
    const fractured=suffixes.filter(m=>spec.fractures.includes(m.id));
    if (fractured.length<2) return null;
    const pause=reason=>({reason});
    if (spec.mods.includes(goal))
      return pause('You already have +2. Keep it. If you only need the stat, clear the optional Well reservation.');
    if (fractured.length!==2) return pause('All suffixes are fractured. There is no suffix to cycle.');
    const loose=suffixes.find(m=>!fractured.includes(m));
    const kept=held.filter(m=>m!==loose);
    const marked=m=>m.abyss || spec.desecrated.includes(m.id);
    if (kept.some(m=>C.prevents(m,target)))
      return pause('A retained modifier blocks the Projectile Skills group. Cycling cannot add +2.');
    if (kept.some(marked)) return pause('Another modifier already holds the desecration. Do not apply a Rib.');
    if (loose && spec.protected.includes(loose.id))
      return pause('The unfractured suffix is protected. Do not replace it.');
    if (kept.filter(m=>m.side==='prefix').length!==3)
      return pause('Finish the three prefixes before cycling. Compare a Chaos roll on a disposable mod with a Perfect Exalt into a free prefix. Check every unfractured keeper first.');
    if ((spec.well && spec.well!==goal) || spec.targets.some(id=>id!==goal &&
        !kept.some(m=>C.meets(m,index.get(id)))))
      return pause('Finish your other targets first. All of them must fit on the three prefixes and two fractured suffixes.');
    if (kept.filter(m=>C.essenceOnly(m) || spec.crafted.includes(m.id)).length>=(spec.astrid?2:1))
      return pause('No crafted slot remains for a suffix reset. The craft on a keeper cannot be displaced safely.');
    if (!loose)
      return pause('One suffix is open. An Exalted Orb can fill it. Keep an early +2. You can also reveal directly in the opening. Check the actual sixth roll before cycling.');
    const options=pool.replacements.filter(r=>r.mod.side==='suffix' && r.mod.level<=spec.level &&
      !kept.some(m=>C.prevents(m,r.mod) || C.prevents(r.mod,m)))
      .map(r=>({...r,fee:cost([r.name],prices)}))
      .sort((a,b)=>(a.fee??Infinity)-(b.fee??Infinity));
    if (!options.length) return pause('No compatible suffix reset is modeled at this item level. Check a different route.');
    const reset=options.find(o=>o.name===spec.cycleEssence) || options[0];
    const miss=!!marked(loose);
    const revealFee=cost(reveal,prices), fee=cost([...reveal,reset.name],prices);
    const limit=spec.limit!=null && [reset.fee,revealFee].some(n=>n==null || n>spec.limit);
    // Budget for one reset per reveal, even though a hit needs no reset.
    const budget=fee==null?null:60*fee;
    const margin=Number.isFinite(spec.win) && Number.isFinite(spec.now)?spec.win-spec.now:null;
    const uneconomic=margin!=null && budget!=null && margin<=budget;
    const warning=limit?'Pause. A step is unpriced or exceeds your per-step limit.':
      fee==null?'Check Currency prices. A missing quote prevents a cycle comparison.':
      uneconomic?'Stop. The projected spend meets or exceeds the added value. Compare buying finished gloves.':'';
    const paused=limit || uneconomic || (margin!=null && budget==null);
    const choices=miss?[reset.mod]:[...C.wellMods(pool),...pool.desecrated].filter(m=>
      m.side==='suffix' && m.level<=spec.level && !kept.some(x=>C.prevents(x,m)));
    const items=miss?[reset.name]:reveal;
    const step={name:items.join(' + '),items,fee:miss?reset.fee:revealFee,
      rows:choices.map(m=>({cycle:true,remove:loose.id,add:m.id,rarity:'Rare',crafted:miss,desecrated:!miss}))};
    return {step,miss,loose,fractured,options,reset,revealFee,fee,budget,margin,warning,paused,active:!!spec.cycle};
  }

  function comparison({cycle:c,amount,esc}) {
    const delta=c.margin==null?'Check the current roll’s Sell now and Finished values under Profit before spending.':
      `Added value <b>${amount(c.margin)}</b>. ${!c.paused && c.budget!=null && c.margin>c.budget?
        'That leaves '+amount(c.margin-c.budget)+' after this budget. Compare buying a finished pair.':''}`;
    return `<div class="summary cycleCosts"><span>Reveal <b>${amount(c.revealFee)}</b></span>
      <span>Reset <b>${amount(c.reset.fee)}</b></span><span>Cycle <b>${amount(c.fee)}</b></span>
      <span>60 cycles <b>${amount(c.budget)}</b></span></div>
      <p>${delta}</p>${c.warning?'<div class="notice">'+esc(c.warning)+'</div>':''}
      <small>Workshop estimate only. The Well’s odds are unknown. Allow one reset per reveal for budgeting. A hit needs no reset. Base and prefix costs excluded.</small>`;
  }

  function display(ctx) {
    const {cycle:c,esc,index,amount,art,htmlMod,spec,log}=ctx;
    if (!c) return '';
    const label='<div class="eyebrow">+2 Projectile Skills · Budget route</div>';
    if (c.reason) return `<section>${label}<p>${esc(c.reason)}</p></section>`;
    if (!c.active) return `<section>${label}
      <p>Confirm Kolr’s Hunt, six affixes and two fractured suffixes. Only cycle if you can lose ${htmlMod(c.loose)}.</p>
      ${comparison(ctx)}<button class="full" id="toggleCycle">Review suffix cycle</button></section>`;
    const {step,miss}=c;
    const menu=step.rows.map((r,i)=>{
      const m=index.get(r.add);
      return `<option value="${i}">${m.abyss?'Abyss':'T'+m.tier} · ${esc(m.text)} · ${esc(m.name)}</option>`;
    });
    const select=`<label class="field">Suffix reset<select id="cycleEssence">
      <option value="">${c.options[0].fee==null?'Auto':'Lowest quoted'} · ${esc(c.options[0].name)} · ${amount(c.options[0].fee)}</option>
      ${c.options.map(x=>`<option value="${esc(x.name)}">${esc(x.name)} · ${amount(x.fee)}</option>`).join('')}</select></label>`;
    return `<section class="playCard">${label}
      <div class="line wrapActions"><h2>${esc(spec.base)} · ${c.paused?'Cycle paused':miss?'Reset the miss':'Reveal a suffix'}</h2>
        <button class="text" id="toggleCycle">Use regular plan</button></div>
      <p>Check Kolr’s Hunt, all three prefixes and these two fractured suffixes in game. This method assumes a forced suffix replaces the only unfractured suffix on a full item.</p>
      <div class="summary">${c.fractured.map(m=>`<span>${htmlMod(m)}</span>`).join('')}</div>
      ${c.paused?select:`<div class="stepBar line"><span class="eyebrow">Step ${log.length+1} · ${miss?'Suffix craft':'Well of Souls'}</span><strong>${amount(step.fee)}</strong></div>
      <div class="useList">${step.items.map(n=>`<div class="useItem">${art.currency(n)}<b>${esc(n)}</b></div>`).join('')}</div>
      <p>Replace only ${htmlMod(c.loose)}.</p>
      ${miss?`${select}<p>Confirm the crafted suffix ${htmlMod(c.reset.mod)} before the next reveal.</p>`:
        `<p>Activate Dextral Necromancy before the Rib. At the Well, keep +2 and stop if offered. Record the chosen suffix even on a miss.</p>`}`}
      ${comparison(ctx)}
      ${c.paused?'':`<div class="rollForm cycleRoll">
        ${miss?'':`<label class="field">Chosen suffix<select id="cycleTier"><option value="">Select the actual roll…</option>
          ${menu[step.rows.findIndex(r=>r.add===goal)]}${menu.filter((_,i)=>step.rows[i].add!==goal).join('')}</select></label>`}
        <div class="line wrapActions"><button id="cyclePaste">Paste rolled item</button>
        <button id="cycleRecord" class="primary" ${miss?'':'disabled'}>${miss?'I applied the essence · Record reset':'Record reveal'}</button></div>
      </div>`}
      <div class="line wrapActions"><button class="text" id="cycleMath">Compare reset prices</button>
        <button class="text" id="cycleProfit">Check profit</button></div></section>`;
  }
  return {inspect,comparison,display};
})();
if (typeof module!=='undefined') module.exports=ProjectileCycle;
