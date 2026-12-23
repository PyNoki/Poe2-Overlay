// The native selects remain the source of truth. Filtering never changes
// the item, and only a deliberate choice dispatches a native change event.
const CraftSearch = (() => {
  'use strict';
  const fields=new WeakMap(), inputs=new WeakMap();
  let active,observer,serial=0;
  const element=(tag,cls)=>{
    const el=document.createElement(tag);
    el.className=cls;
    return el;
  };
  const normalize=s=>s.toLowerCase().normalize('NFKD').replace(/[\u0300-\u036f'’]/g,'')
    .replace(/\btier\s*(\d+)/g,'t$1').replace(/[^a-z0-9%]+/g,' ').trim();
  const hidden=opt=>opt.hidden || opt.parentElement?.hidden;
  const disabled=opt=>opt.disabled || opt.parentElement?.disabled;

  function reflect(field) {
    const {select,input,compact,box}=field;
    const text=select.selectedOptions[0]?.label || '';
    if (input.disabled!==select.disabled) input.disabled=select.disabled;
    if (box.hidden!==select.hidden) box.hidden=select.hidden;
    if (active?.field===field) return;
    const value=compact?text.split(' · ')[0]:select.value?text:'';
    if (input.value!==value) input.value=value;
    input.placeholder=text || 'Type to search…';
    input.title=(text?text+' · ':'')+'Type to search';
  }
  function enhance(select) {
    if (fields.has(select)) return reflect(fields.get(select));
    const compact=select.parentElement.classList.contains('tierSwitch');
    const box=element('span','craftCombo'+(compact?' compact':''));
    const input=element('input','craftQuery');
    const label=select.getAttribute('aria-label') || select.closest('label')?.firstChild.textContent.trim() || 'Choose an option';
    input.id=(select.id || 'craftField'+(++serial))+'Search';
    input.type='text';
    input.autocomplete='off';
    input.spellcheck=false;
    input.setAttribute('role','combobox');
    input.setAttribute('aria-autocomplete','list');
    input.setAttribute('aria-label',label);
    input.setAttribute('aria-expanded','false');
    input.setAttribute('aria-haspopup','listbox');
    const field={select,input,box,compact,label};
    fields.set(select,field);
    inputs.set(input,field);
    if (select.id) box.dataset.for=select.id;
    select.classList.add('craftNative');
    box.append(input);
    select.before(box);
    reflect(field);
  }
  function close() {
    if (!active) return;
    const {field,menu}=active;
    active=null;
    menu.remove();
    field.input.setAttribute('aria-expanded','false');
    field.input.removeAttribute('aria-controls');
    field.input.removeAttribute('aria-activedescendant');
    field.input.removeAttribute('style');
    reflect(field);
  }
  function sync() {
    if (typeof document==='undefined' || !document.createElement) return;
    const field=active?.field;
    if (field && (!field.select.isConnected || field.select.hidden || field.select.disabled || !field.box.getClientRects().length ||
        field.select.closest('dialog:not([open])'))) close();
    for (const select of document.querySelectorAll('select:not([multiple])')) enhance(select);
  }
  function focus(select) {
    const input=fields.get(select)?.input;
    (input || select).focus();
    if (input) open(inputs.get(input));
  }
  function place() {
    if (!active) return;
    const {field,menu,list}=active;
    const {box,input,compact}=field;
    const rect=box.getBoundingClientRect();
    const vp=window.visualViewport;
    const top=vp?.offsetTop || 0, left=vp?.offsetLeft || 0;
    const height=vp?.height || window.innerHeight, width=vp?.width || document.documentElement.clientWidth;
    if (!rect.width || rect.bottom<top || rect.top>=top+height) return close();
    const w=Math.min(width-16,Math.max(compact?350:280,rect.width));
    const x=Math.max(left+8,Math.min(rect.left,left+width-w-8));
    const above=rect.top-top, below=top+height-rect.bottom;
    const upward=below<210 && above>below;
    const h=compact?38:rect.height;
    const y=upward?rect.bottom-h:rect.top;
    if (compact) Object.assign(input.style,{position:'fixed',left:x+'px',width:w+'px',top:y+'px',height:h+'px'});
    list.style.maxHeight=Math.max(56,Math.min(300,(upward?y-top:top+height-y-h)-50))+'px';
    menu.style.width=w+'px';
    menu.style.left=x+'px';
    menu.style.top=(upward?y-menu.offsetHeight-4:y+h+4)+'px';
  }
  function highlight(pos) {
    const {field,list,choices}=active;
    choices[active.pos]?.row.classList.remove('current');
    active.pos=pos;
    if (!choices[pos]) return field.input.removeAttribute('aria-activedescendant');
    const {row}=choices[pos];
    row.classList.add('current');
    field.input.setAttribute('aria-activedescendant',row.id);
    const offset=row.offsetTop;
    if (offset<list.scrollTop) list.scrollTop=offset;
    else if (offset+row.offsetHeight>list.scrollTop+list.clientHeight)
      list.scrollTop=offset+row.offsetHeight-list.clientHeight;
  }
  function filter() {
    const {field,list,status}=active;
    const {select,input}=field;
    const query=normalize(input.value), words=query.split(' ');
    const tier=query.match(/^t?\s*(\d+)$/)?.[1];
    const matches=[];
    for (const option of select.options) {
      if (hidden(option)) continue;
      const text=option.label;
      if (query && !option.value && /^(choose|search|select|no match)/i.test(text)) continue;
      const name=normalize(text);
      const search=[name,normalize(option.dataset.search || ''),/^p /.test(name)?'prefix':/^s /.test(name)?'suffix':''].join(' ');
      if (!words.every(w=>search.includes(w))) continue;
      const priority=!query?0:tier && name.split(' ')[0]==='t'+tier?-1:name.startsWith(query)?0:name.includes(query)?1:2;
      matches.push({option,text,priority});
    }
    matches.sort((a,b)=>a.priority-b.priority);
    list.replaceChildren();
    const choices=active.choices=[];
    let lastGroup;
    for (const {option,text} of matches) {
      const group=option.parentElement.label;
      if (group && group!==lastGroup) {
        const header=element('div','craftGroup');
        header.textContent=group;
        header.setAttribute('role','presentation');
        list.append(header);
      }
      lastGroup=group;
      const row=element('div','craftOption');
      row.setAttribute('role','option');
      row.setAttribute('aria-selected',String(option.selected));
      row.textContent=text;
      if (group) row.setAttribute('aria-label',group+' · '+text);
      if (disabled(option)) row.setAttribute('aria-disabled','true');
      else {
        row.id=list.id+'-'+option.index;
        row.dataset.pos=String(choices.length);
        choices.push({option,row});
      }
      list.append(row);
    }
    status.textContent=matches.length?`${matches.length} option${matches.length===1?'':'s'} · ${query?'Enter to select':'Type to filter'}`:'No matches. Try another search.';
    list.scrollTop=0;
    place();
    if (!active) return;
    const current=query?-1:choices.findIndex(c=>c.option.selected);
    highlight(choices.length?Math.max(0,current):-1);
  }
  function open(field) {
    if (active?.field===field || field.select.disabled) return;
    close();
    const {input,label}=field;
    const menu=element('div','craftMenu'), list=element('div','craftList'), status=element('div','craftStatus');
    list.id=input.id+'Options';
    list.setAttribute('role','listbox');
    list.setAttribute('aria-label',label);
    status.setAttribute('role','status');
    menu.append(status,list);
    (input.closest('dialog') || document.body).append(menu);
    active={field,menu,list,status,pos:-1};
    input.value='';
    input.placeholder='Type to search…';
    input.setAttribute('aria-controls',list.id);
    input.setAttribute('aria-expanded','true');
    menu.onmousedown=e=>e.preventDefault();
    list.onclick=e=>{
      const row=e.target.closest('[data-pos]');
      if (row && active?.list===list) commit(+row.dataset.pos);
    };
    filter();
  }
  function commit(pos) {
    const {field,choices}=active;
    const {select}=field;
    const option=choices[pos]?.option;
    if (!option || disabled(option) || hidden(option) || select.disabled ||
        !select.isConnected || option.closest('select')!==select) return;
    const changed=!option.selected;
    select.selectedIndex=option.index;
    close();
    // Choosing even the displayed tier in the modifier dialog adds it.
    if (changed || select.hasAttribute('data-pick-tier'))
      select.dispatchEvent(new Event('change',{bubbles:true}));
    sync();
  }
  function keyboard(e) {
    const field=inputs.get(e.target);
    if (!field || e.isComposing) return;
    if (e.key==='Escape' && active) {
      e.preventDefault();
      e.stopPropagation();
      return close();
    }
    if (e.key==='Tab') return close();
    const arrow=e.key==='ArrowDown' || e.key==='ArrowUp';
    if (active?.field!==field) {
      if (arrow || e.key==='Enter') e.preventDefault();
      if (arrow || e.key==='Enter' || (e.key.length===1 && !e.altKey && !e.ctrlKey && !e.metaKey)) open(field);
      return;
    }
    if (e.key==='Enter') {
      e.preventDefault();
      commit(active.pos);
    } else if (arrow) {
      e.preventDefault();
      highlight(Math.min(active.choices.length-1,Math.max(0,active.pos+(e.key==='ArrowDown'?1:-1))));
    }
  }
  function init() {
    if (observer || typeof document==='undefined' || typeof MutationObserver==='undefined') return;
    sync();
    observer=new MutationObserver(records=>{
      // Ignore our own list rendering. Dynamic roll and tier controls
      // are replaced as a unit after each recalculation.
      if (records.every(r=>r.target.closest?.('.craftMenu,.craftCombo'))) return;
      sync();
      if (active && records.some(r=>active.field.select.contains(r.target))) filter();
    });
    observer.observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['disabled','hidden','open','selected']});
    for (const type of ['focusin','click']) document.addEventListener(type,e=>{
      const field=inputs.get(e.target);
      if (field) open(field);
    });
    document.addEventListener('focusout',e=>{if (e.target===active?.field.input) close();});
    // Pasting plain text, dictation and mobile keyboards can produce
    // an input event without a preceding printable key.
    document.addEventListener('input',e=>{
      const field=inputs.get(e.target);
      if (!field) return;
      if (active?.field!==field) {
        const typed=e.target.value;
        open(field);
        if (!active) return;
        e.target.value=typed;
      }
      filter();
    });
    document.addEventListener('keydown',keyboard);
    document.addEventListener('change',e=>{if (fields.has(e.target)) sync();});
    document.addEventListener('scroll',e=>{if (active && e.target!==active.list) place();},true);
    window.addEventListener('resize',place);
    window.visualViewport?.addEventListener('resize',place);
  }
  return {init,sync,focus};
})();
