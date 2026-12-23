// English item copies are evidence for an editable draft. Never invent a tier
// from a stat name alone, or discard an unknown explicit as an empty slot.
const CraftImport = (() => {
  'use strict';
  const norm = text => text.trim().toLowerCase().replace(/\s+/g,' ')
    .replace(/[‘’]/g,"'").replace(/[“”]/g,'"').replace(/[‐–—−]/g,'-');
  const divider = line => /^-{3,}$/.test(line);
  const all = pool => [...new Map([...pool.mods,...(pool.replacements || []).map(r=>r.mod)].map(m=>[m.id,m])).values()];

  function baseOf(title, rarity, data) {
    const name = norm(title).replace(/^(superior|exceptional) /,'');
    const matches = [];
    for (const pool of data.pools) {
      for (const base of pool.bases) {
        const key = norm(base);
        if (key === name) matches.push({pool,base});
        else if (rarity === 'Magic' && (' '+name+' ').includes(' '+key+' ')) {
          const start = (' '+name+' ').indexOf(' '+key+' ');
          const before = name.slice(0,start).trim(), after = name.slice(start+key.length).trim();
          // A Magic title can name an augment-only affix. It identifies the
          // base, but only a separate rune line can unlock that affix pool.
          const known = (part,side) => !part || [...all(pool),...(pool.augments || []).flatMap(a=>a.mods)]
            .some(m=>m.side===side && norm(m.name)===part);
          if (known(before,'prefix') && known(after,'suffix')) matches.push({pool,base});
        }
      }
    }
    return matches.length===1 ? matches[0] : null;
  }

  function classMatches(label,pool) {
    const canonical = s => norm(s).replace(/-/g,' ').replace(/handed/g,'hand')
      .replace(/^focus$/,'foci').replace(/s$/,'');
    const actual = canonical(label);
    const expected = canonical(pool.name.split(' (')[0]);
    return actual === expected || (expected==='trarthan cannon' && actual==='crossbow') ||
      (expected==='grasping mail' && actual==='body armour') ||
      (actual==='shield' && ['tower shield','crest shield','targe','buckler'].includes(expected));
  }

  // Both fixed values (+4) and each separate interval (Adds (x-y) to (a-b))
  // must agree. A printed range disambiguates overlapping adjacent tiers.
  function stat(text, template) {
    const numbers = [];
    const value = template
      ? /\+?(?:\((\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)\)|(\d+(?:\.\d+)?))/g
      : /\+?(\d+(?:\.\d+)?)(?:\(\+?(\d+(?:\.\d+)?)-\+?(\d+(?:\.\d+)?)\))?/g;
    const pattern = norm(text).replace(/ - unscalable value$/,'').replace(value,(_,a,b,c)=>{
      numbers.push(template ? {low:+(a??c),high:+(b??c)} : {roll:+a,low:+b,high:+c});
      return '#';
    });
    return {pattern,numbers};
  }
  function matches(want,got) {
    return want.pattern===got.pattern && want.numbers.length===got.numbers.length &&
      want.numbers.every(({low,high},i)=>{
        const n=got.numbers[i];
        return n.roll>=low && n.roll<=high &&
          (!Number.isInteger(low) || !Number.isInteger(high) || Number.isInteger(n.roll)) &&
          (Number.isNaN(n.low) || (low===n.low && high===n.high));
      });
  }

  // A plain copy can show one hybrid or two unrelated affixes with exactly
  // the same lines. Only keep assignments shared by every complete reading.
  function resolve(rows, catalog, header) {
    if (!rows.length || rows.length>18) return [];
    const options = rows.map(()=>[]);
    for (const {mod,stats} of catalog) {
      if (header && (mod.side!==header.side || (header.name && norm(mod.name)!==header.name) ||
          (header.tier!=null && mod.tier!==header.tier) || stats.length!==rows.length)) continue;
      function pair(part,bits) {
        if (part===stats.length) {
          const choice = {mod,bits};
          for (let i=0;i<rows.length;i++) if (bits & (1<<i)) options[i].push(choice);
          return;
        }
        rows.forEach((row,i)=>{
          if (!(bits & (1<<i)) && matches(stats[part],row.stat)) pair(part+1,bits|(1<<i));
        });
      }
      pair(0,0);
    }
    let common=null, budget=512;
    function read(used, chosen) {
      if (--budget<0) return;
      const i=options.findIndex((opts,j)=>opts.length && !(used & (1<<j)));
      if (i<0) {
        common=common===null ? chosen : common.filter(c=>chosen.includes(c));
        return;
      }
      for (const c of options[i]) {
        if (!(used & c.bits)) read(used|c.bits,chosen.concat(c));
        if (budget<0 || common?.length===0) return;
      }
    }
    read(0,[]);
    return budget<0 ? [] : common || [];
  }

  // Read explicit pool changes before matching stats, even if the rune is
  // printed after the affected affix. A stat alone cannot identify a rune.
  function readAugments(lines,pool,warnings) {
    const names=new Set(), consumed=new Set(), choices=pool.augments || [];
    for (const line of lines) {
      const text=norm(line).replace(/\s*\((?:rune|enchant(?:ment)?|socketed|augment)\)$/,'')
        .replace(/ - unscalable value$/,'');
      const kind=text.match(/^can roll (.+?) modifiers\.?$/)?.[1];
      const named=text.match(/^\{\s*(?:rune|enchant(?:ment)?|socketed|augment)(?: modifier)?\s+"([^"]+)"/)?.[1]
        || text.match(/^(?:rune|socketed|augment):\s*(.+)$/)?.[1];
      const matches=choices.filter(a=>kind ? norm(a.kind)===kind : norm(a.name)===(named || text));
      if (!kind && !named && !matches.length) continue;
      if (!line.startsWith('{')) consumed.add(line);
      if (matches.length===1) names.add(matches[0].name);
      else warnings.add('Could not match the augment “'+line+'”. Verify the modifier pool before planning.');
    }
    if (names.size) warnings.add('Confirm that your starting base has '+[...names].join(' and ')+' socketed before rolling.');
    return {names:[...names],consumed};
  }

  function parse(text,data,{target=false}={}) {
    if (typeof text!=='string' || !text.trim() || text.length>65536)
      return {error:'Paste one English item copied in game.'};
    const input=text.split(/\r\n?|\n/).map(s=>s.trim()).filter(Boolean);
    const hasClass=/^item class:/i.test(input[0]);
    const match=input[+hasClass]?.match(/^rarity:\s*(normal|magic|rare)$/i);
    if (!match || input.length>250 || input.some(s=>s.length>1000) ||
        input.filter(s=>/^rarity:/i.test(s)).length!==1)
      return {error:'Paste one complete English Normal, Magic or Rare item.'};
    if (input.some(s=>/^unidentified(?: item)?$/i.test(s))) return {error:'Identify the item before copying its affixes.'};
    const flags=[...new Set(input.filter(s=>/^(?:corrupted|mirrored|sanctified|unmodifiable|cannot be modified)(?: item)?$/i.test(s)))];
    if (flags.length && !target) return {error:flags[0]+' items cannot be planned. Choose identified, modifiable gear.'};
    const rarity=match[1][0].toUpperCase()+match[1].slice(1).toLowerCase();
    const split=input.findIndex(divider);
    const titles=input.slice(+hasClass+1,split);
    if (split<0 || !titles.length || titles.length>2) return {error:'Item name or base is missing.'};
    const found=baseOf(titles[titles.length-1],rarity,data);
    if (!found) return {error:'No unambiguous base match. Select the equipment and affixes manually.'};
    const {pool,base}=found;
    if (hasClass && !classMatches(input[0].slice(11),pool)) return {error:'The item class and base do not match.'};
    const pos=input.findIndex(s=>/^item level:/i.test(s));
    const level=Number(input[pos]?.match(/^item level:\s*(\d{1,3})$/i)?.[1]);
    if (pos<=split || !level || level>100 || input.filter(s=>/^item level:/i.test(s)).length!==1)
      return {error:'A single Item Level from 1 to 100 is required.'};

    const warnings=new Set();
    const details=input.slice(pos+1).filter(s=>!/^note:/i.test(s));
    const {names:augments,consumed}=readAugments([...input.slice(split+1,pos),...details],pool,warnings);
    const active=augments.length ? (typeof Crafter!=='undefined' ? Crafter : require('./engine.js')).withAugments(pool,augments) : pool;
    const catalog=all(active).filter(m=>m.level<=level).map(mod=>({mod,stats:mod.text.split('\n').map(s=>stat(s,true))}));
    const result={pool:pool.name,base,level,rarity,augments,mods:[],fractures:[],crafted:[],warnings:[],lines:[]};
    if (target) {
      result.flags=flags;
      if (flags.length) warnings.add('This item is marked “'+flags.join(', ')+'” and cannot be modified. Use its affixes as targets on a separate modifiable base.');
    }
    const blocks=[];
    let block=null;
    for (const line of details) {
      if (divider(line)) { block=null; continue; }
      if (flags.includes(line) || consumed.has(line) || /^(?:fractured(?: item)?|split)$/i.test(line)) continue;
      if (!block?.header && /^grants skill: level \d+ /i.test(line)) continue;
      if (line.startsWith('{')) {
        block={header:line,lines:[]};
        blocks.push(block);
      } else if (!/\((?:rune|implicit|enchant(?:ment)?|socketed|augment)\)$/i.test(line)) {
        if (!block) { block={lines:[]}; blocks.push(block); }
        block.lines.push(line);
      }
    }
    for (const {header,lines} of blocks) {
      const full=norm(header || '');
      if (/^\{\s*(?:implicit|enchant(?:ment)?|rune|socketed|augment)\b/.test(full)) continue;
      const h=full.match(/^\{\s*(?:(fractured|crafted|essence) )?(prefix|suffix) modifier\b.*\}$/);
      const tier=full.match(/\btier:\s*(\d+)\b/);
      if (header && (!h || (full.includes('tier:') && !tier))) {
        result.lines.push(header,...lines);
        continue;
      }
      const meta=h && {side:h[2],name:full.match(/"([^"]*)"/)?.[1],tier:tier ? +tier[1] : null};
      const rows=lines.map(line=>({
        line, kind:line.match(/\((crafted|fractured)\)$/i)?.[1].toLowerCase() || h?.[1] || '',
        stat:stat(line.replace(/\s*\((crafted|fractured)\)$/i,''),false)
      }));
      if (!header) warnings.add('Plain stats can combine several modifiers. Verify all tiers and hybrid affixes with Ctrl+Alt+C.');
      const choices=resolve(rows,catalog,meta);
      let used=0;
      for (const {mod,bits} of choices) {
        const parts=rows.filter((r,i)=>bits & (1<<i));
        const kind=parts[0].kind;
        if (parts.some(r=>r.kind!==kind) || (h?.[1] && h[1]!==kind) || result.mods.includes(mod.id)) continue;
        result.mods.push(mod.id);
        if (kind==='fractured') result.fractures.push(mod.id);
        if (kind==='crafted' || kind==='essence' || mod.weight===0) result.crafted.push(mod.id);
        used|=bits;
      }
      if (header && !used) result.lines.push(header);
      rows.forEach((r,i)=>{if (!(used & (1<<i))) result.lines.push(r.line);});
    }
    if (rarity==='Normal' && result.mods.length) return {error:'Normal gear cannot have explicit affixes. Verify this copy.'};
    if (result.lines.length) warnings.add('Some lines were ambiguous, incomplete or unsupported. Account for each explicit modifier before planning.');
    if (result.crafted.length) warnings.add(target ? 'Check how to obtain the crafted target tiers. The new base starts without these crafts.'
      : 'Check each crafted modifier. Special sources may have different blocking and removal rules.');
    const fractured=input.some(s=>/^fractured(?: item)?$/i.test(s));
    if (target && (result.fractures.length || fractured))
      warnings.add('The copied fracture does not transfer to the starting base. Only its modifier tier is a target.');
    else if (!result.fractures.length && fractured)
      warnings.add('The item is fractured. Mark every locked modifier before continuing.');
    if (rarity!=='Normal' && !result.mods.length) warnings.add(target ? 'No explicit affixes matched. Select target tiers manually.'
      : 'No explicit affixes matched. Confirm the item state manually.');
    if (details.some(s=>!consumed.has(s) && /can roll .+ modifiers|additional crafted modifiers|additional (?:suffix|prefix)/i.test(s)))
      warnings.add('Check for altered modifier pools or slot limits. Special rules may change the odds.');
    result.warnings=[...warnings];
    return result;
  }
  return {parse};
})();
if (typeof module!=='undefined') module.exports = CraftImport;
