// Verify matching from complete clipboard text against actual solver outcomes.
'use strict';
const assert=require('node:assert/strict');
const data=require('../src/Resources/CraftData.json');
const C=require('../src/Crafting/engine'), I=require('../src/Crafting/import');
const R=require('../src/Crafting/recovery'), P=require('../src/Crafting/progress');
const Art=require('../src/Crafting/art');
const timeline=require('../src/Crafting/timeline');
const boots=data.pools.find(p=>p.name==='Boots (INT)');
const base={pool:boots.name,base:'Wrapped Sandals',level:82,mods:[],targets:['449','42','49','1183','198','250'],
  rarity:'Normal',rare:true,repair:true,protect:true,augments:[],fractures:[],crafted:[],desecrated:[]};
const snapshot=structuredClone(base);
const plan=C.solve(boots,base);
const first=plan.actions[0];
const blue=I.parse("Item Class: Boots\nRarity: Magic\nHellion's Wrapped Sandals\n--------\nItem Level: 82\n--------\n35% increased Movement Speed",data);
const check=(item,action=first)=>P.identify(C,R,boots,base,action,item);
const match=check(blue);
assert.equal(first.rows[match.i].add,'450');
assert.deepEqual(base,snapshot);
for(const diff of [{level:81},{base:'Sekhema Sandals'},{rarity:'Rare'},{mods:['449']},{mods:[]},{mods:['450','42']},
  {lines:['unsupported roll']},{fractures:['450']},{desecrated:['450']},{crafted:['450']},{augments:['unknown']},
  {error:'Mirrored'},{warnings:['The item is marked desecrated.']}]) assert(check({...blue,...diff}).error);
const one=first.rows[match.i];
assert(check(blue,{rows:[one,one]}).error);
assert.equal(check({...blue,mods:['449']},plan.actions.find(a=>a.name==='Orb of Transmutation')).error,undefined);
const index=new Map(C.allMods(boots).map(m=>[m.id,m]));
const groups=P.groupRows(index,first);
assert.equal(groups.flatMap(g=>g.rows).length,first.rows.length);
assert.equal(P.groupRows(index,first,undefined,'hellion T1')[0].rows[0].i,match.i);
assert.equal(P.groupRows(index,first,undefined,'nonexistent').length,0);
const sword=data.pools.find(p=>p.name==='One Hand Swords');
const bad={...base,pool:sword.name,base:'Imperial Sword',mods:['617','502','1051','943','7','618'],
  targets:['617','502','1051','943','624'],rarity:'Rare'};
const repair=C.solve(sword,bad);
const chaos=repair.actions.find(a=>a.name==='Omen of Whittling + Perfect Chaos Orb');
const source=new Map(C.allMods(sword).map(m=>[m.id,m]));
assert.equal(P.groupRows(source,chaos,undefined).length,0);
assert.equal(P.groupRows(source,chaos,'618').flatMap(g=>g.rows).length,chaos.rows.length);
const updated={...bad,mods:['7','625','943','1051','617','502']};
const win=P.identify(C,R,sword,bad,chaos,updated);
assert.equal(chaos.rows[win.i].status,'Finish');
const mark=repair.actions.find(a=>a.name==='Sovereign Iron');
assert(P.identify(C,R,sword,bad,mark,updated).error);
const partial=P.identify(C,R,sword,bad,mark,updated,true);
assert(partial.verify && mark.rows[partial.i].fracture);
assert.equal(mark.rows[P.identify(C,R,sword,bad,mark,{...updated,fractures:['625']}).i].add,'625');
const context={C,art:Art,spec:base,plan,pool:boots,index,log:[],view:0,esc:String,pct:String,
  amount:n=>Number.isFinite(n)?n+' ex':'Unpriced',htmlMod:m=>m.text,prices:{}};
assert.match(timeline.timeline(context),/Unpriced/);
assert.equal((timeline.timeline(context).match(/data-phase="current"/g)||[]).length,1);
assert.match(timeline.targets(context),/Can roll/);
assert.match(timeline.targets({...context,pool:sword,index:source,spec:bad,plan:repair}),/Blocked/);
assert.equal(timeline.timeline({...context,plan:{complete:true}}).includes('data-phase="possible"'),false);
assert.deepEqual(base,snapshot);
for(const p of data.pools) {
  for(const svg of [Art.item(p.name),...C.currencyNames(p).map(n=>Art.currency(n))]) {
    assert.match(svg,/<svg\b.*class="craftArt"/);
    assert.doesNotMatch(svg,/NaN|undefined|<script|<image|onload=|javascript:/i);
  }
}
console.log('Progression, recorded and pasted outcomes, irreversible misses and offline artwork passed.');
