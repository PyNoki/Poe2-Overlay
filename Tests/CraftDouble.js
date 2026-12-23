// node Tests/CraftDouble.js
'use strict';
const assert = require('node:assert/strict');
const Crafter = require('../src/Crafting/engine.js');
const {compare} = require('../src/Crafting/double.js');
const sword = require('../src/Resources/CraftData.json').pools.find(p => p.name==='One Hand Swords');
const name = n => sword.mods.find(m => m.name===n).id;
const sin = 'Omen of Sinistral Exaltation', dex = 'Omen of Dextral Exaltation';
const greater = 'Omen of Greater Exaltation', perfect = 'Perfect Exalted Orb';
const prices = {[sin]:4,[dex]:3,[greater]:1,[perfect]:10,'Greater Exalted Orb':5};
const near = (a,b) => assert(Math.abs(a-b)<1e-12,a+' vs '+b);
const hybrid = name("Dictator's"), phys = name('Merciless'), flat = name('Flaring');
const war = name('of War'), speed = name('of Celebration'), strength = name('of the Titan');
const spec = {rarity:'Rare',level:82,mods:[hybrid,war,speed,strength],targets:[hybrid,phys,flat],
    protected:[hybrid],fractures:[war],prices};
const plan = Crafter.solve(sword,spec);
const rows = compare(Crafter,sword,spec,plan,prices);
assert.equal(rows.length,3);

// Independent sums from the class table. The hybrid and all three suffixes
// stay intact. Each first hit removes every tier of its own family.
for (const [i,total,afterPhys,afterFlat] of [[0,39395,35620,33095],[1,16095,15720,13795],[2,10195,10020,8895]]) {
    const row = rows[i], orb = [1,5,10][i];
    assert.equal(row.side,'prefix');
    assert.deepEqual(row.doubleItems,[greater,row.currency]);
    assert.deepEqual(row.singleItems,[row.currency]);
    near(row.p,25/total*100/afterPhys + 100/total*25/afterFlat);
    near(row.firstHit,125/total);
    near(row.earlyStop,1-125/total);
    near(row.doubleCost,1+orb);
    near(row.singleCost,orb*(1+125/total));
    near(row.singleMax,2*orb);
    near(row.saving,row.singleCost-row.doubleCost);
}
assert.deepEqual(compare(Crafter,sword,{...spec,protected:[],fractures:[]},plan,prices),rows);

// A second open side requires one directional omen for the double, and a
// fresh one per single. The step cap compares individual payments.
const open = {...spec,mods:[hybrid,war]};
const run = (s,p=prices) => compare(Crafter,sword,s,{},p);
const prefix = run(open)[2];
assert.deepEqual(prefix.doubleItems,[greater,sin,perfect]);
assert.deepEqual(prefix.singleItems,[sin,perfect]);
near(prefix.p,rows[2].p);
near(prefix.doubleCost,15);
near(prefix.singleFee,14);
near(prefix.singleMax,28);
near(prefix.singleCost,14*(1+125/10195));
assert.equal(run({...open,limit:15}).length,3);
assert.equal(run({...open,limit:14}).length,2);
assert.equal(run({...open,limit:5}).length,0);
assert.equal(run({...open,limit:100},{...prices,[greater]:null}).length,0);
const unpriced = run(open,{...prices,[greater]:null})[2];
assert.equal(unpriced.doubleCost,null);
assert.equal(unpriced.saving,null);
near(unpriced.singleCost,prefix.singleCost);

// Thrud's Might adds 2,750 legal suffix weight but grants neither target.
const suffix = {...open,mods:[strength],targets:[war,speed],protected:[],fractures:[]};
const rune = {...suffix,augments:["Thrud's Might"]};
const active = Crafter.withAugments(sword,rune.augments);
const extra = compare(Crafter,active,rune,{},prices)[2];
assert.deepEqual(extra.doubleItems,[greater,dex,perfect]);
near(extra.p,2*100/24100*100/23800);
near(run(suffix)[2].p,2*100/21350*100/21050);
assert.deepEqual(run({...rune,targets:[active.augments[0].mods[0].id,speed]}),[]);

// The minimum-level exception keeps a level-45 top tier. A hit on A
// blocks the only suffix, so that branch needs no second directional omen.
function mod(id,family,tier,level,weight,groups,side='prefix') {
    return {id,family,tier,level,weight,groups,side,tags:[],name:id,text:id};
}
const test = {name:'Fixture',weighted:true,mods:[
    mod('a','A',1,45,2,['A']),mod('a2','A',2,20,6,['A']),
    mod('b','B',1,60,3,['B']),mod('b2','B',2,41,9,['B']),
    mod('c','C',1,60,4,['B']),mod('d','D',1,60,1,['D']),
    mod('suffix','E',1,60,7,['A'],'suffix')
]};
const wanted = {rarity:'Rare',level:60,mods:[],targets:['a','b']};
const result = () => compare(Crafter,test,wanted,{},prices)[2];
near(result().p,2/10*3/8 + 3/10*2/3);
near(result().singleCost,14 + 2/10*10 + 3/10*14);
test.mods[2].blocks=['A']; // B before A is no longer a winning order.
near(result().p,2/10*3/8);
near(result().earlyStop,0.8);
near(result().singleCost,14 + 2/10*10);
test.mods[5].blocks=['A','B','C']; // D would leave no eligible second prefix.
assert.deepEqual(compare(Crafter,test,wanted,{},prices),[]);

for (const change of [{rarity:'Magic'},{homogeneous:true},{well:phys},{targets:[phys]},
    {targets:[phys,speed]},{targets:[phys,flat,speed]},{mods:[hybrid,war,name('Heavy')]}]) {
    assert.deepEqual(run({...open,...change}),[]);
}
assert.deepEqual(compare(Crafter,sword,spec,{reveal:flat},prices),[]);
assert.deepEqual(compare(Crafter,{...sword,weighted:false},spec,plan,prices),[]);
console.log('Two-roll Exalt comparisons passed.');
