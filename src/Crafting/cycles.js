// A full-item Well loop is opt-in. Keep repeated resets and unpublished
// reveal probabilities out of the finite planner and its expected profit.
const CraftCycle = (() => {
  'use strict';
  const cost=(items,prices)=>items.every(k=>Number.isFinite(prices[k]) && prices[k]>0)
    ? items.reduce((sum,k)=>sum+prices[k],0) : null;
  const marked=(s,m)=>m.abyss || s.desecrated?.includes(m.id);
  const crafted=(C,s,m)=>C.essenceOnly(m) || s.crafted?.includes(m.id);
  const available=(C,pool)=>[...C.wellMods(pool),...(pool.desecrated||[])];
  const opposite=side=>side==='prefix'?'suffix':'prefix';
  const title=side=>side==='prefix'?'Prefix':'Suffix';
  function candidate({C,pool,index,spec,plan},preparing=false) {
    if (spec.rarity!=='Rare' || plan?.complete || plan?.error || C.check(pool,spec)) return null;
    const held=spec.mods.map(id=>index.get(id));
    const goals=spec.targets.map(id=>index.get(id));
    const need=goals.filter(t=>!held.some(m=>C.matches(spec,m,t)));
    if (!need.length) return null;
    const fractured=m=>spec.fractures?.includes(m.id);
    const count=t=>held.filter(m=>m.side===t.side && fractured(m)).length;
    const goal=preparing?need.find(t=>goals.filter(g=>g.side===t.side).length===1 &&
        !goals.some(g=>g!==t && (g.abyss || g.id===spec.well || C.spiritCutoff(spec,g))) &&
        !C.essenceOnly(t) && available(C,pool).some(m=>m.id===t.id) &&
        C.resets(pool).some(r=>r.mod.side===t.side && r.mod.level<=spec.level)):
      need.find(t=>count(t)>=2) || need[0];
    if (!goal) return null;
    const side=goal.side, same=held.filter(m=>m.side===side);
    if (C.essenceOnly(goal) || !available(C,pool).some(m=>m.id===goal.id)) return null;
    return {held,goals,need,goal,side,same,fractured:same.filter(fractured)};
  }
  function keeperProblem({C,spec,pool},kept,goal) {
    if (kept.some(m=>C.prevents(m,goal)))
      return 'A retained modifier blocks the requested group. Cycling cannot add the target.';
    if (kept.some(m=>marked(spec,m))) return 'Another modifier holds the desecration. Do not apply a bone.';
    const crafts=kept.filter(m=>crafted(C,spec,m));
    if (crafts.length>=(spec.astrid?2:1) ||
        (pool.name==='Amulets' && goal.side==='prefix' && crafts.some(m=>m.side==='suffix')))
      return 'A keeper uses the crafted slot. Check the retained modifiers before spending on a reset.';
    return '';
  }
  // A miss can itself block a replacement family. Recompute after each
  // confirmation, including after choosing a different result at the Well.
  function resets({C,pool,spec,prices={}},side,held) {
    return C.resets(pool).filter(r=>r.mod.side===side && r.mod.level<=spec.level &&
      !held.some(m=>C.prevents(m,r.mod) || C.prevents(r.mod,m)))
      .map(r=>({...r,fee:cost([r.name],prices)}))
      .sort((a,b)=>(a.fee??Infinity)-(b.fee??Infinity));
  }
  function inspect(ctx) {
    const {C,pool,spec,prices={}}=ctx;
    const state=candidate(ctx);
    if (!state || state.fractured.length<2) return null;
    const {held,goals,goal,side,same,fractured}=state;
    const pause=reason=>({reason,goal,side});
    if (C.caps(pool,spec.base,'Rare').some(n=>n!==3))
      return pause('Check the special slot limits. This cycle requires three prefixes and three suffixes.');
    if (fractured.length!==2) return pause('All '+side+'es are fractured. No slot remains to cycle.');
    const loose=same.find(m=>!fractured.includes(m));
    const kept=held.filter(m=>m!==loose);
    if (held.some(m=>C.matches({...spec,well:null},m,goal)))
      return pause('The stat is already present. Keep it and clear the optional Well reservation if the source does not matter.');
    const problem=keeperProblem(ctx,kept,goal);
    if (problem) return pause(problem);
    if (loose && spec.protected?.includes(loose.id))
      return pause('The unfractured '+side+' is protected. Do not replace it.');
    if (kept.filter(m=>m.side!==side).length!==3)
      return pause('Finish the three '+opposite(side)+'es before cycling. Check all keepers first.');
    if ((spec.well && spec.well!==goal.id) || goals.some(t=>t!==goal && !kept.some(m=>C.matches(spec,m,t))))
      return pause('Finish your other targets first. Every keeper must survive replacing the last '+side+'.');
    if (!loose)
      return pause('One '+side+' is open. Try a direct reveal in the opening or fill it with an Exalted Orb. Keep an early hit and check the sixth roll before cycling.');
    const miss=!!marked(spec,loose);
    const options=resets(ctx,side,miss?held:kept);
    if (!options.length) return pause('No compatible '+side+' reset at this level with these modifier groups. Check another route.');
    const reset=options.find(o=>o.name===spec.cycleEssence) || options[0];
    const bone='Preserved '+C.boneType(pool);
    const reveal=['Omen of '+(side==='prefix'?'Sinistral':'Dextral')+' Necromancy',bone];
    const revealFee=cost(reveal,prices), fee=cost([...reveal,reset.name],prices);
    const light=cost(['Omen of Light','Orb of Annulment',bone],prices);
    const limit=spec.limit!=null && [reset.fee,revealFee].some(n=>n==null || n>spec.limit);
    const glove=pool.name.startsWith('Gloves (') && goal.id==='17747' && spec.augments?.includes("Kolr's Hunt");
    const spirit=pool.name==='Amulets' && goal.id==='1210';
    const suggested=glove?60:spirit?25:null;
    const tries=Number.isSafeInteger(spec.cycleTries) && spec.cycleTries>0?spec.cycleTries:suggested;
    const budget=fee==null || !tries?null:tries*fee;
    const margin=Number.isFinite(spec.win) && Number.isFinite(spec.now)?spec.win-spec.now:null;
    const uneconomic=margin!=null && fee!=null && margin<=(budget??fee);
    const warning=limit?'Pause. A step is unpriced or exceeds your per-step limit.':
      fee==null?'Check Currency prices. A missing quote prevents a cycle comparison.':
      uneconomic?'Stop. The projected spend meets or exceeds the added value. Compare buying the finished item.':'';
    const paused=limit || uneconomic || (margin!=null && fee==null);
    const choices=miss?[reset.mod]:available(C,pool).filter(m=>
      m.side===side && m.level<=spec.level && !kept.some(x=>C.prevents(x,m)));
    const items=miss?[reset.name]:reveal;
    const step={name:items.join(' + '),items,fee:miss?reset.fee:revealFee,
      rows:choices.map(m=>({cycle:true,remove:loose.id,add:m.id,rarity:'Rare',crafted:miss,desecrated:!miss}))};
    return {side,goal,step,miss,loose,fractured,options,reset,reveal,revealFee,fee,light,tries,suggested,
      budget,margin,warning,paused,glove,spirit,active:!!spec.cycle};
  }

  // Before the reforge, a held family can deliberately exclude unwanted
  // rolls. Marks and protections are never treated as actual fractures.
  function preparation(ctx) {
    const {C,pool,spec,prices={},esc,amount,htmlMod}=ctx;
    const state=candidate(ctx,true);
    if (!state || state.fractured.length>=2) return '';
    const {held,goal,side,same,need}=state;
    const kept=held.filter(m=>m.side!==side);
    if (C.caps(pool,spec.base,'Rare').some(n=>n!==3) || !resets(ctx,side,kept).length ||
        held.some(m=>C.matches({...spec,well:null},m,goal))) return '';
    const mark=C.marks(pool)[spec.level>=35?1:0], bone='Preserved '+C.boneType(pool);
    const problem=keeperProblem(ctx,kept,goal);
    const blockers=same.filter(m=>!marked(spec,m) && !crafted(C,spec,m));
    function setup() {
      if (problem) return problem;
      if (spec.fractures?.length) return 'An existing fracture prevents applying fresh marks. Check any marks already applied or compare another base.';
      if (same.some(m=>spec.protected?.includes(m.id))) return 'A protected '+side+' would be at risk. Keep it and compare a different route.';
      if (kept.length<3 || need.length>1) return 'Finish the three '+opposite(side)+'es first. Leave the crafted slot and the Well available. Budget two '+esc(mark)+
        ' marks ('+amount(cost([mark,mark],prices))+') for the disposable '+side+'es. Wait to mark until every keeper is confirmed.';
      if (same.length<3 && !same.some(m=>marked(spec,m) || C.prevents(m,goal)))
        return 'An open '+side+' can take a direct '+esc(bone)+' reveal ('+amount(cost([bone],prices))+
          '). Full '+opposite(side)+'es force the side. Keep a hit. Record a miss and check the expendable rolls before marking.';
      if (same.length<3) return 'A current group or desecration blocks the initial reveal. Check recovery or fill the open '+side+' and reassess before marking.';
      if (!blockers.length) return 'Check for a disposable natural '+side+' before placing marks.';
      const spare=blockers.find(m=>m.id===spec.cycleBlocker) || blockers.find(m=>C.prevents(m,goal)) || blockers[0];
      const quote=cost([mark,mark],prices);
      const limit=spec.limit!=null && (quote==null || quote/2>spec.limit);
      const low=quote!=null && Number.isFinite(spec.now) && Number.isFinite(spec.win) && quote>=spec.win-spec.now;
      return `<label class="field">Leave this disposable ${side} to block its family during the reforge
        <select id="cycleBlocker">${blockers.map(m=>`<option value="${m.id}" ${m===spare?'selected':''}>${esc(m.text)}</option>`).join('')}</select></label>
        <p>2 × ${esc(mark)} · ${amount(quote)}${limit?' · Check step limit':''}${low?' · Stop, marks alone use the added sale value':''}.
        Check these two expendable ${side}es. Place both marks before using the Reforging Bench.</p>
        <div class="summary">${same.filter(m=>m!==spare).map(m=>'<span>'+htmlMod(m)+'</span>').join('')}</div>
        <p>Both results fracture permanently and can block the goal. Keep an early hit. Paste the actual result before replacing the last ${side}.</p>
        <button class="text" id="checkReforge">Check both fractures</button>`;
    }
    return `<section><details ${spec.cycleBlocker?'open':''}><summary>Block two ${side}es for a single target</summary>
      <p>Seek ${htmlMod(goal)} on the only replaceable ${side}.</p>${setup()}</details></section>`;
  }

  function comparison({cycle:c,amount,esc}) {
    const delta=c.margin==null?'Enter Sell now and Finished under Profit to compare added value.':
      `Added value <b>${amount(c.margin)}</b>. ${!c.paused && c.budget!=null && c.margin>c.budget?
        'That leaves '+amount(c.margin-c.budget)+' after this budget.':''}`;
    const note=c.glove?'The glove example allows 60 reveals. ':c.spirit?
      'The amulet example estimates 20–25 reveals for T2 or better. Reaching 45+ may take more. ':'';
    return `<div class="summary cycleCosts"><span>Reveal <b>${amount(c.revealFee)}</b></span>
      <span>Reset <b>${amount(c.reset.fee)}</b></span><span>Cycle <b>${amount(c.fee)}</b></span>
      ${c.tries?`<span>${c.tries} cycles <b>${amount(c.budget)}</b></span>`:''}</div>
      <p>${delta}</p>${c.warning?'<div class="notice">'+esc(c.warning)+'</div>':''}
      <small>${note}Well odds are unknown. Budget one reset per reveal. A hit needs no reset. Base and preparation costs excluded.</small>`;
  }
  function analysis(ctx,table) {
    const {cycle:c,esc,amount}=ctx;
    return `<section><h2>${title(c.side)} cycle costs</h2>
      <p>Each retry needs ${esc(c.reveal.join(' + '))} and a compatible ${c.side} reset.
      Recheck all six modifiers and both fractured ${c.side}es after each swap.</p>
      ${table(['Reset','One reset',c.tries?c.tries+' cycles':'One cycle'],c.options.map(o=>`<tr><td>${esc(o.name)}</td><td>${amount(o.fee)}</td>
        <td>${amount(o.fee==null || c.revealFee==null?null:(c.tries||1)*(o.fee+c.revealFee))}</td></tr>`).join(''))}
      <p>Alternatively, Omen of Light + Orb of Annulment to remove a miss, then ${esc(c.reveal[1])} into the opening · ${amount(c.light)}.
      Never annul without Light. Costs use fresh quotes or your overrides.</p>${comparison(ctx)}</section>`;
  }
  function display(ctx) {
    const {cycle:c,esc,index,amount,art,htmlMod,spec,log,C}=ctx;
    if (!c) return '';
    const {side,goal,step,miss}=c;
    const label=`<div class="eyebrow">${title(side)} cycle · ${C.spiritCutoff(spec,goal)?'45+ Spirit':htmlMod(goal)}</div>`;
    if (c.reason) return `<section>${label}<p>${esc(c.reason)}</p></section>`;
    const check=`Confirm ${c.glove?'Kolr’s Hunt, ':''}three finished ${opposite(side)}es and two fractured ${side}es.
      Only cycle if you can lose ${htmlMod(c.loose)}.`;
    if (!c.active) return `<section>${label}<p>${check}</p>
      ${comparison(ctx)}<button class="full" id="toggleCycle">Review ${side} cycle</button></section>`;
    const menu=step.rows.map((r,i)=>{
      const m=index.get(r.add);
      return `<option value="${i}">${m.abyss?'Abyss':'T'+m.tier} · ${esc(m.text)} · ${esc(m.name)}</option>`;
    });
    return `<section class="playCard">${label}
      <div class="line wrapActions"><h2>${esc(spec.base)} · ${c.paused?'Cycle paused':miss?'Reset the miss':'Reveal a '+side}</h2>
        <button class="text" id="toggleCycle">Use regular plan</button></div>
      <p>${check}</p>
      <div class="summary">${c.fractured.map(m=>`<span>${htmlMod(m)}</span>`).join('')}</div>
      ${c.paused?'':`<div class="stepBar line"><span class="eyebrow">Step ${log.length+1} · ${miss?title(side)+' craft':'Well of Souls'}</span><strong>${amount(step.fee)}</strong></div>
      <div class="useList">${step.items.map(n=>`<div class="useItem">${art.currency(n)}<b>${esc(n)}</b></div>`).join('')}</div>
      ${miss?`<p>Replace only the miss. Confirm the crafted ${side} ${htmlMod(c.reset.mod)} before the next reveal.</p>`:
        `<p>Activate ${esc(c.reveal[0])} before the ${esc(c.reveal[1])}. Stop on a hit. Record the chosen ${side} even on a miss.</p>`}`}
      <div class="fields"><label class="field">${title(side)} reset<select id="cycleEssence">
        <option value="">${c.options[0].fee==null?'Auto':'Lowest quoted'} · ${esc(c.options[0].name)} · ${amount(c.options[0].fee)}</option>
        ${c.options.map(x=>`<option value="${esc(x.name)}">${esc(x.name)} · ${amount(x.fee)}</option>`).join('')}</select></label>
      <label class="field">Cycles to budget<input type="number" min="1" step="1" id="cycleTries" placeholder="${c.suggested||'Optional'}" value="${c.tries||''}"></label></div>
      ${comparison(ctx)}
      ${c.paused?'':`<div class="rollForm cycleRoll">
        ${miss?'':`<label class="field">Chosen ${side}<select id="cycleTier"><option value="">Select the actual roll…</option>
          ${menu[step.rows.findIndex(r=>r.add===goal.id)]}${menu.filter((_,i)=>step.rows[i].add!==goal.id).join('')}</select></label>
          <div id="cycleValue"></div>`}
        <div class="line wrapActions"><button id="cyclePaste">Paste rolled item</button>
        <button id="cycleRecord" class="primary" ${miss?'':'disabled'}>${miss?'I applied the reset · Record':'Record reveal'}</button></div>
      </div>`}
      <div class="line wrapActions"><button class="text" id="cycleMath">Compare reset prices</button>
        <button class="text" id="cycleProfit">Check profit</button></div></section>`;
  }
  return {inspect,preparation,comparison,display,analysis};
})();
if (typeof module!=='undefined') module.exports=CraftCycle;
