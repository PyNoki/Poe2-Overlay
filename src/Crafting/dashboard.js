(() => {

  'use strict';
  const $ = id => document.getElementById(id);
  const esc = s => String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const options = (values,first) => (first?`<option value="">${esc(first)}</option>`:'') +
    values.map(x=>`<option>${esc(x)}</option>`).join('');
  const data = JSON.parse($('catalog').textContent), market = JSON.parse($('snapshot').textContent);
  const poolOf = name => data.pools.find(p=>p.name===name);
  const table = (headers,rows) => `<div class="scroll"><table><thead><tr>${headers.map(h=>`<th>${h}</th>`).join('')}</tr></thead><tbody>${rows}</tbody></table></div>`;
  const htmlMod = m => `<span class="tier ${m.side}">${m.abyss?'Abyss':m.weight?'T'+m.tier:m.alloy?'Alloy':'Ess.'}</span> ${esc(m.text).replace('\n',' · ')}`;
  const positive=x=>Number.isFinite(x) && x>0;
  const freshQuote=q=>positive(q?.price) && Date.parse(q.until)>Date.now() && Date.parse(q.at)<Date.now()+60000;
  const divineRate=()=>{
    const q=market.quotes?.['Divine Orb'];
    return overrides['Divine Orb'] ?? (freshQuote(q)?q.price:null);
  };
  const unitRate=()=>preferDiv ? divineRate() : null;
  // Avoid rejecting a 29 ex action at a 0.29 div cap and 100 ex/div.
  const toEx=(value,rate)=>Number((value*rate).toPrecision(15));
  function amount(ex,rate=unitRate()) {
    const value=ex/(rate??1);
    if (!Number.isFinite(ex) || !Number.isFinite(value)) return 'Unpriced';
    const format=Math.abs(value)<1 ? {maximumSignificantDigits:4} : {maximumFractionDigits:2};
    return value.toLocaleString('en-US',format)+(rate?' div':' ex');
  }
  const pct = x => x>0 && x<0.000001?'<0.0001%':(x>0.99995 && x<1-1e-12?'>99.99%':(100*x).toFixed(x>0 && x<0.001?4:2)+'%');
  const currencyKey = 'poe2.crafting.'+data.version+'.'+market.league;
  const progressKey=currencyKey+'.inProgress';
  let activeCraft=false, editing=false, resumeAction=null, pendingRoll=null, busyPlan=false;
  const usefulQuotes = () => Object.entries(market.quotes||{}).filter(([n,q]) => n!=='Exalted Orb' && freshQuote(q));
  const quoteMap = () => Object.fromEntries(usefulQuotes().map(([n,q])=>[n,q.price]));
  let overrides = {}, saved = [], log = [], pool, index, plan, view=0, spec, draft, worker, debounce;
  let storageOK = true;
  try { saved = JSON.parse(localStorage.getItem(currencyKey)||'[]'); } catch { storageOK=false; }
  function saveBook() {
    try { localStorage.setItem(currencyKey,JSON.stringify(saved)); } catch { storageOK=false; }
    $('count').textContent=saved.length;
  }
  let refreshModal;
  function modal(title,markup,onExpiry=null) {
    refreshModal=onExpiry;
    $('title').textContent=title;
    $('body').innerHTML=markup;
    if (!$('modal').open) $('modal').showModal();
    $('modal').scrollTop=0;
  }
  function close() { $('modal').close(); }
  $('close').onclick=close;
  $('guide').onclick=()=>modal('Crafting guide',CraftGuide.html());
  const examples = [
    ['Sword · last physical prefix','One Hand Swords','Imperial Sword','Rare',['617','502','1051','943','7'],['617','502','624','1051','943']],
    ['Sword · rescue a low hybrid','One Hand Swords','Imperial Sword','Rare',['617','502','1051','943','7','618'],['617','502','624','1051','943']],
    ['Sword · early Perfect Essence of Battle','One Hand Swords','Imperial Sword','Rare',['617','502','7'],['617','502','1051','15057']],
    ['Bow · physical damage & speed','Bows','Warmonger Bow','Magic',['617'],['617','500','1047']],
    ['Dagger · keep fire & shade','Daggers','Spectral Kris','Magic',['520','1553'],['520','1553','1050']],
    ['Boots · block life & mana','Boots (INT)','Sekhema Sandals','Rare',['86','98','43','51','59'],['449','43','51','59']],
    ['Gloves · melee skill levels','Gloves (STR)','Titan Mitts','Magic',['466'],['466','937','1043']],
    ['Robe · temporary Life blocker','Body Armours (INT)','Altar Robe','Rare',['252','43','51','59'],['252','43','51','59','204']],
    ['Sword · two suffixes','One Hand Swords','Imperial Sword','Rare',['617','502','7'],['617','502','7','1051','943']],
    ['Sword · keep a blocker until the Well','One Hand Swords','Imperial Sword','Rare',['617','502','1051','7','16'],['617','502','1051','7','624','943'],{well:'943',desecrated:['16']}],
    ['Gloves · +2 Projectile Skills · premium','Gloves (STR/DEX)','Blacksteel Gauntlets','Magic',
      ['17747','17727'],['17747','17727','465','474','1183','42'],{augments:["Kolr's Hunt"],well:'474',echoes:true}],
    ['Gloves · +2 Projectile Skills · budget starter','Gloves (STR/DEX)','Blacksteel Gauntlets','Magic',
      ['17727','43'],['17727','464','473','17747'],{augments:["Kolr's Hunt"]}],
    ['Gloves · +2 Projectile Skills · budget cycle','Gloves (STR/DEX)','Blacksteel Gauntlets','Rare',
      ['17727','465','474','43','17','1035'],['17727','464','473','17747'],
      {augments:["Kolr's Hunt"],fractures:['17727','43','17'],cycle:true}],
    ['Amulet · +3 Projectile Skills · Magic starter','Amulets','Lapis Amulet','Magic',
      ['951'],['951','13','62','1210'],{spirit45:true}],
    ['Amulet · +3 Projectile Skills · block with Mana','Amulets','Gold Amulet','Rare',
      ['951','22','40','86','150','106'],['951','22','40','1210'],{spirit45:true}],
    ['Amulet · +3 Projectile Skills · 45+ Spirit cycle','Amulets','Gold Amulet','Rare',
      ['951','22','40','86','157','106'],['951','22','40','1210'],{fractures:['86','157'],spirit45:true,cycle:true}],
    ['Sword · block two suffixes for attack speed','One Hand Swords','Imperial Sword','Rare',
      ['617','502','624','7','16','1047'],['617','502','624','1051']]
  ];
  const fields=['now','win','miss','limit'];
  // Saved crafts, roll history and the solver always use ex. Retain exact
  // values when other fields change or the display rate expires.
  let preferDiv=true, inputRate=null;
  const shown={};
  function moneyFields() {
    inputRate=unitRate();
    const unit=inputRate?'div':'ex';
    $('moneyUnit').disabled=!divineRate();
    $('moneyUnit').value=unit;
    for (const id of fields) {
      $(id+'Unit').textContent=unit;
      $(id).value=spec[id]==null?'':Number((spec[id]/(inputRate??1)).toPrecision(12));
      shown[id]=String($(id).value);
    }
  }
  function setValue(id,ex) {
    spec[id]=ex;
    moneyFields();
    edited();
  }
  function reprice() {
    if (view && activeCraft) resumeAction=plan?.actions?.[view]?.name;
    moneyFields();
    renderItem();
    calculate();
    if ($('modal').open) refreshModal?.();
  }
  $('moneyUnit').onchange=()=>{preferDiv=$('moneyUnit').value==='div';reprice();};
  const controls=['rare','homogeneous','repair','astrid','protect'];
  const flags=['fractures','crafted','desecrated','protected'];
  const blank = name => ({pool:name,base:'',level:82,rarity:'Normal',mods:[],targets:[],augments:[],fractures:[],crafted:[],protect:true,repair:true,rare:true});
  $('examples').innerHTML=options(examples.map(e=>e[0]),'Choose an example…');
  $('pool').innerHTML=options(data.pools.map(p=>p.name).sort());
  $('version').textContent=`${data.pools.length} pools · ${data.pools.reduce((sum,p)=>sum+p.bases.length,0)} bases · CoE ${data.version} · ${data.date}`;
  let activeCount=0;
  function quoteStatus() {
    const fresh=usefulQuotes(), divine=divineRate();
    activeCount=fresh.length;
    const rate=divine?'1 div ≈ '+amount(divine,null)+(overrides['Divine Orb']?' (manual)':''):'Divine rate unavailable';
    $('rateInfo').textContent=divine ? rate+' · Values are stored in ex and converted for display.' :
      'Using ex. Set the Divine Orb rate in Currency prices to use div.';
    $('market').textContent = [market.league || 'Offline',
      fresh.length ? `${fresh.length} fresh quotes` : 'Manual prices · reopen from overlay to refresh',
      rate,Object.keys(overrides).length ? 'Manual overrides active':''].filter(Boolean).join('   ·   ');
  }
  function setPool() {
    pool=Crafter.withAugments(poolOf(spec.pool),spec.augments);
    index=new Map(Crafter.allMods(pool).map(m=>[m.id,m]));
  }
  function load(item,example='',review=null,pane=null) {
    editing=false;
    $('saveState').textContent='';
    resumeBanner();
    spec=structuredClone(item);
    spec.augments??=[];
    spec.rolls??={};
    spec.desecrated??=[];
    spec.protected??=[];
    spec.protect??=true;
    if (spec.suggested) {
      // Older saved copies may contain an unconfirmed example starter.
      spec.mods=[];spec.rolls={};spec.suggested=false;
      for (const key of flags) spec[key]=[];
    }
    screen=pane || (spec.rarity==='Normal' && !log.length?'start':'play');
    setPool();
    draft=review;
    $('pool').value=spec.pool;
    $('base').innerHTML=options(pool.bases,'Choose a base…');
    for (const id of ['base','level','rarity']) $(id).value=spec[id]??'';
    moneyFields();
    for (const id of controls) $(id).checked=!!spec[id];
    $('examples').value=example;
    $('filter').value=''; $('status').value='';
    tab('outcomes');
    renderItem();
    calculate();
  }
  function example(e) {
    const [title,name,base,rarity,mods,targets,options]=e;
    activeCraft=false;log=[];
    load({...blank(name),base,rarity,mods,targets,...options},title);
  }
  function edited() {
    $('examples').value='';
    for (const id of ['base','rarity']) spec[id]=$(id).value;
    spec.level=$('level').value===''?null:Number($('level').value);
    const changedRate=inputRate!==unitRate();
    let skipped=false;
    for (const id of fields) {
      const text=String($(id).value);
      if (text===shown[id]) continue;
      if (!text) spec[id]=null;
      else if (changedRate) skipped=true;
      else spec[id]=inputRate?toEx(Number(text),inputRate):Number(text);
      shown[id]=text;
    }
    if (changedRate) moneyFields();
    for (const id of controls) spec[id]=$(id).checked;
    renderItem();
    calculate(180);
    if (skipped) $('rateInfo').textContent='The exchange rate changed before your edit. Previous values are shown. Check the units and enter the amount again.';
  }
  function resetValue() {
    fields.slice(0,3).forEach(id=>{$(id).value='';});
    log=[];
  }
  $('examples').onchange=()=>{if ($('examples').value) example(examples[$('examples').selectedIndex-1]);};
  $('clear').onclick=()=>{activeCraft=false;log=[];load({...blank(pool.name),base:spec.base,level:spec.level||82});};
  $('pool').onchange=()=>{
    activeCraft=false;log=[];
    load({...blank($('pool').value),rarity:spec.rarity==='Magic'?'Magic':'Normal',level:spec.level||82});
  };
  for (const id of ['base','level']) $(id).onchange=()=>{resetValue();edited();};
  $('rarity').onchange=()=>{
    // Shopping suggestions never become held modifiers without confirmation.
    screen=$('rarity').value==='Magic'?'play':'start';
    activeCraft=false;editing=true;
    spec.mods=[];spec.rolls={};spec.suggested=false;
    for (const key of flags) spec[key]=[];
    spec.usedPerfect=false;
    spec.cycle=false;
    if (draft?.starter) draft=null;
    resetValue();edited();
  };
  for (const id of fields) $(id).oninput=edited;
  for (const id of controls) $(id).onchange=edited;
  $('refresh').onclick=edited;
  $('addMod').onclick=()=>choose('mods');
  $('addTarget').onclick=()=>choose('targets');
  const priceBand=()=>spec.level<75?'<75':spec.level<80?'75-79':spec.level>=83?'83+':String(spec.level);
  function showBand() {
    const band=priceBand();
    const b = market.bases?.[spec.base]?.[band];
    $('band').innerHTML = b && spec.rarity==='Normal' && !spec.augments.length && !spec.astrid && Date.now() - Date.parse(b.Day) < 3*86400000 ?
      `<p>POE2WAY · Normal iLvl ${esc(band)} · ${b.Listings} listings, ${esc(b.From)} to ${esc(b.Day)}.</p>
      <button class="text" id="median">Use ${amount(b.Exalted)} listing median</button>`:'';
    if ($('median')) $('median').onclick=()=>setValue('now',b.Exalted);
    const matched=fields.slice(0,3).filter(k=>spec[k]!=null).length;
    $('valuation').textContent = Crafter.wellTarget(spec,index)?'Only the preparation can be ranked. Enter sale values on the ready base to see the break-even reveal chance.':
      matched===3?'Comparing net profit with selling now. Only priced routes qualify.':
      matched ? `Enter ${3-matched} more value${matched===2?'':'s'} for a profit estimate.` :
      'Use a conservative exit price for every failed branch. Check comparable rare listings yourself.';
  }
  function renderRunes() {
    const runes=pool.augments||[];
    if (!runes.length) { $('augments').innerHTML=''; return; }
    const sets=[[],...runes.map(r=>[r])];
    // Only a copy that explicitly lists both effects can supply a dual setup.
    if (runes.length===2 && spec.augments.length===2) sets.push(runes);
    const active=sets.findIndex(set=>set.length===spec.augments.length && set.every(r=>spec.augments.includes(r.name)));
    $('augments').innerHTML=`<label class="field">Socketed augment<select id="rune">${
      sets.map((set,i)=>`<option value="${i}">${i===0?'None · base modifiers only':set.length===1?
        esc(set[0].name+' · '+set[0].kind):'Both glove runes · requires two sockets'}</option>`).join('')}</select></label>
      ${active>0?`<small class="gold">${esc(sets[active].map(r=>r.kind).join(' + '))} rolls enabled. These augments bind permanently.</small>`:''}`;
    $('rune').value=active;
    $('rune').onchange=()=>{
      const next=sets[+$('rune').value].map(r=>r.name);
      const legal=new Set(Crafter.allMods(Crafter.withAugments(poolOf(spec.pool),next)).map(m=>m.id));
      const removed=[...new Set([...spec.mods,...spec.targets])].filter(id=>!legal.has(id));
      const apply=()=>{
        spec.augments=next;
        for (const id of removed) clearFlags(id);
        for (const key of ['mods','targets']) spec[key]=spec[key].filter(id=>legal.has(id));
        setPool();resetValue();edited();
      };
      if (!removed.length) return apply();
      $('rune').value=active;
      modal('Change the planned sockets?',`<p>Changing this setup removes the following selections from the plan. Use a different base if a bound rune is already socketed.</p>
        ${removed.map(id=>`<p>${htmlMod(index.get(id))}</p>`).join('')}
        <button class="full" id="dropRune">Remove these modifiers and change setup</button>`);
      $('dropRune').onclick=()=>{close();apply();};
    };
  }
  function tierChoices(m) {
    return [...index.values()].filter(x=>x.family===m.family && x.side===m.side && !!x.weight===!!m.weight &&
      (x.weight || x.id===m.id) && x.level<=spec.level).sort((a,b)=>a.tier-b.tier);
  }
  function tierMenu(m,kind,pick=null) {
    if (m.alloy) return `<span class="tier ${m.side}">Alloy</span>`;
    if (m.abyss) return `<span class="tier abyss" title="Well of Souls">Abyss</span>`;
    if (!m.weight) return `<span class="tier ${m.side}" title="Perfect essence">Ess.</span>`;
    const label=kind==='mods'?'Current':'Target';
    const action=pick==null?'data-tier="'+m.id+'"':'data-pick-tier="'+pick+'"';
    return `<span class="tierSwitch tier ${m.side}"><span aria-hidden="true">${m.level>spec.level?'—':'T'+m.tier}</span>
      <select ${action} aria-label="${label} tier for ${esc(m.name)}">
      ${m.level>spec.level?'<option disabled selected>—</option>':''}
      ${tierChoices(m).map(x=>`<option value="${x.id}" ${x.id===m.id?'selected':''}>T${x.tier} · ${esc(x.text.replace('\n',' · '))} · iLvl ${x.level}</option>`).join('')}
      </select></span>`;
  }
  function sourceNote(m,current) {
    if (m.abyss) return `<small class="abyssText">Well of Souls only · ${esc(m.lord)}</small>`;
    if (current) return spec.desecrated.includes(m.id)?'<small class="abyssText">Desecrated</small>':'';
    const notes=[];
    const source=spec.origin;
    if (source?.desecrated?.includes(m.id)) {
      const roll=source.rolls?.[m.id];
      notes.push('Desecrated on copy'+(roll==null?'':' · '+m.text.replace(/\([\d.]+-[\d.]+\)/,String(roll))));
      const low=Number(m.text.match(/\(([\d.]+)-/)?.[1]);
      if (roll>low) notes.push('This tier starts at '+low+'. Check the value before accepting a reveal.');
    }
    if (source?.fractures?.includes(m.id)) notes.push('Fractured on copy');
    if (Crafter.essenceOnly(m) || source?.crafted?.includes(m.id)) {
      const methods=[...pool.essences.filter(x=>x.id===m.id),...Crafter.resets(pool).filter(x=>x.mod.id===m.id)];
      notes.push(methods.length?methods.map(x=>x.name).join(' / '):'Crafted on the copy · natural tier available');
    }
    return notes.map(n=>`<small class="abyssText">${esc(n)}</small>`).join('');
  }
  function spiritInput(id,roll) {
    return `<label class="field">Actual Spirit<select id="${id}"><option value="">Select the roll…</option>
      ${[43,44,45,46].map(n=>`<option value="${n}" ${n===roll?'selected':''}>+${n}</option>`).join('')}</select></label>`;
  }
  function renderSource(goals) {
    const exclusive=goals.find(m=>m.abyss);
    const copied=goals.find(m=>spec.origin?.desecrated?.some(id=>index.get(id)?.family===m.family));
    const candidates=goals.filter(m=>m.weight && Crafter.wellMods(pool).some(n=>n.id===m.id));
    const area=$('sourceChoice');
    if (exclusive) {
      area.innerHTML=`<div class="copyNote"><strong>Well of Souls required</strong>
        <div>Reserve a ${exclusive.side} for ${esc(exclusive.name)}. Ordinary currency cannot add this modifier.</div></div>`;
      return;
    }
    if (!candidates.length) {area.innerHTML='';return;}
    const list=`<label class="field">Well of Souls finish<select id="well">
      <option value="">No reserved slot · match the stats</option>
      ${candidates.map(m=>`<option value="${m.id}">T${m.tier} · ${esc(m.text.replace('\n',' · '))}</option>`).join('')}
      </select></label>`;
    const note=spec.well && !Crafter.wellTarget(spec,index)?'Your current item already has the requested desecration. Keep that roll.':
      spec.well?`Reserve one ${index.get(spec.well).side} and reveal this modifier last.`:
      copied?`Use the regular crafting route for the stat, or select ${esc(copied.name)} here to reproduce the desecration.`:
        'Choose a natural modifier to seek at the Well instead of rolling it with orbs.';
    area.innerHTML=copied || spec.well?list+`<p>${note}</p>`:`<details><summary>Optional desecration</summary>${list}<p>${note}</p></details>`;
    if (spec.pool==='Amulets' && spec.targets.includes('1210')) {
      area.innerHTML+=`<label><input type="checkbox" id="spirit45" ${spec.spirit45?'checked':''}> 45+ Spirit</label>
        <small>Seek Spirit at the Well unless already met. T2 includes 43 and 44.</small>`;
      $('spirit45').onchange=()=>{
        spec.spirit45=$('spirit45').checked;
        if (spec.spirit45 && spec.well!=='1210') spec.well=null;
        edited();
      };
    }
    $('well').value=spec.well||'';
    $('well').onchange=()=>{
      spec.well=$('well').value||null;
      if (spec.well && spec.well!=='1210') spec.spirit45=false;
      if (spec.suggested && spec.mods.includes(spec.well)) {
        clearFlags(spec.well);spec.mods=[];spec.suggested=false;
      }
      edited();
    };
  }
  function renderItem() {
    if (!spec.targets.includes(spec.well)) spec.well=null;
    if (!spec.targets.includes('1210') || spec.targets.some(id=>index.get(id)?.abyss)) spec.spirit45=false;
    const occupied=spec.mods.map(k=>index.get(k)), goals=spec.targets.map(k=>index.get(k));
    const slots=Crafter.caps(pool,spec.base,spec.rarity), max=Crafter.caps(pool,spec.base,'Rare');
    const blue=spec.rarity==='Magic', white=spec.rarity==='Normal';
    const count=(mods,caps)=>['prefix','suffix'].map((s,i)=>`${mods.filter(m=>m.side===s).length}/${caps[i]} ${i?'S':'P'}`).join('   ·   ');
    $('slots').textContent=count(occupied,slots);
    $('targetSlots').textContent=count(goals,max);
    $('source').textContent=spec.copied?'Copied target':$('examples').value?'Worked example':'Custom craft';
    $('intro').textContent=spec.copied?'These are the tiers to reproduce. Choose the base you’ll start with.':
      'Paste a finished item with Ctrl+V or choose a base and add your own target modifiers.';
    $('starter').hidden=white;
    $('pasteCurrent').disabled=!spec.base || !spec.targets.length;
    $('inProgress').hidden=spec.rarity!=='Rare';
    $('starterTitle').textContent=blue?'Blue starter':'Current modifiers';
    $('starterHelp').innerHTML=blue && !log.length?'<p>Only enter modifiers already on your blue item. Include unwanted rolls too.</p>':'';
    $('pasteBlue').hidden=!blue;
    $('addMod').textContent=blue?'+ Add starter modifier':'+ Add current modifier';
    $('addMod').hidden=white || occupied.length>=slots[0]+slots[1];
    $('addMod').disabled=$('addTarget').disabled=!spec.base;
    $('addTarget').hidden=goals.length>=max[0]+max[1];
    renderRunes();
    for (const kind of ['mods','targets']) {
      const current=kind==='mods';
      $(kind).innerHTML=spec[kind].map(id=>{
        const m=index.get(id), isWell=m.abyss || (current?spec.desecrated.includes(id):id===spec.well);
        const met=!current&&occupied.some(x=>Crafter.matches(spec,x,m));
        const required=spec.targets.includes(id);
        const covered=spec.targets.some(t=>Crafter.sameGroup(m,index.get(t)));
        const labels={fractures:'Fractured',crafted:'Crafted',desecrated:'Desecrated',protected:'Protect'};
        const toggles=current && flags.filter(k=>k==='protected' || (k==='desecrated' ?
          !blue && !white && m.weight && !spec.fractures.includes(id) && !spec.crafted.includes(id) &&
          Crafter.wellMods(pool).some(n=>n.id===id) : !isWell)).map(k=>
          `<label><input type="checkbox" data-flag="${k}" data-id="${id}" ${spec[k].includes(id)||(!m.weight&&k==='crafted')?'checked':''} ${!m.weight&&k==='crafted'?'disabled':''}> ${labels[k]}</label>`).join('');
        return `<div class="mod">
          ${tierMenu(m,kind)}
          <div><button class="text" data-edit="${id}">${esc(m.text).replace('\n',' · ')}</button>
            <small>${met?'<span class="mint">✓ Met · </span>':''}${m.side} · ${esc(m.name)} · <span class="${m.level>spec.level?'red':''}">lvl ${m.level}</span></small>
            ${sourceNote(m,current)}
            ${current && Crafter.spiritCutoff(spec,m)?spiritInput('heldSpirit',spec.rolls[id]):''}
            ${current?`<div class="flags">${toggles}
              ${m.alloy?'Reset craft':`<label title="Include this tier as a target"><input type="checkbox" data-keep="${id}" ${required?'checked':''} ${covered&&!required?'disabled':''}> Keep tier</label>`}</div>`:''}</div>
          <button class="delete" aria-label="Remove ${esc(m.name)}" data-delete="${id}">×</button>
        </div>`;
      }).join('') || `<p>${current?'No starter modifiers entered.':spec.base?'Add the modifiers you want on the finished item.':'Choose a base to see its modifiers.'}</p>`;
      $(kind).onchange=e=>{
        const old=e.target.dataset.tier, next=e.target.value;
        if (!old || !tierChoices(index.get(old)).some(m=>m.id===next)) return;
        spec[kind][spec[kind].indexOf(old)]=next;
        if (!current && spec.well===old) spec.well=next;
        if (current) {
          delete spec.rolls[old];
          spec.suggested=false;
          for (const key of flags) spec[key]=spec[key].map(id=>id===old?next:id);
          resetValue();
        } else $('win').value='';
        edited();
      };
      $(kind).onclick=e=>{
        const {edit,flag,id,keep,delete:del}=e.target.dataset;
        if (keep) {
          spec.targets=e.target.checked?[...spec.targets,keep]:spec.targets.filter(x=>x!==keep);
          $('win').value='';
          edited();
        }
        if (edit) choose(kind,edit);
        if (del) {
          spec[kind]=spec[kind].filter(x=>x!==del);
          if (current) {clearFlags(del);spec.suggested=false;resetValue();}
          else $('win').value='';
          edited();
        }
        if (flag) {
          spec[flag]=e.target.checked?[...spec[flag],id]:spec[flag].filter(x=>x!==id);
          edited();
        }
      };
    }
    if ($('heldSpirit')) $('heldSpirit').onchange=()=>{
      spec.rolls['1210']=Number($('heldSpirit').value);
      resetValue();edited();
    };
    renderSource(goals);
    $('review').innerHTML=draft?`<div class="${draft.lines.length?'notice':'copyNote'}"><strong>${draft.lines.length?'Not included in your target':draft.starter?'About this starter':'About your copy'}</strong>
      ${[...draft.warnings,...(draft.issues||[])].map(t=>`<div>${esc(t)}</div>`).join('')}
      ${draft.lines.map(t=>`<div class="raw">${esc(t)}</div>`).join('')}
      ${draft.lines.length?'<button id="correct" class="text">Paste corrected target</button><button id="accept" class="full">Plan only the listed targets</button>':''}</div>`:'';
    if (draft?.lines.length) {
      $('correct').onclick=()=>pasteDialog();
      $('accept').onclick=()=>{draft=null;edited();};
    }
    showBand();
    $('history').innerHTML=log.length?`<div class="line"><details><summary>${log.length} recorded step${log.length===1?'':'s'} · ${log.some(x=>x.fee==null)?'cost incomplete':amount(log.reduce((n,l)=>n+l.fee,0))} spent</summary>
      ${log.map((l,i)=>`<p>${i+1}. ${esc(l.name)} · ${amount(l.fee)} → ${esc(l.text)}</p>`).join('')}</details>
      <button class="tiny" id="undo">Undo last roll</button></div>`:'';
    if ($('undo')) $('undo').onclick=()=>load(log.pop().before,'',null,'play');
  }
  function clearFlags(id) {
    delete spec.rolls[id];
    for (const key of flags) spec[key]=spec[key].filter(x=>x!==id);
  }
  function choose(kind,old) {
    const current=kind==='mods', held=spec[kind].filter(k=>k!==old).map(k=>index.get(k));
    const room=Crafter.caps(pool,spec.base,current?spec.rarity:'Rare');
    const method=m=>m.abyss?'abyss':m.weight?'roll':m.alloy?'alloy':'ess';
    const groups=new Map();
    for (const m of index.values()) {
      if (!current && m.alloy) continue;
      if (m.level>spec.level || (!m.weight && current && spec.rarity!=='Rare')) continue;
      if (m.abyss && held.some(x=>x.abyss || (current?spec.desecrated.includes(x.id):x.id===spec.well))) continue;
      if (!current && Crafter.essenceOnly(m) && held.some(Crafter.essenceOnly)) continue;
      if (held.filter(x=>x.side===m.side).length>=room[+(m.side==='suffix')]) continue;
      if (held.some(x=>Crafter.prevents(x,m)&&Crafter.prevents(m,x))) continue;
      const key=m.weight?m.family:'ess'+m.id;
      if (!groups.has(key)) groups.set(key,[]);
      groups.get(key).push(m);
    }
    const families=[...groups.values()].map(tiers=>tiers.sort((a,b)=>a.tier-b.tier));
    const special=families.some(tiers=>!tiers[0].weight);
    const kinds=[['roll','Natural rolls'],['ess','Perfect essence only'],['alloy','Alloy reset'],['abyss','Well of Souls only']]
      .filter(([k])=>families.some(tiers=>method(tiers[0])===k));
    modal(current?'Starter modifier':'Target modifier',`<p>${esc(spec.base)} · iLvl ${spec.level} · ${esc(spec.augments.join(' + ')||'Base pool only')}. Select a tier or choose the best available.</p>
      <div class="line filters"><input id="find" type="search" placeholder="Search stats, names or tags…" aria-label="Modifier search"><select id="side"><option value="">Both sides</option><option>prefix</option><option>suffix</option></select></div>
      ${special?`<label class="field">Modifier source<select id="modSource">${kinds.map(([k,n])=>`<option value="${k}">${n}</option>`).join('')}</select></label>`:''}
      <div id="choices" class="choices"></div>`);
    if (special) $('modSource').value=old && kinds.some(([k])=>k===method(index.get(old)))?method(index.get(old)):kinds[0][0];
    const picks=new Map();
    function list() {
      picks.clear();
      const words=$('find').value.trim().toLowerCase().split(/\s+/);
      $('choices').innerHTML=families.map((tiers,i)=>{
        const first=tiers[0], essence=Crafter.resets(pool).find(e=>e.mod.id===first.id);
        if (special && $('modSource').value!==method(first)) return '';
        if ($('side').value && $('side').value!==first.side) return '';
        const source=first.lord || pool.augments?.find(a=>a.mods.some(x=>x.id===first.id))?.kind;
        const match=tiers.find(m=>{
          const search=[m.text,m.name,...m.tags,...m.groups,'T'+m.tier,m.side,source,essence?.name].join(' ').toLowerCase();
          return words.every(w=>search.includes(w));
        });
        if (!match) return '';
        const m=(!words[0] && tiers.find(t=>t.id===old))||match;
        picks.set(String(i),m.id);
        return `<div class="pickRow">
          ${tierMenu(m,kind,i)}
          <button class="pick" data-choice="${i}">${esc(m.text).replace('\n',' · ')}
            <small>${m.side} · ${esc(Crafter.essenceOnly(m)?essence?.name:m.name)} · lvl ${m.level}${source?' · '+esc(source):''}</small>
            <small>${esc(m.tags.join(', '))}</small></button></div>`;
      }).join('')||'<p>No eligible modifiers match this search.</p>';
    }
    $('find').oninput=list; $('side').onchange=list;
    if (special) $('modSource').onchange=list;
    list(); $('find').focus();
    function select(id) {
      if (!id) return;
      if (old) {
        spec[kind][spec[kind].indexOf(old)]=id;
        if (current) clearFlags(old);
      } else spec[kind].push(id);
      if (current) {
        if (index.get(id).abyss) spec.desecrated.push(id);
        spec.suggested=false;resetValue();
      }
      else $('win').value='';
      close();edited();
    }
    $('choices').onclick=e=>select(picks.get(e.target.closest('[data-choice]')?.dataset.choice));
    $('choices').onchange=e=>{
      const tiers=families[e.target.dataset.pickTier];
      if (tiers?.some(m=>m.id===e.target.value)) select(e.target.value);
    };
  }
  const workerUrl=typeof Worker==='function' && URL.createObjectURL ?
      URL.createObjectURL(new Blob([$('engine').textContent,'\n',$('starters').textContent],{type:'text/javascript'})) : null;
  const warning = t => `<div class="notice">${esc(t)}</div>`;
  let screen='start',baseWorker=null,comparison=null,cycle=null;
  const context=()=>({spec,plan,pool,index,view,log,cycle,esc,amount,pct,htmlMod,C:Crafter,art:CraftArt,prices:{...quoteMap(),...overrides,'Exalted Orb':1}});
  const currentAction=()=>cycle?.active?(cycle.paused?null:cycle.step):plan?.actions?.[view];
  const flow=CraftProgress.create({$,esc,htmlMod,pct,amount,C:Crafter,R:CraftRecovery,art:CraftArt,
    record:recordRow,paste:mode=>pasteDialog('','',mode),show,selectAction,begin,inspect:inspectRoll,
    restart:()=>show('start',true),enableRescue:()=>{$('repair').checked=true;edited();}});
  const views={start:'navStart',play:'navPlay',math:'navMath',sale:'navSale'};
  for (const [key,id] of Object.entries(views)) $(id).onclick=()=>{
    if (key==='play' && plan && !$('examples').value) {activeCraft=true;saveAttempt();}
    show(key,true);
  };
  // Keep the most recent real attempt on this device, separate from saved
  // profit comparisons. Store parsed IDs, never clipboard text or trade notes.
  let checkpoint=null, persistence=true;
  function validSavedState(s) {
    return s && s.base && Array.isArray(s.mods) && Array.isArray(s.targets) && s.targets.length &&
      s.mods.length<=8 && s.targets.length<=8 && flags.every(k=>Array.isArray(s[k])) &&
      Array.isArray(s.augments) && !Crafter.check(poolOf(s.pool),s);
  }
  try {
    const p=JSON.parse(localStorage.getItem(progressKey)||'null');
    if (p && validSavedState(p.spec) && Array.isArray(p.log) && p.log.every(x=>
      validSavedState(x.before) && typeof x.name==='string' && typeof x.text==='string' &&
      (x.fee==null || Number.isFinite(x.fee)))) checkpoint=p;
  } catch {persistence=false;}
  function resumeBanner() {
    const area=$('resumeBar');
    area.innerHTML='';
    if (activeCraft || !checkpoint) return;
    const {spec:s,log:steps}=checkpoint;
    area.innerHTML=`<div class="resumeLine"><div><span class="eyebrow">Last attempt</span>
      <b>${esc(s.base)}</b><small>Level ${s.level} · ${steps.length} recorded · ${s.targets.length} targets</small></div>
      <div><button class="text" id="forgetNow">Forget</button><button id="resumeNow" class="primary">Continue craft</button></div></div>`;
    $('forgetNow').onclick=()=>{
      modal('Forget this attempt?',`<p>Remove the locally saved progress for ${esc(s.base)}. Your saved comparisons are separate.</p>
        <button id="forgetYes">Forget attempt</button>`);
      $('forgetYes').onclick=()=>{
        try {localStorage.removeItem(progressKey);}
        catch {notice('Browser storage is unavailable. You can remove the saved attempt in browser settings.');}
        checkpoint=null;resumeBanner();close();
      };
    };
    $('resumeNow').onclick=()=>{
      activeCraft=true;
      log=structuredClone(checkpoint.log);
      resumeAction=checkpoint.action;
      load({...checkpoint.spec,now:null},'',null,'play');
      show('play',true);
    };
  }
  function saveAttempt() {
    if (!activeCraft || !plan || plan.error || draft?.lines.length || !spec.targets.length) return;
    const action=plan.actions?.[view]?.name;
    checkpoint=structuredClone({spec,log,action});
    $('resumeBar').innerHTML='';
    if (persistence) {
      try { localStorage.setItem(progressKey,JSON.stringify(checkpoint)); }
      catch {persistence=false;}
    }
    $('saveState').textContent=persistence?'Saved on this device':'Browser storage unavailable · keep this tab open';
  }
  function finishRender() {
    if (pendingRoll && !busyPlan && !$('modal').open) {
      const pending=pendingRoll;
      pendingRoll=null;
      $('incoming').innerHTML='';
      if (pending.spec===spec && pending.goal===spec.targets.join(',') && pending.held===spec.mods.join(',')) {
        // While repricing, the first available currency may have changed.
        // The queued copy therefore needs explicit review.
        acceptPaste(pending.text,false,true);
      } else notice('Your item changed. Paste the latest roll again.');
    }
  }
  function notice(message) {
    $('incoming').innerHTML=`<div class="resumeLine"><span>${esc(message)}</span><button class="text" id="dismissPaste">Dismiss</button></div>`;
    $('dismissPaste').onclick=()=>{$('incoming').innerHTML='';};
  }
  function showTracker() {
    const active=screen==='play' && spec.targets.length && !draft?.lines.length && spec.base;
    $('trackerArea').hidden=!active;
    $('editor').hidden=!!(active && !editing && plan && !plan.error);
    $('editSetup').textContent=$('editor').hidden?'Edit item & targets':'Hide editor';
    $('editSetup').setAttribute?.('aria-expanded',String(!$('editor').hidden));
    if (active) $('goalTracker').innerHTML=CraftTimeline.targets(context());
  }
  $('editSetup').onclick=()=>{
    editing=$('editor').hidden;showTracker();
    $(editing?'editor':'trackerArea').scrollIntoView({block:'nearest'});
  };
  $('syncCurrent').onclick=()=>pasteDialog('','','current');
  function renderTimeline() {
    $('currencyTimeline').innerHTML=CraftTimeline.timeline(context());
    if ($('seeTimeline')) $('seeTimeline').onclick=()=>$('currencyTimeline').scrollIntoView({block:'start',behavior:'smooth'});
  }
  function show(key,scroll=false) {
    screen=key;
    showTracker();
    for (const [name,id] of Object.entries(views)) $(id).setAttribute?.('aria-pressed',name===key?'true':'false');
    $('basePlan').hidden=key!=='start';
    $('workshop').hidden=key!=='play' && (key!=='start' || !!spec.mods.length);
    $('progression').hidden=key!=='play';
    $('analysis').hidden=$('mathExtras').hidden=$('notes').hidden=key!=='math';
    $('sale').hidden=key!=='sale';
    if (key==='start' && plan && !comparison && !baseWorker) compareStarts();
    if (scroll) $('bench').scrollIntoView({block:'start'});
  }
  function idle(title,message) {
    const blue=spec.rarity==='Magic' && !spec.mods.length && spec.base && spec.targets.length;
    const content=`<section class="startView"><div class="gearHead"><div class="itemArt">${CraftArt.item(pool.name)}</div>
      <div><span class="eyebrow">Master Crafter</span><h2>${esc(title)}</h2></div></div>
      <p>${esc(message)}</p>`;
    $('basePlan').innerHTML=content+`<div class="actions wrapActions"><button id="emptyPaste" class="primary">Paste target</button>
      <button id="emptyCustom">${spec.base?'Add target modifier':'Choose a base'}</button></div>
      <div class="walk"><div><b>1</b>Choose a white or blue item</div><div><b>2</b>Use one currency</div><div><b>3</b>Record what rolled</div></div></section>`;
    $('emptyPaste').onclick=()=>pasteDialog();
    $('emptyCustom').onclick=()=>spec.base?choose('targets'):CraftSearch.focus($('base'));
    $('step').innerHTML=content+(blue?'<button id="enterBlue" class="primary">Paste my blue item</button> <button id="enterMod">Add a modifier</button> ':
      '')+'<button id="returnStart">Starting base</button></section>';
    if (blue) {
      $('enterBlue').onclick=()=>pasteDialog('','',true);
      $('enterMod').onclick=()=>choose('mods');
    }
    $('returnStart').onclick=()=>show('start',true);
  }
  function compareStarts() {
    if (baseWorker || comparison) return;
    $('basePlan').innerHTML='<section class="working">Comparing white bases, single mods and prefix / suffix pairs…</section>';
    const request={kind:'starters',pool,spec:{...spec,prices:{...quoteMap(),...overrides}},
      whitePlan:spec.rarity==='Normal' && !plan?.profit?plan:null};
    function finish(report) {
      comparison=report;
      flow.starters(context(),report);
      if (!$('baseOptions') || !report.white || spec.augments.length || spec.astrid || spec.mods.length || log.length) return;
      const band=priceBand();
      // These bases share the roll pool. Their implicits and defences may
      // differ, so show prices separately and never change the user's base.
      const priced=pool.bases.filter(n=>!pool.caps?.[n]).map(name=>({name,q:market.bases?.[name]?.[band]}))
        .filter(({q})=>positive(q?.Exalted) && Date.now()-Date.parse(q.Day)<3*86400000)
        .sort((a,b)=>a.q.Exalted-b.q.Exalted);
      if (!priced.length) return;
      const selected=priced.find(x=>x.name===spec.base);
      const cheapest=priced[0];
      const label=selected?`${esc(spec.base)} · ${amount(selected.q.Exalted)}`:`No median for ${esc(spec.base)}`;
      $('baseOptions').innerHTML=`<details><summary>White base prices · ${label}</summary>
        <p>Keep ${esc(spec.base)} to match the base. The lowest listed median for this modifier pool is ${amount(cheapest.q.Exalted)} for ${esc(cheapest.name)}. Check base stats and implicits before switching.</p>
        <small>POE2WAY · Item level ${esc(band)} · listing medians</small>
        ${table(['Base','Listings','Median',''],priced.map(({name,q},i)=>`<tr><td>${esc(name)}</td><td>${q.Listings}</td><td>${amount(q.Exalted)}</td>
          <td>${name===spec.base?'Selected':`<button class="tiny" data-basepick="${i}">Use base</button>`}</td></tr>`).join(''))}</details>`;
      $('baseOptions').onclick=e=>{
        const picked=priced[e.target.dataset.basepick];
        if (!picked) return;
        $('base').value=picked.name;$('base').onchange();
      };
    }
    function local() {
      try { finish(CraftStarters.compare(Crafter,pool,request.spec,request.whitePlan)); }
      catch (error) { finish({error:error.message}); }
    }
    if (!workerUrl) return local();
    try { baseWorker=new Worker(workerUrl); }
    catch { return local(); }
    const running=baseWorker;
    running.onmessage=({data})=>{
      if (running!==baseWorker) return;
      running.terminate();baseWorker=null;
      finish(data);
    };
    running.onerror=()=>{
      if (running!==baseWorker) return;
      running.terminate();baseWorker=null;
      local();
    };
    running.postMessage(request);
  }
  function begin(mods,manual=false) {
    const blue=manual || !!mods.length;
    const run=()=>{
      const start={...spec,mods,rolls:{},rarity:blue?'Magic':'Normal',usedPerfect:false,suggested:false,cycle:false,
        repair:log.length?true:spec.repair};
      for (const key of flags) start[key]=[];
      if (spec.mods.length || blue || log.length) {start.now=null;start.miss=null;}
      activeCraft=true;log=[];
      load(start,'',draft?.starter?null:draft,'play');
      show('play',true);
    };
    if (!log.length && !spec.mods.length) return run();
    modal('Start on a different item?',`<p>Keep the targets and replace this item with the selected ${blue?'blue':'white'} base. This clears recorded steps, current value and failed exit value.</p>
      <button class="primary" id="confirmStart">Start new attempt</button> <button id="cancelStart">Keep this item</button>`);
    $('confirmStart').onclick=()=>{close();run();};
    $('cancelStart').onclick=close;
  }
  const sameMembers=(a,b)=>a.length===b.length && a.every(id=>b.includes(id));
  function isSameBase(item) {
    return !item.error && item.pool===spec.pool && item.base===spec.base && item.level===spec.level;
  }
  function syncedState(item) {
    if (!isSameBase(item) || !item.mods.length || item.lines.length ||
        item.warnings.some(w=>/marked desecrated|item is fractured|no explicit affixes|altered modifier/i.test(w)) ||
        !sameMembers(spec.augments,item.augments) || !['Magic','Rare'].includes(item.rarity)) return null;
    if (spec.rarity==='Rare' && item.rarity!=='Rare') return null;
    if (spec.fractures.some(id=>!item.fractures.includes(id))) return null;
    // Missing source flags can make a removal look safe. Require a detailed
    // copy before syncing a change that cannot be matched to one known step.
    for (const flag of ['crafted','desecrated'])
      if (spec[flag].some(id=>item.mods.includes(id) && !item[flag].includes(id))) return null;
    const next={...spec,rarity:item.rarity,mods:item.mods,rolls:item.rolls||{},fractures:item.fractures,crafted:item.crafted,
      desecrated:item.desecrated,protected:spec.protected.filter(id=>item.mods.includes(id)),now:null,miss:null};
    return Crafter.check(pool,next)?null:next;
  }
  function offerSync(item,error) {
    const old=spec,next=syncedState(item);
    const added=next?.mods.filter(id=>!spec.mods.includes(id)) || [];
    const lost=next?spec.mods.filter(id=>!next.mods.includes(id)):[];
    const fractured=next?.fractures.filter(id=>!spec.fractures.includes(id)) || [];
    const spirit=next && Crafter.spiritCutoff(spec,index.get('1210')) && item.mods.includes('1210') &&
      item.rolls?.['1210']!==spec.rolls['1210']?'Spirit rolled '+item.rolls['1210']:'';
    const markup=next && (added.length || lost.length || fractured.length || spirit || item.rarity!==spec.rarity)?`
      <div class="selection"><h3>Update the current item?</h3>
        ${lost.map(id=>`<p class="red">Lost ${htmlMod(index.get(id))}</p>`).join('')}
        ${added.map(id=>`<p>Added ${htmlMod(index.get(id))}</p>`).join('')}
        ${fractured.map(id=>`<p class="gold">Fractured ${htmlMod(index.get(id))}</p>`).join('')}
        ${spirit?'<p>'+esc(spirit)+'</p>':''}
        <p>Keep all ${spec.targets.length} targets and earlier steps. This change will have an unknown cost. Check the modifiers before continuing.</p>
        <button id="syncRoll" class="full">Use these changes &amp; replan</button></div>`:'';
    $('matchResult').innerHTML=warning(error)+markup;
    if (markup) $('syncRoll').onclick=()=>{
      if (spec!==old) return;
      close();
      activeCraft=true;
      const text=[...lost.map(id=>'Lost '+index.get(id).text),...added.map(id=>index.get(id).text),
        ...fractured.map(id=>'Fractured '+index.get(id).text),spirit].filter(Boolean).join(' · ');
      log.push({before:structuredClone(spec),name:'Item updated',fee:null,text:text||item.rarity});
      load(next,'',null,'play');show('play',true);
    };
  }
  function acceptPaste(text,quick=true,fromRoll=false) {
    $('incoming').innerHTML='';
    // A clipboard shortcut during an attempt can never replace the goal.
    if (!spec.targets.length) {
      if (fromRoll) {notice('Choose your target and starting item first, then paste the roll.');return;}
      const item=CraftImport.parse(text,data,{target:true});
      if (item.error) pasteDialog(text,item.error);
      else reviewCopy(item);
      return;
    }
    if (!activeCraft && !log.length && !spec.mods.length && screen!=='play') {
      modal('How should this copy be used?',`<p>You already have ${spec.targets.length} targets on ${esc(spec.base)}. You can use this copy as your starting item or explicitly replace the goal.</p>
        <div class="actions wrapActions"><button class="primary" id="copyStart">Keep targets &amp; use this item</button>
        <button id="copyGoal">Paste as new target</button></div>`);
      $('copyStart').onclick=()=>{pasteDialog(text,'','current');$('read').onclick();};
      $('copyGoal').onclick=()=>pasteDialog(text);
      return;
    }
    if (busyPlan) {
      pendingRoll={text,spec,goal:spec.targets.join(','),held:spec.mods.join(',')};
      notice('Checking this copy when the plan is ready.');
      return;
    }
    const item=CraftImport.parse(text,data);
    const same=isSameBase(item) && !item.lines.length && item.rarity===spec.rarity && sameMembers(item.mods,spec.mods);
    const changedSpirit=same && spec.spirit45 && item.mods.includes('1210') && item.rolls?.['1210']!==spec.rolls['1210'];
    if (same && !changedSpirit && ['fractures','desecrated','crafted'].every(k=>sameMembers(item[k],spec[k]))) {
      notice('Those modifiers are already recorded. No currency was added. For a reroll into the same tier, record it manually.');
      return;
    }
    if (!cycle?.active && plan?.ready && isSameBase(item) && !item.lines.length && item.rarity==='Rare' &&
        item.mods.length===spec.mods.length+1 && spec.mods.every(id=>item.mods.includes(id)) &&
        ['augments','fractures','crafted'].every(k=>sameMembers(item[k],spec[k]))) {
      const extra=item.mods.find(id=>!spec.mods.includes(id));
      const field=$('wonTier');
      if (extra && field && [...field.options].some(o=>o.value===extra) &&
          (!item.desecrated.length || item.desecrated.includes(extra))) {
        show('play');field.value=extra;field.onchange();
        if (Crafter.spiritCutoff(spec,index.get(extra)) && item.rolls?.[extra]) {
          $('wellSpirit').value=String(item.rolls[extra]);$('wellSpirit').onchange();
        }
        CraftSearch.sync();
        $('wellCheck').textContent+=' Confirm the Well outcome and costs below.';
        $('wellCheck').scrollIntoView({block:'center'});return;
      }
    }
    const a=currentAction();
    const action=(cycle?.active || a?.p && (!plan.stop || view))?a:null;
    if (quick && action && (!same || cycle?.active) && !item.error && !item.issues?.length) {
      const match=CraftProgress.identify(Crafter,CraftRecovery,pool,spec,action,item);
      if (match.i!=null) {
        recordRow(match.i,a,item.rolls?.[a.rows[match.i].add]);
        return;
      }
    }
    inspectRoll(action,text);
  }
  function inspectRoll(a,text='') {
    const previous=plan;
    modal('Check your rolled item',`<p>Copy the updated ${esc(spec.base)} with Ctrl+Alt+C. ${a?'Checking one use of '+esc(a.name)+'. ':''}Your target and earlier rolls stay in place.</p>
      <textarea id="rollCopy" aria-label="Updated item text" maxlength="65536" placeholder="Paste the full item here…"></textarea>
      <div id="matchResult"></div><button class="primary full" id="matchRoll">Check this roll</button>
      <button class="text" id="replaceGoal">Use as a new target instead</button>`);
    $('rollCopy').value=text;
    $('rollCopy').focus();
    $('replaceGoal').onclick=()=>pasteDialog($('rollCopy').value);
    const changed=()=>previous!==plan || (a && a!==currentAction());
    const stale=()=>{$('matchResult').innerHTML=warning('The recommendation changed. Recheck the action before recording.');};
    $('rollCopy').oninput=()=>{$('matchResult').innerHTML='';};
    $('matchRoll').onclick=()=>{
      if (changed()) return stale();
      const copy=$('rollCopy').value;
      const item=CraftImport.parse(copy,data);
      if (!a) return offerSync(item,item.error || 'There is no active currency step. Check the item before replanning.');
      const match=CraftProgress.identify(Crafter,CraftRecovery,pool,spec,a,item,true);
      if (match.error) return offerSync(item,match.error);
      const row=a.rows[match.i];
      const updated=CraftRecovery.after(Crafter,pool,spec,row);
      const missing=['fractures','crafted','desecrated'].flatMap(k=>updated[k].filter(id=>!item[k].includes(id))
        .map(id=>(k==='fractures'?'Fractured':k==='crafted'?'Crafted':'Desecrated')+' · '+index.get(id).text));
      $('matchResult').innerHTML=`<div class="selection"><small>${match.verify?'Check the missing flags':'Verified one outcome'}</small>
        ${match.verify?warning('The copy omits these flags. Confirm only if they match your item, or copy with Ctrl+Alt+C. '+missing.join(' / ')):''}
        ${row.remove?`<p class="red">Lost ${htmlMod(index.get(row.remove))}</p>`:''}
        ${row.add?`<p>Added ${htmlMod(index.get(row.add))}</p>`:''}
        <button class="primary full" id="confirmRoll">Record &amp; recalculate</button></div>`;
      $('confirmRoll').onclick=()=>{
        if (changed() || $('rollCopy').value!==copy) return stale();
        close();recordRow(match.i,a,item.rolls?.[row.add]);
      };
    };
    if (text) $('matchRoll').onclick();
  }
  function calculate(delay=0) {
    busyPlan=false;
    clearTimeout(debounce);
    if (worker) { worker.terminate(); worker=null; }
    if (baseWorker) {baseWorker.terminate();baseWorker=null;}
    comparison=null;
    quoteStatus();
    plan=null; view=0;cycle=null;
    $('workshop').innerHTML='';
    $('currencyTimeline').innerHTML='';
    $('tactics').innerHTML='';
    $('profitSummary').innerHTML='';
    $('reveal').innerHTML='';
    $('wellNow').innerHTML='';
    $('branches').hidden=true;
    show(screen);
    if (!spec.base || !spec.targets.length && !draft?.lines.length) {
      $('result').innerHTML=`<section class="hero"><div class="eyebrow">Plan a craft</div>
        <h2 class="decision">${spec.base?'Choose your target modifiers':'What would you like to craft?'}</h2>
        <p>Copy an item in PoE2 with Ctrl+C, then paste it here with Ctrl+V. Its modifiers become the target. You can also build a custom target from the workbench.</p>
        <p>Start from a blank white base or a blue item with one prefix, one suffix, or both. The plan updates after each roll you record.</p>
        <button id="startPaste" class="primary">Paste target</button></section>`;
      $('startPaste').onclick=()=>pasteDialog();
      idle('Set your target',spec.base?'Add a target modifier in the workbench.':'Choose equipment and a base, or paste a finished item to copy.');
      return;
    }
    const invalid=draft?.lines.length?(draft.issues?.[0]||'Add the missing modifiers or choose which targets to keep.'):
      spec.rarity==='Magic' && !spec.mods.length && !log.length?'Add or paste the modifiers already on your blue starter.':Crafter.check(pool,spec);
    if (invalid) {
      $('result').innerHTML=`<section><h2>Check the item</h2><p>${esc(invalid)}</p></section>`;
      idle('Check your item',invalid);
      if (spec.rarity==='Magic' && !spec.mods.length && !draft?.lines.length) compareStarts();
      return;
    }
    if (/^(Claws|Flails|One Hand Axes|Two Hand Axes)$/.test(pool.name)) {
      idle('Reference only','Current league availability is unverified for this class.');
      $('result').innerHTML='<section><h2>Reference only</h2><p>Current league availability is unverified for this class. Use the picker to inspect the data.</p></section>';
      return;
    }
    $('result').innerHTML='<section><h2>Calculating branches…</h2><p>Checking blockers, available tiers and follow-up costs.</p></section>';
    busyPlan=true;
    $('step').innerHTML=$('basePlan').innerHTML='<section class="working">Checking legal rolls, costs and blockers…</section>';
    debounce=setTimeout(()=>{
      const request={pool,spec:{...spec,prices:{...quoteMap(),...overrides}}};
      const local=()=>{
        try { plan=Crafter.solve(request.pool,request.spec); }
        catch (error) { plan={error:error.message}; }
        renderPlan();
      };
      if (!workerUrl) return local();
      try { worker=new Worker(workerUrl); }
      catch { return local(); }
      const running=worker;
      worker.onerror=()=>{
        if (worker!==running) return;
        running.terminate();worker=null;
        local();
      };
      worker.onmessage=({data})=>{
        if (worker!==running) return;
        running.terminate();worker=null;
        plan=data; renderPlan();
      };
      running.postMessage(request);
    },delay);
  }
  const metric=(title,number,color='')=>`<div><small>${title}</small><b class="${color}">${number}</b></div>`;
  const gain=x=>x==null?'—':(x>0?'+':'')+amount(x);
  function routePreview(a) {
    let steps='', n=0, total=0;
    for (let x=a.path;x;x=x.then) {
      total=total==null || x.fee==null?null:total+x.fee;
      const m=index.get(x.add), removed=index.get(x.remove);
      steps+='<tr><td>'+ ++n +'</td><td>'+esc(x.name)+'<small>'+amount(x.fee)+'</small></td><td>'+
        (removed?'<small>Lose '+esc(removed.groups.join(' / '))+'</small>':'')+
        (m?htmlMod(m):'Removal only')+'</td><td class="num">'+pct(x.odds)+'</td></tr>';
    }
    return n>1?'<details><summary>One possible success · '+n+' steps · '+amount(total)+'</summary><p>This example assumes specific rolls. Follow Progression and record the actual result after each step.</p>'+
      table(['Step','Use','Example result','Odds'],steps)+'</details>':'';
  }
  function renderWell(path) {
    const target=index.get(plan.reveal);
    let held=spec.mods.map(id=>index.get(id));
    let desecrated=spec.desecrated;
    for (let x=path;x;x=x.then) {
      if (x.remove) held=held.filter(m=>m.id!==x.remove);
      if (x.remove) desecrated=desecrated.filter(id=>id!==x.remove);
      if (x.add) held.push(index.get(x.add));
    }
    const ready=plan.ready, area=$(ready?'wellNow':'reveal');
    const guide=Crafter.wellOptions(pool,{...spec,desecrated},target,held,{...quoteMap(),...overrides});
    if (!guide) {area.innerHTML=warning('The required slot or modifier group is blocked. Do not apply a bone.');return;}
    const selected=guide.options.find(o=>o.bone===spec.bone)||guide.options[0];
    // Include an actual miss. This is a list of possible selections to
    // record, not a prediction of the three choices the game will show.
    const offered=ready?[...Crafter.wellMods(pool),...(pool.desecrated||[])].filter(m=>
      m.side===target.side && m.level<=spec.level && !held.some(h=>Crafter.prevents(h,m)) &&
      (!selected.bone.startsWith('Ancient') || m.level>=40 || m.abyss)):[];
    const menu=hit=>offered.filter(m=>Crafter.meets(m,target)===hit)
      .sort((a,b)=>a.family===b.family?a.tier-b.tier:a.text.localeCompare(b.text))
      .map(m=>`<option value="${m.id}">${m.abyss?'Abyss':'T'+m.tier} · ${esc(m.text)} · ${esc(m.name)}</option>`).join('');
    const costs=[selected.fee,...(spec.echoes?[guide.echoes]:[])];
    const price=costs.some(x=>x==null)?null:costs.reduce((s,n)=>s+n,0);
    const retry=price==null || guide.resetFee==null?null:price+guide.resetFee;
    const limit=spec.limit!=null && (price==null || price>spec.limit);
    const roll=Crafter.spiritCutoff(spec,target)?'45+ Spirit':target.abyss?target.text:`${target.name} (T${target.tier})${target.tier>1?' or better':''}`;
    const action=guide.force?'Activate '+guide.force+' first. Both sides have space.':
      'The opposite side is full, so no directional omen is needed.';
    let economics='';
    if (ready && price!=null && Number.isFinite(spec.win) && Number.isFinite(spec.now)) {
      const margin=spec.win-spec.now;
      if (margin<=price) economics=warning('Stop. Even a hit pays no more than selling the prepared base after costs.');
      else {
        if (Number.isFinite(spec.miss) && spec.win>spec.miss) {
          const threshold=(spec.now+price-spec.miss)/(spec.win-spec.miss);
          economics+=`<p>Selling a miss at ${amount(spec.miss)} requires a hit chance above <b>${pct(threshold)}</b> to beat selling now.</p>`;
        }
        if (retry!=null) economics+=`<p>If every miss is removed and you repeat on the same base, each attempt needs a hit chance above <b>${pct(retry/(margin+guide.resetFee))}</b> to break even.</p>`;
      }
    }
    const controls=ready?`<div class="rollForm"><h2>What did you choose?</h2>
      <label class="field">Revealed modifier<select id="wonTier">
        <option value="">Select the actual roll…</option>
        <optgroup label="Target tier or better">${menu(true)}</optgroup>
        <optgroup label="Other results">${menu(false)}</optgroup>
      </select></label><div id="wellValue"></div><p id="wellCheck"></p>
      <div class="actions wrapActions"><button id="wonWell" disabled class="primary">Record &amp; recalculate</button>
      <button id="lostWell">Already removed a miss with Light + Annul</button></div></div>`:'';
    area.innerHTML=`<section><div class="eyebrow">${ready?'Base ready':'After the example steps'} · Well of Souls</div>
      <div class="gearHead">${CraftArt.currency(selected.bone)}<h2 class="decision">${esc(selected.bone)} · ${target.side}</h2></div>
      <p>${htmlMod(target)} · ${esc(target.name)}</p>
      <div class="fields">
        <label class="field">Bone and side control<select id="bone">
        ${guide.options.map(o=>`<option value="${esc(o.bone)}">${esc(o.bone)} · ${amount(o.fee)}</option>`).join('')}</select></label>
        <label class="field">Before revealing<select id="echoes"><option value="">One reveal</option><option value="yes">Abyssal Echoes · ${amount(guide.echoes)}</option></select></label>
      </div>
      <ol>
        <li>Start with ${esc(spec.base)} at Rare rarity, with an open ${target.side} and no desecrated modifier. A full item risks losing a modifier.</li>
        <li>${esc(action)} Apply the ${esc(selected.bone)}.${selected.bone.startsWith('Ancient')?' Its minimum modifier level is 40.':''}</li>
        <li>${spec.echoes?'Activate Omen of Abyssal Echoes before revealing. If the first set misses, reroll the choices once. ':''}At the Well of Souls, choose ${esc(roll)}. Keep the best matching option.</li>
        <li>Record a miss before spending again. With two fractured ${target.side}es, compare a same-side reset on the full item. To reopen the slot, use <b>Omen of Light + Orb of Annulment</b>. Do not annul without Light.</li>
      </ol>
      <div class="summary"><span>Attempt <b>${amount(price)}</b></span><span>Remove miss <b>${amount(guide.resetFee)}</b></span><span>Miss and reset <b>${amount(retry)}</b></span></div>
      ${limit?warning('Pause. This reveal is unpriced or above your step limit.'):''}
      ${spec.limit!=null && (guide.resetFee==null || guide.resetFee>spec.limit)?warning('Do not budget a retry. The reset is unpriced or above your step limit.'):''}
      ${economics}
      <p>The reveal weights are unpublished. Prices cover the selected steps. <a href="https://poe2db.tw/us/Desecrated_Modifiers" target="_blank" rel="noopener">Check the bone and omen rules</a>.</p>
      ${controls}</section>`;
    $('bone').value=selected.bone;
    $('echoes').value=spec.echoes?'yes':'';
    $('bone').onchange=()=>{spec.bone=$('bone').value;renderWell(path);renderTimeline();saveAttempt();};
    $('echoes').onchange=()=>{spec.echoes=$('echoes').value==='yes';renderWell(path);renderTimeline();saveAttempt();};
    if (!ready) return;
    const selectedMod=()=>offered.find(m=>m.id===$('wonTier').value);
    $('wonTier').onchange=()=>{
      const m=selectedMod();
      const exact=Crafter.spiritCutoff(spec,m);
      $('wellValue').innerHTML=exact?spiritInput('wellSpirit'):'';
      const confirm=()=>{
        const value=exact?Number($('wellSpirit').value):null;
        $('wonWell').disabled=!m || (exact && !value);
        $('wellCheck').textContent=!m?'':exact && !value?'Check the actual roll.':
          Crafter.meets(m,target) && (!exact || value>=45)?'Target hit.':'Record this before removing it to check your recovery options.';
      };
      if (exact) $('wellSpirit').onchange=confirm;
      confirm();
    };
    function record(kept) {
      const chosen=kept && selectedMod();
      if (kept && !chosen) return;
      const exact=chosen && Crafter.spiritCutoff(spec,chosen);
      const value=exact?Number($('wellSpirit').value):null;
      if (exact && !value) return;
      activeCraft=true;
      const items=selected.items.concat(spec.echoes?['Omen of Abyssal Echoes']:[],kept?[]:guide.reset);
      log.push({before:structuredClone(spec),name:items.join(' + '),fee:kept?price:retry,
        text:kept?exact?'+'+value+' Spirit':chosen.text:'Miss removed · same open slot'});
      if (kept) {
        if (exact) spec.rolls[chosen.id]=value;
        spec.mods.push(chosen.id);spec.desecrated=[chosen.id];
        spec.now=null;
      }
      load(spec,'',null,'play');
      show('play',true);
    }
    $('wonWell').onclick=()=>record(true);
    $('lostWell').onclick=()=>record(false);
  }
  function explainAction(a) {
    const additions=new Set(a.rows.filter(r=>r.add).map(r=>index.get(r.add).side));
    const losses=new Set(a.rows.filter(r=>r.remove).map(r=>index.get(r.remove).side));
    const side=[...additions][0], lost=[...losses][0];
    const directed=a.items.find(n=>/^Omen of (Sinistral|Dextral)/.test(n));
    const fixed=a.rows.every(r=>!r.weight);
    let why='';
    if (directed && losses.size) why=`${directed} restricts removal to a ${lost}. `;
    else if (directed) why=`${directed} forces a ${side}. The modifier and tier still roll.`;
    else if (a.items.includes('Omen of Whittling')) why='Only one removable modifier has the lowest modifier level. Check its identity before rolling. ';
    if (additions.size===2 && losses.size) why+='The replacement can land on either side.';
    if (additions.size===1 && !fixed && (!directed || losses.size)) {
      why+=`Only ${side}es are eligible for this roll.`;
      if (a.name.endsWith('Exalted Orb')) why+=' Save the directional omen.';
    }
    if (spec.desecrated.length && plan.reveal && a.path && !a.path.remove)
      why+=' Leave the revealed blocker in place for this roll. Clear it before applying the final bone.';
    const risk=a.risk>0 ? `<span class="red">Chance of removing a target tier · ${pct(a.immediate)} now · ${pct(a.risk)} over this route</span>`:
      spec.protect?'Target protection on · no step can remove a met target in this model.':'No target removal on this route.';
    return (why?`<p>${esc(why.trim())}</p>`:'')+`<small>${risk}</small>`;
  }

  // These are separate comparisons. A conditional Exalt after an unknown
  // reveal must never contribute to the main route's probability or profit.
  function blockerComparison(block,prices,a,need) {
    // Re-solve the last natural target after actually selecting this family.
    // The cost of finding the blocker is unknown. Price exactly one setup.
    if (plan.reveal || need.length!==1 || !spec.repair || !need[0].weight) return '';
    const trial=Crafter.solve(pool,{...spec,prices,mods:spec.mods.concat(block.blocker),desecrated:[block.blocker]});
    const route=trial.actions?.find(x=>x.name===block.action);
    if (!route?.p) return '';
    const cost=block.setupFee==null || route.mean==null?null:block.setupFee+route.mean;
    const difference=plan.profit && cost!=null ? route.edge-block.setupFee-a.edge : null;
    const odds=route.p-a.p;
    const verdict=difference!=null ? (difference>0?`Conditional gain vs the main plan is ${amount(difference)}.`:
      `Skip this setup. Even a first-try blocker earns ${amount(-difference)} less on average.`):
      odds>1e-10 && cost!=null && a.mean!=null && cost>a.mean?
        `The extra finish chance needs a finished item worth over ${amount((cost-a.mean)/odds)} more than the failed exit to justify the extra spend.`:
      odds<=1e-10?'This setup gives no improvement to the overall finish chance.':'Verify setup costs and resale values before spending.';
    return `<p><b>Full route if offered on the first try</b> · ${pct(route.p)} to finish for ${amount(cost)} on average, versus ${pct(a.p)} for ${amount(a.mean)} on the main route. ${verdict}</p>
      <small>Includes Light and Annulment when a playable miss needs the slot back. Assumes you keep the extra mod on a hit. Additional reveals cost extra.</small>`;
  }
  function renderTactics() {
    const area=$('tactics');
    area.innerHTML='';
    if (spec.rarity!=='Rare' || view || plan.obstacle || plan.stop || !plan.actions?.length) return;
    const prices={...quoteMap(),...overrides,'Exalted Orb':1};
    const a=plan.actions[0], held=spec.mods.map(id=>index.get(id));
    const need=spec.targets.map(id=>index.get(id)).filter(t=>!held.some(m=>Crafter.matches(spec,m,t)));
    const block=CraftBlockers.analyze(Crafter,pool,spec,plan,prices);
    const pair=DoubleExalt.compare(Crafter,pool,spec,plan,prices);
    let body='';
    if (block.blocker) {
      const m=index.get(block.blocker), direct=plan.actions.find(x=>x.name===block.bestAction);
      const delta=block.after-block.bestBefore;
      const premium=block.extra==null || block.fee==null || direct?.fee==null?null:block.extra+block.fee-direct.fee;
      const hurdle=premium>0?`For a single roll the extra hit must be worth over ${amount(premium/delta)} to cover the difference, even with a first-try reveal.`:
        premium==null?'Fill the missing currency prices before spending.':'Check the price of failed reveals before committing.';
      body+=`<details open><summary>Temporary ${block.side} blocker · ${pct(block.bestBefore)} → ${pct(block.after)} on the next Exalt</summary>
        <p>Conditional on revealing <b>${esc(m.text.replace(/\([\d.]+-[\d.]+\)/g,'#').replace(/\n/g,' · '))}</b> (any tier). The best direct roll is ${esc(block.bestAction)} at ${pct(block.bestBefore)}. The odds of finding the blocker are unknown.</p>
        <ol><li>Setup costs ${amount(block.setupFee)} for ${esc(block.setup.join(' + '))}. ${plan.reveal?'Keep the final Well slot in mind. A temporary choice must be cleared before that final reveal.':'At the Well, take a needed target if offered.'} Only count the block after selecting this family. Paste the actual result to replan.</li>
          <li>With the blocker in place, ${esc(block.action)} (${amount(block.fee)}) has ${block.hitWeight} / ${block.remaining} weight to hit a needed tier, up from ${block.hitWeight} / ${block.total}.</li>
          <li>To reopen the slot, use ${esc(block.cleanup.join(' + '))} (${amount(block.cleanupFee)}). Check the result first. Skip cleanup if selling as is.</li></ol>
        ${blockerComparison(block,prices,a,need) || `<p>Setup and cleanup cost <b>${amount(block.extra)}</b> on the first try. ${hurdle} This comparison excludes retries and later steps.</p>`}</details>`;
    }
    if (pair.length) {
      const best=pair.reduce((x,y)=>y.p>x.p?y:x);
      body+=`<details ${body?'':'open'}><summary>Two ${best.side}es · double Exalt or stop after a miss?</summary>
        <p>With two rolls of the same grade, either method has the same chance to hit both targets. Singles stop when the first roll rules out a finish on the second. The double always spends for both rolls and fills two slots.</p>`+
        table(['Paired action','Hit both','Stop early¹','Mean singles','Pair cost','Lower mean'],pair.map(x=>
          `<tr><td>${esc(x.doubleItems.join(' + '))}</td><td class="num">${pct(x.p)}</td><td>${pct(x.earlyStop)}</td>
          <td class="num">${amount(x.singleCost)}</td><td class="num">${amount(x.doubleCost)}</td><td>${x.saving==null?'Price needed':Math.abs(x.saving)<1e-9?'Equal':(x.saving>0?'Pair':'Singles')+' by '+amount(Math.abs(x.saving))}</td></tr>`).join(''))+
        `<p>¹ Singles only. Leave off Greater Exaltation for singles. Recheck the side after each roll. After a double, use <b>Paste current item</b> to replan. This two-roll comparison excludes resale and later recoveries.</p></details>`;
    }
    let finish=null;
    if (!plan.reveal && need.length===1 && Crafter.wellMods(pool).some(m=>m.id===need[0].id)) {
      const options=Crafter.wellOptions(pool,spec,need[0],held,prices)?.options || [];
      finish=options.filter(x=>spec.limit==null || x.fee!=null && x.fee<=spec.limit)
        .sort((x,y)=>(x.fee??Infinity)-(y.fee??Infinity))[0];
      if (finish) {
        const threshold=plan.profit && finish.fee!=null?a.p+(finish.fee-a.mean)/(spec.win-spec.miss):a.p;
        const mode=plan.profit && finish.fee!=null?'expected return with the same failure value':'finish chance';
        const compare=threshold>=1?`A reveal cannot improve the plan’s ${mode}.`:
          threshold<0?'The cheaper attempt beats this route on the entered values even if it misses. Verify the sale values.':
          `To beat the route’s ${mode}, one reveal must hit more than ${pct(threshold)} of the time.`;
        body+=`<details ${body?'':'open'}><summary>Last target · roll normally or use the Well?</summary>
          <p>${htmlMod(need[0])}</p><p>${esc(finish.items.join(' + '))} costs ${amount(finish.fee)} for one attempt. ${compare} Reveal odds are unknown. This excludes Echoes and resets.</p>
          <button class="text" id="reserveWell">Plan this ${need[0].side} at the Well</button></details>`;
      }
    }
    if (!body && block.wait && !plan.reveal && !spec.desecrated.length) body=`<small>${esc(block.wait)}</small>`;
    if (body) area.innerHTML=`<section>${body}</section>`;
    if (finish) $('reserveWell').onclick=()=>{
      spec.well=need[0].id;spec.bone=finish.bone;spec.echoes=false;edited();
      show('play',true);
    };
  }
  function renderPlan() {
    try { updatePlan(); }
    finally { finishRender(); }
  }
  function renderWorkshop() {
    cycle=CraftCycle.inspect(context());
    const ctx=context(),active=cycle?.active;
    const advice=active?'':AmuletWorkshop.advice(ctx) || GloveWorkshop.advice(ctx);
    $('workshop').innerHTML=active?'':cycle?CraftCycle.display(ctx):advice || CraftCycle.preparation(ctx);
    if ($('gloveAction')) $('gloveAction').onclick=e=>selectAction(+e.currentTarget.dataset.choice);
    if ($('gloveFracture')) $('gloveFracture').onclick=()=>inspectRoll(null);
    if ($('checkReforge')) $('checkReforge').onclick=()=>inspectRoll(null);
    if ($('cycleBlocker')) $('cycleBlocker').onchange=()=>{
      spec.cycleBlocker=$('cycleBlocker').value;renderPlan();
    };
    if (active) $('step').innerHTML=CraftCycle.display(ctx);
    if (!cycle?.step) return;
    $('toggleCycle').onclick=()=>{
      spec.cycle=!active;
      renderPlan();
      show('play',true);
    };
    if (!active) return;
    const {step,miss,options}=cycle;
    const tier=$('cycleTier'), record=$('cycleRecord'), select=$('cycleEssence');
    select.value=options.some(o=>o.name===spec.cycleEssence)?spec.cycleEssence:'';
    select.onchange=()=>{spec.cycleEssence=select.value;renderPlan();};
    $('cycleTries').onchange=()=>{
      const n=Number($('cycleTries').value);
      spec.cycleTries=Number.isSafeInteger(n) && n>0?n:null;
      renderPlan();
    };
    if (!cycle.paused) {
      const needsValue=()=>!miss && tier.value!=='' && Crafter.spiritCutoff(spec,index.get(step.rows[+tier.value]?.add));
      if (!miss) tier.onchange=()=>{
        const exact=needsValue();
        $('cycleValue').innerHTML=exact?spiritInput('cycleSpirit'):'';
        record.disabled=tier.value==='' || exact;
        if (exact) $('cycleSpirit').onchange=()=>{record.disabled=!$('cycleSpirit').value;};
      };
      record.onclick=()=>{
        if (step!==currentAction() || (!miss && tier.value==='')) return;
        const roll=needsValue()?Number($('cycleSpirit').value):undefined;
        if (needsValue() && !roll) return;
        recordRow(miss?0:+tier.value,step,roll);
      };
      $('cyclePaste').onclick=()=>inspectRoll(step);
    }
    $('cycleMath').onclick=()=>show('math',true);
    $('cycleProfit').onclick=()=>show('sale',true);
    $('branches').hidden=true;
    $('tactics').innerHTML=$('wellNow').innerHTML='';
    $('valuation').textContent='Enter Sell now and Finished for the cycle budget. Failed exit is only used in the regular plan.';
    $('profitSummary').innerHTML=CraftCycle.comparison(ctx);
    $('result').innerHTML=CraftCycle.analysis(ctx,table);
  }
  function updatePlan() {
    busyPlan=false;
    if (resumeAction) {
      const idx=plan.actions?.findIndex(a=>a.name===resumeAction && a.p>0);
      if (idx>=0 && !plan.stop) view=idx;
      resumeAction=null;
    }
    $('reveal').innerHTML='';
    $('profitSummary').innerHTML='';
    showBand();
    renderWorkshop();
    showTracker();
    if (!cycle?.active) flow.next(context());
    renderTimeline();
    saveAttempt();
    if (screen==='start') compareStarts();
    if (cycle?.active) return;
    const top=plan.actions?.[0];
    if (plan.profit && top?.p) {
      $('profitSummary').innerHTML=`<div class="selection">
        <h3 class="${plan.stop?'gold':'mint'}">${plan.stop?'Sell now':esc(top.name)}</h3>
        <p>${gain(top.edge)} expected vs selling · ${pct(top.outperform)} to beat selling · ${amount(top.mean)} mean spend</p>
        <button class="text" id="profitAction">Review the plan</button></div>`;
      $('profitAction').onclick=()=>{if (view) selectAction(0);else show('play',true);};
    } else if (plan.profit || plan.ready || plan.reveal || plan.error || plan.complete) {
      $('profitSummary').innerHTML=`<p>${esc(plan.reveal?'Check the Well costs and break-even chance in Progression.':plan.why || plan.error || '')}</p>`;
    }
    if (plan.ready) {
      $('branches').hidden=true;
      $('result').innerHTML='<section class="hero"><h2>Ready for desecration</h2><p>'+esc(plan.why)+'</p></section>';
      renderWell(null);
      return;
    }
    if (plan.error || plan.complete) {
      $('result').innerHTML=`<section class="hero"><div class="eyebrow">${plan.error?'Check assumptions':'Finished'}</div>
        <h2 class="decision">${esc(plan.error||'Target met · stop crafting')}</h2><p>${esc(plan.why||'')}</p></section>`;
      return;
    }
    const a=plan.actions[view], no=a==null, stop=plan.stop && view===0;
    renderTactics();
    const unpriced=plan.missing.length && (plan.profit||spec.limit!=null);
    const label=view?'Alternative action':stop?'Stop here':plan.obstacle?'Rescue attempt':'Next step';
    const nav=`<div class="line"><span class="eyebrow ${stop?'red':''}">${label} · ${plan.reveal?'Prepare for the Well':plan.profit?'Expected profit':'Finish chance'}</span>
      ${view?'<button id="back" class="text">Back to best route</button>':'<button class="text" id="pin">Save craft ＋</button>'}</div>`;
    const headline=stop ? plan.profit && a?.p ? 'Sell now' : 'Pause this route' : a.name;
    const from=spec.rarity==='Normal'?'blank white base':spec.rarity==='Magic'?'blue starter':'rare item';
    let detail=stop?`<p>${esc(plan.why)}</p>`:`<p>Start with ${esc(spec.base)} at item level ${spec.level} (${from}).${spec.mods.length?' Use the modifiers shown in the workbench.':''}</p>`;
    if (spec.augments.length) detail+=warning('Requires '+spec.augments.join(' and ')+' socketed before rolling. Include the sockets and bound runes in the starting base value. Step costs exclude them.');
    if (a) {
      const hit = a.rows.filter(r=>['Finish','Hit','Ready'].includes(r.status)).reduce((n,r)=>n+r.prob,0);
      const pass=Math.max(0,1-a.dead-hit);
      const hitText=plan.reveal?'Hit or ready':a.rows.some(r=>r.remove)?'Favourable roll':'Target hit now';
      detail+=`<p>${stop?`Best attempt reviewed · ${esc(a.name)}. `:''}${esc(a.note)}</p>
        <div class="metrics">
          ${metric(plan.reveal?'Reach the Well':'Finish all targets',pct(a.p),'mint')}
          ${metric('This step',amount(a.fee))}
          ${metric(plan.reveal?'Mean preparation':'Mean per attempt',amount(a.mean))}
          ${plan.profit?metric('Net vs selling',gain(a.edge),a.edge>0?'mint':'red'):metric(plan.reveal?'Max preparation':'Max route cost',amount(a.max))}
        </div>
        ${plan.profit?`<div class="summary"><span>Break-even sale <b>${a.even==null?'Unreachable':amount(a.even)}</b></span><span>Max spend <b>${amount(a.max)}</b></span><span>Chance to beat selling <b>${pct(a.outperform)}</b></span></div>`:''}
        <div class="track" aria-hidden="true"><span style="width:${100*hit}%"></span><span style="width:${100*pass}%"></span><span style="width:${100*a.dead}%"></span></div>
        <div class="summary"><span class="mint">${hitText} ${pct(hit)}</span><span class="gold">Other playable ${pct(pass)}</span><span class="red">Stop on roll ${pct(a.dead)}</span></div>`;
      detail+=explainAction(a);
      if (plan.reveal) {
        detail+='<p>Keep one '+index.get(plan.reveal).side+' open for the Well of Souls. These odds and costs cover preparation only. The final reveal is priced separately below.</p>';
        if (a.p && a.path) renderWell(a.path);
      }
      if (!plan.reveal && a.p>0 && a.mean!=null && !stop && a.p<1-1e-12)
        detail+=`<p><b>${amount(a.mean/a.p)}</b> average currency per finish if you repeat this plan from identical bases. Excludes base costs and resale.</p>`;
      if (!plan.reveal && !plan.profit) detail+=`<p class="dim">Mean spend includes attempts that stop early. Enter sale values to compare crafting with selling now.</p>`;
      if (a.mean==null) detail+=warning('At least one currency price is missing. Open Currency prices to enter costs.');
      detail+=routePreview(a);
    }
    if (spec.astrid) detail+=warning('Two crafted slots assumed. Include the permanently socketed Astrid’s Creativity in your item values.');
    if (log.length && spec.now==null && spec.win!=null) detail+=warning('Recheck the sell-now value of this roll before spending more. Until then this comparison uses odds only.');
    if (a?.rows.some(r=>r.remove)) detail+=warning('This step removes a modifier. Check every loss in Outcomes. Use Protect to exclude risks to a specific affix.');
    if (a?.rows.some(r=>r.fracture)) detail+=warning('The bench result fractures permanently. A miss can block the craft for good. Compare the price of another base first.');
    if (plan.guarded && (stop || no)) detail+=warning('Protection excluded actions that could remove a keeper. Check individual locks and Protect target tiers before considering a riskier attempt.');
    if (plan.obstacle && plan.obstacle!==plan.why) detail+=warning(plan.obstacle+' Only one rescue is included.');
    if (plan.obstacle && !spec.repair) detail+='<button class="full" id="rescue">Compare one rescue attempt</button>';
    if (unpriced) detail+=warning(`${plan.missing.length} missing currency price(s) excluded from the comparison. Check Currency prices.`);
    if (plan.overLimit) detail+=warning('Some actions exceed your per-step cap.');
    if (log.length && log.at(-1).stop && !plan.complete)
      detail=warning('The prior route stopped on this result. Any new attempt is a separate decision. Recheck what this item can sell for.')+detail;
    $('result').innerHTML=`<section class="hero ${stop?'stop':''}">${nav}<h2 class="decision">${esc(headline)}</h2>${detail}
      <small>Estimated from community weights · ${plan.states.toLocaleString()} follow-up states · ${esc(spec.base||spec.pool)} · iLvl ${spec.level}</small></section>`;
    if ($('pin')) $('pin').onclick=pin;
    if ($('rescue')) $('rescue').onclick=()=>{$('repair').checked=true;edited();};
    if ($('back')) $('back').onclick=()=>selectAction(0);
    $('branches').hidden=no;
    if (no) return;
    renderRolls();
    $('alternatives').innerHTML=`<p>Compare the whole route after each possible first action. Select a row to inspect its rolls. Each later step adapts to the result.</p>`+
      table(['First action','Cost',plan.reveal?'Reach Well':'Finish','Target loss','Mean cost','Net gain',''],plan.actions.map((x,i)=>`
        <tr class="${i===view?'selected':''}"><td>${esc(x.name)}<small>${esc(x.note)}</small></td>
        <td class="num">${amount(x.fee)}</td><td class="num">${pct(x.p)}</td><td class="num ${x.risk?'red':''}">${pct(x.risk)}</td><td class="num">${amount(x.mean)}</td>
        <td class="${x.edge==null?'':x.edge>0?'mint':'red'} num">${gain(x.edge)}</td>
        <td><button class="tiny" data-action="${i}">View</button></td></tr>`).join(''));
    $('blocks').innerHTML=`<p>Each explicit modifier blocks every overlapping group. Tags describe the modifier and can overlap freely. Full sides and level filters remove additional tiers.</p>`+
      table(['Current affix','Blocks these groups','Tags','Tiers blocked'],spec.mods.map(id=>{
        const m=index.get(id);
        const count=pool.mods.filter(x=>x.level<=spec.level&&Crafter.prevents(m,x)).length;
        const extra=m.blocks?'<small>Also prevents later rolls of '+esc([...new Set(pool.mods.filter(x=>m.blocks.includes(x.family)).flatMap(x=>x.groups))].join(', '))+'</small>':'';
        return `<tr><td>${htmlMod(m)}</td><td>${esc(m.groups.join(', '))}${extra}</td><td>${esc(m.tags.join(', ')||'—')}</td><td>${count}</td></tr>`;
      }).join(''))+
      `<p>Eligible natural tier weights at this item level, before side caps and currency floors</p>`+
      table(['Side','Initial weight','After existing groups','Removed'],['prefix','suffix'].map(side=>{
        const natural=pool.mods.filter(m=>m.side===side&&m.level<=spec.level);
        const sum=rows=>rows.reduce((n,r)=>n+r.weight,0);
        const start=sum(natural), after=sum(natural.filter(m=>!spec.mods.some(id=>Crafter.prevents(index.get(id),m))));
        return `<tr><td>${side}</td><td>${start}</td><td>${after}</td><td>${start-after}</td></tr>`;
      }).join(''));
  }
  function renderRolls() {
    const a=plan?.actions?.[view];
    if (!a) return;
    const term=$('filter').value.trim().toLowerCase(), status=$('status').value;
    const priority=['Finish','Ready','Hit','Continue','Stop'];
    const rows=a.rows.map((r,i)=>({...r,i})).filter(r=>{
      if (status && status!==r.status) return false;
      const words=[r.add,r.remove].filter(Boolean).map(id=>{
        const m=index.get(id);return [m.name,m.text,m.side,'T'+m.tier,...m.tags,...m.groups].join(' ');
      }).join(' ').toLowerCase();
      return term.split(/\s+/).every(w=>words.includes(w));
    }).sort((a,b)=>priority.indexOf(a.status)-priority.indexOf(b.status)||b.prob-a.prob);
    $('rolls').innerHTML=`<p>${rows.length} of ${a.rows.length} rolls · ${pct(rows.reduce((s,r)=>s+r.prob,0))} combined. Record the actual outcome to replan.</p>`+
      table(['Roll','Odds','What to do next',''],rows.map(r=>{
        const m=index.get(r.add), gone=index.get(r.remove);
        return `<tr><td class="outcome">${gone?`<small class="red">Lose ${esc(gone.name)} · ${esc(gone.text)}</small>`:''}
          ${m?`${htmlMod(m)}<small>${esc(m.name)} · ${m.side} · lvl ${m.level}${r.fracture?' · fractured':''}${r.crafted?' · crafted':''}</small>`:'Remove only'}</td>
          <td class="num">${pct(r.prob)}<small>${r.weight?`${r.weight} / ${r.total}`:'Fixed'}${r.removals>1?` × 1/${r.removals}`:''}</small></td>
          <td class="next"><b class="${r.status}">${r.status}</b> ${r.p && r.status!=='Finish'?`· ${esc(r.next)}`:''}
          <small>${esc(r.why||`${pct(r.p)} to ${plan.reveal?'reach the Well':'finish'} · ${amount(r.mean)} expected`)}</small></td>
          <td><button class="tiny" data-roll="${r.i}">Record</button></td></tr>`;
      }).join(''));
  }
  function selectAction(i) {
    view=i;$('filter').value='';$('status').value='';tab('outcomes');renderPlan();
    show('play',true);
  }
  function tab(id) {
    for (const b of document.querySelectorAll('[data-tab]')) {
      $(b.dataset.tab).hidden=b.dataset.tab!==id;
      b.classList.toggle('active',b.dataset.tab===id);
    }
  }
  document.querySelectorAll('[data-tab]').forEach(b=>b.onclick=()=>tab(b.dataset.tab));
  $('status').onchange=renderRolls;
  $('filter').oninput=renderRolls;
  $('alternatives').onclick=e=>{if (e.target.dataset.action!=null) selectAction(+e.target.dataset.action);};
  function recordRow(i,a=currentAction(),roll) {
    if (!a?.rows[i]) return;
    const r={...a.rows[i],roll};
    activeCraft=true;
    const exact=Crafter.spiritCutoff(spec,index.get(r.add)) && Number.isFinite(roll);
    const text=[r.remove?'Lost '+index.get(r.remove).text:'',exact?'+'+roll+' Spirit':r.add?index.get(r.add).text:''].filter(Boolean).join(' · ');
    log.push({before:structuredClone(spec),name:a.name,fee:a.fee,text,stop:r.status==='Stop'});
    load(CraftRecovery.after(Crafter,pool,spec,r),'',null,'play');
    show('play',true);
  }
  $('rolls').onclick=e=>{
    if (e.target.dataset.roll!=null) recordRow(+e.target.dataset.roll);
  };
  function reviewCopy(item,starter=false) {
    activeCraft=!!starter;log=[];
    const {pool:name,base,level,rarity,mods,augments,fractures,crafted,warnings,lines}=item;
    const review=warnings.length || lines.length?{warnings,lines,starter,issues:item.issues}:null;
    if (starter) {
      // A starter changes only the starting state. Preserve the target and
      // require the new base to have all socket-bound modifiers it needs.
      const sockets=augments.length>spec.augments.length?augments:spec.augments;
      const keep=starter==='current'?spec.protected.filter(id=>mods.includes(id)):[];
      load({...spec,base,level,rarity,mods,rolls:item.rolls||{},augments:sockets,fractures,crafted,desecrated:item.desecrated||[],
        repair:true,usedPerfect:false,cycle:false,protected:keep,suggested:false,now:null,miss:null},'',draft?.lines.length?draft:review);
    } else {
      const origin={fractures,crafted,desecrated:item.desecrated||[],rolls:item.rolls};
      const spirit45=name==='Amulets' && mods.includes('1210') && item.rolls?.['1210']>=45;
      load({...blank(name),base,level,augments,targets:mods,origin,spirit45,copied:rarity!=='Normal',rare:rarity!=='Magic'},'',review);
    }
    $(lines.length?'review':'bench').scrollIntoView({block:lines.length?'center':'start'});
  }
  function pasteDialog(text='',error='',starter=false) {
    const current=starter==='current';
    const prompt=current?'Copy the Magic or Rare item you are working on with Ctrl+Alt+C. This keeps your targets, replaces the current modifiers and clears recorded steps. Check the locks and sockets after import.':
      starter?'Paste your identified blue starter for this same base. Its existing affixes and item level will be used.':
      'Copy the finished item with Ctrl+C in PoE2. Paste the English text here to use its tiers as targets. Ctrl+Alt+C helps separate hybrid modifiers.';
    modal(current?'Paste current item':starter?'Paste a blue starter':'Paste a target item',`<p>${prompt}</p>
      <textarea id="copied" placeholder="Item Class: One Hand Swords&#10;Rarity: Rare&#10;…" maxlength="65536" aria-label="Copied item text"></textarea>
      <div id="issue"></div><button class="primary full" id="read">${current?'Update current item':starter?'Use this blue base':'Use as target'}</button>`);
    $('copied').value=text;
    if (error) $('issue').innerHTML=warning(error);
    $('copied').focus();
    $('read').onclick=()=>{
      const item=CraftImport.parse($('copied').value,data,{target:!starter});
      if (item.error) { $('issue').innerHTML=warning(item.error); return; }
      if (starter && (item.rarity!=='Magic' && !(current && item.rarity==='Rare') || item.pool!==spec.pool || spec.base && item.base!==spec.base)) {
        $('issue').innerHTML=warning('Choose a Magic '+(current?'or Rare ':'')+'item on the same base as the target ('+(spec.base||spec.pool)+').');return;
      }
      if (current && item.rarity==='Rare' && spec.targets.includes('17747') && !item.augments.includes("Kolr's Hunt")) {
        $('issue').innerHTML=warning('Could not verify Kolr’s Hunt on this Rare. Copy the socketed gloves with Ctrl+Alt+C and include the Marksman rune line.');return;
      }
      if (starter && (!item.mods.length || item.lines.length || item.warnings.some(w=>/marked desecrated|item is fractured/i.test(w)))) {
        $('issue').innerHTML=warning('Could not verify each starter modifier. Copy with Ctrl+Alt+C to include fracture and desecration details.');return;
      }
      if (starter && spec.augments.some(n=>!item.augments.includes(n)) && item.augments.some(n=>!spec.augments.includes(n))) {
        $('issue').innerHTML=warning('The current item and target use different socket-bound augments. Choose a compatible starter.');return;
      }
      close();
      reviewCopy(item,starter);
    };
  }
  $('paste').onclick=()=>pasteDialog();
  $('pasteBlue').onclick=()=>pasteDialog('','',true);
  $('pasteCurrent').onclick=()=>pasteDialog('','','current');
  document.addEventListener('paste',e=>{
    if ($('modal').open || e.target?.isContentEditable) return;
    const text=e.clipboardData?.getData('text/plain');
    if (!text || !/^(item class|rarity):/i.test(text.trim())) return;
    if (/^(INPUT|TEXTAREA)$/.test(e.target?.tagName) && !e.target?.classList?.contains('craftQuery')) return;
    e.preventDefault();
    e.target?.blur?.();
    acceptPaste(text);
  });
  $('marketButton').onclick=()=>{
    const names=[...new Set(['Divine Orb',...Crafter.currencyNames(pool).filter(n=>!n.includes('Homogenising')||spec.homogeneous)])];
    function quote(name,prices) {
      const q=market.quotes?.[name];
      const unit=name==='Exalted Orb', automatic=unit?1:prices[name];
      const source=q?`${q.source} · ${new Date(q.at).toLocaleString()}`:'No quote';
      const info=overrides[name]?'Manual override':unit?'Fixed at 1 ex':automatic?source:q?'Expired · '+source:'No current quote';
      const price=overrides[name]??automatic, rate=divineRate();
      const label=name==='Divine Orb'?'Exalted Orbs per Divine Orb':price && rate?amount(price,rate):'';
      return {info:[label,info].filter(Boolean).join(' · '),hint:automatic?+automatic.toPrecision(6):'—'};
    }
    function refresh() {
      const prices=quoteMap();
      names.forEach((name,i)=>{
        const q=quote(name,prices);
        $('quote'+i).textContent=q.info;
        $('price'+i).placeholder=q.hint;
      });
    }
    const fresh=quoteMap();
    modal('Currency prices',`<p>Enter prices in Exalted Orbs (ex) for ${esc(market.league||'manual planning')}. Set the Divine Orb rate to convert all costs and sale values. Blank entries use fresh quotes only. Overrides last until you close or reload this page.</p>
      <input id="currencySearch" type="search" placeholder="Filter currencies…" aria-label="Currency search">
      <div class="choices">${names.map((name,i)=>{
        const q=quote(name,fresh);
        return `<label class="priceLine">${CraftArt.currency(name)}<span>${esc(name)}<small id="quote${i}">${esc(q.info)}</small></span>
          <input type="number" id="price${i}" min="0" step="any" data-price="${i}" placeholder="${q.hint}" ${name==='Exalted Orb'?'disabled':''} value="${overrides[name]??''}"></label>`;
      }).join('')}</div><div id="issue"></div>
      <div class="line"><button id="restore" class="text">Clear all overrides</button><button class="primary" id="apply">Apply prices</button></div>`,refresh);
    $('currencySearch').oninput=()=>{
      const term=$('currencySearch').value.trim().toLowerCase();
      document.querySelectorAll('[data-price]').forEach(el=>{
        el.parentElement.style.display=names[el.dataset.price].toLowerCase().includes(term)?'grid':'none';
      });
    };
    $('restore').onclick=()=>{overrides={};close();reprice();};
    $('apply').onclick=()=>{
      const inputs=names.map((_,i)=>$('price'+i));
      if (inputs.some(el=>el.validity.badInput || (el.value && !positive(el.valueAsNumber)))) {
        $('issue').innerHTML=warning('Enter a positive cost or leave the override blank.');return;
      }
      for (const el of inputs) {
        const key=names[el.dataset.price];
        if (el.value) overrides[key]=el.valueAsNumber;
        else delete overrides[key];
      }
      close();reprice();
    };
  };
  $('comps').onclick=()=>{
    modal('Price from comparable listings',`<p>Use three or more plausible listings for one outcome, separated by commas or lines. Add ex or div to each number. Exclude duplicates and outliers. Asking prices can overstate actual sales.</p>
      <div class="fields"><label class="field">Apply to<select id="destination"><option value="win">Finished</option><option value="now">Sell now</option><option value="miss">Failed exit</option></select></label>
      <label class="field">Discount for resale (%)<input id="discount" type="number" min="0" max="100" step="any" value="0"></label></div>
      <p id="divInfo"></p><textarea id="listings" placeholder="3 div, 990 ex, 3.5 div" aria-label="Listing prices"></textarea>
      <div id="stats"></div>`,summarize);
    function summarize() {
      const div=divineRate();
      $('divInfo').textContent=div?'1 div ≈ '+amount(div,null):'Enter amounts in ex or set the Divine Orb rate in Currency prices.';
      const raw=$('listings').value.split(/[,\n]+/).map(s=>s.trim()).filter(Boolean);
      const discounts=$('discount').valueAsNumber;
      const prices=raw.map(s=>{
        const m=s.match(/^(\d+(?:\.\d+)?)\s*(ex|div)$/i);
        return m ? (m[2].toLowerCase()==='div'?toEx(Number(m[1]),div??NaN):Number(m[1])) : NaN;
      }).sort((a,b)=>a-b);
      if (prices.length<3 || prices.some(x=>!Number.isFinite(x)||x<=0) || !(discounts>=0&&discounts<=100)) {
        $('stats').innerHTML='<p>Enter at least three positive prices with units and a discount from 0 to 100.</p>';return;
      }
      function quantile(q) {
        const pos=q*(prices.length-1), i=Math.floor(pos);
        return (prices[i]+(pos-i)*(prices[i+1]-prices[i]))*(1-discounts/100);
      }
      const low=quantile(.25), mid=quantile(.5);
      $('stats').innerHTML=`<p>${prices.length} listing prices after discount</p><div class="line">
        <button id="low">Use 25th percentile · ${amount(low)}</button><button id="mid">Use median · ${amount(mid)}</button></div>`;
      const use=value=>{
        if (div!==divineRate()) {summarize();return;}
        close();setValue($('destination').value,value);
      };
      $('low').onclick=()=>use(low);
      $('mid').onclick=()=>use(mid);
    }
    $('listings').oninput=summarize;$('discount').oninput=summarize;summarize();
  };
  $('trade').onclick=async()=>{
    let url='https://www.pathofexile.com/trade2';
    if (market.league&&spec.base&&typeof CompressionStream!=='undefined') {
      const query={status:{option:'securable'},type:spec.base,stats:[{type:'and',filters:[]}]};
      const zipped=new Blob([JSON.stringify(query)]).stream().pipeThrough(new CompressionStream('gzip'));
      const bytes=new Uint8Array(await new Response(zipped).arrayBuffer());
      const token=btoa(String.fromCharCode(...bytes)).replaceAll('+','-').replaceAll('/','_').replace(/=+$/,'');
      url+='/search/poe2/'+encodeURIComponent(market.league)+'/'+token;
    }
    modal('Check comparable listings',`<p>Check the same base, item level, sockets, fractures and other valuable modifiers. Apply these tier thresholds on the trade site.</p>
      ${spec.targets.map(id=>`<p>${htmlMod(index.get(id))}</p>`).join('')}
      <p>Use realistic net resale estimates for the current item, a finished item and a failed outcome. Exclude outliers and check listing age.</p>
      <a href="${esc(url)}" target="_blank" rel="noopener">Open official trade for ${esc(spec.base||'this league')} ↗</a>`);
  };
  function pin() {
    const a=plan.actions[0];
    const label=[spec.base||spec.pool,...spec.targets.map(k=>index.get(k).name)].join(' · ');
    modal('Save this craft',`<p>Save a comparison snapshot locally in this browser. Only selections and values are stored. Reload the craft to reprice it.</p>
      <label class="field">Name<input id="label" maxlength="100" value="${esc(label.slice(0,100))}"></label>
      <button class="primary full" id="save">Save comparison</button>`);
    $('save').onclick=()=>{
      saved.push({title:$('label').value||label,spec:structuredClone(spec),p:a?.p??0,edge:a?.edge??null,mean:a?.mean??null,
        well:!!plan.reveal,name:plan.stop?'Stop':a.name,date:new Date().toLocaleString()});
      saveBook();book();
    };
  }
  function book() {
    const entries=saved.map((s,i)=>({...s,i})).sort((a,b)=>(b.edge??-Infinity)-(a.edge??-Infinity)||b.p-a.p);
    modal('Saved crafts',`<p>${esc(market.league||'Offline')} · Historical estimates ranked by gain over selling now. ${unitRate()?'Stored ex values are shown at the current Divine rate. ':''}Load a craft to recalculate with current prices. Check the three sale values again.</p>
      ${!storageOK?warning('Browser storage unavailable. Saved crafts last only until this tab closes.'):''}
      ${saved.length?table(['Craft','Finish','Mean cost','Net gain',''],entries.map(s=>`
      <tr><td><button class="text" data-load="${s.i}">${esc(s.title)}</button><small>${esc(s.date)} · ${esc(s.name)}</small></td>
        <td>${s.well?'Reach Well · ':''}${pct(s.p)}</td><td>${amount(s.mean)}</td><td class="${s.edge>0?'mint':''}">${gain(s.edge)}</td>
        <td><button class="tiny" data-drop="${s.i}">Remove</button></td></tr>`).join('')):'<p>Use Save craft at the top of a plan to compare it here.</p>'}`,book);
  }
  $('compare').onclick=book;
  $('body').addEventListener('click',e=>{
    const {load:pick,drop}=e.target.dataset;
    if (pick!=null) {log=[];activeCraft=false;close();load(saved[pick].spec);}
    if (drop!=null) {saved.splice(+drop,1);saveBook();book();}
  });
  $('count').textContent=saved.length;
  if (typeof market.item==='string') {
    const item=CraftImport.parse(market.item,data,{target:true});
    if (item.error) {
      load(blank('One Hand Swords'));
      pasteDialog(market.item,item.error);
    } else reviewCopy(item);
  } else load(blank('One Hand Swords'));
  CraftSearch.init();
  if (market.handoff) CraftHandoff.start(market.handoff,text=>{
    if ($('modal').open || busyPlan) return false;
    acceptPaste(text,true,true);
    return true;
  });
  // An open offline file must not keep showing an expired profit recommendation.
  function updateAge() {
    if (activeCount!==usefulQuotes().length || inputRate!==unitRate()) reprice();
  }
  setInterval(updateAge,15000);
  document.addEventListener('visibilitychange',updateAge);

})();
