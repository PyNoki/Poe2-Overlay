// Exercise the exact outcome rows the player can record. A miss stops the
// original cost estimate even when a fresh recovery decision is possible.
'use strict';
const assert=require('node:assert/strict');
const C=require('../src/Crafting/engine');
const R=require('../src/Crafting/recovery');
const {pools}=require('../src/Resources/CraftData.json');
const sword=pools.find(p=>p.name==='One Hand Swords');
const rings=pools.find(p=>p.name==='Rings');
const amulets=pools.find(p=>p.name==='Amulets');
const kept=['617','502','1051','7','16'];
const base={base:'Imperial Sword',level:82,rarity:'Rare',rare:true,repair:true,
  mods:kept,targets:kept.concat('624'),protect:true};
function expect(spec,kind,pool=sword) {
  const plan=C.solve(pool,spec);
  const state=R.assess(C,pool,spec,plan);
  assert.equal(state.kind,kind,JSON.stringify(state));
  assert(state.title && state.reason);
  return {plan,state};
}
function record(spec,action,id,pool=sword) {
  const chosen=C.solve(pool,spec).actions.find(a=>a.name===action);
  assert(chosen,'Action missing: '+action);
  const row=chosen.rows.find(r=>r.add===id);
  assert(row,'Outcome missing: '+id);
  const before=structuredClone(spec);
  const next=R.after(C,pool,spec,row);
  assert.deepEqual(spec,before);
  assert.deepEqual(next.targets,spec.targets);
  assert.notEqual(next.mods,spec.mods);
  assert.equal(next.now,null);
  return next;
}
const original=expect(base,'playable');
const weak=original.plan.actions.find(a=>a.name==='Exalted Orb').rows.find(r=>r.add==='618');
assert.equal(weak.status,'Stop');
const miss=R.after(C,sword,base,weak);
assert.equal(miss.repair,true);
const recover=expect(miss,'rescue');
assert.equal(recover.plan.actions[0].name,'Omen of Whittling + Perfect Chaos Orb');
const mark=recover.plan.actions.find(a=>a.name==='Sovereign Iron');
assert(Math.abs(mark.brick-(1-mark.p))<1e-10);
assert(mark.rows.find(r=>r.add==='521').permanent);
assert.equal(recover.plan.actions[0].brick,0);
assert.match(recover.state.reason,/Squire's blocks T2 Emperor's/);
assert(recover.plan.actions[0].p>0);
expect(record(base,'Exalted Orb','625'),'complete');
expect({...miss,fractures:['618']},'brick');
expect({...miss,protected:['618']},'protected');
expect({...miss,repair:false},'blocked');
expect({...base,mods:['617','502','1051','7','16','625'],
  targets:['616','502','1050','624','15057']},'protected');
expect({...base,limit:0.5},'budget');
expect({...base,now:100,win:120,miss:10},'sell');
expect({...base,level:10},'error');

// A mark miss can be permanent even if the fractured roll is unrelated
// to the target family. Chaos can roll exactly the same stat and be freed.
const marked=record(miss,'Sovereign Iron','521');
assert.deepEqual(marked.fractures,['521']);
assert.equal(marked.repair,false);
assert.match(expect(marked,'brick').state.reason,/prefix slots/);
const changed=record(miss,'Omen of Whittling + Perfect Chaos Orb','521');
assert.equal(changed.repair,false);
expect(changed,'blocked');
expect({...changed,repair:true},'rescue');
expect(record(miss,'Sovereign Iron','625'),'complete');

// A Magic base has fewer slots than the eventual Rare. Do not use the
// Magic cap to diagnose a brick or silently select the desired roll.
const blank={...base,rarity:'Normal',mods:[],targets:['617'],now:1};
const blue=record(blank,'Orb of Transmutation','616');
assert.equal(blue.rarity,'Magic');
assert.deepEqual(blue.mods,['616']);
expect(blue,'rescue');
const empty=record(blue,'Orb of Annulment',undefined);
assert.deepEqual(empty.mods,[]);
assert.equal(empty.rarity,'Magic');
expect(empty,'playable');
const optedOut=record({...blank,repair:false},'Orb of Transmutation','616');
assert.equal(optedOut.repair,false);
expect(optedOut,'blocked');
expect({...blue,mods:['502'],fractures:['502']},'playable');
const ring={...base,base:'Tenebrous Ring',mods:['85'],targets:['102']};
expect({...ring,fractures:['85']},'brick',rings);
expect({...ring,protected:['85']},'protected',rings);
expect({...ring,targets:['85'],fractures:['85']},'complete',rings);

// Remove stale source flags even if a replacement returns the same id.
const replaced=R.after(C,sword,{...miss,crafted:['618'],protected:['7']},
  {remove:'618',add:'618',rarity:'Rare'});
assert.deepEqual(replaced.crafted,[]);
assert.deepEqual(replaced.protected,['7']);
assert.equal(replaced.mods.filter(id=>id==='618').length,1);
const essence=record({...base,mods:['617','502','7'],targets:['617','502','15057','624'],
  fractures:['617'],protected:['502']},'Omen of Dextral Crystallisation + Perfect Essence of Battle','15057');
assert.deepEqual(essence.mods,['617','502','15057']);
assert.deepEqual(essence.fractures,['617']);
assert.deepEqual(essence.protected,['502']);
assert.deepEqual(essence.crafted,['15057']);
assert(essence.usedPerfect && essence.repair);

// The same number rolled naturally cannot fulfill a specific Well source.
const spirit={...base,base:'Stellar Amulet',mods:['85','7','1209'],targets:['85','7','1210'],
  well:'1210',desecrated:['1209']};
expect(spirit,'rescue',amulets);
const ready=record(spirit,'Omen of Light + Orb of Annulment',undefined,amulets);
assert.deepEqual(ready.desecrated,[]);
expect(ready,'well',amulets);
const rolled={...ready,mods:['85','7','1210']};
expect({...rolled,desecrated:['1210']},'complete',amulets);
expect({...rolled,fractures:['1210']},'brick',amulets);
expect({...rolled,well:null,fractures:['1210']},'complete',amulets);
console.log('Craft recovery, brick detection and recorded outcomes passed.');
