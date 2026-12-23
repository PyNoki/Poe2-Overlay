'use strict';
const assert = require('node:assert/strict');
const C = require('../src/Crafting/engine');
const B = require('../src/Crafting/blockers');
const data = require('../src/Resources/CraftData.json');
const chest = data.pools.find(p => p.name === 'Body Armours (INT)');
const wand = data.pools.find(p => p.name === 'Wands');
const rings = data.pools.find(p => p.name === 'Rings');
const base = {level:82,rarity:'Rare',mods:['252','43','51','59'],targets:['204']};
const prices = {
  'Greater Exalted Orb':3,'Perfect Exalted Orb':7,'Omen of Homogenising Exaltation':1,
  'Omen of Sinistral Exaltation':1,'Omen of Dextral Exaltation':1,
  'Omen of Sinistral Necromancy':2,'Omen of Dextral Necromancy':2,
  'Gnawed Rib':0.1,'Preserved Rib':2,'Ancient Rib':20,'Preserved Jawbone':4,
  'Omen of Light':7,'Orb of Annulment':1
};
function inspect(changes={},pool=chest,rates=prices) {
  const spec = {...base,...changes,prices:rates};
  const plan = C.solve(pool,spec);
  assert(!plan.error,plan.error);
  return B.analyze(C,C.withAugments(pool,spec.augments),spec,plan,rates);
}

// Three resistances and %ES. Pure Life blocks all of its eligible tiers.
// The hybrid Life/ES family can still appear after the reveal.
const r = inspect();
assert.equal(r.blocker,'90');
assert.equal(r.side,'prefix');
assert.equal(r.action,'Perfect Exalted Orb');
assert.equal(r.before,1000/18000);
assert.equal(r.after,1000/12000);
assert.equal(r.bestBefore,r.before);
assert.equal(r.bestAction,r.action);
assert.deepEqual([r.hitWeight,r.total,r.remaining],[1000,18000,12000]);
assert.deepEqual(r.setup,['Preserved Rib']);
assert.deepEqual(r.cleanup,['Omen of Light','Orb of Annulment']);
assert.deepEqual([r.setupFee,r.fee,r.cleanupFee,r.extra],[2,7,8,10]);
assert.deepEqual(r.missing,[]);
assert.equal(inspect({limit:8}).after,r.after); // per step, not per cycle
assert.match(inspect({limit:7}).wait,/limit/);
assert.match(inspect({limit:8},chest,{...prices,'Omen of Light':null}).wait,/prices/);
const unpriced = inspect({},chest,{});
assert.equal(unpriced.after,r.after);
assert.equal(unpriced.extra,null);
assert.equal(unpriced.fee,null);
assert.deepEqual(unpriced.missing,['Preserved Rib','Perfect Exalted Orb',...r.cleanup]);
const twoSides = inspect({mods:['252','43','51']});
assert.deepEqual(twoSides.setup,['Omen of Sinistral Necromancy','Preserved Rib']);
assert.equal(twoSides.action,'Omen of Sinistral Exaltation + Perfect Exalted Orb');
assert.deepEqual([twoSides.setupFee,twoSides.fee,twoSides.extra],[4,8,12]);
assert.match(inspect({mods:['252','43','51'],limit:8},chest,
  {...prices,'Omen of Sinistral Necromancy':7}).wait,/limit/);
const suffix = inspect({mods:['252','204','43'],targets:['51']});
assert.equal(suffix.side,'suffix');
assert.equal(suffix.setup[0],'Omen of Dextral Necromancy');
assert.match(suffix.action,/Dextral Exaltation/);

// Cross-check the conditional result by putting the actual temporary Life
// roll on a copy. There is still one slot available for the Exalt.
const withBlock = C.solve(chest,{...base,mods:[...base.mods,'78'],desecrated:['78']});
const after = withBlock.actions.find(a => a.name === r.action);
assert.equal(after.rows.find(row => row.add === '204').prob,r.after);
assert(after.rows.some(row => row.add === '330'));
assert(!after.rows.some(row => row.add === '90'));
const tagged = inspect({homogeneous:true});
assert.equal(tagged.blocker,'402');
assert.equal(tagged.before,1000/9000);
assert.equal(tagged.after,1000/7000);
assert.match(tagged.action,/Homogenising/);
const augmented = inspect({augments:[chest.augments[0].name]});
assert.equal(augmented.blocker,'90');
assert.deepEqual([augmented.total,augmented.remaining],[21000,14500]);
const caster = inspect({mods:['752','1062','1124','1161'],targets:['1486']},wand);
assert.equal(caster.blocker,'104');
assert.equal(caster.after,500/4650);
assert.deepEqual(caster.setup,['Preserved Jawbone']);

// Preserve the final Well request. Neither it nor its lower tiers are fodder.
const reserved = inspect({targets:['204','90'],well:'90'});
assert.notEqual(reserved.blocker,'90');
assert.equal(reserved.hitWeight,1000);
const both = inspect({targets:['204','90']});
assert.equal(both.hitWeight,2000);
assert.notEqual(both.blocker,'90');
assert.match(inspect({mods:['252','1210','43','51','59']}).wait,/two free/);
assert.match(inspect({desecrated:['252']}).wait,/already/);
assert.match(inspect({mods:['252','15538','43','51']}).wait,/already/);
assert.match(inspect({mods:['252','43'],rarity:'Magic'}).wait,/Rare/);
assert.match(inspect({targets:['252']}).wait,/No further/);

// Minimal pool: a blocker that adds the mana tag reopens a heavy family
// for Homogenising. Removing only the original blocker's rows overstates odds.
const mod = (id,weight,tags,other={}) => ({id,family:id,groups:[id],side:'prefix',
  level:1,tier:1,text:id,name:id,weight,tags,...other});
const anchor = mod('anchor',10,['attack'],{side:'suffix'});
const goal = mod('goal',10,['attack']);
const junk = mod('junk',5,['attack','mana']);
const mana = mod('mana',100,['mana']);
const pool = {name:'Gloves',weighted:true,bases:['Test'],mods:[anchor,goal,junk,mana]};
const request = {mods:['anchor'],targets:['goal'],homogeneous:true};
assert.match(inspect(request,pool).wait,/best direct/);
// A socket-only source or a one-way block that shuts out the goal cannot
// be offered as a sacrificial family, even if it has the most weight.
const socketPool = {...pool,mods:[anchor,goal],augments:[{name:'Test',mods:[junk]}]};
assert.match(inspect({...request,augments:['Test']},socketPool).wait,/best direct/);
assert.match(inspect(request,{...pool,mods:[anchor,goal,{...junk,blocks:['goal']}]}).wait,/best direct/);
const spec = {...base,...request,prices};
const plan = C.solve(pool,spec);
const fake = plan.actions[0];
const unsupported = ['Omen of Greater Exaltation','Omen of Sinistral Coronation'].map(omen =>
  ({...fake,items:[omen,'Perfect Exalted Orb']}));
assert.match(B.analyze(C,pool,spec,{...plan,actions:unsupported},prices).wait,/single Exalt/);
assert.match(inspect({mods:[],base:'Tenebrous Ring',targets:['102']},rings).wait,/two free/);
assert.deepEqual(rings.caps['Tenebrous Ring'],[1,5]);
console.log('Craft blocker checks passed');
