'use strict';
const assert=require('node:assert/strict');
const data=require('../src/Resources/CraftData.json');
const {parse}=require('../src/Crafting/import.js');
const read=text=>parse(text,data);
const target=text=>parse(text,data,{target:true});
const sword='Item Class: One Hand Swords\nRarity: Rare\nAzure Thorn\nShortsword\n--------\nItem Level: 82\n--------\n';
const ring='Rarity: Rare\nBlue Wind\nGold Ring\n--------\nItem Level: 82\n--------\n';

const advanced=read(('\uFEFF'+sword.replace('Item Level','Physical Damage: 80-160 (augmented)\n'+
  'Requires: Level 60\n--------\nSockets: S S\n--------\nItem Level')+
  '40% increased Physical Damage (rune)\n--------\n{ Implicit Modifier — Attack }\n'+
  '+32 to Strength\n--------\n{ Fractured Prefix Modifier "Merciless" (Tier: 1) — Attack }\n'+
  '177(170–179)% increased Physical Damage\n{ Prefix Modifier “Dictator’s” (Tier: 1, Lvl: 81) }\n'+
  '+180(175-200) to Accuracy Rating\n77(75-79)% increased Physical Damage\n'+
  '{ Suffix Modifier "of War" (Tier: 1) }\n+4 to Level of all Melee Skills — Unscalable Value\n'+
  '--------\nFractured Item\n--------\nNote: ~b/o 2 divine').replace(/\n/g,'\r\n'));
assert.deepEqual(advanced,{
  base:'Shortsword',pool:'One Hand Swords',level:82,rarity:'Rare',mods:['617','625','943'],
  augments:[],fractures:['617'],crafted:[],lines:[],warnings:[]
});

const plain=read('Item Class: One-Handed Swords\nRarity: Magic\nMerciless Charred Shortsword of the Titan\n'+
  '--------\nItem Level: 82\n--------\n175% increased Physical Damage (fractured)\n+32 to Strength (crafted)');
assert.equal(plain.base,'Charred Shortsword');
assert.deepEqual(plain.mods,['617','7']);
assert.deepEqual(plain.fractures,['617']);
assert.deepEqual(plain.crafted,['7']);
assert.ok(plain.warnings.length);
const normal=read('Item Class: Two Hand Swords\nRarity: Normal\nSuperior Greatsword\n--------\n'+
  'Item Level: 83\n--------\n+28 to Dexterity (implicit)\n+31 to Strength (enchant)');
assert.equal(normal.pool,'Two Hand Swords');
assert.deepEqual(normal.mods,[]);
assert.deepEqual(normal.lines,[]);
assert.deepEqual(read(ring+'{ Crafted Prefix Modifier "Virile" }\n+120 to maximum Life').crafted,['85']);
const essence=read(sword+'Gain 17% of Damage as Extra Physical Damage');
assert.deepEqual(essence.mods,['15045']);
assert.deepEqual(essence.crafted,['15045']);
assert.deepEqual(read(sword+'Leeches 9.4% of Physical Damage as Life').mods,['1005']);
assert.deepEqual(read('Item Class: Body Armours\nRarity: Rare\nAmber Shell\nChain Mail\n--------\n'+
  'Item Level: 83\n--------\n{ Prefix Modifier "Centurion\'s" (Tier: 1) }\n'+
  '+43 to Evasion Rating\n+50 to Armour\n41% increased Armour and Evasion').mods,['408']);

// The exact same printed values fit two flat damage tiers. Rarity can
// also roll on either side. A hybrid and a pair of singles can overlap.
const overlap='Adds 30 to 49 Physical Damage';
assert.deepEqual(read(sword+overlap).lines,[overlap]);
assert.deepEqual(read(sword+'Adds 30(26-39) to 49(44-66) Physical Damage').mods,['502']);
assert.deepEqual(read(sword+'{ Prefix Modifier "Tempered" (Tier: 2) }\n'+overlap).mods,['501']);
assert.deepEqual(read(ring+'17% increased Rarity of Items found').mods,[]);
assert.deepEqual(read(ring+'{ Suffix Modifier "of Archaeology" (Tier: 1) }\n17% increased Rarity of Items found').mods,['1183']);
const ambiguous=read(sword+'77% increased Physical Damage\n+180 to Accuracy Rating\n+33 to Strength');
assert.deepEqual(ambiguous.lines,['77% increased Physical Damage','+180 to Accuracy Rating']);
assert.deepEqual(ambiguous.mods,['7']);
assert.ok(ambiguous.warnings.length);

for (const bad of [
  '{ Prefix Modifier "Dictator\'s" (Tier: 1) }\n+180 to Accuracy Rating',
  '{ Prefix Modifier "Merciless" (Tier: 2) }\n178% increased Physical Damage',
  '{ Prefix Modifier "Merciless" (Tier: ?) }\n178% increased Physical Damage',
  '{ Suffix Modifier "Merciless" (Tier: 1) }\n178% increased Physical Damage',
  '{ Prefix Modifier "Merciless" (Tier: 1) }\n100% increased Physical Damage',
  '{ Desecrated Prefix Modifier "Merciless" (Tier: 1) }\n179% increased Physical Damage',
  '{ Suffix Modifier "" (Tier: 1) }\nUpgrading Forgemark — Unscalable Value',
  '{ Fractured Suffix Modifier "of Blood" (Tier: 1) }\nGrants Skill: Unleash — Unscalable Value',
  '179% increased Physical Damage (desecrated)',
  '179(160-180)% increased Physical Damage',
  'Unknown stat (crafted)'
]) {
  const draft=read(sword+bad);
  assert.deepEqual(draft.mods,[]);
  assert.ok(draft.lines.length && draft.warnings.length);
}
assert.ok(read(sword+'Fractured Item').warnings.some(w=>w.includes('locked')));
assert.deepEqual(read(sword.replace('Level: 82','Level: 78')+'178% increased Physical Damage').mods,[]);
for (const bad of ['', 'nonsense', sword+sword, sword.replace('Rare','Unique'),sword.replace('82','0'),
  sword.replace('82','101'), sword.replace('Item Level: 82','Level: 82'),
  sword.replace('One Hand Swords','Daggers'), sword.replace('Shortsword','Not A Shortsword'),
  ...['Corrupted','Mirrored','Sanctified','Unidentified','Unmodifiable'].map(flag=>sword+flag)]) {
  assert.ok(read(bad).error);
}

// A locked item can supply target tiers but can never be a starting item.
for (const flag of ['Corrupted','Mirrored','Sanctified','Unmodifiable','Cannot be modified']) {
  const copy=sword+'175% increased Physical Damage\n--------\n'+flag;
  assert.ok(read(copy).error);
  const goal=target(copy);
  assert.deepEqual(goal.flags,[flag]);
  assert.deepEqual(goal.mods,['617']);
  assert.deepEqual(goal.lines,[]);
  assert.ok(goal.warnings.some(s=>s.includes('separate modifiable base')));
  assert.ok(target(copy+'\nUnidentified').error);
  assert.ok(target(copy.replace('Rare','Unique')).error);
}
const template=target(sword+'{ Fractured Prefix Modifier "Merciless" (Tier: 1) }\n'+
  '175(170-179)% increased Physical Damage\n--------\nFractured Item\n--------\nMirrored\nCorrupted');
assert.deepEqual(template.flags,['Mirrored','Corrupted']);
assert.deepEqual(template.mods,['617']);
assert.deepEqual(template.fractures,['617']);
assert.ok(template.warnings.some(s=>s.includes('does not transfer')));
assert.deepEqual(template.lines,[]);
assert.deepEqual(target(sword+overlap+'\nCorrupted').lines,[overlap]);
const unknown=target(sword+'Can roll Unknown modifiers (rune)\n--------\n175% increased Physical Damage');
assert.deepEqual(unknown.augments,[]);
assert.deepEqual(unknown.mods,['617']);
assert.ok(unknown.warnings.some(s=>s.includes('Unknown modifiers')));
// A matching rune must be present before identifying a rune-only tier.
const gloves='Item Class: Gloves\nRarity: Magic\nAncient Mitts of the Hunt\n--------\nItem Level: 82\n--------\n';
const projectile='+2 to Level of all Projectile Skills';
const roll='Can roll Marksman modifiers';
const hunt="Kolr's Hunt";
for (const evidence of [roll,roll+' (rune)',roll+' (enchant)','Rune: '+hunt,
  '{ Rune Modifier "Kolr’s Hunt" }\n'+roll, '{ Enchantment Modifier }\n'+roll]) {
  const copy=gloves+evidence+'\n--------\n'+projectile;
  const goal=target(copy+'\nCorrupted');
  assert.deepEqual(goal.augments,[hunt]);
  assert.deepEqual(goal.mods,['17747']);
  assert.deepEqual(goal.lines,[]);
  assert.ok(goal.warnings.some(s=>s.includes(hunt)));
  assert.deepEqual(read(copy).mods,['17747']);
}
const explicit=gloves+'{ Suffix Modifier "of the Hunt" (Tier: 1) }\n'+projectile;
assert.deepEqual(target(explicit+'\n--------\n'+roll+' (rune)').mods,['17747']);
for (const missing of [explicit,gloves+projectile,gloves+projectile+'\nNote: '+hunt]) {
  const goal=target(missing);
  assert.deepEqual(goal.augments,[]);
  assert.deepEqual(goal.mods,[]);
  assert.ok(goal.lines.includes(projectile));
}
assert.deepEqual(target(gloves.replace('82','64')+roll+' (rune)\n'+projectile).mods,[]);
assert.deepEqual(target(sword+roll+' (rune)').augments,[]);
const decay=gloves.replace('of the Hunt','of Decay')+'Can roll Decay modifiers (rune)\n--------\n'+
  '{ Suffix Modifier "of Decay" (Tier: 1) }\nLeech 9% of Physical Attack Damage as Life';
assert.deepEqual(target(decay).mods,[]);
assert.deepEqual(target(decay+'\nLeech Life 20% faster').mods,['17709']);
assert.deepEqual(target(decay+'\nLeech Life 20% slower').mods,['17710']);

// Every exported base resolves to its own pool. This also tests real
// overlapping names such as Shortsword and Charred Shortsword.
for (const pool of data.pools) for (const base of pool.bases) {
  const draft=read('Rarity: Normal\n'+base+'\n--------\nItem Level: 83');
  assert.equal(draft.pool,pool.name,base);
  assert.equal(draft.base,base);
}
console.log('Crafting item import tests passed.');
