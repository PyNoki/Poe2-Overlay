'use strict';
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const data = require('../src/Resources/CraftData.json');
const C = require('../src/Crafting/engine');
const imp = require('../src/Crafting/import');
const sword = data.pools.find(p=>p.name==='One Hand Swords');
const wand = data.pools.find(p=>p.name==='Wands');
const make = (mods,targets,ext={})=>({mods,targets,rarity:'Rare',level:82,...ext});
const action=(plan,name)=>plan.actions.find(a=>a.name===name);
const any = (plan,name,id)=>action(plan,name).rows.some(x=>x.add===id);

assert.equal(new Set(data.pools.flatMap(p=>p.bases)).size,994);
for (const p of data.pools) {
  assert(p.weighted);
  assert.equal(new Set(p.mods.map(m=>m.id)).size,p.mods.length);
  assert(p.mods.every(m=>m.weight>0 && m.level>0 && m.tier>0 && m.groups.length && m.text));
  assert(p.essences.every(e=>p.mods.some(m=>m.id===e.id)));
}
assert(C.solve(sword,make([],['502'],{locked:true})).error);
assert(C.solve(sword,make(['502'],['617'],{rarity:'Normal'})).error);
assert(C.solve(sword,make(['15057'],['15057'],{rarity:'Magic'})).error);
assert(C.solve(sword,make([],['15045','15057'])).error);
const mana=C.solve(wand,make(['873'],['1486','1565']));
assert.equal(action(mana,'Exalted Orb').rows[0].total,84150);
for (const id of ['1394','1561']) assert(!any(mana,'Exalted Orb',id));
for (const id of ['1486','1565']) assert(any(mana,'Exalted Orb',id));
const lookup = id => C.allMods(wand).find(m=>m.id===id);
assert(!C.prevents(lookup('1561'),lookup('873')));
assert(C.prevents(lookup('873'),lookup('1561')));
const sorcery=lookup('15061');
assert.equal(sorcery.tier,2);
assert(!C.meets(sorcery,wand.mods.find(m=>m.family===sorcery.family && m.tier===1)));
const names=['617','502','943','7','16'];
const target=['624'];
const rescue=C.solve(sword,make([...names,'618'],target));
assert(!rescue.actions.some(x=>x.name==='Crimson Iron'));
assert(action(rescue,'Sovereign Iron'));
for (const a of rescue.actions) {
  assert(Math.abs(a.rows.reduce((n,r)=>n+r.prob,0)-1)<1e-9);
  assert(Math.abs(a.rows.reduce((n,r)=>n+r.p*r.prob,0)-a.p)<1e-9);
}
assert(C.solve(sword,make(names,target,{limit:0.99})).stop);
const normal=C.solve(sword,make([],['617','500','1050'],{rarity:'Normal',rare:true}));
assert(!normal.stop && normal.actions.every(a=>a.name.includes('Transmutation')));
assert(normal.actions[0].path.then.then);
assert(normal.actions.every(a=>a.mean===null));
const magic=C.solve(sword,make(['617','943'],['1050'],{rarity:'Magic'}));
assert(!magic.actions.some(a=>a.name.includes('Coronation')||a.name.includes('Augmentation')));
assert.equal(action(magic,'Greater Essence of Haste').p,1);
const made=make(['617','502','1051','7','16'],['617','502','1051','15057'],
  {crafted:['502'],repair:false,prices:{'Perfect Essence of Battle':15},now:100,win:250,miss:20});
assert(C.solve(sword,made).stop);
const socketed=action(C.solve(sword,{...made,astrid:true}),'Perfect Essence of Battle');
assert.equal(socketed.p,2/3);
assert.equal(socketed.outperform,2/3);
assert.equal(action(C.solve(sword,{...made,astrid:true,win:115}),'Perfect Essence of Battle').outperform,0);

// Execute dashboard handlers as plain functions with in-memory controls. No external
// browser, filesystem origin, network or actual clipboard needed for these tests.
const read = name => fs.readFileSync('src/Crafting/'+name,'utf8');
let controls;
const register = markup => {
  for (const [,id] of markup.matchAll(/\bid="([a-zA-Z0-9]+)"/g)) {
    controls[id]={value:'',checked:false,hidden:false,open:false,focus(){},select(){},
      scrollIntoView(){},addEventListener(name,fn){this[name]=fn;},
      showModal(){this.open=true;},close(){this.open=false;},
      set innerHTML(s){this.html=s;register(s);},get innerHTML(){return this.html;}
    };
  }
};
const el=id=>controls[id];
let last, request;
const ctx={
  Crafter:C,CraftImport:imp, Blob,URL,structuredClone,
  CraftSearch:{init(){},sync(){}},CraftTimeline:require('../src/Crafting/timeline'),
  GloveWorkshop:require('../src/Crafting/workshop'),AmuletWorkshop:require('../src/Crafting/amulet'),
  CraftCycle:require('../src/Crafting/cycles'),
  CraftProgress:require('../src/Crafting/progress'),CraftArt:require('../src/Crafting/art'),
  CraftStarters:require('../src/Crafting/starters'),CraftRecovery:require('../src/Crafting/recovery'),
  CraftBlockers:require('../src/Crafting/blockers'),DoubleExalt:require('../src/Crafting/double'),CraftGuide:require('../src/Crafting/guide'),
  document:{getElementById:el,querySelectorAll:()=>[],addEventListener(key,fn){this[key]=fn;}},
  localStorage:{getItem(){return null;},setItem(){}},
  setInterval(){},setTimeout(cb){cb();},clearTimeout(){},
  Worker:class {
    terminate(){}
    postMessage({pool,spec,kind,whitePlan}) {
      if (kind==='starters') return this.onmessage({data:ctx.CraftStarters.compare(C,pool,spec,whitePlan)});
      request=spec;
      last=C.solve(pool,spec);
      this.onmessage({data:last});
    }
  }
};
function launch(item) {
  last=request=undefined;
  controls={};
  register(read('planner.html'));
  el('catalog').textContent=JSON.stringify(data);
  el('snapshot').textContent=JSON.stringify({league:'Test',item,quotes:{
    'Greater Exalted Orb':{price:50,source:'test',at:'2024-01-01T00:00:00Z',until:'2024-01-01T00:01:00Z'},
    'Perfect Exalted Orb':{price:12,source:'test',at:new Date().toISOString(),until:'2099-01-01T00:00:00Z'}
  }});
  el('engine').textContent=read('engine.js');
  vm.runInNewContext(read('dashboard.js'),ctx);
}
launch(null);
assert.equal(last,undefined);
assert.equal(el('base').value,'');
assert.equal(el('source').textContent,'Custom craft');
assert(el('addTarget').disabled);
el('examples').value='example';
el('examples').selectedIndex=1;
el('examples').onchange();
assert.match(el('result').html,/2\.99%/);
assert.match(el('result').html,/12 ex/);
assert.equal(action(last,'Greater Exalted Orb').fee,null);
assert.match(el('blocks').html,/LocalPhysicalDamagePercent/);
el('now').value='100';el('miss').value='10';el('win').value='150';el('win').oninput();
assert(last.profit && last.stop);
assert.match(el('result').html,/Sell now/);
el('win').value='10000';el('win').oninput();
assert(!last.stop && last.actions[0].edge>0);
el('pin').onclick();el('save').onclick();
assert.equal(el('count').textContent,1);
el('modal').close();
const hit=last.actions[0].rows.findIndex(r=>r.status==='Finish');
el('rolls').onclick({target:{dataset:{roll:String(hit)}}});
assert(last.complete && el('history').html.includes('recorded'));
el('undo').onclick();
assert(last.profit && !last.complete);
el('marketButton').onclick();
assert.match(el('body').html,/Expired/);
el('modal').close();
el('comps').onclick();
el('discount').valueAsNumber=10;
el('listings').value='100 ex, 200 ex, 300 ex, 400 ex, 500 ex';
el('listings').oninput();
assert.match(el('stats').html,/180 ex/);
assert.match(el('stats').html,/270 ex/);
el('listings').value='1 div, 200 ex, 300 ex';
el('listings').oninput();
assert(!el('stats').html.includes('Use median'));
el('modal').close();
const count=(el('examples').html.match(/<option/g)||[]).length-1;
assert(count>=17);
for (let i=1;i<=count;i++) {
  el('examples').value='example';
  el('examples').selectedIndex=i;
  el('examples').onchange();
  assert(!last.error,'Invalid worked example '+i);
  if (i===14) {
    assert.equal(request.rarity,'Magic');
    assert.match(el('workshop').html,/Greater Essence of the Body/);
  }
  if (i===15) {
    // Both marks are applied manually before a single reforge.
    assert.equal(request.rarity,'Rare');
    assert.equal(request.mods.length,6);
    assert.equal(request.fractures.length,0);
    assert.match(el('workshop').html,/2 × Auric Gold/);
  } else if (i===16) {
    assert(request.cycle && request.spirit45);
    assert.match(el('step').html,/Reveal a prefix/);
    assert.match(el('step').html,/Preserved Collarbone/);
  } else if (i===17) {
    assert.match(el('workshop').html,/Block two suffixes/);
    assert.match(el('workshop').html,/2 × Sanguine Iron/);
  } else if (request.cycle) assert.match(el('step').html,/Reveal a suffix/);
  else assert(!el('branches').hidden && last.actions[0].p>0,'Invalid worked example '+i);
}
el('paste').onclick();
el('copied').value='Item Class: One Hand Swords\nRarity: Rare\nShortsword\n--------\nItem Level: 82\n--------\n175% increased Physical Damage\n<unknown>';
el('read').onclick();
assert(el('branches').hidden && el('review').html.includes('&lt;unknown&gt;'));
assert.match(el('targets').html,/Merciless/);
assert.doesNotMatch(el('mods').html,/Merciless/);
el('accept').onclick();
assert.equal(el('review').html,'');
assert.equal(request.rarity,'Normal');
assert.equal(request.targets.join(','),'617');

// A copied target never contributes affixes, fractures or crafting flags to the starter.
const native='Item Class: One Hand Swords\nRarity: Rare\nShortsword\n--------\nItem Level: 83\n--------\n'+
  '{ Fractured Prefix Modifier "Merciless" (Tier: 1) }\n175(170-179)% increased Physical Damage';
launch(native);
assert.equal(el('examples').value,'');
assert.equal(el('base').value,'Shortsword');
assert.equal(el('level').value,83);
assert.equal(request.targets.join(','),'617');
assert.equal(request.mods.length+request.crafted.length+request.fractures.length,0);
assert.equal(el('rarity').value,'Normal');
assert.match(el('review').html,/does not transfer/);
assert.match(el('targets').html,/data-tier="617"/);
assert(!el('branches').hidden && !el('modal').open);
assert(last.actions.every(a=>a.name.endsWith('Orb of Transmutation')));

// A rejected native copy stays editable. Tags in the text must never
// create controls, including when an unmatched line appears in review.
const tagged=native+'\n--------\n</textarea><div id="injected">bad</div>';
const mismatch=tagged.replace('One Hand Swords','Rings');
launch(mismatch);
assert.equal(last,undefined);
assert.equal(el('examples').value,'');
assert.equal(el('base').value,'');
assert(el('branches').hidden && el('modal').open);
assert.equal(el('copied').value,mismatch);
assert.match(el('issue').html,/class and base do not match/);
assert.equal(el('injected'),undefined);
el('copied').value=tagged;
el('read').onclick();
assert(!el('modal').open && el('branches').hidden);
assert.match(el('review').html,/&lt;\/textarea&gt;/);
assert.equal(el('injected'),undefined);
assert.equal(el('base').value,'Shortsword');
assert.match(el('targets').html,/Merciless/);
assert.equal(last,undefined);

// Recreate the six target tiers from the Wrapped Sandals screenshot.
const boots='Item Class: Boots\nRarity: Rare\nBreeze Step\nWrapped Sandals\n--------\nItem Level: 82\n--------\n'+
  '30% increased Movement Speed\n+37% to Fire Resistance\n+34% to Cold Resistance\n16% increased Rarity of Items found\n'+
  '+39 to maximum Energy Shield\n86% increased Energy Shield';
const blue="Item Class: Boots\nRarity: Magic\nCheetah's Wrapped Sandals\n--------\nItem Level: 82\n--------\n30% increased Movement Speed";
function change(id,value) {el(id).value=value;el(id).onchange();}
launch(boots);
const targetIds='449,42,49,1183,198,250';
assert.equal(request.targets.join(','),targetIds);
assert.equal(request.mods.length,0);
assert.equal(last.actions[0].name,'Perfect Orb of Transmutation');
assert.match(el('result').html,/One possible success.*6 steps/);
assert(!el('basePlan').hidden && el('analysis').hidden);
assert.match(el('basePlan').html,/Blue · two mods/);
assert(el('recordNext').disabled);
el('startwhite').onclick();
assert(!el('progression').hidden && el('basePlan').hidden);
assert.match(el('step').html,/Step 1/);
// The Perfect orb's floor excludes the T2 starter, even though it
// meets the objective. T1 can be recorded after this specific action.
el('pasteRoll').onclick();
el('rollCopy').value=blue;
el('matchRoll').onclick();
assert.match(el('matchResult').html,/does not match/);
el('rollCopy').value=blue.replace('Cheetah','Hellion').replace('30%','35%');
el('matchRoll').onclick();
assert.match(el('matchResult').html,/35% increased Movement Speed/);
assert.equal(request.mods.length,0);
el('confirmRoll').onclick();
assert.equal(request.mods.join(','),'450');
assert.match(el('step').html,/Step 2/);
assert.match(el('step').html,/Last roll/);
el('undo').onclick();
assert.equal(request.mods.length,0);
assert(!el('progression').hidden);
el('navStart').onclick();
assert(el('starter').hidden);
assert.equal((el('targets').html.match(/data-tier=/g)||[]).length,6);
const tier=(old,value)=>el('targets').onchange({target:{dataset:{tier:old},value}});
const prior=last.actions[0].p;
tier('449','450');
assert.equal(request.targets[0],'450');
assert(last.actions[0].p<prior);
tier('450','449');
el('startpair').onclick();
assert.equal(request.mods.length,2);
assert(!request.suggested && request.mods.every(x=>request.targets.includes(x)));
assert.equal(request.targets.join(','),targetIds);
assert(last.actions.every(a=>!a.name.includes('Transmutation')));
change('rarity','Magic');
assert.doesNotMatch(el('mods').html,/data-edit=/);
assert.match(el('step').html,/Paste my blue item/);
el('pasteBlue').onclick();
el('copied').value=blue.replace('Wrapped Sandals','Sekhema Sandals');
el('read').onclick();
assert.match(el('issue').html,/same base/);
el('copied').value=blue;
el('read').onclick();
assert(!request.suggested && request.mods.join(',')==='449');
assert.match(el('targets').html,/✓ Met/);
assert.match(el('result').html,/5 steps/);
assert.equal(request.targets.join(','),targetIds);
change('rarity','Normal');
assert.equal(request.mods.length,0);
assert.equal(request.targets.join(','),targetIds);
assert.equal(last.actions[0].p,prior);
el('clear').onclick();
assert.equal(el('source').textContent,'Custom craft');
assert.doesNotMatch(el('targets').html,/data-tier=/);
change('pool','Gloves (STR)');
change('base','Titan Mitts');
const find=s=>{el('addTarget').onclick();el('find').value=s;el('find').oninput();return el('choices').html;};
assert.doesNotMatch(find('projectile skills'),/of the Hunt/);
assert.doesNotMatch(find('maximum energy shield'),/pickRow/);
change('rune','1');
assert.match(find('projectile skills'),/of the Hunt/);
assert.doesNotMatch(find('projectile skills'),/Decay/);
change('level','64');
assert.doesNotMatch(find('projectile skills'),/\+2 to Level/);
change('level','75');
assert.match(find('projectile skills'),/\+2 to Level/);
const pick=el('choices').html.match(/data-pick-tier="(\d+)"/)[1];
el('choices').onchange({target:{dataset:{pickTier:pick},value:'17747'}});
assert.equal(request.targets.join(','),'17747');
assert.equal(request.augments.join(','),"Kolr's Hunt");
assert(last.actions[0].rows.some(r=>r.add==='17747'));
change('rune','0');
assert(el('modal').open);
el('dropRune').onclick();
assert.doesNotMatch(el('targets').html,/of the Hunt/);
assert.doesNotMatch(find('projectile skills'),/of the Hunt/);
el('modal').close();
const event={target:{tagName:'INPUT'},clipboardData:{getData(){return boots;}},preventDefault(){this.prevented=true;}};
ctx.document.paste(event);
assert(!event.prevented);
event.target.tagName='BODY';
ctx.document.paste(event);
assert(event.prevented && request.targets.join(',')===targetIds);

// The +44 Spirit copy is a T5 natural affix on armour that was obtained
// through the Well. The source is optional when only the stat is needed.
const robe='Item Class: Body Armours\nRarity: Rare\nAmber Shell\nAltar Robe\n--------\nItem Level: 82\n--------\n';
const marchioness='{ Desecrated Prefix Modifier "Marchioness" (Tier: 5) }\n+44(43-46) to Spirit';
const armour=robe+marchioness+'\n{ Fractured Suffix Modifier "of the Savant" (Tier: 2) }\n+29(28-30) to Intelligence\n'+
  '{ Crafted Prefix Modifier "Essences" }\n9(8-10)% increased maximum Life\n'+
  '{ Prefix Modifier "Resplendent" (Tier: 1) }\n+94(91-96) to maximum Energy Shield\n'+
  '{ Suffix Modifier "of Haast" (Tier: 1) }\n+43(41-45)% to Cold Resistance\n'+
  '{ Suffix Modifier "of Tzteosh" (Tier: 1) }\n+42(41-45)% to Fire Resistance';
launch(armour);
assert.doesNotMatch(el('review').html,/unmatched|Not included/);
assert.match(el('targets').html,/data-tier="1210"/);
assert.match(el('targets').html,/\+44 to Spirit/);
assert.match(el('targets').html,/Perfect Essence of the Body/);
assert.equal(request.targets.join(','),'1210,24,15042,204,51,43');
assert(request.mods.length===0 && !last.reveal && last.actions[0].p>0);
assert(action(last,'Orb of Transmutation').rows.some(r=>r.add==='1210'));
change('well','1210');
assert.equal(last.reveal,'1210');
assert.match(el('result').html,/Reach the Well/);
assert.match(el('reveal').html,/Preserved Rib/);
assert.match(el('reveal').html,/opposite side is full/);
assert(!last.profit && last.actions[0].p>0);
assert.equal(action(last,'Orb of Transmutation').rows.find(r=>r.add==='1210').status,'Stop');
let safety=10;
while(!last.ready && --safety) {
  const a=last.actions[0];
  const roll=a.rows.findIndex(r=>r.add===a.path.add && r.remove===a.path.remove);
  assert(roll>=0);
  el('rolls').onclick({target:{dataset:{roll:String(roll)}}});
}
assert(last.ready && !last.complete && safety>0);
assert.equal(request.mods.length,5);
assert.match(el('wellNow').html,/Select the actual roll/);
assert.match(el('wellNow').html,/Other results/);
assert(!el('wonTier').value);
change('wonTier','1209');
el('wonWell').onclick();
assert.equal(request.desecrated.join(','),'1209');
assert(last.obstacle && !last.complete && last.actions.some(a=>a.name.includes('Light')));
el('undo').onclick();
assert(last.ready && !request.desecrated.length);
assert.match(el('wellNow').html,/Omen of Light/);
change('bone','Ancient Rib');
change('echoes','yes');
el('lostWell').onclick();
assert(last.ready && request.mods.length===5);
assert.match(el('history').html,/Miss removed/);
el('wonTier').value='1211';
el('wonWell').onclick();
assert(last.complete && request.mods.includes('1211'));
assert.equal(request.desecrated.join(','),'1211');
assert.equal(request.crafted.join(','),'15042');
el('undo').onclick();
assert(last.ready && request.desecrated.length===0);

const body=data.pools.find(p=>p.name==='Body Armours (INT)');
const spirit=body.mods.find(m=>m.id==='1210');
const sample={base:'Altar Robe',level:82,mods:[],targets:['1210'],rarity:'Rare',well:'1210'};
const prices={'Preserved Rib':2,'Omen of Sinistral Necromancy':3,'Omen of Light':4,'Orb of Annulment':6};
const opts=C.wellOptions(body,sample,spirit,[],prices);
assert.equal(opts.force,'Omen of Sinistral Necromancy');
assert.equal(opts.options[0].fee,5);
assert.equal(opts.resetFee,10);
assert(!opts.options.some(x=>x.bone==='Gnawed Rib'));
assert.equal(C.wellOptions(body,sample,spirit,[spirit],prices),null);
assert(C.solve(body,{...sample,mods:['1210'],fractures:['1210']}).stop);
assert(C.solve(body,{...sample,mods:['1210'],desecrated:['1210']}).complete);
assert(C.solve(body,{...sample,mods:['1210'],desecrated:['1210'],fractures:['1210']}).error);
assert(C.solve(body,{...sample,targets:['15538','15539'],well:null}).error);
const exclusive=robe+'{ Desecrated Suffix Modifier "of Ulaman" }\n+15(13-17)% to Lightning and Chaos Resistances';
launch(exclusive);
assert.equal(last.reveal,'15538');
assert.match(el('targets').html,/Well of Souls only/);
assert.match(el('reveal').html,/Omen of Dextral Necromancy/);
assert(last.actions.every(a=>a.rows.every(r=>r.add!=='15538')));
assert(!last.profit);
el('clear').onclick();
assert.doesNotMatch(find('Lightning and Chaos Resistances'),/of Ulaman/);
change('modSource','abyss');
assert.match(el('choices').html,/of Ulaman/);

// The in-progress paste is deliberately separate from target paste.
launch(armour);
assert(request.protect && el('protect').checked);
el('guide').onclick();
assert.equal((el('body').html.match(/<details/g)||[]).length,11);
assert.match(el('body').html,/Craft \+2 Projectile Skills gloves/);
assert.match(el('body').html,/Craft a \+3 Projectile Skills amulet with 45\+ Spirit/);
assert.match(el('body').html,/Sinistral means prefix/);
assert.match(el('body').html,/Greater Exaltation/);
el('close').onclick();
el('pasteCurrent').onclick();
el('copied').value=native;
el('read').onclick();
assert.match(el('issue').html,/same base/);
assert(el('modal').open);
el('copied').value=robe+marchioness+'\nUnverified stat';
el('read').onclick();
assert.match(el('issue').html,/Could not verify/);
el('copied').value=robe+marchioness;
el('read').onclick();
assert.equal(request.targets.join(','),'1210,24,15042,204,51,43');
assert.equal(request.mods.join(','),'1210');
assert.equal(request.desecrated.join(','),'1210');
assert.equal(request.rarity,'Rare');
assert.match(el('mods').html,/data-flag="protected"/);
el('mods').onclick({target:{checked:true,dataset:{flag:'protected',id:'1210'}}});
assert.equal(request.protected.join(','),'1210');
el('mods').onchange({target:{dataset:{tier:'1210'},value:'1211'}});
assert.equal(request.protected.join(','),'1211');
assert.equal(request.desecrated.join(','),'1211');
change('rarity','Normal');
assert.equal(request.protected.length+request.desecrated.length,0);

function worked(index) {
  el('examples').value='example';
  el('examples').selectedIndex=index;
  el('examples').onchange();
}
worked(8);
assert.match(el('tactics').html,/5\.56% → 8\.33%/);
assert.match(el('tactics').html,/11\.95% to finish.*10\.74%/);
assert.match(el('tactics').html,/maximum Life/);
assert.match(el('tactics').html,/Omen of Light/);
assert.match(el('tactics').html,/odds of finding the blocker are unknown/);
el('reserveWell').onclick();
assert(last.ready && last.reveal==='204');
assert.equal(el('tactics').html,'');
worked(9);
assert.match(el('tactics').html,/Omen of Greater Exaltation/);
assert.match(el('tactics').html,/Omen of Dextral Exaltation/);
worked(10);
assert.match(el('result').html,/Leave the revealed blocker/);
assert.match(el('result').html,/Omen of Light/);
assert.match(el('alternatives').html,/Target loss/);
worked(3);
assert.match(el('result').html,/Omen of Dextral Crystallisation/);
el('protect').checked=false;
el('protect').onchange();
const unsafe=last.actions.findIndex(a=>a.name==='Perfect Essence of Battle');
assert(unsafe>=0);
el('alternatives').onclick({target:{dataset:{action:String(unsafe)}}});
assert.match(el('result').html,/66\.67% now/);
assert.match(el('result').html,/66\.67% over this route/);
el('protect').checked=true;
el('protect').onchange();
assert(!last.actions.some(a=>a.name==='Perfect Essence of Battle'));
const first=last.actions[0];
assert.equal(first.rows.length,1);
el('rolls').onclick({target:{dataset:{roll:'0'}}});
assert(request.usedPerfect && request.crafted.includes('15057'));
el('undo').onclick();
assert(!request.usedPerfect);
worked(2);
assert.match(el('step').html,/Recovery available/);
assert.match(el('step').html,/Omen of Whittling/);
const irreversible=last.actions.findIndex(a=>a.name==='Sovereign Iron');
el('alternatives').onclick({target:{dataset:{action:String(irreversible)}}});
assert.match(el('step').html,/permanently blocking/);
assert.match(el('rolledFamily').html,/data-search=/);
const badRow=last.actions[irreversible].rows.findIndex(r=>r.add==='521');
el('rolls').onclick({target:{dataset:{roll:String(badRow)}}});
assert.match(el('step').html,/Brick for this target/);
assert.doesNotMatch(el('step').html,/id="recordNext"/);
el('newBase').onclick();el('startwhite').onclick();el('confirmStart').onclick();
assert.equal(request.mods.length,0);
assert.equal(request.targets.length,5);
assert.equal(request.fractures.length,0);
assert.equal(el('history').html,'');

// Active copies are rolls even from Analysis and Profit. The snapshot
// remains resumable and duplicate or uncertain pastes cannot spend twice.
const memory=new Map();
ctx.localStorage={getItem:k=>memory.get(k)||null,setItem:(k,v)=>memory.set(k,v),removeItem:k=>memory.delete(k)};
const pasteRoll=text=>{
  const event={target:{tagName:'INPUT',classList:{contains:n=>n==='craftQuery'}},
    clipboardData:{getData(){return text;}},preventDefault(){this.consumed=true;}};
  ctx.document.paste(event);
  assert(event.consumed);
};
const firstBlue=blue.replace('30%','35%').replace('Cheetah','Hellion');
const secondBlue=firstBlue.replace('Wrapped Sandals','Wrapped Sandals of Tzteosh')+'\n+44% to Fire Resistance';
launch(boots);
pasteRoll(firstBlue);
assert(el('modal').open && el('copyStart'));
assert.equal(request.targets.join(','),targetIds);
el('close').onclick();
el('startwhite').onclick();
assert.equal((el('goalTracker').html.match(/data-state=/g)||[]).length,6);
assert.equal((el('currencyTimeline').html.match(/data-phase="possible"/g)||[]).length,5);
assert(el('editor').hidden);
el('navMath').onclick();
pasteRoll(firstBlue);
assert.equal(request.mods.join(','),'450');
assert.equal(request.targets.join(','),targetIds);
assert.match(el('goalTracker').html,/1 \/ 6 met/);
assert.match(el('currencyTimeline').html,/data-phase="recorded"/);
pasteRoll(firstBlue);
assert.match(el('incoming').html,/already recorded/);
el('navSale').onclick();
pasteRoll(secondBlue);
assert.equal(request.mods.join(','),'450,43');
assert.match(el('goalTracker').html,/2 \/ 6 met/);
assert.equal((el('currencyTimeline').html.match(/data-phase="recorded"/g)||[]).length,2);
pasteRoll(native);
assert(el('modal').open);
assert.equal(request.targets.join(','),targetIds);
assert.equal(request.mods.join(','),'450,43');
el('close').onclick();
launch(null);
assert.match(el('resumeBar').html,/Continue craft/);
el('resumeNow').onclick();
assert.equal(request.targets.join(','),targetIds);
assert.equal(request.mods.join(','),'450,43');
assert.match(el('history').html,/2 recorded steps/);
el('undo').onclick();
assert.equal(request.mods.join(','),'450');
el('editSetup').onclick();
assert(!el('editor').hidden);
el('clear').onclick();
el('forgetNow').onclick();
el('forgetYes').onclick();
assert.equal(memory.size,0);

// The glove workshop can use a full item only after a separate opt-in.
// Ordinary Well planning still requires an opening and can now record +2.
launch(null);
worked(11);
assert.match(el('workshop').html,/Keep this \+2 pair/);
assert.match(el('sourceChoice').html,/17747/);
assert.match(el('step').html,/Greater Essence of Opulence/);
el('recordNext').onclick();
assert.match(el('workshop').html,/Dextral Exaltation/);
const dextral=last.actions.findIndex(a=>a.name==='Omen of Dextral Exaltation + Perfect Exalted Orb');
el('gloveAction').onclick({currentTarget:{dataset:{choice:String(dextral)}}});
const res=last.actions[dextral].rows.findIndex(r=>r.add==='42');
el('rolls').onclick({target:{dataset:{roll:String(res)}}});
assert.match(el('workshop').html,/Manual fracture/);
el('gloveFracture').onclick();
const glove='Item Class: Gloves\nRarity: Rare\nTerror Touch\nBlacksteel Gauntlets\n--------\nItem Level: 82\n--------\n'+
  'Can roll Marksman modifiers (rune)\n--------\n39% increased Projectile Speed (fractured)\n';
el('rollCopy').value=glove+'+2 to Level of all Projectile Skills\n16% increased Rarity of Items found (crafted)\n+38% to Fire Resistance';
el('matchRoll').onclick();
assert.match(el('matchResult').html,/Fractured/);
el('syncRoll').onclick();
assert.equal(request.fractures.join(','),'17727');
assert.match(el('history').html,/cost incomplete/);
worked(12);
assert.match(el('workshop').html,/Budget starter/);
worked(13);
assert.match(el('step').html,/Omen of Dextral Necromancy/);
assert.match(el('goalTracker').html,/Reveal/);
assert.match(el('currencyTimeline').html,/Preserved Rib/);
assert.doesNotMatch(el('currencyTimeline').html,/Chaos Orb/);
el('limit').value='1';el('limit').oninput();
assert.match(el('step').html,/Cycle paused/);
assert.doesNotMatch(el('step').html,/cycleRecord/);
assert.doesNotMatch(el('currencyTimeline').html,/data-phase="current"/);
el('limit').value='';el('limit').oninput();
const pickMiss=el('step').html.match(/value="(\d+)">T2 · \+1 to Level of all Projectile Skills/);
change('cycleTier',pickMiss[1]);
el('cycleRecord').onclick();
assert.equal(request.desecrated.join(','),'17746');
assert.match(el('step').html,/Reset the miss/);
change('cycleEssence','Perfect Essence of Opulence');
el('cycleRecord').onclick();
assert.equal(request.crafted.join(','),'15070');
assert.equal(request.desecrated.length,0);
assert.match(el('step').html,/Reveal a suffix/);
const readyGlove=glove+'Adds 14(10-15) to 25(18-26) Physical Damage to Attacks\nAdds 24(20-24) to 33(33-36) Fire damage to Attacks\n'+
  '+45% to Fire Resistance (fractured)\n+35 to Dexterity (fractured)';
pasteRoll(readyGlove+'\n+2 to Level of all Projectile Skills (desecrated)');
assert(last.complete);
assert.equal(request.desecrated.join(','),'17747');
assert.match(el('history').html,/3 recorded/);
el('undo').onclick();
assert.match(el('step').html,/Reveal a suffix/);
el('toggleCycle').onclick();
assert.match(el('workshop').html,/Review suffix cycle/);
el('pasteCurrent').onclick();
el('copied').value=readyGlove.replace('Can roll Marksman modifiers (rune)','');
el('read').onclick();
assert.match(el('issue').html,/Kolr/);
el('copied').value=readyGlove;
el('read').onclick();
assert(!request.cycle);
change('well','17747');
assert(last.ready);
assert.match(el('wellNow').html,/value="17747"/);
change('wonTier','17747');
el('wonWell').onclick();
assert(last.complete && request.desecrated.includes('17747'));
worked(16);
const spiritCopy='Item Class: Amulets\nRarity: Rare\nDoom Bond\nGold Amulet\n--------\nItem Level: 82\n--------\n'+
  '+3 to Level of all Projectile Skills\n+24 to Intelligence\n+30% to Fire Resistance\n'+
  '+150 to maximum Life (fractured)\n48% increased Armour (fractured)\n';
change('cycleTries','7');
assert.match(el('result').html,/7 cycles/);
const spiritChoice=el('step').html.match(/value="(\d+)">T2 · \+\(43-46\) to Spirit/);
change('cycleTier',spiritChoice[1]);
assert(el('cycleRecord').disabled);
change('cycleSpirit','44');
el('cycleRecord').onclick();
assert.equal(request.rolls['1210'],44);
assert.match(el('step').html,/Reset the miss/);
assert.match(el('goalTracker').html,/Rolled 44/);
change('cycleEssence','Runic Alloy');
pasteRoll(spiritCopy+'9% increased maximum Runic Ward (crafted)');
assert.equal(request.crafted.join(','),'16652');
assert.equal(request.rolls['1210'],undefined);
pasteRoll(spiritCopy+'+45 to Spirit (desecrated)');
assert(last.complete);
assert.match(el('history').html,/\+45 Spirit/);
el('undo').onclick();
assert.match(el('step').html,/Reveal a prefix/);
el('pasteCurrent').onclick();
el('copied').value=spiritCopy;
el('read').onclick();
assert(last.ready);
change('wonTier','1210');
assert(el('wonWell').disabled);
change('wellSpirit','43');
assert.doesNotMatch(el('wellCheck').textContent,/Target hit/);
change('wellSpirit','46');
assert.match(el('wellCheck').textContent,/Target hit/);
el('wonWell').onclick();
assert(last.complete);
assert.equal(request.rolls['1210'],46);
worked(17);
change('cycleBlocker','7');
assert.equal(el('workshop').html.includes('value="7" selected'),true);
console.log('Craft state, route and dashboard handler tests passed.');
