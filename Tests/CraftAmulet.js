// Offline preparation checkpoints for +3 Projectile Skills and Spirit.
'use strict';
const assert=require('node:assert/strict');
const C=require('../src/Crafting/engine');
const {advice}=require('../src/Crafting/amulet');
const {pools}=require('../src/Resources/CraftData.json');
const pool=pools.find(p=>p.name==='Amulets'), index=new Map(C.allMods(pool).map(m=>[m.id,m]));
const plus='951', spirit='1210', suffixes=[plus,'24','64'];
const base={pool:pool.name,base:'Gold Amulet',level:82,targets:[...suffixes,spirit],
  rarity:'Rare',mods:[...suffixes,'84','104','147'],spirit45:true,rare:true,protect:true,
  repair:true,augments:[],fractures:[],protected:[],crafted:[],desecrated:[]};
const prices={'Auric Gold':5,'Preserved Collarbone':3,'Greater Essence of the Body':8,
  'Omen of Catalysing Exaltation':1,'Omen of Greater Exaltation':2,
  'Omen of Dextral Exaltation':4,'Greater Exalted Orb':6};
const ctx={C,pool,index,prices,amount:n=>n+' ex',htmlMod:m=>m.text,plan:{}};
const show=(changes={},extra={})=>advice({...ctx,spec:{...base,...changes},...extra});
const snapshot=structuredClone(base);
assert.equal(show({targets:[plus]}),'');
assert.equal(show({targets:[spirit],mods:['24']}),'');
assert.equal(show({level:74}),'');
assert.equal(show({locked:true}),'');
assert.equal(show({},{plan:{error:'Invalid'}}),'');
assert.equal(show({},{pool:pools.find(p=>p.name==='Rings')}),'');
assert.match(show({targets:[spirit]}),/Protect \+3/);
assert.match(show({base:'Penumbra Amulet',mods:[plus]}),/three prefix and three suffix/);
assert.match(show({rarity:'Normal',mods:[]}),/unfractured amulet.*\+4/);
assert.match(show({mods:['950']}),/suffix is blocked/);
for (const settings of [{crafted:['24']},{desecrated:['64']},{mods:[plus,'24','15538']}])
  assert.match(show(settings),/Keep all three suffixes natural/);
assert.match(show({fractures:['24']}),/prevents new Forgemarks/);
assert.match(show({fractures:['104']}),/prevents new Forgemarks/);
assert.match(show({mods:[plus,'24','63']}),/requested tier is blocked/);
assert.match(show({mods:[plus,'24','64','84'],well:'24'}),/Well slot/);

// Navigation points to an actual eligible solver action. Never manufacture
// a row for the manual stacked-omen option.
const blue={rarity:'Magic',mods:[plus],well:spirit,spirit45:false};
const plan=C.solve(pool,{...base,...blue,prices});
const menu=show(blue,{plan}), button=menu.match(/id="gloveAction" data-choice="(\d+)"/);
assert(button);
assert.equal(plan.actions[+button[1]].name,'Greater Essence of the Body');
assert(plan.actions[+button[1]].p>0);
assert.doesNotMatch(show(blue,{plan,view:+button[1]}),/gloveAction/);
assert.doesNotMatch(show(blue,{plan:{...plan,stop:true}}),/gloveAction/);
assert.match(show({...blue,mods:[plus,'86']}),/Regal upgrade/);
const double=show({mods:[plus,'84'],crafted:['84']});
assert.match(double,/Adaptive Catalyst.*elemental catalyst.*Catalysing.*Greater Exaltation.*Dextral Exaltation.*13 ex/);
assert.match(double,/gloveFracture/);
assert.doesNotMatch(show({mods:[plus,'84','104','147']}),/Dextral Exaltation/);
assert.match(show({mods:[plus,'84','24']}),/One suffix remains/);
const open={mods:[...suffixes,'84','104']};
assert.match(show(open),/Preserved Collarbone.*3 ex.*Skip Abyssal Echoes/);
assert.doesNotMatch(show(open,{plan:{ready:true}}),/gloveFracture/);
assert.doesNotMatch(show({...open,desecrated:['104']}),/Preserved Collarbone/);
assert.doesNotMatch(show({mods:[...suffixes,'1209']}),/Preserved Collarbone/);

const marks=show({crafted:['84'],desecrated:['147']});
assert.match(marks,/2 × Auric Gold · 10 ex.*Leave .*maximum Mana.*before.*Reforging Bench/);
assert.match(marks,/maximum Life.*maximum Energy Shield.*gloveFracture/);
assert.match(show({},{prices:{}}),/Unpriced/);
assert.match(show({limit:4}),/step limit/);
assert.doesNotMatch(show({limit:5}),/step limit/);
assert.match(show({now:500,win:510}),/Stop/);
assert.doesNotMatch(show({protected:['84']}),/Auric Gold/);
assert.doesNotMatch(show({targets:[...base.targets,'147']}),/Auric Gold/);
assert.equal(show({fractures:['84','147']}),'');
const rolled={mods:[...suffixes,'84','147',spirit],fractures:['84','147']};
assert.equal(show({...rolled,rolls:{[spirit]:44}}),'');
assert.match(show({...rolled,rolls:{[spirit]:45}},{plan:{complete:true}}),/Stop rolling Spirit.*Adaptive Catalyst.*stale/);
assert.match(show({...rolled,spirit45:false,rolls:{[spirit]:43}}),/Stop rolling Spirit/);
assert.match(show({...rolled,fractures:[spirit,'84'],rolls:{[spirit]:44}}),/fractured Spirit roll blocks/);
assert.match(show({...rolled,fractures:[]}),/Confirm at least 45/);
assert.match(show({mods:[...suffixes,'1211']}),/Stop rolling Spirit/);
assert.doesNotMatch(show({...rolled,targets:[plus,'1211'],rolls:{[spirit]:46}}),/Stop rolling Spirit/);
assert.deepEqual(base,snapshot);
console.log('Amulet starters, suffix preparation, Auric Gold checks and Spirit handoff passed.');
