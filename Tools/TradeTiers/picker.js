// Scope the picker to numeric stat rows. COUNT and weighted totals also have
// minmax inputs, but those are in the header, outside .filter-group-body.
const rowSelector='.search-advanced-pane.brown .filter-group-body .filter > .filter-body';
const slotClass='p2tt-slot', menuId='p2tt-menu';
if (document.getElementById('p2tt-style')) return;
const style=document.createElement('style');
style.id='p2tt-style';
style.textContent=`
.p2tt-slot{display:table-cell!important;width:1%!important;padding-left:3px;white-space:nowrap;vertical-align:middle}
.p2tt-slot>.p2tt-side,.p2tt-slot>.p2tt-open{vertical-align:middle}
.p2tt-slot>.p2tt-side{display:inline-block;box-sizing:border-box;width:22px;margin-right:4px;text-align:center;font:700 12px/20px "Segoe UI",sans-serif;border:1px solid #396775;border-radius:3px;background:#10262e;color:#9fe6fa;cursor:help}
.p2tt-slot>.p2tt-side[data-side=S]{background:#251d35;border-color:#615081;color:#dcc2ff}
.p2tt-slot>.p2tt-side[data-side=B]{background:#302613;border-color:#846933;color:#ffda86}
.p2tt-slot>.p2tt-open{box-sizing:border-box;display:inline-flex;align-items:center;justify-content:center;gap:6px;min-width:60px;height:30px;margin:0;padding:0 7px;background:#1e2124;border:1px solid #655638;border-radius:2px;cursor:pointer;color:#eed19a;font:600 12px/1 "Segoe UI",sans-serif}
.p2tt-open:after{content:"";border:4px solid transparent;border-bottom:0;border-top-color:currentColor}
.p2tt-slot>.p2tt-open[data-picked]{color:#a7e1ca;border-color:#41695f;background:#132d27}
.p2tt-slot>.p2tt-open[data-detected]{color:#b2def9;border-color:#40647a;background:#10242f}
.p2tt-slot>.p2tt-open[data-ambiguous]{color:#ffda91;border-color:#876837;background:#322615}
.p2tt-slot>.p2tt-open:hover,.p2tt-slot>.p2tt-open[aria-expanded=true]{background:#423623;border-color:#c69c55;color:#ffe3a6}
.p2tt-slot>.p2tt-open[data-preview]{color:#cec2ab;border-color:#514939;background:#191b1d}
.p2tt-bulk{display:flex;flex-wrap:wrap;align-items:center;gap:5px;padding:4px 0;margin:0 38px 3px;font:12px/1.3 "Segoe UI",sans-serif;color:#b9c6ce;color-scheme:dark}
.p2tt-bulk [hidden]{display:none!important}
.p2tt-bulk select,.p2tt-bulk button{box-sizing:border-box;cursor:pointer;background:#191e21;color:#e1e1da;border:1px solid #383e42;border-radius:3px;margin:0;min-width:0;height:28px;padding:0 6px;font:inherit}
.p2tt-bulk select:hover,.p2tt-bulk button:hover,.p2tt-bulk :focus-visible{border-color:#dfbd74;color:#ffe1aa}
.p2tt-bulk .p2tt-t1{margin-left:auto;background:#352a18;border-color:#81643a;color:#ffda93;font-weight:600;padding:0 10px}
.p2tt-bulk .p2tt-rank{color:#edcf96;border-color:#685335}
.p2tt-bulk .p2tt-gear{max-width:144px}
.p2tt-bulk .p2tt-restore{color:#9adecc;background:#142c28;border-color:#31554d}
.p2tt-bulk .p2tt-feedback:not(:empty){width:100%;text-align:right;color:#bdd8ce;padding-top:2px}
.p2tt-bulk .p2tt-feedback[data-skipped]{color:#edc589}
@media(max-width:620px){.p2tt-bulk{margin-inline:3px}}
#p2tt-menu,#p2tt-menu *{box-sizing:border-box}
#p2tt-menu{position:fixed;z-index:2147483646;display:flex;flex-direction:column;overflow:hidden;width:min(382px,calc(100vw - 16px));max-height:min(520px,calc(100vh - 16px));text-align:left;font:14px/1.35 "Segoe UI",system-ui,sans-serif;color:#f3ebdc;background:#121619;border:1px solid #806537;border-radius:6px;box-shadow:0 14px 34px #000c;color-scheme:dark}
#p2tt-menu [hidden]{display:none!important}
#p2tt-menu button{appearance:none;min-height:30px;text-align:left;font:inherit;cursor:pointer;margin:0;background:transparent;color:#eed09a;border:0;border-radius:3px;padding:5px 8px}
#p2tt-menu button:hover{background:#2b3032;color:white}
#p2tt-menu :focus-visible,.p2tt-open:focus-visible{outline:2px solid #e6b560;outline-offset:-2px}
#p2tt-menu header,#p2tt-menu footer{display:flex;align-items:center;justify-content:space-between;gap:8px;flex:none;position:static;margin:0;width:auto;background:#1c2124;padding:9px 12px;border:0}
#p2tt-menu header{border-bottom:1px solid #383431}
#p2tt-menu header strong{font-size:14px;color:#ffedce;line-height:1.35}
#p2tt-menu footer{padding:4px 8px;font-size:13px;border-top:1px solid #373d3f}
#p2tt-menu .p2tt-close{font-size:21px;line-height:1;color:#d8d1c7;padding:0 6px}
#p2tt-menu .p2tt-note{margin:8px 13px;color:#bbc5ca;font-size:12px}
#p2tt-menu .p2tt-warning{margin:6px 10px;padding:7px 9px;color:#f2d19b;background:#302616;border-left:2px solid #c6954b;font-size:13px}
#p2tt-menu .p2tt-choice:disabled{cursor:default;background:transparent}
#p2tt-menu .p2tt-body{overflow-y:auto;overscroll-behavior:contain;padding:4px 6px;min-height:46px}
#p2tt-menu .p2tt-filter{margin:0 10px 6px;height:33px;min-height:33px;color:white;background:#0a0c0e;border:1px solid #465057;border-radius:3px;font:inherit;padding:0 9px;width:calc(100% - 20px)}
#p2tt-menu .p2tt-group,#p2tt-menu .p2tt-choice{display:grid;gap:4px 9px;align-items:center;grid-template-columns:1fr auto;width:100%;padding:9px 8px;line-height:1.32;border-bottom:1px solid #293033}
#p2tt-menu .p2tt-group span{font-size:13px;color:#dce4e7}
#p2tt-menu .p2tt-group small{font-size:12px;color:#a9b6be;grid-column:1}
#p2tt-menu .p2tt-group b{font-size:13px;color:#f6ce88;grid-column:2;grid-row:1 / span 2}
#p2tt-menu .p2tt-choice{grid-template-columns:34px minmax(92px,auto) 1fr;color:#f1f4f4;padding:6px}
#p2tt-menu .p2tt-choice[aria-pressed=true]{background:#18352e}
#p2tt-menu .p2tt-choice[data-detected]{background:#173244;box-shadow:inset 3px 0 #71bce5}
#p2tt-menu .p2tt-match{color:#b2def9}
#p2tt-menu .p2tt-choice span{display:inline-block;background:#3c3225;color:#ffd692;padding:4px;text-align:center;font-size:12px;font-weight:650;border-radius:3px}
#p2tt-menu .p2tt-choice b{font-size:14px;font-variant-numeric:tabular-nums}
#p2tt-menu .p2tt-choice small{justify-self:end;text-align:right;font-size:12px;color:#b5c3c9}
#p2tt-menu .p2tt-choice em{font:12px/1.3 "Segoe UI",sans-serif;color:#b5c3c9;grid-column:2 / 4}
#p2tt-menu .p2tt-mode{display:flex;gap:3px;padding:3px;margin:1px 10px 3px;background:#090c0e;border-radius:4px;font-size:13px}
#p2tt-menu .p2tt-mode button{flex:1;text-align:center;color:#b8c2c9}
#p2tt-menu .p2tt-mode button[aria-pressed=true]{background:#433724;color:#ffdc9f}
#p2tt-menu button.p2tt-back{padding:3px 6px;margin:6px 7px 3px;font-size:13px}
@media(max-width:560px){.p2tt-slot>.p2tt-open{min-width:45px;padding:0 3px;gap:3px}}
`;
document.head.append(style);

let index, pools, current, pending=0, better=false;
const state=new WeakMap();
function node(tag,cls='',text='') {
  const el=document.createElement(tag);
  if (cls) el.className=cls;
  if (text) el.textContent=text;
  return el;
}
function button(cls,text,action) {
  const el=node('button',cls,text);
  el.type='button';
  el.addEventListener('click',e=>{e.preventDefault();e.stopPropagation();action();});
  return el;
}
function titleText(el) {
  if (!el) return '';
  const copy=el.cloneNode(true);
  copy.querySelectorAll('i.mutate-type,.filter-tip,.p2tt-slot').forEach(e=>e.remove());
  copy.querySelectorAll('br').forEach(br=>br.replaceWith(' '));
  return copy.textContent.replace(/\s*↵\s*/g,' ').replace(/\s+/g,' ').trim();
}
function selection(field) {
  if (!field) return '';
  const selected=field.querySelector('.multiselect__single, option:checked');
  return (selected?.textContent || (field.classList.contains('modified') &&
    field.querySelector('.multiselect__placeholder')?.textContent) || '').trim();
}
function context() {
  let category='';
  for (const row of document.querySelectorAll('.search-advanced-pane.blue .filter-property .filter-body')) {
    if (!/^(?:item )?category$/i.test(titleText(row.querySelector('.filter-title')))) continue;
    if (!row.closest('.filter.disabled')) category=selection(row.querySelector('.filter-select,select'));
    break;
  }
  const base=selection(document.querySelector('.search-bar .search-left .search-select'));
  // Unique names and arbitrary text searches are not inferred item bases.
  return {category,base:base && index.resolve({base}).length?base:''};
}
function read(body,scope) {
  const title=body.querySelector('.filter-title');
  const inputs=body.querySelectorAll('input.minmax');
  if (!title || inputs.length!==2 || body.closest('.filter-group-header,.filter-padded') ||
      body.querySelector('.filter-select-mutate')) return null;
  const [min,max]=inputs;
  const type=title.querySelector('i.mutate-type');
  const kind=type?.className.match(/\bmutate-type-([\w-]+)/)?.[1] || type?.textContent.trim() || 'explicit';
  const label=titleText(title);
  const disabled=min.disabled||max.disabled||min.readOnly||max.readOnly||!!body.closest('.filter.disabled');
  const signature=[label,kind,scope.base,scope.category].join('|');
  return {min,max,kind,label,disabled,signature};
}
function bounds(g,t,orBetter) {
  return [orBetter&&g.inverse?'':String(t.min),orBetter&&!g.inverse?'':String(t.max)];
}
function display(lo,hi) {
  return lo===''?'≤ '+hi:hi===''?'≥ '+lo:lo===hi?lo:lo+' – '+hi;
}
const values=s=>[s.min.value,s.max.value];
const same=(a,b)=>a.every((v,i)=>v===b[i] || (v!==''&&b[i]!==''&&+v===+b[i]));
// A tier selection sets numeric bounds. Both affix sides can still match.
function affixBadge(groups) {
  const prefix=groups.some(g=>g.side==='prefix');
  const suffix=groups.some(g=>g.side==='suffix');
  const code=prefix&&suffix?'B':prefix?'P':'S';
  const el=node('span','p2tt-side',code);
  el.dataset.side=code;
  el.setAttribute('aria-hidden','true');
  el.title={P:'Prefix',S:'Suffix',B:'Both · Can roll as a prefix or a suffix'}[code];
  const source=groups[0].source;
  if (source.startsWith('Augment: ') && groups.every(g=>g.source===source))
    el.title+=' · Requires '+source.slice('Augment: '.length);
  return el;
}
function selectionInfo(s) {
  const value=values(s);
  if (s.last && same(s.last.value,value)) return s.last;
  if (s.warning) return {};
  const hits=TradeTiers.infer(s.groups,value);
  if (!hits.length) return {};
  const ranks=[...new Set(hits.map(h=>h.tier.tier))].sort((a,b)=>a-b).map(n=>'T'+n);
  const group=hits.every(h=>h.group===hits[0].group)?hits[0].group:null;
  const exact=hits.every(h=>same(value,bounds(h.group,h.tier,false)));
  const gap=hits[0].gap;
  const caption=ranks.length>2?'T?':(gap?'≈':'')+ranks.join('/');
  const filter=value[0]===''?'Max '+value[1]:value[1]===''?'Min '+value[0]:display(...value);
  const ranges=hits.map(({tier:t})=>'T'+t.tier+' ('+display(String(t.min),String(t.max))+')');
  const detail=hits.length>2?ranks.join(' / '):[...new Set(ranges)].join(' or ');
  const description=filter+(gap?' falls between tiers. Nearest qualifying tier · ':
    ranks.length>1?' matches multiple tiers · ':' matches ')+detail;
  return {group,caption,description,hits,detected:!exact,ambiguous:ranks.length>1};
}
function badge(s) {
  const {caption,description,detected,ambiguous}=selectionInfo(s);
  const text=caption||'Tier';
  if (s.btn.textContent!==text) s.btn.textContent=text;
  s.btn.toggleAttribute('data-picked',!!caption&&!detected);
  s.btn.toggleAttribute('data-detected',!!detected);
  s.btn.toggleAttribute('data-ambiguous',!!ambiguous);
  s.btn.toggleAttribute('data-preview',s.disabled);
  s.btn.setAttribute('aria-label','Choose tier for '+s.label+(s.side?', '+s.side.title:'')+(caption?', '+caption:''));
  s.btn.title=(s.warning||s.label+' · '+(description||'Fill Min and Max'))+
    (s.disabled?' · Preview only. Enable this filter to apply a range.':'');
}
function detach(body,s) {
  if (current===s) closeMenu();
  s.slot.remove();
  state.delete(body);
}
function refresh() {
  pending=0;
  if (current && !current.body.isConnected) closeMenu();
  const bodies=document.querySelectorAll(rowSelector);
  if (!bodies.length) {syncBulk();return;}
  if (!index) {
    pools=readTierPools();
    index=TradeTiers.create(pools);
  }
  const scope=context();
  let mounted=false;
  for (const body of bodies) {
    let s=state.get(body);
    const fields=read(body,scope);
    if (s && (!fields || s.min!==fields.min || s.max!==fields.max || s.signature!==fields.signature || !s.slot.isConnected)) {
      detach(body,s);
      s=null;
    }
    if (!fields) continue;
    if (!s) {
      const {label,kind}=fields;
      let groups=index.lookup(label,{...scope,kind});
      let warning='';
      // Keep a known stat discoverable even if the search targets a base
      // that cannot roll it. Never substitute a different stat's ranges.
      if (!groups.length && (scope.base||scope.category)) {
        groups=index.lookup(label,{kind});
        if (groups.length) {
          warning='No matching range for '+(scope.base||scope.category)+'. Showing other equipment.';
          if (/^#% increased attack speed$/i.test(label) &&
              index.lookup(label+' (Local)',{...scope,kind}).length)
            warning='This is global Attack Speed. For weapon speed, use Attack Speed (Local).';
        }
      }
      if (!groups.length) continue;
      s={...fields,groups,scope,body,warning};
      const btn=button('p2tt-open','Tier',()=>current===s?closeMenu():openMenu(s));
      btn.setAttribute('aria-haspopup','dialog');
      btn.setAttribute('aria-expanded','false');
      s.btn=btn;
      const slot=s.slot=node('span',slotClass);
      // Other-equipment previews have no valid affix on the selected base.
      if (!warning) {
        s.side=affixBadge(groups);
        slot.append(s.side);
      }
      slot.append(btn);
      const first=[...body.children].find(el=>el===s.min || el.contains(s.min));
      if (!first) continue;
      body.insertBefore(slot,first.previousElementSibling?.classList.contains('sep')?first.previousElementSibling:first);
      state.set(body,s);
      mounted=true;
    }
    if (s.disabled!==fields.disabled && s===current) closeMenu();
    s.disabled=fields.disabled;
    badge(s);
  }
  syncBulk();
  if (mounted) followLoad();
}
function schedule() {
  if (!pending) pending=requestAnimationFrame(refresh);
}
// Trade sometimes restores .value after mounting the controls without an
// input event or attribute mutation. Recheck briefly on each load only.
let loadChecks=[];
function followLoad() {
  loadChecks.forEach(clearTimeout);
  loadChecks=[120,500,1500,4000].map(ms=>setTimeout(schedule,ms));
}

// The native number controls commit on change. A bubbling input event keeps
// listeners in sync. Stop if the page has meanwhile reused the row.
function commit(s,value,selection,undo=false) {
  const valid=()=>{
    const f=s.body.isConnected && read(s.body,context());
    return f && !f.disabled && f.signature===s.signature && f.min===s.min && f.max===s.max;
  };
  if (!valid()) {closeMenu();schedule();return;}
  const previous=values(s);
  closeMenu(true);
  for (const [i,input] of [s.min,s.max].entries()) {
    if (!valid()) {schedule();return;}
    if (input.value===value[i]) continue;
    input.value=value[i];
    input.dispatchEvent(new Event('input',{bubbles:true}));
    input.dispatchEvent(new Event('change',{bubbles:true}));
  }
  s.undo=undo?null:{value:previous,last:s.last};
  s.last=selection || null;
  badge(s);
  schedule();
  return true;
}

// Bulk changes share the single-row writer. Each row keeps its own damage
// average, tier numbering, direction and selected affix family.
const bars=new Map();
let batch=null;
function bulkRows(bar) {
  const root=bar.scope.value==='all'?bar.body.closest('.search-advanced-pane.brown'):bar.body;
  return [...root.querySelectorAll('.filter > .filter-body')].filter(body=>
    body.matches(rowSelector) && body.querySelectorAll('input.minmax').length===2 &&
    !body.closest('.filter-group-header, .filter-padded'));
}
function selectedFamily(s) {
  if (s.groups.length===1) return s.groups[0];
  const v=values(s);
  if (s.last && same(s.last.value,v)) return s.last.group;
  if (v.includes('')) return null;
  const matched=s.groups.filter(g=>g.tiers.some(t=>same(v,bounds(g,t,false))));
  return matched.length===1?matched[0]:null;
}
function bulkOptions(select,options) {
  const key=JSON.stringify(options);
  if (select.optionsKey===key) return;
  select.optionsKey=key;
  const previous=select.value;
  select.replaceChildren(...options.map(([v,label])=>new Option(label,v)));
  if (options.some(([v])=>v===previous)) select.value=previous;
}
function configure(bar) {
  const rows=bulkRows(bar).map(body=>state.get(body)).filter(s=>s&&!s.disabled&&!s.warning);
  const ranks=new Set(), gear=new Set();
  for (const s of rows) {
    const family=selectedFamily(s);
    for (const g of s.groups) {
      for (const t of g.tiers) ranks.add(t.tier);
      if (!family) for (const p of g.pools) gear.add(p);
    }
  }
  bulkOptions(bar.rank,[['','Other tier'],...[...ranks].sort((a,b)=>a-b).map(n=>[String(n),'T'+n])]);
  bulkOptions(bar.gear,[['','Equipment…'],...[...gear].sort().map(p=>[p,p])]);
  bar.gear.hidden=gear.size<2;
  if (bar.gear.hidden) bar.gear.value='';
  bar.restore.hidden=batch?.bar!==bar;
}
function feedback(bar,text,skipped=false) {
  bar.feedback.textContent=text;
  bar.feedback.toggleAttribute('data-skipped',skipped);
}
function applyBulk(bar,tier) {
  closeMenu();
  const plus=bar.mode.value==='better', caption='T'+tier+(plus?'+':'');
  const records=[], reasons=new Map();
  const skip=why=>reasons.set(why,(reasons.get(why)||0)+1);
  let sameCount=0;
  for (const body of bulkRows(bar)) {
    const s=state.get(body);
    if (body.closest('.filter-group.disabled, .filter.disabled, [hidden]') ||
        !body.getClientRects().length || s?.disabled) {skip('disabled or hidden');continue;}
    if (!s || s.warning) {skip(s?'different gear':'unsupported');continue;}
    let g=selectedFamily(s);
    if (!g && bar.gear.value) {
      const matches=s.groups.filter(x=>x.pools.includes(bar.gear.value));
      if (!matches.length) {skip('different gear');continue;}
      if (matches.length===1) g=matches[0];
    }
    if (!g) {skip('need a gear or row choice');continue;}
    const t=g.tiers.find(t=>t.tier===tier);
    if (!t) {skip('without T'+tier);continue;}
    const value=bounds(g,t,plus);
    const before=values(s);
    if (same(before,value)) {sameCount++;continue;}
    const previous={before,last:s.last,undo:s.undo};
    const selection={value,caption,description:g.label+' · '+display(...value),group:g};
    if (commit(s,value,selection)) records.push({s,previous,selection});
    else skip('changed on page');
  }
  if (records.length) {
    if (batch && batch.bar!==bar) {
      batch.bar.restore.hidden=true;
      feedback(batch.bar,'');
    }
    batch={bar,records};
    bar.restore.hidden=false;
  }
  const report=[records.length+' set to '+caption];
  if (sameCount) report.push(sameCount+' already set');
  for (const [why,count] of reasons) report.push(count+' '+why);
  feedback(bar,report.join(' · '),reasons.size>0);
}
function undoBulk(bar) {
  if (batch?.bar!==bar) return;
  const {records}=batch;
  batch=null;
  let restored=0;
  for (const {s,previous,selection} of records) {
    // A manual edit, different row choice or recycled Vue row wins over Undo.
    if (state.get(s.body)!==s || s.last!==selection || !same(values(s),selection.value) ||
        !s.body.isConnected || !s.body.getClientRects().length || s.body.closest('.filter-group.disabled')) continue;
    if (commit(s,previous.before,previous.last,true)) {
      s.undo=previous.undo;
      restored++;
    }
  }
  bar.restore.hidden=true;
  const skipped=records.length-restored;
  feedback(bar,restored+' restored'+(skipped?' · '+skipped+' changed or unavailable':''),!!skipped);
}
function makeBar(body) {
  const el=node('div','p2tt-bulk');
  const bar={body,el};
  el.setAttribute('role','group');
  el.setAttribute('aria-label','Bulk tier selection');
  for (const event of ['click','mousedown','input','change','keydown'])
    el.addEventListener(event,e=>e.stopPropagation());
  function select(cls,title,pairs=[]) {
    const field=node('select',cls);
    field.title=title;
    field.setAttribute('aria-label',title);
    bulkOptions(field,pairs);
    return field;
  }
  bar.scope=select('p2tt-scope','Filters to change',[['group','This group'],['all','All groups']]);
  bar.mode=select('p2tt-exact','Bulk range mode',[['exact','Exact tier'],['better','Tier or better']]);
  bar.gear=select('p2tt-gear','Equipment for rows without a chosen range');
  bar.rank=select('p2tt-rank','Apply another tier');
  const top=button('p2tt-t1','Make all T1',()=>applyBulk(bar,1));
  bar.restore=button('p2tt-restore','Undo bulk',()=>undoBulk(bar));
  bar.feedback=node('span','p2tt-feedback');
  bar.feedback.setAttribute('role','status');
  bar.scope.onchange=()=>{bar.gear.value='';feedback(bar,'');configure(bar);};
  bar.rank.onchange=()=>{
    const rank=Number(bar.rank.value);
    bar.rank.value='';
    if (rank) applyBulk(bar,rank);
  };
  el.append(bar.scope,bar.mode,bar.gear,top,bar.rank,bar.restore,bar.feedback);
  body.prepend(el);
  return bar;
}
function syncBulk() {
  const active=new Set();
  for (const body of document.querySelectorAll('.search-advanced-pane.brown .filter-group-body')) {
    if (!body.querySelector('.p2tt-slot')) continue;
    active.add(body);
    let bar=bars.get(body);
    if (!bar || bar.el.parentElement!==body) {
      body.querySelectorAll(':scope > .p2tt-bulk').forEach(el=>el.remove());
      bar=makeBar(body);
      bars.set(body,bar);
    }
    configure(bar);
  }
  for (const [body,bar] of bars) {
    if (active.has(body)) continue;
    bar.el.remove();
    bars.delete(body);
  }
  if (batch && !batch.bar.el.isConnected) batch=null;
}

function place() {
  if (!current) return;
  const {menu,btn}=current;
  if (!btn.isConnected||!btn.getClientRects().length) return closeMenu();
  const r=btn.getBoundingClientRect();
  const width=document.documentElement.clientWidth, height=window.innerHeight;
  if (r.bottom<=0 || r.top>=height) return closeMenu();
  const fit=(n,d,max)=>Math.max(8,Math.min(n,max-d-8));
  const below=r.bottom+5;
  const top=below+menu.offsetHeight<height || r.top<height/2 ? below : r.top-menu.offsetHeight-5;
  menu.style.left=fit(r.right-menu.offsetWidth+75,menu.offsetWidth,width)+'px';
  menu.style.top=fit(top,menu.offsetHeight,height)+'px';
}
function closeMenu(focus=false) {
  if (!current) return;
  const {menu,btn}=current;
  current=null;
  btn.setAttribute('aria-expanded','false');
  btn.removeAttribute('aria-controls');
  menu.remove();
  if (focus && btn.isConnected) btn.focus({preventScroll:true});
}
function openMenu(s) {
  closeMenu();
  current=s;
  const info=selectionInfo(s);
  const menu=s.menu=node('div');
  menu.id=menuId;
  menu.setAttribute('role','dialog');
  menu.setAttribute('aria-label','Tier ranges for '+s.label);
  s.btn.setAttribute('aria-expanded','true');
  s.btn.setAttribute('aria-controls',menuId);
  const heading=node('header');
  const exit=button('p2tt-close','×',()=>closeMenu(true));
  exit.setAttribute('aria-label','Close tier picker');
  heading.append(node('strong','',s.label),exit);
  const warnings=s.warning?[node('div','p2tt-warning',s.warning)]:[];
  if (info.detected) warnings.push(node('p','p2tt-note p2tt-match',info.description));
  const footer=node('footer');
  if (s.disabled) footer.append(node('span','','Preview only. Enable this filter to apply a tier.'));
  else footer.append(button('','Clear range',()=>commit(s,['',''])));
  if (s.undo && !s.disabled) {
    footer.append(button('','Undo',()=>commit(s,s.undo.value,s.undo.last,true)));
  }
  const list=node('div','p2tt-body');
  const note=text=>node('p','p2tt-note',text);
  const focusFirst=()=>{
    place();
    const el=list.querySelector('button[aria-pressed=true],button[data-detected]')||list.querySelector('button:not([hidden])');
    // Disabled preview choices cannot receive focus or catch Escape.
    (el && !el.disabled?el:exit).focus({preventScroll:true});
    if (el) list.scrollTop=Math.max(el.offsetTop-list.offsetTop-10,0);
  };
  function groups() {
    const filter=node('input','p2tt-filter');
    filter.type='search';
    filter.placeholder='Find equipment, base or affix…';
    filter.setAttribute('aria-label',filter.placeholder);
    const rows=s.groups.map(g=>{
      const entry=button('p2tt-group','',()=>tiers(g));
      const top=g.tiers[0];
      const [gear,...extra]=g.label.split(' · ');
      entry.title=g.pools.join(', ');
      entry.append(node('span','',gear),node('small','',extra.join(' · ')),
        node('b','','T'+top.tier+'  '+display(String(top.min),String(top.max))));
      const names=pools.filter(p=>g.pools.includes(p.name)).flatMap(p=>p.bases);
      const terms=[g.label,...g.pools,...names,...g.tiers.map(t=>t.name)].join(' ').toLowerCase();
      return {entry,terms};
    });
    const empty=note('No matching item or affix in these ranges.');
    empty.hidden=true;
    list.replaceChildren(...rows.map(r=>r.entry),empty);
    filter.oninput=()=>{
      const words=filter.value.toLowerCase().replace(/\bhanded\b/g,'hand').split(/[\s-]+/);
      rows.forEach(({terms,entry})=>entry.hidden=!words.every(k=>terms.includes(k)));
      empty.hidden=rows.some(row=>!row.entry.hidden);
      list.scrollTop=0;
      place();
    };
    menu.replaceChildren(heading,...warnings,note('Choose the equipment or affix for this range.'),filter,list,footer);
    place();
    filter.focus({preventScroll:true});
  }
  function tiers(g) {
    const many=s.groups.length>1;
    const scope=many?button('p2tt-back','‹  '+g.label,groups):note(g.label);
    scope.title=g.pools.join(', ');
    const modes=node('div','p2tt-mode');
    const exact=button('','Exact tier',()=>{better=false;draw();});
    const plus=button('','Tier or better',()=>{better=true;draw();});
    modes.append(exact,plus);
    function draw() {
      exact.setAttribute('aria-pressed',String(!better));
      plus.setAttribute('aria-pressed',String(better));
      list.replaceChildren(...g.tiers.map(t=>{
        const value=bounds(g,t,better), range=display(...value);
        const caption='T'+t.tier+(better?'+':'');
        const description=g.label+' · '+range;
        const entry=button('p2tt-choice','',()=>commit(s,value,{value,caption,description,group:g}));
        entry.disabled=s.disabled;
        entry.title=t.text+' · Item level '+t.level;
        entry.setAttribute('aria-pressed',String(same(value,values(s))));
        if (info.hits?.some(h=>h.group===g && h.tier===t) && !same(value,values(s))) {
          entry.setAttribute('data-detected','');
          entry.title+=' · '+info.description;
        }
        entry.append(node('span','',caption),node('b','',range),node('small','',t.name));
        if (g.average||g.hybrid) entry.append(node('em','',t.text.replace(/\n/g,' · ')));
        return entry;
      }));
      place();
    }
    const notes=[];
    if (g.average) notes.push('Min and Max use the average of both damage rolls. Adjacent tiers can overlap.');
    if (g.hybrid) notes.push('Trade checks the combined stat. Other modifiers can contribute to it.');
    if (g.inverse) notes.push('The trade filter uses the opposite wording, so these values are negative.');
    menu.replaceChildren(heading,...warnings,scope,modes,list,...notes.map(note),footer);
    draw();
    focusFirst();
  }
  menu.addEventListener('keydown',e=>{
    e.stopPropagation();
    if (e.key==='Escape') {e.preventDefault();closeMenu(true);return;}
    if (e.key==='Enter' && e.target.matches('input')) {
      e.preventDefault();
      const choices=list.querySelectorAll('button:not([hidden])');
      if (choices.length===1) choices[0].click();
      else choices[0]?.focus();
      return;
    }
    if (!['ArrowUp','ArrowDown'].includes(e.key)) return;
    e.preventDefault();
    const choices=[...list.querySelectorAll('button:not([hidden])')];
    const i=choices.indexOf(e.target), delta=e.key==='ArrowUp'?-1:1;
    choices[i<0?(delta>0?0:choices.length-1):(i+delta+choices.length)%choices.length]?.focus();
  });
  menu.addEventListener('click',e=>e.stopPropagation());
  document.body.append(menu);
  if (info.group || s.groups.length===1) tiers(info.group||s.groups[0]);
  else groups();
}
document.addEventListener('pointerdown',e=>{
  if (current && !current.menu.contains(e.target) && !current.btn.contains(e.target)) closeMenu();
},true);
document.addEventListener('focusin',e=>{
  if (current && !current.menu.contains(e.target) && !current.btn.contains(e.target)) closeMenu();
});
window.addEventListener('resize',place);
window.addEventListener('scroll',e=>{
  if (current && !current.menu.contains(e.target)) place();
},true);
function searchLoaded() {closeMenu();schedule();followLoad();}
window.addEventListener('popstate',searchLoaded);
window.addEventListener('pageshow',searchLoaded);
window.navigation?.addEventListener('currententrychange',searchLoaded);
function edited(e) {
  if (!e.target.matches?.('input.minmax')) return;
  const s=state.get(e.target.closest('.filter-body'));
  if (s && e.isTrusted) {s.last=null;s.undo=null;}
  schedule();
}
document.addEventListener('input',edited,true);
document.addEventListener('change',edited,true);

// Trade renders the base picker and advanced stat filters in sibling bars.
// Watch their common panel, leaving the live listing stream out of scope.
const panelSelector='.search-panel, .search-bar.search-advanced, .search-advanced-pane.brown';
let panel;
const observer=new MutationObserver(records=>{
  if (!panel?.isConnected) {
    if (panel || document.querySelector(panelSelector)) watch();
    return;
  }
  for (const r of records) {
    if (!panel.contains(r.target)) continue;
    const el=r.target.nodeType===1?r.target:r.target.parentElement;
    if (el?.closest('.p2tt-slot, .p2tt-bulk, .multiselect__content-wrapper')) continue;
    if (r.type==='attributes'&&!el.matches('.filter, .filter-group, .minmax, .multiselect, .mutate-type, .filter-title')) continue;
    schedule();
    break;
  }
});
function watch() {
  observer.disconnect();
  const stats=document.querySelector('.search-advanced-pane.brown');
  panel=stats?.closest('.search-panel') || stats?.closest('.search-bar') ||
    stats?.parentElement || document.querySelector(panelSelector);
  if (!panel) {
    closeMenu();
    bars.clear();
    batch=null;
    observer.observe(document.body,{childList:true,subtree:true});
    return;
  }
  observer.observe(panel,{subtree:true,childList:true,characterData:true,attributes:true,attributeFilter:['class','disabled','readonly','value']});
  for(let el=panel.parentElement;el;el=el.parentElement) observer.observe(el,{childList:true});
  schedule();
}
watch();
