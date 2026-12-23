// Offline strategy checks on real modifier pools. Run with node Tests/CraftStrategy.js.
'use strict';
const assert = require('node:assert/strict');
const { pools } = require('../src/Resources/CraftData.json');
const { solve } = require('../src/Crafting/engine');
const sword = pools.find(p => p.name === 'One Hand Swords');
const amulet = pools.find(p => p.name === 'Amulets');
const battle = 'Perfect Essence of Battle';
const dextral = 'Omen of Dextral Crystallisation + ' + battle;
const light = 'Omen of Light + Orb of Annulment';
const exalt = 'Exalted Orb';
const prices = {
    [battle]: 4, 'Omen of Dextral Crystallisation': 2,
    'Omen of Sinistral Crystallisation': 2, 'Omen of Sinistral Exaltation': 1,
    'Orb of Annulment': 2, 'Omen of Light': 6,
    'Omen of Sinistral Annulment': 2, 'Chaos Orb': 1, 'Omen of Whittling': 3
};
const plan = (mods, targets, options = {}, pool = sword) => solve(pool, {
    base: pool === sword ? 'Imperial Sword' : 'Stellar Amulet',
    level: 82, rarity: 'Rare', protect: false, repair: true,
    mods, targets, prices, limit: 10, ...options
});
const sum = rows => rows.reduce((n, r) => n + r.prob, 0);
function near(n, expected) {
    assert(Number.isFinite(n) && Math.abs(n - expected) < 1e-10, n + ' vs ' + expected);
}
function action(result, name) {
    assert(!result.error, result.error);
    const a = result.actions?.find(x => x.name === name);
    assert(a, 'Missing ' + name + ' in ' + result.actions?.map(x => x.name));
    near(sum(a.rows), 1);
    near(a.p, a.rows.reduce((n, r) => n + r.prob * r.p, 0));
    assert(a.immediate >= 0 && a.immediate <= a.risk + 1e-10 && a.risk <= 1 + 1e-10);
    return a;
}
function excludes(result, id) {
    assert(!result.error, result.error);
    assert.equal(result.guarded, true);
    for (const a of result.actions)
        assert(!a.rows.some(r => r.remove === id), a.name + ' risks protected ' + id);
}

// Merciless beats the requested Tyrannical tier. Flaring is also a keeper.
// Remove the spare Strength suffix for Battle while the hybrid is still missing.
const partial = ['617', '502', '7'];
const goals = ['616', '502', '624', '15057'];
const early = plan(partial, goals);
const random = action(early, battle);
near(random.immediate, 2 / 3);
near(random.risk, 2 / 3);
const safe = action(early, dextral);
near(safe.immediate, 0);
near(safe.risk, 0);
near(safe.fee, 6);
assert(safe.p > 0 && safe.p < 1 && safe.path.then);
assert.equal(safe.rows.length, 1);
assert.equal(safe.rows[0].remove, '7');
assert.equal(safe.rows[0].add, '15057');
assert(safe.rows[0].crafted && !safe.rows[0].fracture);
assert.equal(safe.rows[0].rarity, 'Rare');
near(random.p, safe.p / 3);
for (const options of [{protect: true}, {protected: ['617']}]) {
    const guarded = plan(partial, goals, options);
    excludes(guarded, '617');
    assert(!guarded.actions.some(a => a.name === battle));
    near(action(guarded, dextral).p, safe.p);
}
assert(plan(partial, goals, {usedPerfect: true, astrid: true}).stop);
assert(plan(partial, goals, {crafted: ['502'], repair: false}).stop);
assert(action(plan(partial, goals, {crafted: ['502'], astrid: true}), dextral).p > 0);
assert(plan(partial, goals, {protected: ['1051']}).error);

// Full suffixes force Battle to remove a suffix. The T1 attack speed
// satisfies a T2 target. A planner lock must reject the entire gamble,
// whereas a real fracture changes the in-game removal distribution.
const five = ['617', '502', '1051', '7', '16'];
const keep = ['616', '502', '1050', '624', '15057'];
const full = [...five, '625'];
const late = action(plan(full, keep), battle);
near(late.p, 2 / 3);
near(late.immediate, 1 / 3);
near(late.risk, 1 / 3);
assert.deepEqual(late.rows.map(r => r.remove).sort(), ['1051', '16', '7']);
assert.equal(late.rows.find(r => r.remove === '1051').status, 'Stop');
for (const options of [{protect: true}, {protected: ['7']}]) {
    const stopped = plan(full, keep, options);
    assert(stopped.stop);
    excludes(stopped, options.protect ? '1051' : '7');
}
const fractured = action(plan(full, keep, {protect: true, fractures: ['1051']}), battle);
near(fractured.p, 1);
near(fractured.risk, 0);
assert.deepEqual(fractured.rows.map(r => r.remove).sort(), ['16', '7']);

// Price only ordinary Exalt and Battle. The hybrid succeeds on 300 of
// 34,620 eligible weight. Exalting first exposes a keeper only on a hit.
// If Battle goes first, a lost keeper ends the route before the Exalt.
const p = 300 / 34620;
const timing = plan(five, keep);
const first = action(timing, exalt);
near(first.immediate, 0);
near(first.risk, p / 3);
near(first.p, p * 2 / 3);
near(first.mean, 1 + 4 * p);
const second = action(timing, battle);
near(second.risk, 1 / 3);
near(second.p, first.p);
near(second.mean, 4 + 2 / 3);
for (const options of [{protect: true}, {protected: ['7']}]) {
    const guarded = plan(five, keep, options);
    assert(guarded.guarded && guarded.stop);
    assert(guarded.actions.every(a => !a.p && !a.risk));
}

// A weak hybrid fills the final prefix. Random Annuls risk five keepers,
// while Whittling can isolate the only level 8 affix. Locking the blocker
// itself must also exclude every rescue, even without global protection.
const blocked = [...five, '618'];
const wanted = [...five, '624'];
const repair = plan(blocked, wanted);
near(action(repair, 'Orb of Annulment').risk, 5 / 6);
near(action(repair, 'Omen of Sinistral Annulment + Orb of Annulment').immediate, 2 / 3);
const careful = plan(blocked, wanted, {protect: true});
excludes(careful, '617');
const whittle = action(careful, 'Omen of Whittling + Chaos Orb');
near(whittle.p, p);
near(whittle.risk, 0);
assert(whittle.rows.every(r => r.remove === '618'));
const locked = plan(blocked, wanted, {protected: ['618']});
assert(locked.stop);
excludes(locked, '618');
assert(plan(blocked, wanted, {repair: false}).stop);

// An unwanted desecrated Spirit tier can be removed without gambling
// either keeper. Reaching the Well gives no probability for the reveal.
const spirit = (options = {}) => plan(['85', '7', '1209'], ['85', '7', '1210'],
    {well: '1210', desecrated: ['1209'], protect: true, ...options}, amulet);
const reset = spirit();
const clear = action(reset, light);
assert.equal(reset.reveal, '1210');
near(clear.p, 1);
near(clear.risk, 0);
near(clear.mean, 8);
assert.equal(clear.rows.length, 1);
assert.equal(clear.rows[0].remove, '1209');
assert.equal(clear.rows[0].status, 'Ready');
assert(!clear.rows[0].add && !clear.rows[0].crafted && !clear.rows[0].fracture);
assert(!spirit({desecrated: []}).actions.some(a => a.name === light));
assert(!spirit({limit: 7}).actions.some(a => a.name === light));
assert(spirit({repair: false}).stop);
const protectedSpirit = spirit({protected: ['1209']});
assert(protectedSpirit.stop);
excludes(protectedSpirit, '1209');

// Keep an already revealed Dexterity suffix temporarily. With suffixes full,
// the Exalt must add a prefix. Pay for Light only after the hybrid hits.
// Clearing first instead buys a directional omen for the same chance.
const blocker = plan(five, ['616', '502', '1050', '7', '624', '943'],
    {desecrated: ['16'], well: '943', protect: true});
const afterHit = action(blocker, exalt);
const beforeHit = action(blocker, light);
near(afterHit.p, p);
near(beforeHit.p, p);
near(afterHit.mean, 1 + 8 * p);
near(beforeHit.mean, 8 + 2);
assert.equal(afterHit.path.then.name, light);
assert.equal(afterHit.path.then.remove, '16');
assert.equal(blocker.reveal, '943');
assert.equal(blocker.profit, false);
// After a confirmed Life reveal, only misses that can still reach the
// target justify clearing it. Eliminate both the blocker and the first
// roll's group before pricing a second Exalt.
const robe=pools.find(p=>p.name==='Body Armours (INT)');
const life={base:'Altar Robe', rarity:'Rare', level:82, mods:['252','43','51','59','90'],
    targets:['252','43','51','59','204'], desecrated:['90'], protect:true,
    prices:{'Omen of Light':3,'Orb of Annulment':3,'Perfect Exalted Orb':25}};
const after = action(solve(robe,life),'Perfect Exalted Orb');
near(after.hit, 1000/12000);
near(after.p, 0.11948529411764706);
near(after.mean, 25 + (7000/12000)*(6+25));
const resets=after.rows.filter(r=>r.next===light);
near(sum(resets),7000/12000);
assert(after.rows.some(r=>r.status==='Stop'));
for (const overrides of [{repair:false},{protected:['90']},{limit:25,prices:{...life.prices,'Omen of Light':26}}]) {
    const single=action(solve(robe,{...life,...overrides}),'Perfect Exalted Orb');
    near(single.p,1/12);
    assert(!single.rows.some(r=>r.next===light));
}
console.log('Craft protection, Perfect Essence timing, rescue and route risk checks passed.');
