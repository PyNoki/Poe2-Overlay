// English PoE2 trade stat labels -> distinct item-pool and affix-family tables.
// No page access. Input comes from the bundled, versioned crafting catalogue.
const TradeTiers = (() => {
  'use strict';
  const clean = s => String(s ?? '').normalize('NFKC').toLowerCase()
    .replace(/[’‘]/g, "'").replace(/[‐‑–—]/g, '-').replace(/\s+/g,' ').trim();
  const shape = s => clean(s)
    .replace(/\+\s*#/g, '#').replace(/#\s*%/g,'#%')
    .replace(/\barmor\b/g, 'armour').replace(/\b(?:metres?|meters?)\b/g, 'metres')
    .replace(/# charge per second$/,'# charges per second')
    .replace(/\bcritical strike chance\b/g, 'critical hit chance')
    .replace(/^inherent rage loss starts 1 second later$/, 'inherent rage loss starts # seconds later')
    .replace(/\bseconds? later\b/g, 'seconds later')
    .replace(/^(grenade skills fire|warcries empower|loads|attacks chain) an additional /,'$1 # additional ')
    .replace(/(# cooldown use|# additional (?:time|attack|bolt|projectile))s?$/, '$1');
  const gear = s => clean(s).replace(/^any /,'').replace(/[-_]/g,' ')
    .replace(/\b(?:1h|1 hand(?:ed)?|one handed)\b/g,'one hand')
    .replace(/\b(?:2h|2 hand(?:ed)?|two handed)\b/g,'two hand')
    .replace(/\barmor/g,'armour').replace(/\bscepter/g,'sceptre')
    .replace(/staves\b/g,'staff').replace(/s(?= \(|$)/g,'')
    .replace(/\b(foci|focu)\b/g,'focus').replace(/\s+/g,' ').trim();
  const stem = name => name.split(' (')[0];
  const any = s => !s || /^(any|all|any item|any category|any item category|any type|any base|any base type)$/i.test(s);

  function equipment(pools) {
    const aliases=new Map(), bases=new Map(), exact=new Map();
    const names=pools.map(p=>p.name);
    function register(index,key,name) {
      if (!index.has(key)) index.set(key,new Set());
      index.get(key).add(name);
    }
    for (const {name,bases:list} of pools) {
      register(exact,clean(name),name);
      for(const base of list) register(bases,clean(base),name);
      const add=(...labels)=>labels.forEach(s=>register(aliases,gear(s),name));
      const family=stem(name), slot=gear(family);
      add(name,family);
      if (name==='Grasping Mail') add('Body Armour');
      if (name==='Trarthan Cannon') add('Crossbow');
      if (slot==='body armour'||name==='Grasping Mail') add('Chest','armour.chest');
      if (/^(boot|helmet|glove|body armour|grasping mail)$/.test(slot)) {
        add('Armour','armour.'+slot,'armour.'+family);
      } else if (/^(quiver|tower shield|buckler|targe|crest shield|focus)$/.test(slot)) {
        add('Armour','Off Hand','Offhand','armour.'+slot.replace(' ',''));
        if (slot!=='quiver'&&slot!=='focus') add('Shield','armour.shield');
      } else if (/^(ring|amulet|belt)$/.test(slot)) {
        add('Accessory','Accessories','Jewellery','Jewelry','accessory.'+slot);
      } else {
        const one=/^(one hand |spear|flail|claw|dagger|wand|sceptre|trap)/.test(slot);
        add('Weapon','weapon.'+slot.replace(/ hand /,''),one?'One Hand Weapon':'Two Hand Weapon',
          one?'weapon.one':'weapon.two');
        if (/^(one|two) hand /.test(slot)) add(slot.split(' ')[2]);
        if (/^(staff|wand|sceptre)$/.test(slot)) add('Caster Weapon','weapon.caster');
        else if (/^(bow|crossbow|trarthan cannon)$/.test(slot)) add('Ranged Weapon','weapon.ranged');
        else if (slot!=='trap') add('Melee Weapon','weapon.melee',one?'One Hand Melee Weapon':'Two Hand Melee Weapon',
          one?'weapon.onemelee':'weapon.twomelee');
        if (slot==='quarterstaff') add('weapon.warstaff');
        if (name==='Trarthan Cannon') add('weapon.crossbow');
      }
    }
    function resolve({pool,category,base}={}) {
      const filters=[];
      if (!any(clean(pool))) filters.push(exact.get(clean(pool)));
      if (!any(clean(category))) filters.push(aliases.get(gear(category)));
      if (!any(clean(base))) filters.push(bases.get(clean(base)));
      // A mismatched or unknown base is never a wildcard.
      return names.filter(n=>filters.every(f=>f?.has(n)));
    }
    return {resolve,pools:names};
  }

  const number=/\+?(?:\((\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)\)|(\d+(?:\.\d+)?))/g;
  function parseLine(line) {
    const values=[];
    const display=line.replace(/^(grenade skills fire|warcries empower|loads|attacks chain) an additional /i,'$1 1 additional ')
      .replace(number,(_,lo,hi,fixed)=>{
        values.push([+(lo??fixed),+(hi??fixed)]);
        return '#';
      });
    if (!values.length) return null;
    // Trade compares the mean of the two damage endpoints. A trailing
    // constant such as "per 100 maximum Life" is never part of that mean.
    const average=/# to # .*damage/i.test(display);
    const count=average?2:1;
    if (values.slice(count).some(([a,b])=>a!==b)) return null;
    let i=0;
    const key=shape(display.replace(/#/g,()=>i++<count?'#':String(values[i-1][0])));
    const [min,max]=average?values[0].map((v,j)=>(v+values[1][j])/2):values[0];
    return {key,min,max,average};
  }

  const invert={increased:'reduced',reduced:'increased',faster:'slower',slower:'faster',more:'less',less:'more'};
  function query(label,kind) {
    let stat=clean(label);
    const tag=stat.match(/^\[?(explicit|fractured|crafted|essence|desecrated|pseudo|implicit|enchant|rune)\]?:?\s+/);
    if (tag) { stat=stat.slice(tag[0].length); kind=tag[1]; }
    kind=clean(kind)||'explicit';
    const local=stat.match(/\s*\((local|global)\)$/);
    if (local) stat=stat.slice(0,local.index);
    const key=shape(stat);
    const opposite=key.replace(/\b(increased|reduced|faster|slower|more|less)\b/,w=>invert[w]);
    // The site has separate filters for local and global versions of these
    // stats. In particular, a glove's speed value must never fill the weapon row.
    const split=/^(#% (increased|reduced) (attack speed|armour|evasion rating|block chance)|# to (accuracy rating|maximum energy shield|armour|evasion rating))$/.test(key);
    const scope=local?.[1] || (split?'global':'');
    return {key,opposite,kind,scope};
  }
  function isLocal(m,key) {
    const family=String(m.family);
    if (/^#% (?:increased|reduced) attack speed$/.test(key)) return ['31','757','760','741'].includes(family);
    if (key==='#% increased critical hit chance') return family==='33';
    if (key==='# to accuracy rating') return ['25','32','35'].includes(family);
    if (key==='#% increased spirit') return ['897','898'].includes(family);
    return m.groups?.some(g=>/^(?:BaseLocalDefences|LocalPhysical|DefencesPercent|IncreasedShieldBlock)/.test(g))
      || /^adds # to # \w+ damage$/.test(key);
  }
  function accepts(source,kind) {
    if (kind==='all') return true;
    if (kind==='crafted'||kind==='essence') return source==='Essence';
    // The Well also offers ordinary affix families, e.g. Marchioness'
    // on body armour. Preserve their natural tier numbering.
    if (kind==='desecrated') return source==='Desecrated'||source==='Explicit';
    if (kind==='explicit'||kind==='fractured') return source==='Explicit'||source.startsWith('Augment:');
    return false;
  }

  const melee1=['Spears','Flails','Daggers','Claws','One Hand Axes','One Hand Swords','One Hand Maces'];
  const melee2=['Quarterstaves','Talismans','Two Hand Axes','Two Hand Swords','Two Hand Maces'];
  const combined=[
    ['Melee weapons',[...melee1,...melee2]],['1H melee',melee1],['2H melee',melee2],
    ['Shields',['Tower Shields','Bucklers','Targes','Crest Shields']],
    ['Body Armours',['Body Armours','Grasping Mail']],['Crossbows',['Crossbows','Trarthan Cannon']]
  ];
  function describe(group) {
    const list=new Set(group.pools.length===1?group.pools:group.pools.map(stem));
    const classes=[];
    for (const [label,slots] of combined) {
      if (!slots.every(s=>list.has(s))) continue;
      for(const slot of slots) list.delete(slot);
      classes.push(label);
    }
    return [[...classes,...list].join(' / '),group.source==='Explicit'?'':group.source,group.side,
      group.hybrid?'Hybrid with '+group.hybrid:'',group.inverse?'Inverted':''].filter(Boolean).join(' · ');
  }
  function create(pools) {
    const catalogue=equipment(pools);
    const stats=new Map(), parsed=new Map();
    for(const pool of pools) {
      for(const m of pool.mods) {
        let lines=parsed.get(m.text);
        if (!lines) {
          lines=m.text.split(/\r?\n/).map(parseLine);
          parsed.set(m.text,lines);
        }
        lines.forEach((line,i)=>{
          if (!line) return;
          if (!stats.has(line.key)) stats.set(line.key,[]);
          const hybrid=lines.filter((other,j)=>i!==j&&other).map(other=>other.key).join(', ');
          stats.get(line.key).push({pool:pool.name,m,line,hybrid,local:isLocal(m,line.key)});
        });
      }
    }
    function lookup(label,options={}) {
      const {key,opposite,kind,scope}=query(label,options.kind);
      const pools=new Set(catalogue.resolve(options));
      const families=new Map();
      for(const stat of new Set([key,opposite])) {
        for(const {pool,m,line,hybrid,local} of stats.get(stat)||[]) {
          const origin=m.source||'Explicit';
          if (!pools.has(pool)||!accepts(origin,kind)||scope&&local!==(scope==='local')) continue;
          const source=kind==='desecrated'&&origin==='Explicit'?'Natural · Well':origin;
          const inverse=stat!==key;
          const id=[pool,source,m.family,hybrid,stat].join('|');
          if (!families.has(id)) families.set(id,{source,side:m.side,hybrid,inverse,
            average:line.average,pools:[pool],tiers:[]});
          families.get(id).tiers.push({tier:m.tier,name:m.name,level:m.level,text:m.text,
            min:inverse?-line.max:line.min,max:inverse?-line.min:line.max});
        }
      }
      // Merge equipment only when all ranks and their roll ranges agree.
      // An identical single line can belong to multiple distinct hybrids.
      const unique=new Map();
      for(const group of families.values()) {
        group.tiers.sort((a,b)=>a.tier-b.tier);
        const id=JSON.stringify([group.source,group.side,group.inverse,group.tiers]);
        if (unique.has(id)) unique.get(id).pools.push(...group.pools);
        else unique.set(id,group);
      }
      const weight=g=>(g.source==='Explicit'||g.source==='Desecrated'?0:4)+(g.inverse?2:0)+(g.hybrid?1:0);
      const groups=[...unique.values()].sort((a,b)=>weight(a)-weight(b)||b.pools.length-a.pools.length);
      const labels=groups.map(describe);
      groups.forEach((g,i)=>{
        g.label=labels[i];
        if (labels.indexOf(g.label)!==labels.lastIndexOf(g.label)) g.label+=' · '+g.tiers[0].name;
      });
      return groups;
    }
    return {...catalogue,lookup};
  }
  // Match the value Trade actually loaded, without expanding a threshold
  // into a full tier. An overlapping roll may have several valid sources.
  function infer(groups,[min,max]) {
    const hasMin=min!=='', hasMax=max!=='';
    if (!hasMin&&!hasMax) return [];
    const lo=Number(hasMin?min:max), hi=Number(hasMax?max:min);
    if (!Number.isFinite(lo)||!Number.isFinite(hi)||lo>hi) return [];
    const exact=[], hits=[], gaps=[];
    for (const group of groups) {
      for (const tier of group.tiers) {
        if (hasMin && hasMax && lo===tier.min && hi===tier.max) {
          exact.push({group,tier});
        } else if (lo===hi && lo>=tier.min && lo<=tier.max) {
          hits.push({group,tier});
        } else if (hasMin!==hasMax && group.average && Number.isInteger(lo)) {
          // An integer price filter can land between two half-point averages.
          // Use the first qualifying roll only if no tier contains the value.
          const edge=hasMin?tier.min:tier.max;
          if (edge===lo+(hasMin?0.5:-0.5) &&
              group.tiers.some(t=>hasMin?t.max<lo:t.min>lo))
            gaps.push({group,tier,gap:true});
        }
      }
    }
    // Keep custom two-sided ranges distinct from exact tier presets.
    return exact.length?exact:hits.length?hits:gaps;
  }
  return {create,infer};
})();
if(typeof module!=='undefined' && module.exports) module.exports=TradeTiers;
