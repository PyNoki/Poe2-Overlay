'use strict';
const assert=require('node:assert/strict');
const C=require('../src/Crafting/engine');
const {compare}=require('../src/Crafting/starters');
const {pools}=require('../src/Resources/CraftData.json');
const pool=name=>pools.find(p=>p.name===name);
const normal=(base,targets,options={})=>({
  base,targets,level:82,rarity:'Normal',mods:[],rare:true,protect:true,...options
});
const rates=p=>Object.fromEntries(C.currencyNames(p).map(n=>[n,n.startsWith('Perfect')?4:1]));
function near(x,y) {
  assert(Math.abs(x-y)<=Math.max(x,y)*1e-10,x+' vs '+y);
}

// Independently enumerate every desired natural single and opposite-side
// pair. The comparison must match their best conditional completion odds.
function verify(p,spec) {
  const before=structuredClone(spec);
  const white=C.solve(p,spec);
  const result=compare(C,p,spec,white);
  assert.deepEqual(spec,before);
  assert(!result.partial && !result.error);
  assert.deepEqual(result.white.mods,[]);
  near(result.white.p,white.actions[0].p);
  const mods=p.mods.filter(m=>spec.targets.includes(m.id));
  const singles=mods.map(m=>[m.id]);
  const pairs=mods.filter(m=>m.side==='prefix').flatMap(m=>
    mods.filter(n=>n.side==='suffix').map(n=>[m.id,n.id]));
  for (const [option,sets] of [[result.single,singles],[result.pair,pairs]]) {
    const rows=sets.map(held=>C.solve(p,{...spec,rarity:'Magic',mods:held}).actions[0]);
    near(option.p,Math.max(...rows.map(r=>r.p)));
    const chosen=rows[sets.findIndex(ids=>ids.join()===option.mods.join())];
    assert.equal(option.first,chosen.name);
    assert.equal(option.mean,chosen.mean);
    assert.equal(option.max,chosen.max);
    assert.equal(option.risk,chosen.risk);
    assert.equal(option.dead,chosen.dead);
  }
  return result;
}

const boots=pool('Boots (INT)');
const target=normal('Wrapped Sandals',['449','42','49','1183','198','250'],{prices:rates(boots)});
const bootsPlan=verify(boots,target);
assert.equal(bootsPlan.best,'pair');
assert.equal(bootsPlan.minLevel,71);
assert.deepEqual(bootsPlan.single.mods,['42']);
assert.deepEqual(bootsPlan.pair.mods,['198','42']);
near(bootsPlan.white.p,0.0013956831725606199);
near(bootsPlan.pair.p,0.012595391568496704);
assert(bootsPlan.pair.p<1);
assert.match(compare(C,boots,{...target,level:70}).error,/level 71/);
assert.match(compare(C,boots,{...target,base:'Imperial Sword'}).error,/base/);

// The current item and its sell value cannot leak into a new starting item.
const inProgress={...target,rarity:'Rare',mods:['449','42','49'],fractures:['449'],
  crafted:['42'],desecrated:['49'],protected:['449'],usedPerfect:true,now:100,miss:1,win:101};
const existing=C.solve(boots,inProgress);
assert.deepEqual(compare(C,boots,inProgress,existing),bootsPlan);
const sale={...target,now:100,miss:1,win:101};
const losing=C.solve(boots,sale);
assert(losing.profit && losing.stop);
assert.deepEqual(compare(C,boots,sale,losing),bootsPlan);

const sword=pool('One Hand Swords');
const blade=normal('Imperial Sword',['617','502','624','1051','943']);
const swordPlan=verify(sword,blade);
assert.equal(swordPlan.best,'pair');
assert.equal(swordPlan.minLevel,82);
assert.equal(swordPlan.pair.mean,null);
assert(swordPlan.pair.mods.includes('617'));
assert(swordPlan.pair.p<1e-5);
// A cap can rule out every Transmutation yet still leave a legal blue
// route. Identical sides cannot both be present on a Magic sword.
const cap=normal('Imperial Sword',['617','502'],{prices:{'Regal Orb':1},limit:1});
const capped=compare(C,sword,cap,C.solve(sword,cap));
assert.equal(capped.white.p,0);
assert.equal(capped.pair,null);
assert.equal(capped.best,'single');
assert.equal(capped.single.first,'Regal Orb');
assert.equal(compare(C,sword,{...cap,limit:0.1}).best,null);

// An already complete Magic target costs nothing more when Rare is optional.
const wand=pool('Wands');
const magic=normal(wand.bases[0],['873','1561'],{rare:false,limit:1});
const affinity=compare(C,wand,magic);
assert.deepEqual(affinity.pair.mods,['873','1561']);
assert(affinity.pair.complete && affinity.pair.p===1 && affinity.pair.mean===0);
assert.deepEqual(affinity.single.mods,['1561']); // 873 blocks a later 1561
const spell=compare(C,wand,{...magic,targets:['15061']});
assert.deepEqual(spell.single.mods,['864']); // natural +2, never the crafted id

const body=pool('Body Armours (INT)');
const armour=normal('Altar Robe',['1210','24','15042','204','51','43'],{well:'1210'});
const robe=compare(C,body,armour,C.solve(body,armour));
assert.equal(robe.reveal,'1210');
assert.equal(robe.best,'single');
assert.deepEqual(robe.single.mods,['51']);
assert.equal(robe.pair.p,0); // some blue pairs leave no safe Perfect Essence step
for (const x of [robe.single,robe.pair])
  assert(!x.mods.includes('1210') && !x.mods.includes('15042'));
const exclusive=compare(C,body,normal('Altar Robe',['15538']));
assert.equal(exclusive.reveal,'15538');
assert.equal(exclusive.best,'white');
assert(!exclusive.single && !exclusive.pair);
const ring=compare(C,pool('Rings'),normal('Tenebrous Ring',['102']));
assert.match(ring.error,/Rare rarity only/);

const gloves=pool('Gloves (STR)');
const rune=normal('Titan Mitts',['17747','466'],{rare:false,limit:1,augments:["Kolr's Hunt"]});
const socketed=C.withAugments(gloves,rune.augments);
assert.deepEqual(compare(C,socketed,rune).pair.mods,['466','17747']);
assert.match(compare(C,socketed,{...rune,augments:[]}).error,/missing/);
console.log('White and Magic starter comparisons passed.');
