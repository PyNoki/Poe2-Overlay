'use strict';
const assert=require('node:assert/strict');
const fs=require('node:fs');
const {pools}=require('../../src/Resources/CraftData.json');
const TradeTiers=require('./lookup');
const rows=pools.map(p=>({
  name:p.name,bases:p.bases,mods:[
    ...p.mods,
    ...p.desecrated.map(m=>({...m,source:'Desecrated'})),
    ...p.replacements.map(r=>({...r.mod,source:'Essence'})),
    ...p.essences.map(e=>({...p.mods.find(m=>m.id===e.id),source:'Essence'})),
    ...p.augments.flatMap(a=>a.mods.map(m=>({...m,source:'Augment: '+a.name})))
  ]
}));
const {lookup,resolve}=TradeTiers.create(rows);
const swords={category:'One-Handed Sword'};
const local='#% increased Attack Speed (Local)',global='#% increased Attack Speed';
const bounds=(group,tier=1)=>{
  const t=group.tiers.find(t=>t.tier===tier);
  return [t.min,t.max];
};
const only=(label,options)=>{
  const list=lookup(label,options);
  assert.equal(list.length,1,label);
  return list[0];
};
for (const p of pools) {
  assert.deepEqual(resolve({pool:p.name}),[p.name]);
  for(const base of p.bases) assert.deepEqual(resolve({base}),[p.name]);
}
assert.equal(resolve({category:'Any'}).length,pools.length);
assert.deepEqual(resolve({category:'weapon.onesword'}),['One Hand Swords']);
assert.deepEqual(resolve({category:'One Hand Sword'}),['One Hand Swords']);
assert.ok(resolve({category:'One Handed Weapon'}).includes('One Hand Swords'));
assert.ok(!resolve({category:'One Handed Weapon'}).includes('Two Hand Swords'));
assert.deepEqual(resolve({category:'Any Armour',base:'Wrapped Sandals'}),['Boots (INT)']);
assert.deepEqual(resolve({category:'Body Armor',base:'Grasping Mail'}),['Grasping Mail']);
assert.deepEqual(resolve({category:'Quarterstaff'}),['Quarterstaves']);
assert.deepEqual(resolve({category:'Focus'}),['Foci']);
assert.deepEqual(resolve({category:'Crossbow',base:'Trarthan Cannon'}),['Trarthan Cannon']);
assert.deepEqual(resolve({category:'Staff',base:'Ashen Staff'}),['Staves (Fire)']);
assert.deepEqual(resolve({category:'Boots',base:'Altar Robe'}),[]);
assert.deepEqual(resolve({base:'Unlisted base'}),[]);
assert.deepEqual(resolve({category:'Any Gem'}),[]);
assert.deepEqual(resolve({pool:'Unknown'}),[]);

// The two speed filters are separate even before picking equipment.
assert.deepEqual(bounds(only(global)),[14,16]);
assert.equal(lookup(local).length,2);
assert.deepEqual(bounds(only(local,swords)),[26,28]);
assert.deepEqual(bounds(only(local,{category:'Bow'})),[17,19]);
assert.deepEqual(bounds(only(local,{base:'Imperial Sword'}),3),[20,22]);
assert.deepEqual(lookup(global,swords),[]);
assert.deepEqual(lookup(local,{category:'Gloves'}),[]);
assert.deepEqual(lookup('# to Accuracy Rating',swords),[]);
assert.deepEqual(lookup('# to maximum Energy Shield',{base:'Wrapped Sandals'}),[]);
assert.deepEqual(bounds(only('+# to maximum Energy Shield (Local)',{base:'Wrapped Sandals'})),[48,60]);
assert.deepEqual(bounds(only('# to maximum Energy Shield',{category:'Amulet'})),[80,89]);
assert.deepEqual(bounds(only('#% increased Elemental Damage with Attacks',swords)),[87,100]);
assert.deepEqual(bounds(only('#% INCREASED ELEMENTAL DAMAGE WITH ATTACKS',{category:'Two Hand Mace'})),[120,139]);

// Damage endpoints are averaged without truncating a half point. A trailing
// constant is part of the filter, not a third roll.
const fire=only('Adds # to # Fire Damage',swords);
assert.ok(fire.average);
assert.deepEqual(bounds(fire),[110.5,127.5]);
assert.deepEqual(bounds(only('Adds # to # Fire Damage',{category:'weapon.crossbow'})),[155,179.5]);
assert.deepEqual(bounds(only('Adds # to # Fire Damage to Attacks',{category:'Ring'})),[31,37]);
assert.deepEqual(bounds(only('Adds # to # Lightning Damage',swords),9),[7,10]);
assert.deepEqual(bounds(only('# to # Fire Thorns damage per 100 maximum Life',{category:'Belt',kind:'desecrated'})),[3,3]);
assert.deepEqual(lookup('# to # Fire Thorns damage per 200 maximum Life',{kind:'all'}),[]);
assert.deepEqual(bounds(only('# to Level of all Melee Skills',swords)),[4,4]);
assert.deepEqual(bounds(lookup('#% increased Movement Speed',{base:'Wrapped Sandals'})[0],2),[30,30]);
assert.deepEqual(bounds(only('+#% to Fire Resistance',{category:'Boots'}),2),[36,40]);
assert.deepEqual(bounds(only('Flasks gain # charges per Second',{category:'Belt'})),[0.57,0.62]);
const positive=only('#% reduced Flask Charges used',{category:'Belt'});
const inverse=only('#% increased Flask Charges used',{category:'Belt'});
assert.ok(!positive.inverse&&inverse.inverse);
assert.deepEqual(bounds(positive),[23,25]);
assert.deepEqual(bounds(inverse),[-25,-23]);

// Price checks often pass Min alone. Preserve the number, especially when
// damage endpoints average to a half point or two tiers share a roll.
const attack=element=>lookup('Adds # to # '+element+' Damage to Attacks',{category:'Gloves'});
const ranks=(groups,min,max='')=>TradeTiers.infer(groups,[min,max]).map(hit=>hit.tier.tier);
assert.deepEqual(ranks(attack('Cold'),'26'),[1]);
assert.ok(TradeTiers.infer(attack('Cold'),['26',''])[0].gap);
assert.deepEqual(ranks(attack('Cold'),'','26'),[2]);
assert.deepEqual(ranks(attack('Cold'),'25.5'),[2]);
assert.deepEqual(ranks(attack('Fire'),'32'),[1]);
assert.deepEqual(ranks(attack('Lightning'),'14'),[6]);
assert.deepEqual(ranks(attack('Lightning'),'14.5'),[5]);
assert.deepEqual(ranks(attack('Lightning'),'31'),[1,2]);
assert.deepEqual(ranks(attack('Lightning'),'24.5','31'),[2]);
assert.deepEqual(ranks(attack('Fire'),'32','32'),[1]);
assert.deepEqual(ranks([inverse],'','-24'),[1]);
assert.deepEqual(ranks(lookup(local,{...swords,kind:'crafted'}),'24'),[2]);
for (const [lo,hi] of [['',''],['999',''],['0',''],['bad',''],['32','18'],['11','33']])
  assert.deepEqual(ranks(attack('Fire'),lo,hi),[]);

// Keep sources, tiers and sides separate when a stat is shared.
const physical=lookup('#% increased Physical Damage',swords);
assert.deepEqual(physical.map(g=>bounds(g)),[[170,179],[75,79]]);
assert.match(physical[1].label,/hybrid.*accuracy/i);
assert.deepEqual(lookup('#% increased Rarity of Items found',{category:'Ring'}).map(g=>g.side).sort(),['prefix','suffix']);
assert.deepEqual(only(local,{...swords,kind:'crafted'}).tiers.map(t=>t.tier),[2,4,6]);
assert.deepEqual(bounds(only('Fractured: '+local,swords)),[26,28]);
const glove=lookup('#% increased Critical Hit Chance',{base:'Barbed Bracers'});
assert.deepEqual(glove.map(g=>g.source),['Explicit',"Augment: Kolr's Hunt"]);
const desecrated=lookup('#% chance for Flasks you use to not consume Charges',{kind:'desecrated'});
assert.equal(new Set(desecrated.map(g=>g.label)).size,2);
const spirit=only('# to Spirit',{kind:'desecrated',base:'Altar Robe'});
assert.equal(spirit.source,'Natural · Well');
assert.equal(spirit.tiers.find(t=>t.tier===5).name,"Marchioness'");
assert.deepEqual(bounds(spirit,5),[43,46]);
for(const kind of ['pseudo','implicit','sanctum','rune','enchant','skill','augment']) {
  assert.deepEqual(lookup(local,{kind}),[]);
}
assert.deepEqual(lookup('Pseudo: # to maximum Life'),[]);
assert.deepEqual(lookup('Adds # to # Fire Damage to Spells',swords),[]);
assert.deepEqual(lookup('Unknown #'),[]);

// Optional cross-check against local snapshots of the English trade catalogues.
if(process.argv[2]) {
  const snapshot=file=>JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,'')).result;
  for (const section of snapshot(process.argv[2])) {
    const matches=section.entries.map(x=>lookup(x.text,{kind:x.type})).filter(groups=>groups.length);
    for(const groups of matches) {
      assert.equal(groups.length,new Set(groups.map(g=>g.label)).size);
      for(const {tiers} of groups) {
        assert.equal(tiers.length,new Set(tiers.map(t=>t.tier)).size);
        assert.ok(tiers.every(t=>Number.isFinite(t.min)&&Number.isFinite(t.max)&&t.min<=t.max));
      }
    }
    console.log(section.label,matches.length,'matched trade filters');
  }
  if(process.argv[3]) {
    const options=snapshot(process.argv[3]).flatMap(x=>x.filters).find(f=>f.id==='category').option.options;
    for(const {id,text} of options) assert.deepEqual(resolve({category:id}),resolve({category:text}),text);
  }
}
console.log('Trade tiers passed for equipment, sources, local stats, averages, hybrids and inverse ranges.');
