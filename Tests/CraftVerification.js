// Run with node Tests/CraftVerification.js. The constants are independent sums
// from the pinned Craft of Exile 1.0.0.5.2 class tables. Recheck on data updates.
'use strict';
const assert = require('node:assert/strict');
const { pools } = require('../src/Resources/CraftData.json');
const { solve, caps, sameGroup, withAugments, meets } = require('../src/Crafting/engine.js');

const pool = name => pools.find(p => p.name === name);
const sword = pool('One Hand Swords'), boots = pool('Boots (INT)'), gloves = pool('Gloves (STR)');
function id(p, name) {
    const matches = p.mods.filter(m => m.name === name);
    assert.equal(matches.length, 1, 'Require one ' + name + ' on ' + p.name);
    return matches[0].id;
}
const names = (p, ...list) => list.map(n => id(p, n));
const plan = (p, mods, targets, options) =>
    solve(p, { level: 82, rarity: 'Rare', repair: false, mods, targets, ...options });
function near(actual, expected) {
    assert(Number.isFinite(actual) && Math.abs(actual - expected) < 1e-10, actual + ' vs ' + expected);
}
function action(result, name) {
    assert(!result.error, result.error);
    const a = result.actions.find(a => a.name === name);
    assert(a, 'Missing action ' + name);
    near(a.rows.reduce((sum, r) => sum + r.prob, 0), 1);
    near(a.rows.reduce((sum, r) => sum + r.prob * r.p, 0), a.p);
    return a;
}

// Two distinct physical families block every tier in each family. The hybrid
// family still allows Emperor's (200) or Dictator's (100). Suffixes are full.
const physical = names(sword, 'Merciless', 'Flaring');
const four = physical.concat(names(sword, 'of War', 'of Celebration'));
const five = four.concat(id(sword, 'of the Titan'));
const hybrid = names(sword, "Emperor's");
const final = plan(sword, five, hybrid);
for (const [name, total] of [['Exalted Orb', 34620], ['Greater Exalted Orb', 15720], ['Perfect Exalted Orb', 10020]]) {
    const a = action(final, name);
    near(a.hit, 300 / total);
    near(a.p, 300 / total);
    near(a.dead, 1 - a.p);
    assert(a.rows.every(r => r.total === total && r.weight / total === r.prob));
    assert.deepEqual(a.rows.filter(r => r.status === 'Finish').map(r => r.add).sort(),
        hybrid.concat(id(sword, "Dictator's")).sort());
}
assert(!final.actions.some(a => a.name.startsWith('Omen of Dextral')));
assert(plan(sword, five.concat(id(sword, "Dictator's")), hybrid).complete);
assert(plan(sword, [], physical, {level: 81}).error);
assert(plan(sword, [], physical.concat(id(sword, 'Heavy'))).error);
assert(plan(boots, [], names(boots, 'of Grounding', 'of Thawing')).error);
assert.deepEqual(caps(pool('Rings'), 'Gloam Ring', 'Rare'), [2, 4]);

// Compare chance to advance now with chance to finish both remaining slots.
// On a miss no suitable slot remains. Only hits pay for the second Exalt.
const p = 300 / 10020, q = 375 / 22250;
const two = plan(sword, four, hybrid.concat(id(sword, 'of Ruin')), {
    prices: {'Perfect Exalted Orb': 20, 'Omen of Sinistral Exaltation': 3}
});
const prefix = action(two, 'Omen of Sinistral Exaltation + Perfect Exalted Orb');
near(prefix.hit, p);
near(prefix.p, p * q);
near(prefix.mean, 23 + p * 20);
near(prefix.max, 43);
near(action(two, 'Omen of Dextral Exaltation + Perfect Exalted Orb').hit, q);
near(action(two, 'Perfect Exalted Orb').p, p * q);

// Ignore missing quotes and compare the priced roll with selling immediately.
const money = {now: 10, win: 1000, miss: 5, prices: {'Perfect Exalted Orb': 20}};
const value = plan(sword, five, hybrid, money);
const bid = action(value, 'Perfect Exalted Orb');
near(bid.edge, p * 1000 + (1 - p) * 5 - 20 - 10);
near(bid.even, 5 + (10 + 20 - 5) / p);
assert.equal(value.stop, false);
assert(!value.actions.some(a => a.name === 'Greater Exalted Orb'));
assert(plan(sword, five, hybrid, {...money, win: 20}).stop);
assert(plan(sword, five, hybrid, {...money, win: 500, limit: 10}).stop);

// Once a weak hybrid fills the last slot, only its removal can work here.
const bad = id(sword, "Squire's"), full = five.concat(bad);
assert(plan(sword, full, hybrid).stop);
const rescue = plan(sword, full, hybrid, {repair: true});
near(action(rescue, 'Perfect Chaos Orb').p, p / 6);
near(action(rescue, 'Omen of Sinistral Erasure + Perfect Chaos Orb').p, p / 3);
near(action(rescue, 'Omen of Whittling + Perfect Chaos Orb').p, p);
const mark = action(rescue, 'Sovereign Iron');
near(mark.p, p);
assert(mark.rows.every(r => r.fracture && r.remove === bad));
assert(plan(sword, full, hybrid, {repair: true, fractures: [bad]}).stop);

// Perfect Augmentation keeps the highest legal tier of families entirely
// below level 70, including the level 41 melee suffix. One attempt only.
const magic = {rarity: 'Magic'};
const roll = 'Perfect Orb of Augmentation';
const melee = names(gloves, 'of Dueling');
near(action(plan(gloves, names(gloves, 'Flaring'), melee, {...magic, level: 75}), roll).hit, 250 / 13450);

// Check the pinned class tables for each distinct socket effect. Slot type,
// defence and weapon subtypes matter even with the same rune installed.
{
    const verify = (p, name, kind, size, prefixWeight, suffixWeight) => {
        const rune = p.augments.find(a => a.name === name);
        assert.equal(rune.kind, kind);
        assert.equal(rune.mods.length, size);
        const sum = side => rune.mods.filter(m => m.side === side).reduce((n, m) => n + m.weight, 0);
        assert.equal(sum('prefix'), prefixWeight);
        assert.equal(sum('suffix'), suffixWeight);
        return rune.mods;
    };
    for (const p of pools) {
        const ids = new Set(p.mods.map(m => m.id));
        for (const a of p.augments) for (const m of a.mods) {
            assert(!ids.has(m.id), p.name + ' duplicate tier ' + m.id);
            ids.add(m.id);
            assert(m.weight > 0 && m.tier > 0 && m.level > 0 && m.groups.length && Array.isArray(m.tags));
            if (a.kind === 'Destruction') assert.equal(m.side, 'suffix', 'Thrud prefixes retired in 1.0');
        }
    }
    for (const name of ['Rings', 'Belts', 'Quivers', 'Tower Shields', 'Foci']) {
        assert.deepEqual(pool(name).augments, []);
    }
    const marksman = verify(gloves, "Kolr's Hunt", 'Marksman', 28, 8000, 16500);
    const decay = verify(gloves, "Katla's Gloom", 'Decay', 23, 10000, 12000);
    const time = verify(boots, "Uhtred's Sidereus", 'Chronomancy', 17, 6000, 8000);
    const soul = verify(pool('Body Armours (DEX)'), "Medved's Tending", 'Soul', 11, 3000, 2500);
    verify(pool('Helmets (STR)'), "Vorana's Carnage", 'Berserking', 30, 13000, 16000);
    const swordMods = verify(sword, "Thrud's Might", 'Destruction', 6, 0, 2750);
    const bowMods = verify(pool('Bows'), "Thrud's Might", 'Destruction', 7, 0, 3250);
    assert(!swordMods.some(m => m.tags.includes('mana')) && bowMods.some(m => m.tags.includes('mana')));
    assert(soul.some(m => m.tags.includes('evasion')) && !soul.some(m => m.tags.includes('armour')));
    assert(sameGroup(time.find(m => m.id === '17627'), boots.mods.find(m => m.name === "Hellion's")));
    const [faster, slower] = decay.filter(m => m.groups.includes('LifeLeech'));
    assert(sameGroup(faster, slower) && !meets(faster, slower) && !meets(slower, faster));
    const projectile = marksman.find(m => m.text === '+2 to Level of all Projectile Skills');
    assert.equal(projectile.tier, 1);
    assert.equal(projectile.level, 65);
    assert(sameGroup(projectile, gloves.mods.find(m => m.id === melee[0])));

    // Level 75 Magic gloves have 13,450 eligible suffix weight for Perfect
    // Augmentation. Marksman adds 6,500, including 500 for +2 projectiles.
    const augmented = {...magic, level: 75, augments: ["Kolr's Hunt"]};
    const start = names(gloves, 'Flaring'), target = [projectile.id];
    assert(plan(gloves, start, target, magic).error);
    assert(plan(gloves, start, target, {...augmented, augments: ["Katla's Gloom"]}).error);
    assert(plan(gloves, [], target, {...augmented, level: 64}).error);
    assert(plan(sword, [], physical, augmented).error);
    const attempt = action(plan(gloves, start, target, augmented), roll);
    near(attempt.hit, 500 / 19950);
    assert(!attempt.rows.some(row => decay.some(m => m.id === row.add)));
    const active = withAugments(gloves, augmented.augments);
    assert.equal(withAugments(active, augmented.augments).mods.length, gloves.mods.length + 28);
    assert.deepEqual(withAugments(active, []).mods, gloves.mods);
}

const speed = names(boots, "Hellion's");
const fresh = plan(boots, names(boots, 'of Haast'), speed, magic);
near(action(fresh, roll).hit, 1 / 6);
near(action(fresh, 'Orb of Augmentation').hit, 1 / 44);
const blocked = names(boots, "Athlete's", 'Chalybeous', 'of Haast', 'of Ephij', 'of Tzteosh');
near(action(plan(boots, blocked, speed), 'Greater Exalted Orb').hit, 1 / 13);
near(action(plan(boots, blocked, names(boots, "Cheetah's")), 'Greater Exalted Orb').hit, 2 / 13);

// On the level 81 bow from craft 5, isolate the pure accuracy miss.
const bow = pool('Bows');
const filled = names(bow, 'Tyrannical', 'Flaring', 'of the Phantom', 'of Acclaim', 'of the Sniper');
const bowRoll = action(plan(bow, filled, names(bow, "Emperor's"), {level: 81}), 'Perfect Exalted Orb');
const accuracyIds = bow.mods.filter(m => m.groups.includes('IncreasedAccuracy')).map(m => m.id);
near(bowRoll.rows.filter(r => accuracyIds.includes(r.add)).reduce((n, r) => n + r.prob, 0), 1100 / 9980);

// Craft 1 and 10 use different essence operations. A fixed attack speed
// upgrade preserves both existing affixes. Battle can lose the speed line.
const haste = plan(sword, names(sword, 'Merciless', 'of War'), names(sword, 'of Infamy'), magic);
const upgrade = action(haste, 'Greater Essence of Haste');
near(upgrade.p, 1);
assert(upgrade.rows[0].crafted && upgrade.rows[0].rarity === 'Rare');
assert(!haste.actions.some(a => a.name.includes('Coronation')), 'Retired Regal omens should stay out');
const battle = sword.replacements.find(r => r.name === 'Perfect Essence of Battle').mod;
const keep = physical.concat(id(sword, 'of Celebration'));
const before = keep.concat(names(sword, 'of the Titan', 'of the Phantom'));
const aim = keep.concat(battle.id);
const finish = plan(sword, before, aim, {prices: {
    'Perfect Essence of Battle': 8, 'Omen of Dextral Crystallisation': 2
}});
const route = 'Perfect Essence of Battle';
near(action(finish, route).p, 2 / 3);
near(action(finish, route).mean, 8);
assert.equal(finish.actions[0].name, route, 'Tied odds should prefer the cheaper direct finish');
assert(!finish.actions.some(a => a.name.includes('Crystallisation')), 'Full suffixes already force suffix removal');
const open = plan(sword, before.slice(0, -1), aim);
near(action(open, route).p, 1 / 4);
near(action(open, 'Omen of Dextral Crystallisation + ' + route).p, 1 / 2);
assert(plan(sword, before, aim, {crafted: [id(sword, 'of Celebration')]}).stop);
const protectedRoll = action(plan(sword, before, aim, {fractures: [id(sword, 'of Celebration')]}), route);
near(protectedRoll.p, 1);
assert(protectedRoll.rows.every(r => r.remove !== id(sword, 'of Celebration')));
assert(plan(sword, [], [battle.id, id(sword, 'of War')]).error);

// Named Abyss outcomes are a separate catalogue. The all-1 source column
// is a placeholder and must never enter Exalted Orb or reveal odds.
{
    const rows = pools.flatMap(p => p.desecrated);
    assert.equal(rows.length, 958);
    assert.equal(new Set(rows.map(m => m.id)).size, 240);
    for (const p of pools) {
        const ordinary = new Set([...p.mods, ...p.augments.flatMap(a => a.mods), ...p.replacements.map(r => r.mod)]
            .map(m => m.id));
        const seen = new Set();
        for (const m of p.desecrated) {
            assert(!ordinary.has(m.id) && !seen.has(m.family), p.name + ' duplicate ' + m.id);
            seen.add(m.family);
            assert(m.abyss && m.weight === 0 && m.level === 65 && m.tier === 1);
            assert(['Amanamu', 'Ulaman', 'Kurgal'].includes(m.lord) && m.name.includes(m.lord));
            assert(!m.text.includes('\\n') && !m.text.includes('#'));
            assert(Array.isArray(m.tags) && Array.isArray(m.groups));
            if (/^(Boots|Gloves|Helmets|Body Armours)/.test(p.name)) assert.equal(m.side, 'suffix');
        }
    }
    // A revealed ordinary Spirit prefix retains its native tier on that base.
    for (const [name, tier] of [['Body Armours (DEX)', 5], ['Amulets', 2]]) {
        const p = pool(name), spirit = p.mods.find(m => m.name === "Marchioness'");
        assert.equal(spirit.text, '+(43-46) to Spirit');
        assert.equal(spirit.tier, tier);
        assert(!spirit.abyss && !p.desecrated.some(m => m.id === spirit.id));
    }
    assert.deepEqual(pool('Sceptres').desecrated, []);
    assert.equal(gloves.desecrated.length, 8);
    assert.equal(pool('Gloves (DEX/INT)').desecrated.length, 13);
    assert.deepEqual(gloves.desecrated.find(m => m.id === '15541').groups, ['Strength', 'Intelligence']);
    assert(pool('Grasping Mail').desecrated.some(m => m.side === 'prefix' && m.id === '15624'));
    assert.equal(pool('Foci').desecrated.find(m => m.text === '+1 to Level of all Minion Skills').side, 'prefix');
    assert.equal(pool('Talismans').desecrated.find(m => m.id === '15741').text,
        'Warcries Empower (1-2) additional Attacks');
    for (const name of ['One Hand Swords', 'Two Hand Swords', 'Daggers', 'Traps']) {
        for (const lord of ['Amanamu', 'Ulaman', 'Kurgal']) {
            assert.equal(pool(name).desecrated.filter(m => m.lord === lord).length, 6, name + ' ' + lord);
        }
    }
}

// Smoke-check one legal last-suffix roll on every weighted equipment pool.
for (const p of pools.filter(p => p.weighted)) {
    const selected = [];
    for (const side of ['prefix', 'suffix']) {
        for (const m of p.mods) {
            if (m.side !== side || m.tier !== 1 || m.level > 82) continue;
            if (!selected.some(other => sameGroup(m, other))) selected.push(m);
            if (selected.filter(x => x.side === side).length === 3) break;
        }
    }
    assert.equal(selected.length, 6, p.name);
    const target = selected.pop();
    const check = plan(p, selected.map(m => m.id), [target.id]);
    for (const currency of ['Exalted Orb', 'Greater Exalted Orb', 'Perfect Exalted Orb']) {
        const a = action(check, currency);
        assert(a.p > 0 && a.p <= 1, p.name);
        near(a.hit, a.p);
        assert(a.rows.every(r => p.mods.some(m => m.id === r.add && m.side === 'suffix')), p.name);
    }
}
console.log('Crafting pool, route, repair and value checks passed.');
