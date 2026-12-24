// Node 18+. Run "node Tools/BuildCraftData.mjs" to rebuild the embedded snapshot.
// Pass --check to verify it instead, or --cache DIR to read data.json and
// english.json offline. On game updates, review both upstream files, change
// the patch, timestamp, hashes and snapshot date below, then rerun the tests.
// Craft of Exile credits Krakenbul and the Prohibited Library for estimated
// PoE2 weights. See https://beta.craftofexile.com/about?game=poe2 and
// https://poe2db.tw/us/weightings. The live server odds are unknown.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { parseArgs } from 'node:util';

const { values } = parseArgs({ options: { cache: { type: 'string' }, check: { type: 'boolean' } } });
const version = '1.0.0.5.2';
const date = '2026-12-23';
const root = 'https://beta.craftofexile.com/json/poe2/' + version + '/';
const output = new URL('../src/Resources/CraftData.json', import.meta.url);

async function source(path, prefix, digest) {
    const url = root + path + '?v=1797706696';
    let raw;
    if (values.cache) {
        raw = await readFile(join(values.cache, path.split('/').pop()));
    } else {
        const response = await fetch(url, { signal: AbortSignal.timeout(60000) });
        assert(response.ok, url + ' returned ' + response.status);
        raw = new Uint8Array(await response.arrayBuffer());
    }
    assert.equal(createHash('sha256').update(raw).digest('hex'), digest, 'Review changed source ' + url);
    // These resources contain JavaScript assignments. Never execute downloaded code.
    const text = new TextDecoder().decode(raw);
    assert(text.startsWith(prefix) && text.endsWith(';'), 'Unexpected format in ' + path);
    return JSON.parse(text.slice(prefix.length, -1));
}

const db = await source('data.json', 'coedata=', '99b0610e496537ad478c14b22f94f0a2d333abd17f81b8816a506d10ca6f62ca');
const labels = await source('localization/english.json', 'coelang=', '3b2b181934a944da0c3664fcc6595de94ad99045d708faaa0a86e2948b04c0a4');
const get = (table, id) => {
    const row = table.entries[table.index[id]];
    assert.equal(row?.id, Number(id));
    return row;
};
const mod = id => get(db.mods, id);
const group = id => get(db.modgroups, mod(id).group);
const key = table => id => get(table, id).key;
const statName = s => labels[s.label].replace(/\[([^\]]+)\]/g, (_, link) => link.split('|').pop());

function statText(stats) {
    const lines = [];
    for (let i = 0; i < stats.length;) {
        // Added damage has two source rows with one shared format string.
        // Hybrid affixes instead have multiple distinct stat lines.
        const current = stats[i++];
        const pattern = statName(current);
        let first = true;
        lines.push(pattern.replace(/#/g, () => {
            const s = first ? current : stats[i++];
            first = false;
            assert.equal(s.label, current.label);
            const [low, high] = s.range;
            assert(Number.isFinite(low) && Number.isFinite(high) && low <= high);
            return low === high ? String(low) : '(' + low + '-' + high + ')';
        }));
    }
    assert(lines.length);
    return lines.join('\n');
}

function describe(id, tier, weight) {
    const m = mod(id), g = group(id);
    const side = db.enums.types[g.type].toLowerCase();
    assert(['prefix', 'suffix'].includes(side) && m.maxlvl === 100);
    // The dagger Abyss suffix has no shared blocking group in either source.
    // Its own family ID still prevents taking the same affix twice.
    assert(g.families.length || m.key === 'AbyssModDaggerAmanamuSuffixMaximumImpales');
    assert(Number.isInteger(m.minlvl) && m.minlvl > 0 && labels[m.label]);
    return {
        id: String(id), family: String(g.id), groups: g.families.map(key(db.families)),
        side, name: labels[m.label], text: statText(m.stats), level: m.minlvl, tier, weight,
        tags: g.tags.map(key(db.tags))
    };
}

function rollableMods(pool, influence) {
    const byFamily = new Map();
    for (const [id, weight] of Object.entries(db.classmods[pool.id])) {
        const g = group(id);
        // The class table also lists corruption, desecration and influence outcomes.
        if (g.influence !== influence || (g.type !== 1 && g.type !== 2)) continue;
        // https://poe2db.tw/us/Version_1.0.0 retired both Thrud prefixes.
        // They still have positive CoE weights but zero game spawn weights.
        if (/^DestructionInfluence(Speed|Critical)ModifierEffect$/.test(mod(id).key)) continue;
        assert.equal(db.enums.domains[g.domain], 'ITEM');
        assert(Number.isInteger(weight) && weight > 0);
        // Katla's faster and slower Life Leech share CoE group 438 and
        // level 45. Each has a single tier. Keep their blocking group but
        // never satisfy a faster-leech target with a slower-leech roll.
        const family = g.id === 438 && influence === 1006 ? '438-' + id : String(g.id);
        if (!byFamily.has(family)) byFamily.set(family, []);
        byFamily.get(family).push({ id, weight });
    }
    const mods = [];
    for (const [key, family] of byFamily) {
        // Rank within this pool before the player's level filter. T1 is best.
        family.sort((a, b) => mod(b.id).minlvl - mod(a.id).minlvl);
        assert.equal(new Set(family.map(m => mod(m.id).minlvl)).size, family.length);
        family.forEach(({ id, weight }, i) => mods.push({ ...describe(id, i + 1, weight), family: key }));
    }
    return mods;
}

// CoE assigns an influence to each of the six "Can roll ... modifiers"
// socket effects. Join the rune item to that influence, using the class
// table for tier eligibility and weights. These are extra rollable affixes,
// separate from both ordinary rolls and the rune's own bonded bonus.
// See https://poe2db.tw/us/Runes_of_Aldur_items and the individual rune pages.
const runes = [
    [1002, 5274, 'Time'], [1003, 5278, 'Soul'], [1004, 5276, 'Berserk'],
    [1005, 5275, 'Marksman'], [1006, 5279, 'Decay'], [1007, 5277, 'Destruction']
];
function augmentPools(pool) {
    const augments = [];
    for (const [influence, item, keyPrefix] of runes) {
        const rune = db.socketables.entries.find(r => r.item === item);
        const name = labels[get(db.items, item).label];
        assert(rune.bound && name);
        const effect = pool.group === 7 || pool.group === 8 ? rune.martial : rune.class?.[pool.class];
        assert.deepEqual(rune.martial, rune.caster);
        const mods = rollableMods(pool, influence);
        assert.equal(Boolean(effect), mods.length > 0, name + ' on ' + labels[pool.label]);
        if (!effect) continue;
        const kind = /^Can roll (\w+) modifiers$/.exec(labels[effect.output])?.[1];
        assert(kind && mods.every(m => mod(m.id).key.startsWith(keyPrefix + 'Influence')));
        assert.equal(db.stats[effect.index].id, 'warping_rune_add_item_tag_' + (influence - 1001));
        augments.push({ name, kind, mods });
    }
    return augments;
}

// https://poe2db.tw/us/Desecrated_Modifiers lists the additional named
// outcomes. Ordinary reveals keep their original tier and ID in pool.mods.
// CoE's all-1 values are placeholders. Zero here means excluded from normal
// currency rolls. Neither those values nor the normal weights give reveal odds.
function abyssMods(pool) {
    const byFamily = new Map();
    for (const id of Object.keys(db.classmods[pool.id])) {
        const g = group(id);
        if (g.influence !== 1000) continue;
        assert.equal(db.enums.domains[g.domain], 'ITEM');
        assert.equal(g.adds.length, 0);
        const row = describe(id, 1, 0);
        // The Focus infusion suffix contains a literal escaped line wrap.
        row.text = row.text.replaceAll('\\n', ' ');
        // Several 1.0 weapons omit the old lord tags, so use the named
        // affix and confirm it against the upstream modifier key.
        const lord = row.name.match(/Amanamu|Ulaman|Kurgal/)?.[0];
        assert(lord && mod(id).key.startsWith('AbyssMod') && mod(id).key.includes(lord));
        assert.equal(row.level, 65);
        if (mod(id).key === 'AbyssModTalismanKurgalPrefixWarcriesEmpowerXAdditionalAttacks') {
            // The English file only gives the singular form for both rolls.
            // https://poe2db.tw/us/Empower lists the full range.
            assert.deepEqual(mod(id).stats[0].range, [1, 2]);
            row.text = 'Warcries Empower (1-2) additional Attacks';
        }
        const entry = { ...row, abyss: true, lord };
        const other = byFamily.get(row.family);
        if (other) {
            // Both maces list the generic and mace-specific IDs for the
            // same Kurgal attack cost efficiency suffix. Keep one selection.
            assert.deepEqual(entry, { ...other, id });
        } else byFamily.set(row.family, entry);
    }
    return [...byFamily.values()];
}

// A neutral wand or staff can acquire an affinity when a mod adds a spawn
// restriction. CoE supplies the added tags. Their excluded families below
// come from spawn_no on https://poe2db.tw/us/Wands and /us/Staves for 1.0.
// These are directional. For instance, Withered Effect cannot roll after
// +Fire Spell Skills but does not itself add no_fire_spell_mods.
// Exposure and Infusion check implicit skill tags, not these dynamic tags.
function spellBlocks(mods) {
    const excluded = {
        no_fire_spell_mods: ['841', '844'],       // level, Flammability
        no_cold_spell_mods: ['842', '845'],       // level, Freeze Buildup
        no_lightning_spell_mods: ['843', '846'],  // level, chance to Shock
        no_chaos_spell_mods: ['798', '805', '806'], // level, Withered Effect, Decay
        no_physical_spell_mods: ['840', '786']    // level, extra Power Charge
    };
    const available = new Set(mods.map(m => m.family));
    for (const m of mods) {
        const blocks = group(m.id).adds.map(key(db.tags)).flatMap(tag => {
            assert(Object.hasOwn(excluded, tag), 'Review new affix tag ' + tag);
            return excluded[tag].filter(family => available.has(family));
        });
        if (blocks.length) m.blocks = blocks;
    }
}

// Rare-item remove/add crafts, checked against the class tables on
// https://poe2db.tw/us/Runic_Alloy and each of the other named alloys.
// Only use simple, single-stat outcomes for a reset. No hybrids, unique
// alloys or effects that can be mistaken for a natural modifier tier.
const resetAlloys = new Set([
    'Runic Alloy', 'Adaptive Alloy', 'Protective Alloy', 'Expansive Alloy',
    'Swift Alloy', 'Cyclonic Alloy', 'Prismatic Alloy', 'Mystic Alloy', 'Sovereign Alloy'
]);
function craftMethods(pool, mods) {
    const essences = [], replacements = [], cycleReplacements = [];
    const natural = new Map(mods.map(m => [m.id, m]));
    for (const e of db.essences.entries) {
        const name = labels[e.label];
        const ids = db.essences.byessences[e.id]?.[pool.class];
        if (ids && e.type === 5 && resetAlloys.has(name)) {
            assert(e.restriction === null && e.level === null && ids.length === 1);
            const [id] = ids, m = mod(id), g = group(id);
            assert(m.key.startsWith('Alloy') && m.stats.length === 1 && g.adds.length === 0);
            assert.equal(db.enums.influences[g.influence], 'NONE');
            // Exposure Effect and maximum Elemental Infusions overlap
            // ordinary rolls on caster bases. Keep plain copies unambiguous.
            if (mods.some(n => n.family === String(g.id))) continue;
            cycleReplacements.push({ name, mod: { ...describe(id, 1, 0), alloy: true } });
            continue;
        }
        if (!ids || e.type > 3 || name.includes('of the Infinite')) continue;
        assert(e.restriction === null && e.level === null);
        if (e.type === 3) {
            if (ids.length !== 1) continue;
            const id = String(ids[0]);
            const replacement = natural.get(id) ?? describe(id, 1, 0);
            // Perfect Sorcery carries its own name, level and crafted flag,
            // but on wands and staves it grants the natural T2 spell bonus.
            // A unique crafted ID by itself does not mean a T1 roll.
            if (!natural.has(id)) {
                const family = mods.filter(m => m.family === replacement.family);
                if (family.length) {
                    const equivalent = family.filter(m => m.text === replacement.text && m.side === replacement.side);
                    assert.equal(equivalent.length, 1, 'Review crafted tier for ' + name + ' on ' + labels[pool.label]);
                    replacement.tier = equivalent[0].tier;
                }
            }
            replacements.push({ name, mod: replacement });
        } else {
            // Enhancement and Greater Battle have class-wide variants (defence
            // type or local/global accuracy). Use only a unique natural match.
            if (ids.length > 1 && !/of Enhancement$|of Battle$/.test(name)) continue;
            const matches = ids.map(String).filter(id => natural.has(id));
            if (matches.length === 1) essences.push({ name, id: matches[0] });
        }
    }
    return { essences, replacements, cycleReplacements };
}

function itemBases(pool) {
    const names = new Set(), caps = {};
    for (const item of db.items.entries) {
        if (item.class !== pool.id || item.unmodifiable || item.corrupt) continue;
        // Exclude placeholder, skill-only, prize, unique-only and modified bases.
        if (/Demigod|Unique|StormBlade|RingBase|Verisium|HelmetWreath/i.test(item.key)) continue;
        const name = labels[item.label];
        assert(name);
        names.add(name);
        const slots = [3, 3];
        for (const id of item.implicits) {
            for (const stat of mod(id).stats) {
                const which = ['local_maximum_prefixes_allowed_+', 'local_maximum_suffixes_allowed_+']
                    .indexOf(db.stats[stat.index].id);
                if (which < 0) continue;
                assert.equal(stat.range[0], stat.range[1]);
                slots[which] += stat.range[0];
            }
        }
        if (slots.some(n => n !== 3)) caps[name] = slots;
    }
    return { bases: [...names].sort(), caps };
}

const pools = [];
for (const pool of db.classes.entries) {
    // Body, boots, gloves, helmets, jewellery, off-hands and both weapon groups.
    if (pool.group < 1 || pool.group > 8 || pool.legacy || pool.unmodifiable) continue;
    const { bases, caps } = itemBases(pool);
    if (!bases.length) continue;
    const mods = rollableMods(pool, db.enums.influences.indexOf('NONE'));
    spellBlocks(mods);
    assert(mods.length > 0);
    const weighted = new Set(mods.map(m => m.weight)).size > 1;
    pools.push({ name: labels[pool.label], bases, caps, weighted, mods, ...craftMethods(pool, mods),
        augments: augmentPools(pool), desecrated: abyssMods(pool) });
}
const snapshot = {
    version, date, source: 'https://beta.craftofexile.com/?game=poe2',
    pools
};
const swords = pools.find(p => p.name === 'One Hand Swords');
assert.equal(swords.mods.length, 161);
assert.equal(swords.mods.find(m => m.name === 'Flaring').text, 'Adds (26-39) to (44-66) Physical Damage');
assert.equal(swords.mods.find(m => m.name === 'Merciless').weight, 25);
assert.equal(swords.replacements.find(r => r.name === 'Perfect Essence of Battle').mod.text, '+2 to Level of all Attack Skills');
for (const pool of pools.filter(p => /^(Wands|Staves)\b/.test(p.name))) {
    const sorcery = pool.replacements.find(r => r.name === 'Perfect Essence of Sorcery').mod;
    assert.equal(sorcery.tier, 2);
    assert.equal(sorcery.weight, 0);
    if (pool.name.includes('(')) {
        assert(!pool.mods.some(m => m.blocks));
    } else {
        const fire = pool.mods.find(m => m.text.includes('Fire Spell Skills'));
        const denied = pool.mods.filter(m => fire.blocks.includes(m.family));
        assert(denied.some(m => m.text.includes('Withered')));
        assert(!denied.some(m => m.text.includes('Exposure') || m.text.includes('Extra Cold Damage')));
        assert(!pool.mods.find(m => m.text.includes('Withered')).blocks);
    }
}
assert.deepEqual(pools.find(p => p.name === 'Rings').caps['Dusk Ring'], [4, 2]);
const amulets = pools.find(p => p.name === 'Amulets');
assert.deepEqual(amulets.cycleReplacements.map(r => [r.name, r.mod.id, r.mod.side]), [
    ['Runic Alloy', '16652', 'prefix'], ['Sovereign Alloy', '16684', 'prefix']
]);
assert.equal(amulets.replacements.find(r => r.name === 'Perfect Essence of Enhancement').mod.id, '15044');
const names = pools.flatMap(p => p.bases);
assert.equal(new Set(names).size, names.length);
const total = field => pools.reduce((n, p) => n + p[field].length, 0);
const conditional = pools.flatMap(p => p.augments).reduce((n, a) => n + a.mods.length, 0);
const text = JSON.stringify(snapshot).replaceAll('},{"id":', '},\n{"id":').replaceAll('},{"name":', '},\n{"name":') + '\n';
if (values.check) {
    assert(text === (await readFile(output, 'utf8')).replaceAll('\r\n', '\n'), 'CraftData.json differs from pinned sources');
} else {
    await writeFile(output, text);
}
console.log(pools.length + ' equipment pools, ' + names.length + ' bases, ' + total('mods') +
    ' natural tiers, ' + conditional + ' augment tiers, ' + total('essences') + ' essence upgrades, ' +
    total('replacements') + ' perfect replacements, ' + total('cycleReplacements') + ' alloy resets, ' +
    total('desecrated') + ' named Abyss outcomes.');
