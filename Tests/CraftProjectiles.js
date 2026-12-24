'use strict';
const assert=require('node:assert/strict');
const data=require('../src/Resources/CraftData.json');
const C=require('../src/Crafting/engine'), R=require('../src/Crafting/recovery');
const P=require('../src/Crafting/progress'), I=require('../src/Crafting/import');
const T=require('../src/Crafting/timeline'), cycle=require('../src/Crafting/cycles');
const base=data.pools.find(p=>p.name==='Gloves (STR/DEX)');
const augments=["Kolr's Hunt"], pool=C.withAugments(base,augments);
const index=new Map(C.allMods(pool).map(m=>[m.id,m]));
const start={pool:pool.name,base:'Blacksteel Gauntlets',level:82,rarity:'Rare',cycle:true,augments,
  mods:['17727','465','474','43','17','1035'],targets:['17727','464','473','17747'],
  fractures:['17727','43','17'],protected:[],protect:true,crafted:[],desecrated:[],repair:true};
const saved=structuredClone(start);
const gold='Perfect Essence of Opulence', shock='Perfect Essence of Grounding';
const prices={'Omen of Dextral Necromancy':3,'Preserved Rib':0.75,[gold]:0.25,[shock]:0.5};
const inspect=(spec,quotes=prices)=>cycle.inspect({C,pool,index,spec,prices:quotes});
const withChanges=edits=>inspect({...start,...edits});
const first=inspect(start);
assert(first.active && !first.miss);
assert.equal(first.reset.name,gold);
assert.equal(first.step.fee,3.75);
assert.equal(first.fee,4);
assert.equal(first.budget,240);
assert.equal(first.margin,null);
assert(!('p' in first.step));
assert.equal(withChanges({cycle:false}).active,false);
assert.equal(withChanges({cycleEssence:shock}).budget,255);
assert.equal(inspect(start,{...prices,[gold]:9}).reset.name,shock);
assert.equal(inspect(start,{...prices,[gold]:null}).reset.name,shock);
for (const unavailable of [0,-2,null,NaN,Infinity]) {
  const expired=inspect(start,{...prices,'Preserved Rib':unavailable});
  assert.equal(expired.budget,null);
  assert.match(expired.warning,/missing quote/);
}
assert.equal(withChanges({limit:3.75}).warning,'');
assert.match(withChanges({limit:3.74}).warning,/step limit/);
assert.match(withChanges({now:10,win:250}).warning,/Stop/);
assert.equal(withChanges({now:10,win:251}).warning,'');
assert.equal(withChanges({fractures:['43','17']}).budget,240);
assert.equal(withChanges({fractures:['43'],protected:['17']}),null);
assert.equal(withChanges({augments:[]}),null);
assert.equal(withChanges({targets:['17746']}).budget,null);
assert.equal(withChanges({targets:['17746']}).goal.id,'17746');
assert.equal(withChanges({locked:true}),null);
assert.equal(withChanges({rarity:'Magic'}),null);
assert.match(withChanges({protected:['1035']}).reason,/protected/);
assert.match(withChanges({crafted:['465']}).reason,/crafted slot/);
assert.match(withChanges({desecrated:['465']}).reason,/desecration/);
assert.match(withChanges({fractures:['43','17','1035']}).reason,/All suffixes/);
assert.match(withChanges({mods:start.mods.slice(0,-1)}).reason,/open/);
assert.match(withChanges({mods:start.mods.filter(id=>id!=='474'),targets:['17747']}).reason,/prefixes/);
assert.match(withChanges({targets:['17747','1035']}).reason,/other targets/);
assert.match(withChanges({well:'464'}).reason,/other targets/);
assert.equal(withChanges({crafted:['465'],astrid:true}).budget,240);
for (const id of ['17746','17745','937']) {
  const mods=start.mods.map(m=>m==='43'?id:m);
  assert.match(withChanges({mods,fractures:[id,'17']}).reason,/blocks/);
  // A skill level on the disposable suffix will be removed before rolling.
  assert(withChanges({mods,fractures:['1035','17']}).step.rows.some(r=>r.add==='17747'));
}
const ids=p=>C.wellMods(p).map(m=>m.id);
assert(!ids(base).includes('17747'));
assert(ids(pool).includes('17747'));
assert(!ids(C.withAugments(pool,augments.concat("Katla's Gloom"))).includes('17698'));
assert(!ids(C.withAugments(pool,[])).includes('17747'));
assert(!first.step.rows.some(r=>['43','17','15539','15070'].includes(r.add)));
assert(first.step.rows.every(r=>index.get(r.add).side==='suffix' && r.remove==='1035'));
const ctx={C,spec:start,pool,index,cycle:first,prices,log:[],plan:C.solve(pool,start),esc:String,
  amount:n=>n+' ex',pct:String,htmlMod:m=>m.text,art:{currency:()=>''}};
assert.match(T.targets(ctx),/Reveal/);
assert.match(T.timeline(ctx),/Omen of Dextral Necromancy/);
assert.doesNotMatch(T.timeline(ctx),/Chaos Orb|240 ex/);

// Each confirmation changes just the last suffix. Exercise repeated swaps,
// both kinds of miss and an ordinary stat carrying the desecration flag.
const take=(spec,id)=>{
  const current=inspect(spec), row=current.step.rows.find(r=>r.add===id);
  assert(row,id);
  const next=R.after(C,pool,spec,row);
  assert.equal(C.check(pool,next),null);
  assert.deepEqual(next.fractures,spec.fractures);
  assert.deepEqual(next.mods.slice(0,5),start.mods.slice(0,5));
  assert.equal(next.mods.length,6);
  assert(next.repair);
  return next;
};
let item=start;
for (const id of ['17746','15538','1035']) {
  item=take(item,id);
  assert.deepEqual(item.desecrated,[id]);
  assert.deepEqual(item.crafted,[]);
  assert(inspect(item).miss);
  assert.equal(inspect(item).step.name,gold);
  item=take(item,'15070');
  assert.deepEqual(item.crafted,['15070']);
  assert.deepEqual(item.desecrated,[]);
  assert(!item.usedPerfect);
}
const copy='Item Class: Gloves\nRarity: Rare\nTerror Touch\nBlacksteel Gauntlets\n--------\nItem Level: 82\n--------\n'+
  'Can roll Marksman modifiers (rune)\n--------\n39% increased Projectile Speed (fractured)\n'+
  'Adds 14(10-15) to 25(18-26) Physical Damage to Attacks\nAdds 24(20-24) to 33(33-36) Fire damage to Attacks\n'+
  '+45% to Fire Resistance (fractured)\n+35 to Dexterity (fractured)\n+2 to Level of all Projectile Skills (desecrated)';
const check=text=>P.identify(C,R,pool,item,inspect(item).step,I.parse(text,data));
assert(check(copy.replace(' (desecrated)','')).error);
assert(check(copy.replace(' (fractured)','')).error);
assert(check(copy.replace('39%','21%')).error);
assert.equal(inspect(item).step.rows[check(copy).i].add,'17747');
const complete=take(item,'17747');
assert.deepEqual(complete.desecrated,['17747']);
assert.equal(C.solve(pool,complete).complete,true);
assert(!inspect(complete)?.step);
assert.deepEqual(start,saved);
console.log('Projectile suffix cycle eligibility, quote selection, budget, timeline and pasted outcomes passed.');
