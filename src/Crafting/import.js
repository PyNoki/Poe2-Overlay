// English item copies are evidence for an editable draft. Never invent a tier
// from a stat name alone, or discard an unknown explicit as an empty slot.
const CraftImport = (() => {
  'use strict';
  const norm = text => text.trim().toLowerCase().replace(/\s+/g,' ')
    .replace(/[‘’ʼ]/g,"'").replace(/[“”]/g,'"').replace(/[‐‑‒–—−]/g,'-');
  // Some copies omit the possessive apostrophe in names ending in s.
  const affixName = text => norm(text).replace(/s'$/,'s');
  const divider = line => /^-{3,}$/.test(line);
  const engine = typeof Crafter!=='undefined' ? Crafter : require('./engine.js');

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
          const possible=[...engine.allMods(pool),...(pool.augments || []).flatMap(a=>a.mods)];
          const known = (part,side) => !part || possible.some(m=>m.side===side && affixName(m.name)===affixName(part));
          if (known(before,'prefix') && known(after,'suffix'))
            matches.push({pool,base,titleNames:{prefix:affixName(before),suffix:affixName(after)}});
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
      : /\+?(\d+(?:\.\d+)?)(?:\s*\(\s*\+?(\d+(?:\.\d+)?)\s*-\s*\+?(\d+(?:\.\d+)?)\s*\))?/g;
    const pattern = norm(text).replace(/\\n/g,' ')
      .replace(/^(warcries empower|attacks chain) an additional /,'$1 1 additional ')
      .replace(value,(_,a,b,c)=>{
      numbers.push(template ? {low:+(a??c),high:+(b??c)} : {roll:+a,low:+b,high:+c});
      return '#';
    }).replace(/# %/g,'#%').replace(/(# (?:cooldown use|additional attack|additional time))s$/,'$1');
    return {pattern,numbers};
  }

  function readHeader(line) {
    const full=norm(line);
    // Only accept known source labels. Read tags outside the quoted name,
    // so names such as "of the Essence" never count as an extra marker.
    const plain=full.replace(/"[^"]*"/g,'');
    if (!/^\{\s*(?:(?:fractured|desecrated|crafted|essence|alloy|explicit|prefix|suffix)\s+)+(?:modifier\b|(?=[(}]))/.test(plain)
        || !/\}$/.test(plain)) return null;
    const side=plain.match(/\b(prefix|suffix)\b/)?.[1];
    const name=full.match(/"([^"]+)"/)?.[1];
    const tier=plain.match(/\btier\s*:?\s*(\d+)\b/)?.[1] || plain.match(/\(\s*t(\d+)\s*\)/)?.[1];
    if ((!side && !name) || (/\btier\b/.test(plain) && !tier) || +tier===0) return null;
    return {side,name:name && affixName(name),tier:tier ? +tier : null,
      flags:plain.match(/\b(desecrated|crafted|fractured|essence|alloy)\b/g) || []};
  }
  function readRow(line) {
    const flags=[];
    let text=norm(line);
    // Advanced text can append a source annotation, an unscalable-value
    // annotation, or both. Keep the full original line for diagnostics.
    while (true) {
      const suffix=text.match(/\s*(?:\((desecrated|crafted|fractured|essence|alloy|augmented|unscalable value)\)|- (unscalable value|desecrated|crafted|fractured|essence|alloy))$/);
      if (!suffix) break;
      const flag=suffix[1] || suffix[2];
      if (flag!=='augmented' && flag!=='unscalable value') flags.push(flag);
      text=text.slice(0,suffix.index);
    }
    return {line,flags,stat:stat(text,false)};
  }
  function readRows(lines,patterns) {
    const rows=[];
    for (const line of lines) {
      let row=readRow(line);
      const previous=rows[rows.length-1];
      // A single long stat can wrap in the copied text. Never join two
      // independently recognized stats or the halves of a hybrid.
      if (previous && !patterns.has(previous.stat.pattern) && !patterns.has(row.stat.pattern)) {
        const joined=readRow(previous.line+'\n'+line);
        if (patterns.has(joined.stat.pattern)) { rows.pop(); row=joined; }
      }
      rows.push(row);
    }
    return rows;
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
  function resolve(rows, catalog, header, titleNames) {
    if (!rows.length || rows.length>18) return [];
    const options = rows.map(()=>[]);
    for (const {mod,stats} of catalog) {
      if (header && ((header.side && mod.side!==header.side) || (header.name && affixName(mod.name)!==header.name) ||
          (header.tier!=null && mod.tier!==header.tier) || stats.length!==rows.length)) continue;
      if (!header && titleNames && titleNames[mod.side]!==affixName(mod.name)) continue;
      function pair(part,bits) {
        if (part===stats.length) {
          const markers=[...(header?.flags || []),...rows.flatMap((r,i)=>bits & (1<<i) ? r.flags : [])];
          if ((markers.includes('alloy') && !mod.alloy) || (markers.includes('essence') && mod.alloy)) return;
          const crafted=markers.includes('crafted') || markers.includes('essence') || mod.alloy;
          if (crafted && (mod.abyss || markers.includes('desecrated'))) return;
          if (markers.includes('desecrated') && !mod.abyss && mod.weight===0) return;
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

  function diagnose(rows,meta,catalog,pool,level) {
    const row=rows[0];
    const name=meta?.name;
    const named=name ? catalog.filter(c=>affixName(c.mod.name)===name) : catalog;
    const candidates=named.filter(c=>!meta?.side || c.mod.side===meta.side);
    const subject=name ? '“'+(named[0]?.mod.name || name)+'”' : 'This modifier';
    if (!row) return subject+' has no stat line. Copy the whole item with Ctrl+Alt+C.';
    if (named.length && !candidates.length) return subject+' is listed on the opposite side. Check prefix and suffix.';
    const like=candidates.filter(c=>c.stats.some(s=>s.pattern===row.stat.pattern));
    const fit=like.filter(c=>c.stats.some(s=>matches(s,row.stat)));
    const eligible=fit.filter(c=>c.mod.level<=level);
    if (fit.length && !eligible.length)
      return subject+' needs item level '+Math.min(...fit.map(c=>c.mod.level))+' or higher. Check the copied item level.';
    if (meta && eligible.length && eligible.every(c=>c.stats.length!==rows.length))
      return subject+' has an unexpected number of stat lines. Copy every line of the modifier with Ctrl+Alt+C.';
    if (like.length && !fit.length)
      return 'The value or printed range does not fit '+(name?subject:'the available tiers')+'. Check the original roll and any scaling.';
    const rune=pool.augments?.find(a=>a.mods.some(m=>(!name || affixName(m.name)===name) &&
      m.text.split('\n').some(s=>matches(stat(s,true),row.stat))));
    if (!like.length && rune) return 'Check whether '+rune.name+' is socketed. Copy its rune line or select it manually.';
    if (!like.length)
      return 'No matching '+pool.name+' modifier. Check the base and any special source, then select the tier manually.';
    if (eligible.length>1) return 'More than one affix fits this line. Use Ctrl+Alt+C to distinguish '+
      [...new Set(eligible.slice(0,3).map(c=>c.mod.name+' T'+c.mod.tier))].join(' / ')+'.';
    return 'Check the tier, source and all lines of this modifier with Ctrl+Alt+C.';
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
    const {pool,base,titleNames}=found;
    if (hasClass && !classMatches(input[0].slice(11),pool)) return {error:'The item class and base do not match.'};
    const pos=input.findIndex(s=>/^item level:/i.test(s));
    const level=Number(input[pos]?.match(/^item level:\s*(\d{1,3})$/i)?.[1]);
    if (pos<=split || !level || level>100 || input.filter(s=>/^item level:/i.test(s)).length!==1)
      return {error:'A single Item Level from 1 to 100 is required.'};

    const warnings=new Set();
    const details=input.slice(pos+1).filter(s=>!/^note:/i.test(s));
    const {names:augments,consumed}=readAugments([...input.slice(split+1,pos),...details],pool,warnings);
    const active=augments.length ? engine.withAugments(pool,augments) : pool;
    const catalog=engine.allMods(active).map(mod=>({mod,stats:mod.text.split('\n').map(s=>stat(s,true))}));
    const eligible=catalog.filter(c=>c.mod.level<=level);
    const patterns=new Set(catalog.flatMap(c=>c.stats.map(s=>s.pattern)));
    const issues=[];
    const result={pool:pool.name,base,level,rarity,augments,mods:[],rolls:{},fractures:[],crafted:[],desecrated:[],warnings:[],lines:[]};
    if (target) {
      result.flags=flags;
      if (flags.length) warnings.add('This item is marked “'+flags.join(', ')+'” and cannot be modified. Use its affixes as targets on a separate modifiable base.');
    }
    const blocks=[];
    let block=null;
    for (const line of details) {
      if (divider(line)) { block=null; continue; }
      if (flags.includes(line) || consumed.has(line) || /^(?:(?:fractured|desecrated)(?: item)?|split)$/i.test(line)) continue;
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
      const meta=header && readHeader(header);
      if (header && !meta) {
        result.lines.push(header,...lines);
        issues.push('The modifier header is incomplete or unsupported. Copy its name, side and tier with Ctrl+Alt+C.');
        continue;
      }
      const rows=readRows(lines,patterns);
      let choices=resolve(rows,eligible,meta,titleNames);
      // The same modifier ID can have different ranks on different bases.
      // Only override a printed rank for a unique complete name + range match.
      if (!choices.length && meta?.name && meta.tier && rows.some(r=>r.stat.numbers.some(n=>Number.isFinite(n.low)))) {
        const retry=resolve(rows,eligible,{...meta,tier:null});
        if (retry.length===1 && retry[0].mod.tier!==meta.tier) {
          const m=retry[0].mod;
          choices=retry;
          warnings.add(m.name+' matches '+m.text.replace(/\n/g,' and ')+'. The copy shows T'+meta.tier+
            ' and the '+base+' uses T'+m.tier+'.');
        }
      }
      let used=0;
      for (const {mod,bits} of choices) {
        const parts=rows.filter((r,i)=>bits & (1<<i));
        const marks=new Set([...(meta?.flags || []),...parts.flatMap(r=>r.flags)]);
        if (result.mods.includes(mod.id)) continue;
        result.mods.push(mod.id);
        if (parts.length===1 && parts[0].stat.numbers.length===1) {
          const n=parts[0].stat.numbers[0];
          if (Number.isFinite(n.roll)) result.rolls[mod.id]=n.roll;
        }
        if (marks.has('fractured')) result.fractures.push(mod.id);
        if (marks.has('desecrated') || mod.abyss) {
          result.desecrated.push(mod.id);
          if (target) warnings.add(mod.abyss ? mod.name+' requires desecration.'
            : mod.name+' was desecrated on the copy. This tier can also roll normally.');
        } else if (marks.has('crafted') || marks.has('essence') || mod.weight===0) {
          result.crafted.push(mod.id);
          if (target) {
            const source=engine.resets(pool).find(r=>r.mod.id===mod.id);
            warnings.add(mod.alloy ? source.name+' is supported for resets only.'
              : mod.weight===0 && source ? 'Use '+source.name+' for '+mod.text.replace(/\n/g,' and ')+'.'
              : mod.name+' was crafted on the copy. Only its tier is a target.');
          }
        }
        used|=bits;
      }
      if (header && !used) result.lines.push(header);
      const unmatched=rows.filter((r,i)=>!(used & (1<<i)));
      if (unmatched.length || (header && !used)) {
        result.lines.push(...unmatched.flatMap(r=>r.line.split('\n')));
        if (header) issues.push(diagnose(unmatched,meta,catalog,pool,level));
        else for (const row of unmatched) issues.push(diagnose([row],null,catalog,pool,level));
      }
    }
    if (rarity==='Normal' && result.mods.length) return {error:'Normal gear cannot have explicit affixes. Verify this copy.'};
    if (issues.length) result.issues=issues;
    if (!target && result.crafted.length) warnings.add('The starting item already has a crafted modifier.');
    if (result.mods.includes('16684'))
      warnings.add('Sovereign Alloy increases displayed resistances. Check the underlying tiers before removing it.');
    if (!result.desecrated.length && input.some(s=>/^desecrated(?: item)?$/i.test(s)))
      warnings.add('The item is marked desecrated. Use Ctrl+Alt+C to identify the affected modifier.');
    const fractured=input.some(s=>/^fractured(?: item)?$/i.test(s));
    if (target && (result.fractures.length || fractured))
      warnings.add('The copied fracture does not transfer to the starting base.');
    else if (!result.fractures.length && fractured)
      warnings.add('The item is fractured. Mark every locked modifier before continuing.');
    if (rarity!=='Normal' && !result.mods.length && !result.lines.length) warnings.add(target ? 'No explicit affixes matched. Select target tiers manually.'
      : 'No explicit affixes matched. Confirm the item state manually.');
    if (details.some(s=>!consumed.has(s) && /can roll .+ modifiers|additional crafted modifiers|additional (?:suffix|prefix)/i.test(s)))
      warnings.add('Check for altered modifier pools or slot limits. Special rules may change the odds.');
    result.warnings=[...warnings];
    return result;
  }
  return {parse};
})();
if (typeof module!=='undefined') module.exports = CraftImport;
