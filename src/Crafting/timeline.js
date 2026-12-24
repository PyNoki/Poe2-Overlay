// The target checklist only uses held modifiers. The path is a conditional
// illustration and never mutates the item, log, or live outcome selection.
const CraftTimeline = (() => {
  'use strict';

  function action({plan,view=0}) {
    if (!plan || plan.error || plan.complete || plan.ready || (plan.stop && !view)) return null;
    const choice=plan.actions?.[view];
    return choice?.p>0?choice:null;
  }

  function targets(ctx) {
    const {C,spec,pool,index,esc,htmlMod,plan,cycle}=ctx;
    const wanted=spec.targets.map(id=>index.get(id)).filter(Boolean);
    if (!wanted.length) return '';
    const held=spec.mods.map(id=>index.get(id)).filter(Boolean);
    const abyss=m=>m.abyss || spec.desecrated?.includes(m.id);
    const cap=C.caps(pool,spec.base,'Rare');
    const crafted=held.filter(m=>C.essenceOnly(m) || spec.crafted?.includes(m.id));
    const noEssence=spec.usedPerfect || crafted.some(C.essenceOnly) || crafted.length>=(spec.astrid?2:1);
    const available=(action(ctx)?.rows || []).filter(r=>r.p>0 && r.add).map(r=>index.get(r.add)).filter(Boolean);
    let met=0;
    const list=wanted.map(t=>{
      const well=t.abyss || t.id===spec.well || C.spiritCutoff(spec,t);
      const match=held.find(h=>C.matches(spec,h,t));
      const info=[t.side,well?'Well of Souls':C.essenceOnly(t)?'Perfect Essence':t.name];
      if (C.spiritCutoff(spec,t)) info.push('Need 45+ Spirit'+(spec.rolls?.['1210']?' · Rolled '+spec.rolls['1210']:''));
      let state='open',status='Needed',reason='',possible=false;
      if (match) {
        state='hit';status='Met';met++;
        if (match.weight && match.tier<t.tier) info.push('T'+match.tier+' rolled');
      } else if (cycle?.active) {
        possible=!cycle.paused && !cycle.miss;
        status=cycle.paused?'Paused':cycle.miss?'Reset first':'Reveal';
        info.push(cycle.side==='prefix'?'Prefix cycle':'Suffix cycle');
      } else {
        const blocker=held.find(h=>C.prevents(h,t)) || (well && held.find(abyss));
        if (blocker) {
          const label=blocker.name || blocker.text;
          reason=(spec.fractures?.includes(blocker.id)?'Fractured ':'')+label+
            (well && abyss(blocker)?' occupies the Well slot':' blocks this mod');
        } else if (t.level>spec.level) reason='Requires item level '+t.level;
        else if (C.essenceOnly(t) && noEssence) reason='No Perfect Essence step available';
        else if (!C.essenceOnly(t) && held.filter(m=>m.side===t.side).length>=cap[+(t.side==='suffix')])
          reason='No open '+t.side+' slot';
        if (reason) {
          state='blocked';status='Blocked';
        } else if (well?plan?.ready:available.some(m=>C.meets(m,t))) {
          possible=true;
          status=well?'Reveal':'Can roll';
        }
      }
      return `<li data-state="${state}"><div>
        ${htmlMod(t)}<small>${info.filter(Boolean).map(esc).join(' · ')}</small>
        ${reason?`<small class="red">${esc(reason)}</small>`:''}</div>
        <span class="goalState${possible?' goalPossible':''}">${status}</span></li>`;
    }).join('');
    return `<section class="craftTargets" aria-label="Target modifiers">
      <div class="line"><h2>Target modifiers</h2><b class="mint">${met} / ${wanted.length} met</b></div>
      <p>Hit each tier or better. T1 is best.</p>
      <ul>${list}</ul></section>`;
  }

  const total=fees=>fees.every(Number.isFinite)?fees.reduce((n,x)=>n+x,0):null;

  function wellStep({C,spec,pool,plan,index,prices={}},path) {
    const goal=index.get(plan.reveal);
    if (!goal) return null;
    // Apply the illustrative rolls to a copy so side-control costs match
    // the slots that would be open upon arriving at the Well.
    let held=spec.mods.map(id=>index.get(id)).filter(Boolean);
    let desecrated=spec.desecrated || [];
    for (const x of path) {
      if (x.remove) {
        held=held.filter(m=>m.id!==x.remove);
        desecrated=desecrated.filter(id=>id!==x.remove);
      }
      if (x.add) held.push(index.get(x.add));
    }
    const guide=C.wellOptions(pool,{...spec,desecrated},goal,held,prices);
    if (!guide) return {name:'Well of Souls',fee:null,well:true,blocked:true,add:goal.id};
    const option=guide.options.find(o=>o.bone===spec.bone) || guide.options[0];
    const fee=spec.echoes?total([option.fee,guide.echoes]):option.fee;
    const items=spec.echoes?option.items.concat('Omen of Abyssal Echoes'):option.items;
    return {name:items.join(' + '),add:goal.id,fee,well:true,
      blocked:spec.limit!=null && (fee==null || fee>spec.limit)};
  }

  function timeline(ctx) {
    const {spec,plan,index,view=0,log=[],art,esc,htmlMod,amount,pct,cycle}=ctx;
    if (!plan || !spec.targets.length) return '';
    const cycling=cycle?.active;
    const a=cycling?null:action(ctx);
    const path=[];
    for (let x=a?.path;x;x=x.then) path.push(x);
    const well=!cycling && plan.reveal && (plan.ready || path.length)?wellStep(ctx,path):null;
    const future=cycling && cycle.paused?[]:cycling?[{name:cycle.step.name,fee:cycle.step.fee,remove:cycle.loose.id,
      add:cycle.miss?cycle.reset.mod.id:cycle.goal.id,well:!cycle.miss}]:well?path.concat(well):path;
    const recorded=total(log.map(x=>x.fee)), example=total(future.map(x=>x.fee));
    const stats=[['Recorded spend',recorded]];
    if (a) stats.push([well?'Mean to reach Well':'Mean remaining cost',a.mean]);
    if (future.length) stats.push([cycling?'Current step':plan.ready?'One reveal':'Remaining in this example',example]);

    function row(x,phase,number) {
      const logged=phase==='recorded', active=phase==='current';
      const label=logged?'Recorded':active?(view?'Alternative':'Now'):'Possible';
      const add=index.get(x.add), lost=index.get(x.remove);
      const line=[];
      if (logged) line.push(esc(x.text));
      else {
        if (lost) line.push('Remove '+htmlMod(lost));
        if (add) line.push((x.well?'Seek ':lost?'Add ':'')+htmlMod(add));
      }
      const name=x.name || 'Item update';
      const icons=x.name && !x.blocked?x.name.split(' + ').map(n=>art.currency(n)).join(''):'';
      const odds=x.well?'Reveal odds unknown':Number.isFinite(x.odds)?esc(pct(x.odds))+' for this result':'';
      return `<li data-phase="${phase}"${active?' aria-current="step"':''}>
        <span class="routeNumber">${number}</span>
        <div class="routeEvent">
          <div class="routeName"><span>${label}</span>
            ${icons?`<div class="routeIcons" aria-hidden="true">${icons}</div>`:''}
            <strong>${esc(name)}</strong>
            <b>${amount(x.fee)}</b>
          </div>
          <div class="routeOutcome">${logged?'':`<small>${x.well?'Well of Souls':'Example'}</small>`}
            ${line.join(' <span aria-hidden="true">→</span> ')}
            ${odds?`<small>${odds}</small>`:''}</div>
          ${x.blocked?'<small class="gold">Pause and check the open slot, prices and step limit.</small>':''}
        </div></li>`;
    }

    // Leave the last recorded step next to the new decision, even on long attempts.
    const old=log.length>2?log.length-1:0;
    const past=log.map((x,i)=>row(x,'recorded',i+1));
    const coming=future.map((x,i)=>row(x,i?'possible':'current',log.length+i+1));
    const end=plan.complete?'Targets met. No further rolls needed.':'Paused. No further currency is planned.';
    return `<section class="craftTimeline" aria-label="Currency timeline">
      <h2>Currency timeline</h2>
      <div class="routeTotals">${stats.map(([key,value])=>`<div><small>${key}</small><b>${amount(value)}</b></div>`).join('')}</div>
      ${a?'<p>One possible route. Each chance assumes the previous rolls shown. Record your actual result to update the next step.</p>':''}
      ${old?`<details><summary>${old} earlier steps</summary><ol>${past.slice(0,old).join('')}</ol></details>`:''}
      <ol>${past.slice(old).join('')}${coming.join('')}</ol>
      ${!future.length?`<p>${end}</p>`:''}
      ${a || well?`<small class="routeFoot">${a?'Mean cost includes attempts that stop early. ':''}${well?'The example includes one reveal and no retries. ':''}Base purchase excluded.</small>`:''}
    </section>`;
  }
  return {targets,timeline};
})();
if (typeof module!=='undefined') module.exports=CraftTimeline;
