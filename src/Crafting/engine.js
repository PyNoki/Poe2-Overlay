// Pure, deterministic finite-horizon planner. Also runs in a browser worker and in Node tests.
const Crafter = (() => {
  'use strict';
  const sides = ['prefix','suffix'];
  const direction = ['Sinistral','Dextral'];
  const orbNames = ['Orb of Transmutation','Orb of Augmentation','Regal Orb','Exalted Orb','Chaos Orb'];
  const grades = ['', 'Greater ', 'Perfect '];
  const omen = (side, type) => 'Omen of ' + direction[side] + ' ' + type;
  const sameGroup = (a,b) => a.family === b.family || a.groups.some(g => b.groups.includes(g));
  // Some spell-level prefixes change later spawn eligibility only in one direction.
  const prevents = (held,roll) => sameGroup(held,roll) || !!held.blocks?.includes(roll.family);
  const meets = (a,b) => a.family === b.family && a.tier <= b.tier;
  const resets = pool => [...(pool.replacements || []),...(pool.cycleReplacements || [])];
  const allMods = pool => [...new Map([...pool.mods, ...resets(pool).map(r => r.mod),
    ...(pool.desecrated || [])].map(m => [m.id,m])).values()];
  const essenceOnly = m => m?.weight===0 && !m.abyss;
  const boneType = pool => /Amulet|Ring|Belt/.test(pool.name)?'Collarbone':
    /Armour|Mail|Helmet|Glove|Boot|Shield|Buckler|Targe|Foci/.test(pool.name)?'Rib':'Jawbone';
  // A tier is enough to forecast an ordinary action. To confirm an actual
  // item, also check the requested source and the workshop's numeric cutoff.
  const spiritCutoff=(spec,m)=>spec.spirit45 && spec.pool==='Amulets' && m?.id==='1210';
  const matches=(spec,m,t)=>meets(m,t) &&
    (!spiritCutoff(spec,t) || m.id!=='1210' || spec.rolls?.[m.id]>=45) &&
    (!(t.abyss || t.id===spec.well) || m.abyss || spec.desecrated?.includes(m.id));
  // Reserve a reveal for 45+ Spirit so natural T2 weights do not imply
  // that every 43–46 roll pays the finished price. Keep a natural 45+ hit.
  function wellTarget(spec,source) {
    const target=spec.targets.map(id=>source.get(id)).find(m=>m?.abyss || m?.id===spec.well || spiritCutoff(spec,m));
    if (!target) return null;
    const existing=spec.mods.find(id=>matches(spec,source.get(id),target));
    return existing?null:target;
  }
  // Kolr's Hunt rolls were observed at the Well on gloves. Only include
  // the active Marksman tiers, without assuming this for every socket.
  function wellMods(pool) {
    if (!pool.nativeMods) return pool.mods;
    const ids=new Set(pool.nativeMods.map(m=>m.id));
    const hunt=pool.augments.find(a=>a.name==="Kolr's Hunt");
    for (const m of hunt?.mods || []) ids.add(m.id);
    return pool.mods.filter(m=>ids.has(m.id));
  }
  function wellOptions(pool,spec,target,held,prices) {
    const type=boneType(pool), side=sides.indexOf(target.side), slots=caps(pool,spec.base,'Rare').slice();
    for (const m of held) slots[sides.indexOf(m.side)]--;
    if (slots[side]<=0 || held.some(x=>x.abyss || spec.desecrated?.includes(x.id) || prevents(x,target))) return null;
    const force=slots[1-side]>0?omen(side,'Necromancy'):null;
    function cost(items) {
      return items.every(n=>Number.isFinite(prices[n]) && prices[n]>0)?items.reduce((v,n)=>v+prices[n],0):null;
    }
    const bones=['Preserved'];
    if (spec.level<=64) bones.push('Gnawed');
    if (spec.level>=40 && target.level>=40) bones.push('Ancient');
    const options=bones.map(name=>{
      const bone=name+' '+type, items=force?[force,bone]:[bone];
      return {bone,items,fee:cost(items)};
    });
    const reset=['Omen of Light','Orb of Annulment'];
    return {force,options,
      echoes:cost(['Omen of Abyssal Echoes']),reset,resetFee:cost(reset)};
  }
  // Always derive the active roll table from the base pool. Repeated selections
  // must not add weight, and disabling a rune must remove every tier it unlocked.
  function withAugments(pool, names=[]) {
    if (!pool?.augments?.length) return pool;
    const extra = pool.augments.filter(r=>names.includes(r.name)).flatMap(r=>r.mods);
    const native = pool.nativeMods || pool.mods;
    return {...pool,nativeMods:native,mods:[...new Map([...native,...extra].map(m=>[m.id,m])).values()]};
  }
  function caps(pool, base, rarity) {
    if (rarity === 'Normal') return [0,0];
    const rare = pool.caps?.[base] || (/^(Ruby|Emerald|Sapphire|Diamond|.*Jewel)s?$/i.test(pool.name) ? [2,2] : [3,3]);
    return rarity === 'Magic' ? (pool.caps?.[base] ? rare.map(n => Math.max(0,n-2)) : [1,1]) : rare.slice();
  }
  function marks(pool) {
    if (/Jewel|^(Ruby|Emerald|Sapphire|Diamond)s?$/i.test(pool.name)) return ['Raw Bloodstone'];
    if (/Amulet|Ring/i.test(pool.name)) return ['Vermilion Gold','Auric Gold','Eternal Gold'];
    if (/Armour|Mail|Helmet|Glove|Boot|Shield|Buckler|Targe|Focus|Foci|Belt/i.test(pool.name))
      return ['Scarlet Hide','Incurable Hide','Undying Hide'];
    return ['Crimson Iron','Sanguine Iron','Sovereign Iron'];
  }
  function currencyNames(pool) {
    const names = orbNames.flatMap(n => grades.map(g => g+n));
    names.push('Orb of Annulment','Omen of Whittling','Omen of Homogenising Exaltation','Omen of Homogenising Coronation');
    names.push('Omen of Light','Omen of Abyssal Echoes','Omen of Greater Exaltation',...['Gnawed','Preserved','Ancient'].map(g=>g+' '+boneType(pool)));
    if (pool.name==='Amulets') names.push('Adaptive Catalyst','Omen of Catalysing Exaltation');
    for (const type of ['Exaltation','Annulment','Erasure','Crystallisation','Necromancy'])
      for (let i=0;i<2;i++) names.push(omen(i,type));
    return [...new Set([...names, ...marks(pool), ...(pool.essences || []).map(r => r.name),
      ...resets(pool).map(r => r.name)])];
  }
  function check(pool, spec) {
    if (!pool || /Flask|Charm|Tablet|Waystone/i.test(pool.name)) return 'Choose supported equipment.';
    if (spec.augments?.some(name=>!pool.augments?.some(r=>r.name===name)))
      return 'Choose a socketed augment that works on this base.';
    if (spec.augments) pool = withAugments(pool,spec.augments);
    if (spec.base && !pool.bases.includes(spec.base)) return 'Choose a base that belongs to this modifier pool.';
    if (!Number.isInteger(spec.level) || spec.level < 1 || spec.level > 100) return 'Enter an item level from 1 to 100.';
    if (!['Normal','Magic','Rare'].includes(spec.rarity)) return 'Only identified, modifiable Normal, Magic or Rare gear is supported.';
    if (spec.locked) return 'This item cannot be modified. Start with an eligible base.';
    if (pool.caps?.[spec.base] && spec.rarity!=='Rare')
      return 'Modified-slot jewellery is supported at Rare rarity only. Verify the actual affix limits first.';
    const source = new Map(allMods(pool).map(m => [m.id, m]));
    const desecrated=spec.mods.filter(id=>source.get(id)?.abyss || spec.desecrated?.includes(id));
    if (desecrated.length>1 || spec.targets.filter(id=>source.get(id)?.abyss || id===spec.well || spiritCutoff(spec,source.get(id))).length>1)
      return 'Choose one Well of Souls modifier. Only one desecration can remain on this item.';
    if (spec.spirit45 && spec.pool==='Amulets' && spec.targets.includes('1210') && spec.mods.includes('1210') &&
        ![43,44,45,46].includes(spec.rolls?.['1210']))
      return 'Confirm the actual T2 Spirit roll (43–46) in Current modifiers before continuing.';
    if (desecrated.length && spec.rarity!=='Rare') return 'Desecration requires a Rare item.';
    if (desecrated.some(id=>spec.fractures?.includes(id) || spec.crafted?.includes(id) || essenceOnly(source.get(id))))
      return 'A desecrated modifier cannot be fractured or take a crafted slot.';
    if (spec.well && !spec.targets.includes(spec.well)) return 'Choose a target for the Well of Souls.';
    if (spec.targets.some(id=>source.get(id)?.alloy))
      return 'Alloy modifiers are supported as reset crafts only. Remove the alloy from the target to plan the other modifiers.';
    if (spec.well && essenceOnly(source.get(spec.well))) return 'A Perfect essence cannot be selected as a Well of Souls roll.';
    if (spec.rarity!=='Rare' && spec.mods.some(id=>essenceOnly(source.get(id))))
      return 'Perfect essence affixes require a Rare item.';
    if (spec.targets.filter(id=>essenceOnly(source.get(id))).length>1)
      return 'Select only one Perfect essence finish.';
    if ((spec.fractures || []).some(id => !spec.mods.includes(id))) return 'Check the fractured affixes.';
    if ((spec.crafted || []).some(id => !spec.mods.includes(id))) return 'Check the crafted affixes.';
    if (spec.protected?.some(id=>!spec.mods.includes(id))) return 'Check the protected affixes.';
    if (spec.desecrated?.some(id=>!spec.mods.includes(id))) return 'Check the desecrated affix.';
    if (spec.mods.filter(id => spec.crafted?.includes(id) || essenceOnly(source.get(id))).length > (spec.astrid?2:1))
      return 'Too many crafted modifiers. Check for a socketed Astrid’s Creativity and confirm each crafted flag.';
    for (const [kind,ids,rarity] of [['Current',spec.mods,spec.rarity],['Target',spec.targets,'Rare']]) {
      const seen = [], room = caps(pool,spec.base,rarity);
      for (const id of ids) {
        const m = source.get(id);
        if (!m) return kind+' modifier is missing from this pool. Select it again.';
        if (m.level > spec.level) return kind+' '+m.text+' needs item level '+m.level+' or higher.';
        if (--room[sides.indexOf(m.side)] < 0) return kind+' '+m.side+' limit exceeded for this base and rarity.';
        const other = seen.find(x => prevents(m,x) && prevents(x,m));
        if (other) return kind+' conflict. '+m.text+' and '+other.text+' share a modifier group.';
        seen.push(m);
      }
    }
    if (!spec.targets.length) return 'Add at least one target tier to plan a route.';
    if (spec.limit != null && (!Number.isFinite(spec.limit) || spec.limit <= 0)) return 'The cost limit per step must be positive.';
    const amounts = [spec.now,spec.win,spec.miss];
    if (amounts.some(n => n != null && (!Number.isFinite(n) || n < 0))) return 'Values must be non-negative numbers.';
    if (amounts.every(Number.isFinite) && (spec.miss > spec.now || spec.miss >= spec.win))
      return 'Use a conservative exit value no higher than selling now and below the finished value.';
    return null;
  }

  function solve(pool, spec) {
    const error = check(pool,spec);
    if (error) return {error};
    if (spec.augments) pool = withAugments(pool,spec.augments);
    const prices = {...spec.prices,'Exalted Orb':1};
    const byId = new Map(allMods(pool).map(m => [m.id,m]));
    const reveal=wellTarget(spec,byId);
    // Reveal weights are not published. Never count a prepared base as a
    // finished sale or rank it by the finished item's price.
    const profit = !reveal && [spec.now,spec.win,spec.miss].every(Number.isFinite);
    const restricted = profit || spec.limit != null;
    const weighted = pool.weighted === true;
    const missing = new Set();
    const goals = spec.targets.map(id => byId.get(id)).filter(m=>m!==reveal);
    const rareCap = caps(pool,spec.base,'Rare'), magicCap = caps(pool,spec.base,'Magic');
    const fractures = new Set(spec.fractures || []);
    const isGoal = m => goals.some(t => meets(m,t));
    const natural = pool.mods.filter(m => m.level <= spec.level && m.weight > 0);
    const perfect = (pool.replacements || []).filter(r => r.mod.level <= spec.level && isGoal(r.mod));
    const exclusive = goals.filter(t => !natural.some(m => meets(m,t)));
    const craftedFull = mods => mods.filter(m=>m.crafted).length >= (spec.astrid?2:1);

    // Two tiers can share a subtree iff their blockers, side, tags and target results agree.
    // Keep the exact ids at the root so the player can record any actual roll.
    const types = new Map();
    for (const m of byId.values()) {
      const signature = JSON.stringify([m.side,m.family,m.groups,m.blocks,spec.homogeneous ? m.tags : null,isGoal(m)]);
      if (!types.has(signature)) types.set(signature,types.size);
      byId.set(m.id, {...m,code:types.get(signature),s:sides.indexOf(m.side),good:isGoal(m)});
    }
    // Group conflicts stay constant across currencies, tiers in a type and item states.
    const reps = [...new Map([...byId.values()].map(m=>[m.code,m])).values()];
    const conflicts = reps.map(held=>reps.map(roll=>prevents(held,roll)));
    const current = spec.mods.map(id => {
      const m=byId.get(id), desecrated=m.abyss || spec.desecrated?.includes(id);
      // A guaranteed Well source cannot be restored with an ordinary orb.
      const keepWell=(desecrated || spec.spirit45) && goals.some(t=>
        (t.abyss || t.id===spec.well || spiritCutoff(spec,t)) && matches(spec,m,t));
      return {...m,fractured:fractures.has(id),desecrated,locked:keepWell || spec.protected?.includes(id),
        crafted:spec.crafted?.includes(id) || essenceOnly(m),perfect:essenceOnly(m)};
    });
    const highest = new Map();
    for (const m of natural) highest.set(m.family,Math.min(highest.get(m.family) ?? Infinity,m.tier));
    const tables = {};
    for (const floor of [0,35,44,50,70]) {
      const groups = new Map();
      for (const mod of natural) {
        if (mod.level < floor && mod.tier !== highest.get(mod.family)) continue;
        const m = byId.get(mod.id);
        if (!groups.has(m.code)) groups.set(m.code,{m,w:0,tiers:[]});
        const group = groups.get(m.code);
        group.w += m.weight;
        group.tiers.push(m);
      }
      tables[floor] = [...groups.values()];
    }
    const empty = {p:0,mean:0,max:0,name:'Stop',why:'No supported continuation.'};
    const done = {p:1,mean:0,max:0,name:reveal?'Well of Souls':'Finish',
      why:reveal?'Rare base ready. Use the reserved '+reveal.side+' for desecration.':'All requested tiers are present.'};
    const states = new Map();
    let overLimit = false, guarded = false;
    const canUsePerfect = mods => !spec.usedPerfect && !mods.some(m=>m.perfect) && !craftedFull(mods);
    function cost(items) {
      let total = 0;
      for (const item of items) {
        if (!(prices[item] > 0 && Number.isFinite(prices[item]))) {
          missing.add(item);
          total = null;
        } else if (total != null) total += prices[item];
      }
      if (spec.limit != null && total > spec.limit) overLimit = true;
      return total;
    }
    function score(a) { return profit ? a.p * (spec.win-spec.miss) - a.mean : a.p; }
    // Compute the chance of beating sell-now using actual path costs. Failed exits
    // cannot win (miss <= now). Skip whole subtrees if even their cost cap fits.
    function beats(node, margin) {
      if (!node.p || margin<=0) return 0;
      if (node.max<margin) return node.p;
      if (node.fee>=margin) return 0;
      return node.wins.reduce((n,b)=>n+b.prob*beats(b.next,margin-node.fee),0);
    }
    function order(a,b) {
      if (!!a.p !== !!b.p) return a.p ? -1 : 1;
      const diff = score(b)-score(a);
      if (Math.abs(diff)>1e-13) return diff;
      if (Math.abs(b.p-a.p)>1e-13) return b.p-a.p;
      // At equal finish odds favour the rescue that leaves a miss
      // removable. Profit mode still compares each action's net return.
      if (spec.protect && a.brick!==b.brick) return a.brick-b.brick;
      return (a.mean ?? Infinity)-(b.mean ?? Infinity) || a.steps-b.steps || a.items.length-b.items.length;
    }
    function space(mods,cap) {
      const slots = cap.slice();
      for (const m of mods) slots[m.s]--;
      return slots;
    }
    function blocked(mods,need) {
      const free = space(mods,rareCap);
      if (reveal) {
        if (mods.some(m=>m.desecrated)) return 'A desecration already occupies the Well slot. Clear it before using another bone.';
        const blocker=mods.find(m=>prevents(m,reveal));
        if (blocker) return (blocker.fractured?'Fractured blocker. ':'')+blocker.text+' blocks the planned reveal of '+reveal.text+'.';
        if (--free[sides.indexOf(reveal.side)]<0) return 'No open '+reveal.side+' for the planned desecration.';
      }
      for (const t of need) {
        const block = mods.find(m => prevents(m,t));
        if (block) return (block.fractured ? 'Fractured blocker. ' : 'Blocked group. ')+block.groups.join(' / ')+' prevents '+t.text+'.';
        if (exclusive.includes(t) && !canUsePerfect(mods)) return 'This target needs a free crafted slot and an available Perfect essence step.';
        const canReplace = perfect.some(r=>meets(r.mod,t)) && canUsePerfect(mods);
        if (!canReplace && --free[sides.indexOf(t.side)] < 0)
          return 'Too few open '+t.side+' slots for the remaining targets.';
      }
      return '';
    }
    function visit(mods, rarity, root=false) {
      const key = rarity + mods.map(m => m.code*32+(m.desecrated?16:0)+(m.locked?8:0)+(m.perfect?4:0)+
        (m.fractured?2:0)+(m.crafted && (rarity!=='Rare'||perfect.length)?1:0)).sort((a,b)=>a-b).join(',');
      if (!root && states.has(key)) return states.get(key);
      const need = goals.filter(t => !mods.some(m => meets(m,t)));
      // A confirmed, unwanted desecration can block a family until the
      // final Well step. Compare clearing it now with carrying it forward.
      const marked = rarity==='Rare' && mods.find(m=>m.desecrated);
      const canClear = marked && !marked.good && !marked.locked && spec.repair!==false;
      const temporary = reveal && canClear;
      const obstacle = temporary && need.length ? blocked(mods.filter(m=>m!==marked),need) : blocked(mods,need);
      if (!obstacle && !need.length && (rarity === 'Rare' || (!spec.rare && !reveal))) return done;
      // A confirmed disposable blocker can also buy room for another roll
      // after a miss. It can be cleared only once and never reappears.
      const clearAfterMiss = obstacle && canClear && !blocked(mods.filter(m=>m!==marked),need);
      if (obstacle && !root && !clearAfterMiss) return {...empty,why:obstacle};
      if (states.size > 240000) throw new Error('This search is too large. Start from a partially rolled base or disable tag omens.');
      const offers = [];
      const hasRoom = space(mods,rareCap);
      // Different grades and omens change the distribution but lead to the
      // same continuation after a given natural roll. Keep removal and fixed
      // operations separate since those can change flags or lose a modifier.
      const additions={Magic:[],Rare:[]};
      const spare=hasRoom.slice();
      for (const m of need) spare[sides.indexOf(m.side)]--;
      function continuation(draw,part,rest,to,fracture,crafted) {
        const m=draw.m;
        if (part.remove?.good && part.failOnLoss) return {...empty,why:'The finish removed a requested modifier.'};
        if (!m) return visit(rest,to);
        if (part.remove || fracture || crafted)
          return visit(rest.concat(fracture || crafted ? {...m,fractured:fracture,crafted,perfect:crafted && !!part.remove} : m),to);
        const next=additions[to];
        if (next[m.code]) return next[m.code];
        // No free slot on this side after reserving one per required group.
        // A Perfect essence replacement can bypass this rule. Keep full
        // explanations for the actual rolls displayed at the root.
        if (!root && !perfect.length && !canClear && !m.good && !spare[m.s]) return empty;
        if (!reveal && (!need.length || (m.good && need.length===1))) {
          if (to==='Rare' || !spec.rare) return done;
        }
        return next[m.code]=visit(rest.concat(m),to);
      }

      // A roll is a distribution of distributions for Chaos (remove first, THEN redraw).
      function offer(items, parts, to, note, fracture=false) {
        if (!parts.length || parts.some(part => !part.draws.length)) return;
        // A lock rejects the entire action. Filtering out a bad draw would
        // falsely improve the odds of the remaining in-game outcomes.
        if (parts.some(({remove})=>remove && (remove.locked || spec.protect && remove.good))) {
          guarded=true;
          return;
        }
        const fee = cost(items);
        if ((restricted && fee == null) || (spec.limit != null && fee > spec.limit)) return;
        const name = items.join(' + ');
        const crafted = items.some(item => item.includes('Essence of '));
        let p=0, mean=fee, max=0, hit=0, dead=0, brick=0, steps=1, path=null, branchMass=0, risk=0, immediate=0;
        const rows = [], wins = [];
        for (const part of parts) {
          const total = part.draws.reduce((n,x) => n+x.w,0);
          const rest = part.remove ? mods.filter(m => m!==part.remove) : mods;
          for (const draw of part.draws) {
            const prob = draw.w / total / parts.length;
            const next = continuation(draw,part,rest,to,fracture,crafted);
            if (profit && next.p) wins.push({prob,next});
            p += prob*next.p;
            if (part.remove?.good) immediate+=prob;
            risk+=prob*(part.remove?.good?1:next.risk||0);
            steps += prob*(next.steps || 0);
            // One illustrative successful sequence, separate from the full distribution.
            if (prob*next.p>branchMass) {
              branchMass=prob*next.p;
              const tier=draw.tiers[0];
              path={name,fee,add:tier?.id,remove:part.remove?.id,
                odds:(draw.fixed?1:tier.weight)/total/parts.length,then:next.path};
            }
            if (next.mean == null) mean=null;
            else if (mean != null) mean += prob*next.mean;
            if (next.max == null) max=null;
            else if (max != null) max = Math.max(max,next.max);
            if (!root) continue;
            const progress = !!draw.m?.good && !part.remove?.good;
            if (progress) hit += prob;
            if (!next.p) dead += prob;
            // A mark is offered only on items without an existing fracture.
            // A bad roll is permanent if it consumes a required slot or
            // blocks a missing family, even after all other rolls are cleared.
            const permanent=fracture && !draw.m.good && (
              spec.targets.filter(id=>byId.get(id).s===draw.m.s).length>=rareCap[draw.m.s] ||
              need.some(t=>prevents(draw.m,t)) || !!(reveal && prevents(draw.m,reveal)));
            if (permanent) brick+=prob;
            const status = next === done ? (reveal?'Ready':'Finish') : !next.p ? 'Stop' : progress ? 'Hit' : 'Continue';
            for (const m of draw.tiers) rows.push({
              add:m?.id,remove:part.remove?.id,fracture,permanent,crafted,rarity:to,status,next:next.name,
              why:next.why,p:next.p,mean:next.mean,prob:(draw.fixed ? 1 : m.weight)/total/parts.length,
              weight:draw.fixed ? null : m.weight,total:draw.fixed ? null : total,removals:parts.length
            });
          }
        }
        const result = {name,items,p,mean,steps,path,fee,wins,risk,immediate,max:max==null || fee==null ? null : max+fee};
        if (root) {
          result.outperform=profit ? beats(result,spec.win-spec.now) : null;
          delete result.wins;
        }
        if (root) Object.assign(result,{rows,fee,note,hit,dead,brick,
          edge:profit ? score(result)+spec.miss-spec.now : null,
          even:profit && p>0 ? spec.miss+(spec.now+mean-spec.miss)/p : null});
        offers.push(result);
      }
      function fixed(m) { return [{m,w:1,tiers:[m],fixed:true}]; }
      function available(rest,to,floor) {
        const slots = space(rest,to==='Magic'?magicCap:rareCap);
        return tables[floor].filter(g => slots[g.m.s]>0 && !rest.some(m => conflicts[m.code][g.m.code]));
      }
      function addOrbs(index,to) {
        if (!weighted) return;
        const type = index === 2 ? 'Coronation' : 'Exaltation';
        const tags = spec.homogeneous && new Set(mods.flatMap(m => m.tags));
        for (let i=0;i<3;i++) {
          const floor = (to==='Magic'?[0,44,70]:[0,35,50])[i];
          if (floor > spec.level) continue;
          const currency = grades[i]+orbNames[index];
          const draws = available(mods,to,floor);
          if (!draws.length) continue;
          const note = (floor ? 'Minimum mod level '+floor+' with a top-tier exception. ' : '')+'Result becomes '+to+'.';
          offer([currency],[{draws}],to,note);
          if (to==='Magic') continue;
          // Directional Coronation omens were removed from drops in 0.3.
          if (index===3) for (let s=0;s<2;s++) {
            const subset = draws.filter(d => d.m.s===s);
            if (subset.length && subset.length<draws.length)
              offer([omen(s,type),currency],[{draws:subset}],to,'Activate the '+sides[s]+' omen first. '+note);
          }
          if (spec.homogeneous && tags.size) {
            const subset = draws.filter(d => d.m.tags.some(t => tags.has(t)));
            if (subset.length && subset.length < draws.length)
              offer(['Omen of Homogenising '+type,currency],[{draws:subset}],to,'Assumes any shared explicit tag qualifies. '+note);
          }
        }
      }
      if (!obstacle) {
        if (rarity==='Normal') addOrbs(0,'Magic');
        if (rarity==='Magic') {
          if (space(mods,magicCap).some(n=>n>0)) addOrbs(1,'Magic');
          addOrbs(2,'Rare');
          if (!craftedFull(mods)) for (const r of pool.essences || []) {
            const m = byId.get(r.id);
            if (m && m.level<=spec.level && hasRoom[m.s]>0 && !mods.some(x => prevents(x,m)))
              offer([r.name],[{draws:fixed(m)}],'Rare','Upgrade Magic to Rare. The affix tier is fixed. Its numeric roll can vary.');
          }
        }
        if (rarity==='Rare') {
          if (hasRoom.some(n=>n>0)) addOrbs(3,'Rare');
          // Try the replacement while a disposable side is isolated, as well
          // as at the end. One such step per route keeps the search finite.
          if (perfect.length && canUsePerfect(mods)) for (const r of perfect) {
            const m = byId.get(r.mod.id);
            if (!need.some(t=>meets(m,t)) || mods.some(x=>prevents(x,m))) continue;
            const full = hasRoom[m.s]===0;
            const loose = mods.filter(x=>!x.fractured && (!full || m.s===x.s));
            for (const s of [-1,0,1]) {
              const from = loose.filter(x=>s<0 || x.s===s);
              if (!from.length || (s>=0 && from.length===loose.length)) continue;
              offer(s<0?[r.name]:[omen(s,'Crystallisation'),r.name],
                from.map(remove=>({remove,draws:fixed(m),failOnLoss:true})),'Rare',
                (from.length===1?'Remove '+from[0].text+'. ':'Lose one of '+from.length+' eligible '+(full?m.side+'es':s<0?'modifiers':sides[s]+'es')+'. ')+
                (full?'That side is full so no omen is needed. ':'')+'Add the fixed '+m.side+' '+m.text+'. Stop if a target is removed.');
            }
          }
        }
      }
      if (marked && spec.repair!==false && (temporary || clearAfterMiss || root && obstacle))
        offer(['Omen of Light','Orb of Annulment'],[{remove:marked,draws:fixed(null)}],rarity,
          'Activate Omen of Light before annulling. Remove only the confirmed desecrated modifier '+marked.text+'.');
      // A blocked start gets ONE recovery operation. Subsequent states never loop on removals.
      if (root && obstacle && spec.repair!==false && rarity!=='Normal') {
        const loose = mods.filter(x=>!fractures.has(x.id));
        for (const s of [-1,0,1,2]) {
          let from = loose.filter(x=>s<0 || s===2 || x.s===s);
          if (!from.length || (s===2 && loose.length<2) || (s>=0 && s<2 && from.length===loose.length)) continue;
          if (s===2) {
            const lowest = Math.min(...loose.map(x=>x.level));
            from = loose.filter(x=>x.level===lowest);
            if (from.length!==1) continue; // no assumed tie-break
          }
          if (from.every(x => blocked(mods.filter(m=>m!==x),goals.filter(t=>!mods.some(m=>m!==x && meets(m,t)))))) continue;
          const note = 'One rescue attempt. Remove '+(s===2?'the unique lowest-level modifier':s<0?'a random unfractured modifier':'a random unfractured '+sides[s])+'.';
          if (s!==2) offer(s<0?['Orb of Annulment']:[omen(s,'Annulment'),'Orb of Annulment'],
            from.map(remove=>({remove,draws:fixed(null)})),rarity,note);
          if (rarity!=='Rare' || !weighted) continue;
          for (let i=0;i<3;i++) {
            const floor = [0,35,50][i];
            if (floor>spec.level) continue;
            const cur = grades[i]+orbNames[4];
            offer(s<0?[cur]:[s===2?'Omen of Whittling':omen(s,'Erasure'),cur],
              from.map(remove=>({remove,draws:available(mods.filter(x=>x!==remove),'Rare',floor)})),
              'Rare',note+' Then draw from all open sides.');
          }
        }
        if (weighted && !fractures.size && rarity==='Rare') for (const remove of loose) {
          const rest = mods.filter(x=>x!==remove);
          if (remove.good || remove.desecrated || blocked(rest,need)) continue;
          marks(pool).forEach((name,i)=>{
            const floor = [0,35,50][i];
            if (floor>spec.level || (i===0 && spec.level>64)) return;
            offer([name],[{remove,draws:available(rest,'Rare',floor).filter(d=>d.m.s===remove.s)}],'Rare',
              'Mark '+remove.text+', then use the Reforging Bench. Assumes a same-side reroll. The result fractures.',true);
          });
        }
      }
      offers.sort(order);
      const best = offers[0];
      let solution = best;
      if (!best || !best.p) solution = {...empty,why:obstacle || (!weighted?'Missing pool weights. Only deterministic routes can be priced.':
        restricted?'No priced path within the current limits.':'No legal finish in the model.')};
      else if (profit && score(best) <= (root ? spec.now-spec.miss : 0))
        solution = {...empty,why:root?'Selling now is worth at least as much as the best priced route.':'The expected return does not cover further rolls.'};
      if (root) return {actions:offers,stop:!solution.p,why:solution.why,obstacle,profit,states:states.size,
        missing:[...missing],overLimit,weighted,guarded};
      states.set(key,solution);
      return solution;
    }
    const plan = visit(current,spec.rarity,true);
    if (plan===done) return reveal?{ready:true,reveal:reveal.id,why:done.why}:{complete:true,why:done.why};
    if (reveal) plan.reveal=reveal.id;
    return plan;
  }
  return {solve,check,allMods,caps,meets,matches,spiritCutoff,sameGroup,prevents,currencyNames,withAugments,
    essenceOnly,wellTarget,wellOptions,wellMods,resets,boneType,marks};
})();
if (typeof module!=='undefined') module.exports = Crafter;
if (typeof WorkerGlobalScope!=='undefined' && self instanceof WorkerGlobalScope) {
  self.onmessage = ({data}) => {
    try {
      self.postMessage(data.kind==='starters'
        ? CraftStarters.compare(Crafter,data.pool,data.spec,data.whitePlan)
        : Crafter.solve(data.pool,data.spec));
    }
    catch (e) { self.postMessage({error:e.message}); }
  };
}
