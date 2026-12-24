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
  augments:[],rolls:{617:177,943:4},fractures:['617'],crafted:[],desecrated:[],lines:[],warnings:[]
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

// The same Spirit modifier prints as T5 on a body armour and T2 on an
// amulet. A name and exact range are stronger evidence than a copied rank.
const spirit='{ Desecrated Prefix Modifier "Marchioness" (Tier: 5) }\n+44(43-46) to Spirit';
const amulet='Item Class: Amulets\nRarity: Rare\nDoom Bond\nStellar Amulet\n--------\nItem Level: 82\n--------\n';
const armour='Item Class: Body Armours\nRarity: Rare\nAmber Shell\nChain Mail\n--------\nItem Level: 83\n--------\n';
// A 44 and a 45 both occupy T2. Preserve the actual roll on a fresh
// target, a starting item, and the item pasted back after a reveal.
for (const n of [43,44,45,46,47,50]) {
  const id=n<47?'1210':'1211', line='+'+n+' to Spirit (desecrated)';
  for (const parseItem of [read,target]) {
    const copy=parseItem(amulet+'+10 to Spirit (implicit)\n--------\n'+line);
    assert.deepEqual(copy.rolls,{[id]:n});
    assert.deepEqual(copy.desecrated,[id]);
  }
}
assert.deepEqual(read(amulet+spirit.replace('44(43-46)','44(42-45)')).rolls,{});

// Alloys and perfect essences use the same crafted slot. Preserve both
// fractures and the projectile suffix when importing a reset in progress.
const runic='9(6-10)% increased maximum Runic Ward';
const reset=read(amulet+'+150 to maximum Life (fractured)\n8% increased maximum Life (fractured)\n'+
  '+3 to Level of all Projectile Skills\n+32 to Dexterity\n+44% to Fire Resistance\n'+
  '{ Crafted Prefix Modifier "Verisium" }\n'+runic+' (crafted)');
assert.deepEqual(reset.lines,[]);
assert.deepEqual(reset.mods,['86','93','951','16','43','16652']);
assert.deepEqual(reset.fractures,['86','93']);
assert.deepEqual(reset.crafted,['16652']);
assert.deepEqual(reset.desecrated,[]);
assert.equal(reset.rolls['16652'],9);
assert.deepEqual(read(amulet+runic).crafted,['16652']);
assert.deepEqual(read(amulet+runic+' (alloy)').crafted,['16652']);
assert.deepEqual(read(amulet+runic+' (desecrated)').mods,[]);
assert.deepEqual(read(amulet+runic+' (essence)').mods,[]);
assert.deepEqual(read(amulet+'+44 to Spirit (alloy)').mods,[]);
assert.deepEqual(read(ring+runic).mods,[]);
assert.deepEqual(read(ring+'+40 to maximum Runic Ward').crafted,['16650']);
const sovereign=read(amulet+'26% increased Explicit Resistance Modifier magnitudes');
assert.deepEqual(sovereign.crafted,['16684']);
assert.ok(sovereign.warnings.some(w=>w.includes('resistances')));
assert.deepEqual(read(amulet+'26% increased Global Armour, Evasion and Energy Shield').crafted,['15044']);
assert.match(read(amulet.replace('82','12')+runic).issues[0],/item level 13/);
assert.ok(target(amulet+runic).warnings.some(w=>w.includes('Runic Alloy')));

// Check the whole alloy table against the importer's plain item syntax.
for (const pool of data.pools) for (const {name,mod} of pool.cycleReplacements) {
  const line=mod.text.replace(/\((\d+)-\d+\)/g,'$1')+' (crafted)';
  const copy=read('Rarity: Rare\nDoom Bond\n'+pool.bases[0]+'\n--------\nItem Level: 82\n--------\n'+line);
  assert.deepEqual(copy.crafted,[mod.id],name+' on '+pool.name);
  assert.deepEqual(copy.lines,[]);
}

for (const item of [amulet,armour]) {
  const goal=target(item+spirit);
  assert.deepEqual(goal.mods,['1210']);
  assert.deepEqual(goal.desecrated,['1210']);
  assert.deepEqual(goal.crafted,[]);
  assert.deepEqual(goal.lines,[]);
  assert.equal(goal.issues,undefined);
  assert.equal(goal.warnings.some(s=>/T5.*T2/.test(s)),item===amulet);
  assert.ok(goal.warnings.some(s=>s.includes('desecrated')));
  assert.deepEqual(target(item+'+44 to Spirit').desecrated,[]);
  assert.deepEqual(target(item+'+44 to Spirit (desecrated)').desecrated,['1210']);
  assert.deepEqual(target(item+spirit.replace('44(43-46)','44(42-45)')).mods,[]);
}
for (const variant of [
  '{ Desecrated Prefix Modifier “Marchioness’” (Tier: 2) — Resource }\n+44 (+43 – +46) to Spirit',
  '{ Prefix Modifier "Marchioness\'" (Tier 2, Lvl: 46) }\n+44 to Spirit (desecrated) — Unscalable Value',
  '{ Desecrated Modifier "Marchioness" (T2) }\n+44 to Spirit',
  '{ Prefix Modifier "Marchioness" (desecrated) }\n+44 to Spirit (augmented)',
  '{ Desecrated Prefix "Marchioness" (Tier: 2) }\n+44(43-46) to Spirit',
  '+44 to Spirit — Desecrated'
]) {
  const item=target(amulet+variant);
  assert.deepEqual(item.mods,['1210'],variant);
  assert.deepEqual(item.desecrated,['1210']);
  assert.deepEqual(item.crafted,[]);
  assert.deepEqual(item.lines,[]);
}
const multi=target(sword+'{ Desecrated Prefix Modifier "Dictator’s" (Tier: 1) }\n'+
  '+180(175-200) to Accuracy Rating\n77(75-79)% increased Physical Damage (desecrated)\n'+
  '{ Fractured Suffix Modifier "of the Titan" (Tier: 1) }\n+32 to Strength (fractured)\n'+
  '{ Crafted Suffix Modifier "of War" (Tier: 1) }\n+4 to Level of all Melee Skills (unscalable value)');
assert.deepEqual(multi.mods,['625','7','943']);
assert.deepEqual(multi.desecrated,['625']);
assert.deepEqual(multi.fractures,['7']);
assert.deepEqual(multi.crafted,['943']);
assert.deepEqual(multi.lines,[]);
assert.ok(multi.warnings.some(t=>t.includes('of War')));
assert.deepEqual(read(sword+'{ Desecrated Prefix Modifier "Merciless" (Tier: 1) }\n179% increased Physical Damage').desecrated,['617']);
assert.deepEqual(read(sword+'179% increased Physical Damage (desecrated)').desecrated,['617']);
assert.deepEqual(read(sword+'179% increased Physical Damage\n--------\nDesecrated Item').desecrated,[]);

// Named Abyss outcomes are never a Perfect Essence craft. A plain line
// shared with a natural tier needs more evidence before choosing either.
const named=target(amulet+'{ Desecrated Suffix Modifier "of Ulaman" }\n+16(13-17)% to Lightning and Chaos Resistances');
assert.deepEqual(named.mods,['15538']);
assert.deepEqual(named.desecrated,['15538']);
assert.deepEqual(named.crafted,[]);
assert.deepEqual(named.lines,[]);
assert.deepEqual(target(amulet+'+16% to Lightning and Chaos Resistances').desecrated,['15538']);
assert.match(target(amulet.replace('82','64')+'+16% to Lightning and Chaos Resistances').issues[0],/item level 65/);
const rare=(base,stats)=>target('Rarity: Rare\nDoom Bond\n'+base+'\n--------\nItem Level: 82\n--------\n'+stats);
const shade='+1 to Shade Limit';
assert.deepEqual(rare('Spectral Kris',shade).lines,[shade]);
assert.deepEqual(rare('Spectral Kris','{ Desecrated Suffix Modifier "of Kurgal" }\n'+shade).desecrated,['15754']);
const natural=rare('Spectral Kris','{ Suffix Modifier "of Nightfall" }\n'+shade);
assert.deepEqual(natural.mods,['1553']);
assert.deepEqual(natural.desecrated,[]);
assert.deepEqual(rare('Acrid Wand','{ Desecrated Prefix Modifier "Amanamu’s" }\n'+
  '35(33-37)% more Spell Damage\nMinions deal 59(55-64)% increased Damage').desecrated,['15677']);
assert.deepEqual(rare('Antler Focus','{ Desecrated Suffix Modifier "of Kurgal" }\n'+
  '20% chance when collecting an Elemental Infusion to gain an\nadditional Elemental Infusion of the same type').desecrated,['15616']);
assert.deepEqual(rare('Alpha Talisman','{ Desecrated Prefix Modifier "Kurgal’s" }\n'+
  'Warcries Empower an additional Attack').desecrated,['15741']);
assert.deepEqual(rare('Trarthan Cannon','{ Desecrated Prefix Modifier "Amanamu’s" }\n'+
  'Grenade Skills have +1 Cooldown Uses').desecrated,['15721']);
assert.deepEqual(rare('Trarthan Cannon','Attacks Chain 1 additional times').desecrated,['15719']);

// The exact same printed values fit two flat damage tiers. Rarity can
// also roll on either side. A hybrid and a pair of singles can overlap.
const overlap='Adds 30 to 49 Physical Damage';
assert.deepEqual(read(sword+overlap).lines,[overlap]);
assert.match(read(sword+overlap).issues[0],/T1.*T2/);
assert.deepEqual(read('Rarity: Magic\nTempered Shortsword\n--------\nItem Level: 82\n--------\n'+overlap).mods,['501']);
assert.deepEqual(read('Rarity: Magic\nGold Ring of Archaeology\n--------\nItem Level: 82\n--------\n'+
  '17% increased Rarity of Items found').mods,['1183']);
assert.deepEqual(read(sword+'Adds 30(26-39) to 49(44-66) Physical Damage').mods,['502']);
assert.deepEqual(read(sword+'{ Prefix Modifier "Tempered" (Tier: 2) }\n'+overlap).mods,['501']);
assert.deepEqual(read(ring+'17% increased Rarity of Items found').mods,[]);
assert.deepEqual(read(ring+'{ Suffix Modifier "of Archaeology" (Tier: 1) }\n17% increased Rarity of Items found').mods,['1183']);
const ambiguous=read(sword+'77% increased Physical Damage\n+180 to Accuracy Rating\n+33 to Strength');
assert.deepEqual(ambiguous.lines,['77% increased Physical Damage','+180 to Accuracy Rating']);
assert.deepEqual(ambiguous.mods,['7']);
assert.ok(ambiguous.issues.length);

for (const bad of [
  '{ Prefix Modifier "Dictator\'s" (Tier: 1) }\n+180 to Accuracy Rating',
  '{ Prefix Modifier "Merciless" (Tier: 2) }\n178% increased Physical Damage',
  '{ Prefix Modifier "Merciless" (Tier: ?) }\n178% increased Physical Damage',
  '{ Suffix Modifier "Merciless" (Tier: 1) }\n178% increased Physical Damage',
  '{ Prefix Modifier "Merciless" (Tier: 1) }\n100% increased Physical Damage',
  '{ Suffix Modifier "" (Tier: 1) }\nUpgrading Forgemark — Unscalable Value',
  '{ Fractured Suffix Modifier "of Blood" (Tier: 1) }\nGrants Skill: Unleash — Unscalable Value',
  '179(160-180)% increased Physical Damage',
  'Unknown stat (crafted)'
]) {
  const draft=read(sword+bad);
  assert.deepEqual(draft.mods,[]);
  assert.ok(draft.lines.length && draft.issues.length);
}
assert.ok(read(sword+'Fractured Item').warnings.some(w=>w.includes('locked')));
assert.deepEqual(read(sword.replace('Level: 82','Level: 78')+'178% increased Physical Damage').mods,[]);
assert.match(read(amulet.replace('Level: 82','Level: 45')+spirit).issues[0],/item level 46/);
assert.match(read(sword+'{ Prefix Modifier "Dictator\'s" (Tier: 1) }\n+180 to Accuracy Rating').issues[0],/stat lines/);
assert.match(read(sword+'179(160-180)% increased Physical Damage').issues[0],/range/);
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
