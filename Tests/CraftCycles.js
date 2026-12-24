'use strict';
const assert=require('node:assert/strict');
const data=require('../src/Resources/CraftData.json');
const C=require('../src/Crafting/engine'), R=require('../src/Crafting/recovery');
const cycle=require('../src/Crafting/cycles'), T=require('../src/Crafting/timeline');
const prices={'Preserved Collarbone':0.5,'Preserved Jawbone':1,'Preserved Rib':2,
  'Omen of Sinistral Necromancy':2,'Omen of Dextral Necromancy':3,
  'Perfect Essence of Enhancement':2,'Runic Alloy':0.5,'Sovereign Alloy':1,
  'Perfect Essence of Abrasion':2,'Protective Alloy':0.25,
  'Omen of Light':7,'Orb of Annulment':1,'Sanguine Iron':5,'Incurable Hide':8};
function context(spec,quotes=prices) {
  const pool=data.pools.find(p=>p.name===spec.pool);
  const index=new Map(C.allMods(pool).map(m=>[m.id,m]));
  return {C,spec,pool,index,prices:quotes,htmlMod:m=>m.text,esc:String,amount:n=>n+' ex'};
}
const inspect=(s,p)=>cycle.inspect(context(s,p));
function take(spec,id,roll) {
  const {pool}=context(spec);
  const c=inspect(spec);
  const row=c.step.rows.find(r=>r.add===id);
  assert(row,id+' unavailable');
  const next=R.after(C,pool,spec,{...row,roll});
  assert.equal(C.check(pool,next),null);
  assert.equal(next.mods.length,6);
  assert.deepEqual(next.mods.slice(0,5),spec.mods.filter(k=>k!==c.loose.id));
  assert.deepEqual(next.fractures,spec.fractures);
  return next;
}
const start={pool:'Amulets',base:'Gold Amulet',level:82,rarity:'Rare',cycle:true,spirit45:true,
  mods:['951','22','40','86','157','106'],targets:['951','22','40','1210'],fractures:['86','157'],
  protected:[],crafted:[],augments:[],desecrated:[],repair:true};
const amulet=context(start).pool;
const first=inspect(start);
assert.equal(first.side,'prefix');
assert.deepEqual(first.step.items,['Omen of Sinistral Necromancy','Preserved Collarbone']);
assert.deepEqual(first.options.map(o=>o.name),['Runic Alloy','Sovereign Alloy','Perfect Essence of Enhancement']);
assert.equal(first.fee,3);
assert.equal(first.budget,75);
assert.equal(first.light,8.5);
assert(!first.step.rows.some(r=>r.add==='16652'));
assert.equal(inspect({...start,cycleTries:4}).budget,12);
assert.equal(inspect({...start,cycleEssence:'Sovereign Alloy'}).budget,87.5);
assert(inspect({...start,limit:2.49}).paused);
assert(!inspect({...start,limit:2.5}).paused);
assert(inspect({...start,now:10,win:85}).paused);
assert(inspect({...start,now:10,win:111},{}).paused);
assert.match(inspect({...start,crafted:['951'],astrid:true}).reason,/crafted/);
assert.match(inspect({...start,desecrated:['40']}).reason,/desecration/);
assert.match(inspect({...start,protected:['106']}).reason,/protected/);
assert.match(inspect({...start,targets:['951','43','1210']}).reason,/other targets/);
assert.match(inspect({...start,mods:start.mods.slice(0,5)}).reason,/open/);
assert.equal(inspect({...start,fractures:['157']}),null);
assert.equal(inspect({...start,locked:true}),null);
const low=take(start,'1210',44);
assert(!C.solve(amulet,low).complete);
assert.equal(inspect(low).miss,true);
assert.equal(inspect(low).step.name,'Runic Alloy');
assert.match(C.check(amulet,{...low,rolls:{}}),/actual T2/);
assert.equal(C.solve(amulet,{...low,spirit45:false}).complete,true);
assert.match(inspect({...low,desecrated:[],fractures:['86','1210']}).reason,/blocks/);
const reset=take(low,'16652');
assert.deepEqual(reset.crafted,['16652']);
assert.deepEqual(reset.desecrated,[]);
assert.equal(reset.rolls['1210'],undefined);
assert(!reset.usedPerfect);
assert.equal(inspect(reset).miss,false);
for (const n of [43,44,45,46,47,50]) {
  const result=take(reset,n<47?'1210':'1211',n);
  const plan=C.solve(amulet,result);
  assert.equal(!!plan.complete,n>=45);
  assert.equal(!!inspect(result)?.step,n<45);
  const natural={...result,desecrated:[]};
  assert.equal(!!C.solve(amulet,natural).complete,n>=45);
  if (n>=45) assert.match(inspect({...natural,well:'1210'}).reason,/already present/);
}
const conflict=take(start,'15646');
assert(!inspect(conflict).options.some(r=>r.name==='Perfect Essence of Enhancement'));
const perfect=take({...low,cycleEssence:'Perfect Essence of Enhancement'},'15044');
assert.deepEqual(perfect.crafted,['15044']);
assert.deepEqual(take(perfect,'1211').desecrated,['1211']);
assert(!perfect.usedPerfect);

// The same six weapon rolls can support either direction, depending on
// which rolls actually fractured. No amulet or glove trial counts transfer.
const sword={...start,pool:'One Hand Swords',base:'Imperial Sword',spirit45:false,
  mods:['617','502','618','7','16','1047'],targets:['624'],fractures:['617','502']};
const prefix=inspect(sword);
assert.deepEqual(prefix.step.items,['Omen of Sinistral Necromancy','Preserved Jawbone']);
assert.equal(prefix.reset.name,'Perfect Essence of Abrasion');
assert.equal(prefix.budget,null);
assert.equal(prefix.fee,5);
assert.equal(inspect({...sword,cycleTries:10}).budget,50);
assert.equal(inspect({...sword,targets:['15045']}),null);
assert.match(inspect({...sword,targets:['624','1051']}).reason,/other targets/);
assert.match(inspect({...sword,fractures:['617','618']}).reason,/blocks/);
assert.equal(inspect(take(sword,'624')),null);
const suffix={...sword,targets:['617','502','618','1051'],fractures:['7','16']};
const other=inspect(suffix);
assert.deepEqual(other.step.items,['Omen of Dextral Necromancy','Preserved Jawbone']);
assert.equal(other.reset.name,'Protective Alloy');
assert.equal(other.budget,null);
assert.equal(inspect({...suffix,now:0,win:4}).paused,true);
const again=take(take(suffix,'1047'),'16661');
assert.equal(inspect(take(again,'1051')),null);
assert.match(T.targets({...context(suffix),cycle:other}),/Suffix cycle/);
const starter={...suffix,fractures:[]};
const prep=s=>cycle.preparation(context(s));
assert.match(prep(starter),/2 × Sanguine Iron · 10 ex/);
assert.match(prep(starter),/value="1047" selected/);
const early=prep({...starter,mods:['617','502','1047']});
assert.match(early,/Finish the three prefixes first/);
assert.doesNotMatch(early,/id="checkReforge"/);
assert.match(C.check(amulet,{...start,targets:['16652']}),/reset crafts only/);
assert.match(prep({...starter,cycleBlocker:'7'}),/value="7" selected/);
assert.match(prep({...starter,fractures:['7']}),/existing fracture/);
assert.match(prep({...starter,protected:['16']}),/protected/);
assert.equal(prep({...starter,targets:['7','1051']}),'');
const boots={...sword,pool:'Boots (INT)',base:'Sekhema Sandals',targets:['449'],fractures:['86','98'],
  mods:['86','98','43','51','59','448']};
assert.equal(inspect(boots).reset.name,'Sovereign Alloy');
assert.equal(inspect(boots).step.items[1],'Preserved Rib');
assert.match(prep({...boots,fractures:[]}),/Incurable Hide/);
assert.equal(inspect(take(boots,'449')),null);
console.log('Single-stat prefix and suffix cycles, actual Spirit values, reforge blockers, reset eligibility and costs passed.');
