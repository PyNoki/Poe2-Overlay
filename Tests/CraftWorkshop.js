// The workshop illustrates independent starters. Only confirmed affixes
// affect the checkpoint and no sample prices enter the main route.
'use strict';
const assert=require('node:assert/strict');
const {pools}=require('../src/Resources/CraftData.json');
const C=require('../src/Crafting/engine');
const {advice}=require('../src/Crafting/workshop');
const hunt="Kolr's Hunt", plus='17747';
const gloves=pools.find(p=>p.name==='Gloves (STR/DEX)');
const base={pool:gloves.name,base:'Blacksteel Gauntlets',level:82,augments:[hunt],rarity:'Magic',
  mods:['466'],targets:['466',plus],fractures:[],protected:[],crafted:[],desecrated:[],repair:true};
const prices={'Chaos Orb':2,'Perfect Orb of Augmentation':9,'Orb of Annulment':4};
function show(options={},plan={},quotes=prices,raw=gloves) {
  const spec={...base,...options};
  const pool=C.withAugments(raw,spec.augments);
  return advice({C,spec,pool,index:new Map(C.allMods(pool).map(m=>[m.id,m])),plan,prices:quotes,
    pct:p=>(100*p).toFixed(2)+'%',amount:n=>n+' ex'});
}
const original=structuredClone(base);
const one=show();
assert.match(one,/500 \/ 23450 \(2\.13%\)/);
assert.match(one,/3000 \/ 9200 \(32\.61%\)/);
assert.match(one,/300 Chaos Orbs.*600 ex/);
assert.match(one,/50 pairs.*650 ex/);
assert.deepEqual(base,original);
assert.match(show({}, {}, {'Chaos Orb':3}),/900 ex.*\n.*Unpriced/);
assert.doesNotMatch(show({limit:9}),/Check step limit/);
assert.match(show({limit:8}),/Check step limit/);
assert.match(show({limit:10},{},{}),/Check step limit/);
assert.doesNotMatch(show({level:69,mods:[plus],targets:[plus]}),/50 pairs|500 \/|3000 \//);
assert.match(show({level:74,mods:[plus],targets:[plus]}),/0 \/ \d+ \(0\.00%\)/);
assert.match(show({rarity:'Normal',mods:[]}),/Level 82/);
assert.match(show({}, {},prices,pools.find(p=>p.name==='Gloves (STR/DEX/INT)')),/3000 \/ 13200/);
// A second socket changes both denominators. Compare the displayed numbers
// with the corresponding single-affix starts in the real engine.
for (const id of ['466',plus]) {
  const options={...base,augments:[hunt,"Katla's Gloom"],mods:[id],
    targets:['466',plus,'17727','474','1183','42'],well:'474'};
  const plan=C.solve(gloves,options);
  const rows=plan.actions.find(a=>a.name==='Perfect Orb of Augmentation').rows;
  const wins=[plus,'466','475','484','493','17722','17727'];
  const weight=rows.filter(r=>wins.includes(r.add)).reduce((sum,r)=>sum+r.weight,0);
  assert(show(options,plan).includes(weight+' / '+rows[0].total));
}

for (const options of [{augments:[]},{targets:['466']},{locked:true},{mods:['unknown']},{level:64},
    {rarity:'Rare',mods:['466','17','43'],fractures:['43','17']}])
  assert.equal(show(options),'');
assert.equal(show({}, {error:'Check the item'}),'');
assert.equal(show({}, {complete:true}),'');
assert.equal(show({}, {},prices,pools.find(p=>p.name==='Amulets')),'');
assert.match(show({}, {stop:true}),/Pause here/);
assert.match(show({mods:[plus]}),/open Magic prefix/);
const weak={mods:[plus,'86']};
assert.match(show(weak),/Sinistral Annulment/);
for (const lock of [{protected:['86']},{fractures:['86']},{targets:[plus,'86']},{repair:false},{limit:10}])
  assert.doesNotMatch(show({...weak,...lock}),/Sinistral Annulment/);
assert.match(show({mods:[plus,'17727']}),/Greater Essence of Opulence/);
assert.match(show({mods:['466','43']}),/Budget starter/);
assert.match(show({mods:['17722','1183']}),/Rarity is already present/);
assert.match(show({mods:['466','17735'],crafted:['17735']}),/crafted slots are occupied/);
for (const blocker of ['17746','17745','937'])
  assert.match(show({mods:['466',blocker]}),/blocks \+2/);

const rare=mods=>({rarity:'Rare',mods});
assert.match(show(rare(['466',plus,'1183'])),/Dextral Exaltation.*Perfect Exalted Orb/);
assert.match(show(rare(['466','43','1183'])),/Dextral Exaltation.*Greater Exalted Orb/);
const premium=rare(['466',plus,'1183','43']);
assert.match(show(premium),/Manual fracture checkpoint.*1 in 4/);
assert.doesNotMatch(show({...premium,desecrated:['43']}),/1 in 4/);
assert.match(show({...premium,fractures:['466']}),/Full suffixes force a prefix/);
assert.match(show({...premium,fractures:['466']},{ready:true}),/Abyssal Echoes/);
const budget=rare(['466','17','43','1183']);
assert.match(show(budget),/Hide marks.*before fracturing/);
assert.match(show({...budget,protected:['43','17']}),/Keep protected rolls/);
assert.match(show({...budget,fractures:['466']}),/prevents new Forgemarks/);
console.log('Projectile glove starter costs, conditional Augmentation odds and fracture checkpoints passed.');
