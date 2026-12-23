// The progression view never uses the example path to identify a roll.
// A player either selects one actual row or confirms a unique before/after match.
const CraftProgress = (() => {
  'use strict';
  const same=(a=[],b=[])=>a.length===b.length && a.every(x=>b.includes(x));
  function identify(C,R,pool,spec,action,item,allowPlain=false) {
    if (item.error) return {error:item.error};
    if (item.pool!==spec.pool || item.base!==spec.base || item.level!==spec.level)
      return {error:'Copy the same '+spec.base+' at item level '+spec.level+'.'};
    if (item.lines?.length || item.warnings?.some(t=>/marked desecrated|item is fractured|no explicit affixes|altered modifier/i.test(t)))
      return {error:'Some modifiers or flags could not be verified. Use Ctrl+Alt+C, or select the result manually.'};
    if (!same(spec.augments,item.augments)) return {error:'Check the socketed augments. The copy and the planned item differ.'};
    const matches=[], unmarked=[];
    action.rows.forEach((r,i)=>{
      if (r.rarity!==item.rarity) return;
      const next=R.after(C,pool,spec,r);
      if (!same(next.mods,item.mods)) return;
      const flags=['fractures','desecrated','crafted'];
      if (flags.every(k=>same(next[k],item[k]))) matches.push(i);
      else if (allowPlain && flags.every(k=>(item[k]||[]).every(id=>next[k].includes(id)))) unmarked.push(i);
    });
    if (matches.length===1) return {i:matches[0]};
    // Ordinary Ctrl+C can omit the source of the stat. Never silently
    // infer those flags. A unique candidate can be confirmed by the user.
    if (!matches.length && unmarked.length===1) return {i:unmarked[0],verify:true};
    return {error:matches.length?'More than one outcome fits. Select the removed and added modifiers manually.':
      'This copy does not match one use of the shown currency. Check the action, flags and tiers. For multiple steps, use Paste current item.'};
  }
  // Prefix and suffix families sometimes use identical text. Keep the
  // side and family key, plus the removed affix, when grouping the rows.
  function groupRows(index,action,removed,term='') {
    const groups=new Map(), words=term.trim().toLowerCase().split(/\s+/);
    action.rows.forEach((r,i)=>{
      if (r.remove!==removed) return;
      const m=index.get(r.add);
      if (!m) return;
      const text=[m.side,m.name,m.text,'T'+m.tier,...m.tags,...m.groups].join(' ').toLowerCase();
      if (!words.every(w=>text.includes(w))) return;
      const key=m.side+'-'+m.family;
      if (!groups.has(key)) groups.set(key,{m,rows:[]});
      groups.get(key).rows.push({i,m});
    });
    const families=Array.from(groups.values());
    families.forEach(g=>g.rows.sort((a,b)=>a.m.tier-b.m.tier));
    return families.sort((a,b)=>a.m.side.localeCompare(b.m.side)||a.m.text.localeCompare(b.m.text));
  }
  function create({$,esc,htmlMod,pct,amount,C,R,art,record,paste,show,selectAction,restart,enableRescue,begin,inspect}) {
    const picture=(m)=>`<div class="itemArt">${art.item(m)}</div>`;
    const title=(pool,spec,note)=>`<div class="gearHead">${picture(pool.name)}<div>
      <small class="eyebrow">${esc(note)}</small><h2>${esc(spec.base)}</h2>
      <small>${esc(pool.name)} · Item level ${spec.level}${spec.augments.length?' · '+esc(spec.augments.join(' + ')):''}</small></div></div>`;
    const choose=(id,fn)=>{const el=$(id);if (el) el.onclick=fn;};
    function starters({pool,index,spec,log},report) {
      const main=$('basePlan');
      const headline=title(pool,spec,'Choose your starting item');
      if (report.error && !report.white) {
        main.innerHTML=`<section>${headline}<p>${esc(report.error)}</p><button id="seeCurrent">View current plan</button></section>`;
        choose('seeCurrent',()=>show('play'));
        return;
      }
      const variants=[['white','White base'],['single','Blue · one mod'],['pair','Blue · two mods']];
      const risk=log.length>0 || spec.mods.length>0;
      const route=key=> {
        const option=report[key];
        if (!option) return '';
        const isBest=report.best===key && option.p>0;
        const yes=key==='white'?'Use blank base':'I have these exact mods';
        const list=option.mods.map(id=>{
          const m=index.get(id);
          return `<div class="shopping">${htmlMod(m)}<small>${esc(m.name)} · ${m.side}</small></div>`;
        }).join('');
        return `<div class="starterChoice ${isBest?'best':''}">
          <div class="line"><h3 class="${key==='white'?'':'blueText'}">${variants.find(v=>v[0]===key)[1]}</h3>${isBest?'<span class="tag">Best odds</span>':''}</div>
          ${list||'<p>No explicit modifiers.</p>'}
          ${option.p?`<div class="baseCost"><div><strong>${pct(option.p)}</strong> ${report.reveal?'to reach the Well':'to finish'}</div>
          <small>${amount(option.mean)} mean spend per try</small></div>
          <button class="${isBest?'primary ':''}full" id="start${key}">${yes}</button>`:
            `<p class="red">${esc(option.why||'No route within your settings.')}</p>`}</div>`;
      };
      const winner=report[report.best];
      const advice=!winner?.p?'No viable starter found. Check target conflicts, protection and your spending limit.':
        report.best==='white'?'Start white. The tested blue starts give no better finish chance.':
        `Look for ${esc(spec.base)} at Magic rarity with ${winner.mods.length===1?'the highlighted modifier':'both highlighted modifiers'}. Choose white if you want to roll from scratch.`;
      main.innerHTML=`<section class="startView">${headline}
        <p class="lead">${advice}</p>
        <p>The highest target requires item level ${report.minLevel}. These estimates use level ${spec.level}. An extra affix can block a target.</p>
        <div class="startGrid">${variants.map(([key])=>route(key)).join('')}</div>
        <p>Odds start <b>after</b> you obtain the item shown. They exclude the purchase price and the chance of finding that blue base. No roll is assumed.</p>
        ${report.partial?'<p class="gold">Some starters could not be evaluated. The ranking covers the tested options only.</p>':''}
        ${report.reveal?'<p class="gold">The Well reveal has unknown odds. These figures cover preparation only.</p>':''}
        ${spec.astrid?'<p class="gold">These estimates require Astrid’s Creativity already socketed.</p>':''}
        <div class="actions wrapActions"><button id="useMine">Paste my actual item</button><button class="text" id="manualBlue">Enter a blue item</button>
        ${risk?'<button class="text" id="seeCurrent">Keep current progress</button>':''}</div>
        <small>Use your own item if its tiers, crafted modifiers or fractures differ.</small>
        <div id="baseOptions"></div></section>`;
      for (const [key] of variants) if (report[key]?.p) choose('start'+key,()=>begin(report[key].mods));
      choose('manualBlue',()=>begin([],true));
      choose('useMine',()=>paste('current'));
      choose('seeCurrent',()=>show('play'));
    }
    function next({spec,plan,pool,index,view,log}) {
      const state=R.assess(C,pool,spec,plan), a=plan.actions?.[view];
      const ready=state.kind==='well', done=state.kind==='complete', brick=state.kind==='brick';
      const active=a?.p>0 && !brick && (!plan.stop || view>0);
      const held=spec.mods.map(id=>index.get(id));
      const hits=spec.targets.filter(id=>{
        const t=index.get(id);
        return held.some(m=>C.meets(m,t) && (!t.abyss && id!==spec.well || m.abyss || spec.desecrated.includes(m.id)));
      }).length;
      const last=log.at(-1);
      const reached=hits+' / '+spec.targets.length+' targets';
      const head=`<div class="line stepHead">${title(pool,spec,{Normal:'White base',Magic:'Magic item',Rare:'Rare item'}[spec.rarity])}
        <button id="jumpGoals" class="met" aria-label="View target modifiers, ${reached}"><b>${reached} ↗</b>
          <span class="pips">${spec.targets.map((_,i)=>`<i class="${i<hits?'filled':''}"></i>`).join('')}</span></button></div>`;
      const previous=last?`<div class="lastRoll"><span>Last roll</span> ${esc(last.text)}</div>`:'';
      const status=active && !view && (state.kind==='rescue' || last?.stop)?
        `<div class="notice"><b>${state.kind==='rescue'?'Recovery available':'Recheck before spending'}</b><div>${esc(state.reason)}</div>
          ${last?.stop?'This is a new attempt. The previous estimate ended on that roll. Check resale before continuing.':''}</div>`:'';
      const footer=`<div class="line wrapActions"><button class="text" id="seeTimeline">Currency timeline ↓</button><button class="text" id="detailsLink">Odds &amp; alternatives</button>
        <button class="text" id="valueLink">Check profit</button>${!ready?'<button class="text" id="restart">Start over</button>':''}</div>`;
      let body='';
      if (active) {
        const omen=a.items.length>1, fixed=a.rows.length===1;
        const line=a.items.map((name,i)=>{
          const instruction=i<a.items.length-1?'Activate first':a.rows.some(r=>r.fracture)?'Apply mark, then reforge':omen?'Then apply once':'Apply once';
          return `<div class="useItem">${art.currency(name)}<div><small>${instruction}</small><h2>${esc(name)}</h2></div></div>`;
        }).join('');
        const added=[...new Set(a.rows.map(r=>r.add).filter(Boolean))];
        const removed=[...new Set(a.rows.map(r=>r.remove).filter(Boolean))];
        const sides=[...new Set(added.map(id=>index.get(id).side))];
        const sure=added.length===1?`The added tier is fixed · ${htmlMod(index.get(added[0]))}`:
          sides.length===1?`Only ${sides[0]}es can roll. The result is random.`:
          added.length?'A prefix or suffix can roll. Check the actual result.':'Check which modifier was removed.';
        const effect=removed.length?`<div class="notice">${esc(a.note)}${a.immediate?' Chance of losing a target now · '+pct(a.immediate):''}</div>`:'';
        const safer=a.brick>0?plan.actions.findIndex(x=>x.p>0 && !x.brick && x.risk<=a.risk):-1;
        const warning=a.brick>0?`<p class="red">${pct(a.brick)} chance of permanently blocking this target with a fracture.</p>`+
          (safer<0?'':`<button class="text" id="noBrick">Compare ${esc(plan.actions[safer].name)} without a permanent block</button>`):
          a.rows.some(r=>r.fracture)?'<p class="gold">The new modifier fractures permanently.</p>':'';
        const aim=spec.targets.map(id=>index.get(id)).filter(t=>added.some(id=>C.meets(index.get(id),t)) && t.id!==plan.reveal);
        const wanted=!fixed && aim.length?`<details class="aim"><summary>What counts as a hit? · ${pct(a.hit)} this step</summary>${aim.map(t=>`<p>${htmlMod(t)} or better</p>`).join('')}</details>`:'';
        body=`<div class="line stepBar"><span class="eyebrow">Step ${log.length+1} · ${view?'Alternative':state.kind==='rescue'?'Rescue':'Next action'}</span><strong>${amount(a.fee)}</strong></div>
          ${view?'<button class="text" id="bestRoute">Back to recommended action</button>':''}
          <div class="useList">${line}</div><p>${sure}</p>${effect}${warning}
          ${!plan.profit && spec.win!=null && spec.now==null?'<p class="gold">Odds only. Update Sell now under Profit to check whether this step pays.</p>':''}
          ${plan.profit?`<p class="mint">${amount(a.edge)} expected net gain over selling now.</p>`:''}
          ${!fixed?`<div class="summary riskSummary">${a.dead>0?`<span class="gold">${pct(a.dead)} chance this attempt ends here</span>`:''}<span>${pct(a.p)} to ${plan.reveal?'reach the Well':'finish the route'}</span></div>`:''}
          ${wanted}
          <div class="rollForm"><div class="line wrapActions pasteLane">
            <div><h3>${fixed?'Confirm the result':'What rolled?'}</h3><span>Copy in game <kbd>Ctrl+C</kbd> <span class="mint">→</span> Paste here <kbd>Ctrl+V</kbd></span><small>Exact matches record the displayed currency. You can undo.</small></div>
            <button id="pasteRoll">Paste rolled item</button></div>
            <div id="rollInput"></div><div id="rollCheck" aria-live="polite"></div>
            <button id="recordNext" class="primary full" disabled>${fixed?'I applied it · Record step':'Record &amp; recalculate'}</button></div>`;
      } else if (ready) {
        body=`<div class="stepBar"><span class="eyebrow">Step ${log.length+1} · Well of Souls</span></div><p>${esc(state.reason)}</p>`;
      } else {
        body=`<div class="stepBar"><span class="eyebrow ${brick?'red':''}">${done?'Finished':brick?'Brick · stop spending':'Pause here'}</span>
          <h2 class="decision">${esc(state.title)}</h2><p>${esc(state.reason)}</p></div>
          <div class="actions wrapActions">${!brick && !done && plan.obstacle && !spec.repair?'<button class="primary" id="tryRescue">Check one rescue</button>':''}
          ${brick || done?'<button class="primary" id="newBase">Choose another base</button>':''}
          <button id="updateState">Paste current item</button></div>`;
      }
      $('step').innerHTML=`<section class="playCard ${brick?'stop':''}">${head}${previous}${status}${body}${ready?'':footer}</section>`;
      choose('jumpGoals',()=>$('trackerArea').scrollIntoView({block:'nearest',behavior:'smooth'}));
      choose('restart',restart);choose('newBase',restart);
      choose('tryRescue',enableRescue);choose('detailsLink',()=>show('math'));choose('valueLink',()=>show('sale'));
      choose('updateState',()=>paste('current'));choose('bestRoute',()=>selectAction(0));
      if (active) {
        choose('noBrick',()=>selectAction(plan.actions.findIndex(x=>x.p>0 && !x.brick && x.risk<=a.risk)));
        choose('pasteRoll',()=>inspect(a));
        picker(a,index);
      }
    }

    function picker(a,index) {
      const rows=a.rows;
      const losses=[...new Set(rows.map(r=>r.remove).filter(Boolean))];
      let removed=losses.length===1?losses[0]:undefined, selection=null;
      const plain=m=>(m.weight?'T'+m.tier+' · ':'')+m.text.replace('\n',' · ')+' · '+m.name;
      const options=(arr,text)=>'<option value="">'+text+'</option>'+arr.join('');
      const submit=$('recordNext');
      submit.onclick=()=>{if (selection!=null) record(selection);};
      function preview(i) {
        selection=i;
        submit.disabled=i==null;
        if (rows.length===1) return;
        if (i==null) {$('rollCheck').innerHTML='';return;}
        const r=rows[i], label=r.permanent?'Brick for this target. The new fracture permanently blocks the craft.':
          r.status==='Stop'?'This attempt ends. We’ll check the actual item for a recovery.':
          r.status==='Finish'?'All targets met.':r.status==='Ready'?'Ready for the Well.':
          r.status==='Hit'?'Target hit. Recalculate with this modifier.':'Keep this roll and check the next step.';
        $('rollCheck').innerHTML=`<div class="selection">${r.remove?`<small class="red">Lost ${esc(plain(index.get(r.remove)))}</small>`:''}
          ${r.add?`<div>${htmlMod(index.get(r.add))}${r.fracture?' · fractured':''}</div>`:''}
          <div class="${r.status==='Stop'?'gold':'mint'}">${label}</div></div>`;
      }
      $('rollInput').innerHTML=(losses.length>1?`<label class="field">Which modifier disappeared?<select id="lostMod">${options(losses.map(id=>
        `<option value="${esc(id)}">${esc(plain(index.get(id)))}</option>`),'Select the lost modifier…')}</select></label>`:'')+'<div id="addedMod"></div>';
      if (losses.length>1) $('lostMod').onchange=()=>{removed=$('lostMod').value||undefined;additions();};
      function additions() {
        preview(null);$('addedMod').innerHTML='';
        if (losses.length && !removed) return;
        const choices=rows.map((r,i)=>r.remove===removed?i:null).filter(i=>i!=null);
        if (choices.length===1) return preview(choices[0]);
        if (choices.length===0) return;
        $('addedMod').innerHTML='<div class="fields pickRoll"><label class="field">Or type the modifier<select id="rolledFamily"></select></label><label class="field">Tier and range<select id="rolledTier" disabled></select></label></div>';
        {
          const groups=groupRows(index,a,removed);
          const family=$('rolledFamily'),tier=$('rolledTier');
          family.innerHTML=options(groups.map(({m,rows},i)=>{
            const aliases=[m.side,...m.tags,...m.groups,...rows.flatMap(({m:t})=>[t.name,t.text,'T'+t.tier])];
            return `<option value="${i}" data-search="${esc(aliases.join(' '))}">${m.side==='prefix'?'P':'S'} · ${esc(m.text.replace(/\([\d.]+-[\d.]+\)|\d+(\.\d+)?/g,'#').replace('\n',' · '))}</option>`;
          }),'Search stat, affix or tag…');
          function tiers() {
            preview(null);
            const group=family.value===''?null:groups[+family.value];
            tier.disabled=!group;
            tier.innerHTML=options(group?group.rows.map(({m,i})=>`<option value="${i}">${esc(plain(m))}</option>`):[],'Select tier…');
            if (group?.rows.length===1) {
              tier.value=String(group.rows[0].i);
              preview(group.rows[0].i);
            }
          }
          family.value='';family.onchange=tiers;tiers();
          tier.onchange=()=>preview(tier.value===''?null:+tier.value);
        }
      }
      additions();
    }
    return {starters,next};
  }
  return {create,identify,groupRows};
})();
if (typeof module!=='undefined') module.exports = CraftProgress;
