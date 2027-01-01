// Node 18+. Rebuild the compact Trade Tiers dataset and loot equipment names.
// Pass --check to verify them or --cache DIR to use local data.json and english.json.
// Review both source hashes and update the patch, timestamp and date together.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { parseArgs } from 'node:util';

const { values } = parseArgs({ options: { cache: { type: 'string' }, check: { type: 'boolean' } } });
const version = '1.0.0.5.2';
const date = '2026-12-23';
const root = 'https://beta.craftofexile.com/json/poe2/' + version + '/';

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

function describe(id, tier) {
    const m = mod(id), g = group(id);
    const side = db.enums.types[g.type].toLowerCase();
    assert(['prefix', 'suffix'].includes(side) && m.maxlvl === 100);
    // The dagger Abyss suffix has no shared blocking group in either source.
    // Its own family ID still prevents taking the same affix twice.
    assert(g.families.length || m.key === 'AbyssModDaggerAmanamuSuffixMaximumImpales');
    assert(Number.isInteger(m.minlvl) && m.minlvl > 0 && labels[m.label]);
    return {
        id: String(id), family: String(g.id), groups: g.families.map(key(db.families)),
        side, name: labels[m.label], text: statText(m.stats), level: m.minlvl, tier
    };
}

function rankedMods(pool, influence) {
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
        // level 45. Keep the two single-tier effects distinct.
        const family = g.id === 438 && influence === 1006 ? '438-' + id : String(g.id);
        if (!byFamily.has(family)) byFamily.set(family, []);
        byFamily.get(family).push(id);
    }
    const mods = [];
    for (const [key, family] of byFamily) {
        // Rank within this pool before the player's level filter. T1 is best.
        family.sort((a, b) => mod(b).minlvl - mod(a).minlvl);
        assert.equal(new Set(family.map(id => mod(id).minlvl)).size, family.length);
        family.forEach((id, i) => mods.push({ ...describe(id, i + 1), family: key }));
    }
    return mods;
}

// CoE assigns an influence to each of the six "Can roll ... modifiers"
// socket effects. Join the rune item to that influence, using the class
// table for tier eligibility. These are extra rollable affixes,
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
        const mods = rankedMods(pool, influence);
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
function abyssMods(pool) {
    const byFamily = new Map();
    for (const id of Object.keys(db.classmods[pool.id])) {
        const g = group(id);
        if (g.influence !== 1000) continue;
        assert.equal(db.enums.domains[g.domain], 'ITEM');
        assert.equal(g.adds.length, 0);
        const row = describe(id, 1);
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
        const other = byFamily.get(row.family);
        if (other) {
            // Both maces list the generic and mace-specific IDs for the
            // same Kurgal attack cost efficiency suffix. Keep one selection.
            assert.deepEqual(row, { ...other, id });
        } else byFamily.set(row.family, row);
    }
    return [...byFamily.values()];
}

function essenceMods(pool, mods) {
    const essences = [], replacements = [];
    const natural = new Map(mods.map(m => [m.id, m]));
    for (const e of db.essences.entries) {
        const name = labels[e.label];
        const ids = db.essences.byessences[e.id]?.[pool.class];
        if (!ids || e.type > 3 || name.includes('of the Infinite')) continue;
        assert(e.restriction === null && e.level === null);
        if (e.type === 3) {
            if (ids.length !== 1) continue;
            const id = String(ids[0]);
            const replacement = natural.get(id) ?? describe(id, 1);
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
    return { essences, replacements };
}

function itemBases(pool) {
    const names = new Set();
    for (const item of db.items.entries) {
        if (item.class !== pool.id || item.unmodifiable || item.corrupt) continue;
        // Exclude placeholder, skill-only, prize, unique-only and modified bases.
        if (/Demigod|Unique|StormBlade|RingBase|Verisium|HelmetWreath/i.test(item.key)) continue;
        const name = labels[item.label];
        assert(name);
        names.add(name);
    }
    return [...names].sort();
}

const pools = [];
for (const pool of db.classes.entries) {
    // Body, boots, gloves, helmets, jewellery, off-hands and both weapon groups.
    if (pool.group < 1 || pool.group > 8 || pool.legacy || pool.unmodifiable) continue;
    const bases = itemBases(pool);
    if (!bases.length) continue;
    const mods = rankedMods(pool, db.enums.influences.indexOf('NONE'));
    assert(mods.length > 0);
    pools.push({ name: labels[pool.label], bases, mods, ...essenceMods(pool, mods),
        augments: augmentPools(pool), desecrated: abyssMods(pool) });
}
const swords = pools.find(p => p.name === 'One Hand Swords');
assert.equal(swords.mods.length, 161);
assert.equal(swords.mods.find(m => m.name === 'Flaring').text, 'Adds (26-39) to (44-66) Physical Damage');
assert.equal(swords.replacements.find(r => r.name === 'Perfect Essence of Battle').mod.text, '+2 to Level of all Attack Skills');
for (const pool of pools.filter(p => /^(Wands|Staves)\b/.test(p.name))) {
    const sorcery = pool.replacements.find(r => r.name === 'Perfect Essence of Sorcery').mod;
    assert.equal(sorcery.tier, 2);
}

// A mod ID can have a different tier on a different base. Deduplicate the
// entire record, preserving pool-specific ranks, hybrid lines and sources.
const rows = [], seen = new Map();
function record(m, source = 'Explicit') {
  assert(m && m.text && m.family && m.tier > 0 && ['prefix','suffix'].includes(m.side));
  const entry = [m.family, m.tier, m.text, m.name, m.level, m.groups, m.side, source];
  const key = JSON.stringify(entry);
  if (!seen.has(key)) seen.set(key, rows.push(entry) - 1);
  return seen.get(key);
}
const equipment = pools.map(p => {
  const ids = new Set(p.mods.map(m => record(m)));
  for (const m of p.desecrated) ids.add(record(m, 'Desecrated'));
  for (const {mod} of p.replacements) ids.add(record(mod, 'Essence'));
  for (const {id} of p.essences) ids.add(record(p.mods.find(m => m.id === id), 'Essence'));
  for (const a of p.augments) for (const m of a.mods) ids.add(record(m, 'Augment: ' + a.name));
  return [p.name, p.bases, [...ids]];
});

const families = pools.flatMap(p => p.bases.map(base => base + '\t' + p.name.split('(')[0].trim())).sort();
assert.equal(new Set(families.map(row => row.split('\t')[0].toLowerCase())).size, families.length);
assert(families.every(row => /^[^\t\r\n]+\t[^\t\r\n]+$/.test(row)));
const data = { version, date, source: 'https://beta.craftofexile.com/?game=poe2', rows, pools: equipment };
const tiers = JSON.stringify(data).replaceAll('],[', '],\n[') + '\n';

async function save(path, text) {
    const output = new URL(path, import.meta.url);
    if (values.check) {
        assert(text === (await readFile(output, 'utf8')).replaceAll('\r\n', '\n'), path + ' differs from pinned sources');
    } else {
        await writeFile(output, text);
    }
}
await save('tiers.json', tiers);
await save('../../src/Resources/GearFamilies.tsv', families.join('\n') + '\n');
console.log(pools.length, 'pools,', families.length, 'bases,', rows.length, 'distinct tiers.');
