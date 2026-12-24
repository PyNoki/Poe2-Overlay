'use strict';
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const data=require('../src/Resources/CraftData.json');
const engine=require('../src/Crafting/engine');
const read=name=>fs.readFileSync('src/Crafting/'+name,'utf8');

// A controlled clock lets each quote expire independently while a dialog
// is open. Exercise the same controls and pricing code as the local planner.
let controls, tick, now, last, input, saved;
const el=id=>controls[id];
function register(markup) {
  for (const [,id,attrs] of markup.matchAll(/\bid="([\w-]+)"([^>]*)>/g)) {
    controls[id]={
      value:attrs.match(/\bvalue="([^"]*)"/)?.[1]??'',validity:{},checked:false,
      dataset:{price:attrs.match(/data-price="(\d+)"/)?.[1]},
      get valueAsNumber(){return Number(this.value);},
      open:false,showModal(){this.open=true;},close(){this.open=false;},
      focus(){},select(){},scrollIntoView(){},addEventListener(name,fn){this[name]=fn;},
      set innerHTML(s){this.html=s;register(s);},get innerHTML(){return this.html;}
    };
  }
}
function launch(rate,book=[],offline=false) {
  now=Date.parse('2026-12-23T12:00:00Z');
  saved=book;
  controls={};
  register(read('planner.html'));
  const quote=(price,seconds)=>({price,source:'test',at:new Date(now).toISOString(),
    until:new Date(now+seconds*1000).toISOString()});
  const quotes={'Perfect Exalted Orb':quote(12,600)};
  if (rate!=null) quotes['Divine Orb']=quote(rate,30);
  el('catalog').textContent=JSON.stringify(data);
  el('snapshot').textContent=JSON.stringify({league:'Test',quotes:offline?null:quotes,
    bases:{Shortsword:{82:{Day:'2026-12-23',From:'2026-12-22',Exalted:60,Listings:12}}}});
  vm.runInNewContext(read('dashboard.js'),{
    Crafter:{...engine,solve(pool,spec){
      input=structuredClone(spec);
      last=engine.solve(pool,spec);
      return last;
    }},
    CraftImport:require('../src/Crafting/import'),structuredClone,
    CraftSearch:{init(){},sync(){}},CraftTimeline:require('../src/Crafting/timeline'),
    GloveWorkshop:require('../src/Crafting/workshop'),AmuletWorkshop:require('../src/Crafting/amulet'),
    CraftCycle:require('../src/Crafting/cycles'),
    CraftProgress:require('../src/Crafting/progress'),CraftArt:require('../src/Crafting/art'),
    CraftStarters:require('../src/Crafting/starters'),CraftRecovery:require('../src/Crafting/recovery'),
    CraftBlockers:require('../src/Crafting/blockers'),DoubleExalt:require('../src/Crafting/double'),CraftGuide:require('../src/Crafting/guide'),
    Date:class extends Date {static now(){return now;}},
    document:{getElementById:el,querySelectorAll:()=>[],addEventListener(){}},
    localStorage:{getItem(k){return k.endsWith('.inProgress')?null:JSON.stringify(saved);},setItem(k,v){if (!k.endsWith('.inProgress')) saved=JSON.parse(v);}},
    setInterval(fn){tick=fn;},setTimeout(fn){fn();},clearTimeout(){}
  });
  el('examples').selectedIndex=1;
  el('examples').value='example';
  el('examples').onchange();
}
function units(name) {
  el('moneyUnit').value=name;
  el('moneyUnit').onchange();
}
function manual(rate) {
  el('marketButton').onclick();
  el('price0').value=String(rate);
  el('apply').onclick();
}
function listings() {
  el('comps').onclick();
  el('destination').value='win';
  el('discount').value='10';
  el('listings').value='1 div, 600 ex, 3 div';
  el('listings').oninput();
}
launch(300);
assert.equal(el('moneyUnit').value,'div');
assert.match(el('market').textContent,/1 div ≈ 300 ex/);
assert.match(el('result').html,/0\.04 div/);
assert.match(el('alternatives').html,/0\.04 div/);
for (const id of ['limit','now','win','miss']) assert.equal(el(id+'Unit').textContent,'div');
el('limit').value='0.1';
el('now').value='0.5';
el('win').value='100';
el('miss').value='0.1';
el('win').oninput();
assert.deepEqual([input.limit,input.now,input.win,input.miss],[30,150,30000,30]);
assert(last.profit && !last.stop);
assert.match(el('result').html,/Net vs selling.*? div/);
assert.match(el('result').html,/Break-even sale.*? div/);
assert.match(el('result').html,/Max spend.*?0\.04 div/);
el('pin').onclick();
el('save').onclick();
assert.match(el('body').html,/0\.04 div/);
assert.equal(saved[0].spec.now,150);
assert.equal(saved[0].mean,12);
const oldBook=saved;
el('modal').close();
const hit=last.actions[0].rows.findIndex(r=>r.status==='Finish');
el('rolls').onclick({target:{dataset:{roll:String(hit)}}});
assert.match(el('history').html,/0\.04 div spent/);
units('ex');
assert.match(el('history').html,/12 ex spent/);
el('undo').onclick();
assert.equal(+el('now').value,150);
units('div');
assert.equal(+el('now').value,0.5);
listings();
assert.match(el('stats').html,/1\.8 div/);
el('mid').onclick();
assert.equal(input.win,540);
assert.equal(+el('win').value,1.8);

// Expiry keeps the ex basis and disables unavailable conversions, including
// a mix of div and ex listings that was valid a moment earlier.
listings();
now+=31000;
tick();
assert(el('moneyUnit').disabled);
assert.equal(el('moneyUnit').value,'ex');
assert.equal(+el('limit').value,30);
assert.equal(+el('win').value,540);
assert.doesNotMatch(el('stats').html,/Use median/);
el('modal').close();
manual(0);
assert(el('modal').open && el('issue').html.includes('positive'));
el('price0').value='250';
el('apply').onclick();
assert.equal(el('moneyUnit').value,'div');
assert.equal(+el('now').value,0.6);
assert.match(el('market').textContent,/250 ex \(manual\)/);
listings();
assert.match(el('stats').html,/2\.16 div/);
el('modal').close();
el('marketButton').onclick();
el('restore').onclick();
assert.equal(el('moneyUnit').value,'ex');
assert.equal(+el('now').value,150);

// Existing saves remain ex-denominated, even when loaded at a new rate.
launch(299,oldBook);
el('compare').onclick();
el('body').click({target:{dataset:{load:'0'}}});
assert(Math.abs(+el('now').value-150/299)<1e-10);
el('refresh').onclick();
assert.equal(input.now,150);
assert.equal(input.limit,30);
el('clear').onclick();
el('base').value='Shortsword';
el('base').onchange();
assert.match(el('band').html,/0\.2007 div/);
el('median').onclick();
units('ex');
assert.equal(+el('now').value,60);

launch(null);
assert.equal(el('moneyUnit').value,'ex');
assert.match(el('result').html,/12 ex/);
manual(300);
assert.match(el('result').html,/0\.04 div/);
launch(null,[],true);
assert.match(el('result').html,/Unpriced/);
el('marketButton').onclick();
el('price0').value='300';
const perfect=el('body').html.match(/Perfect Exalted Orb<small id="quote(\d+)"/);
el('price'+perfect[1]).value='24';
el('apply').onclick();
assert.match(el('result').html,/0\.08 div/);
assert.equal(input.prices['Perfect Exalted Orb'],24);
launch(-1);
assert.equal(el('moneyUnit').value,'ex');
launch(100);
el('limit').value='0.29';
el('limit').oninput();
assert.equal(input.limit,29);
now+=31000;
el('limit').value='1.5';
el('limit').oninput();
assert.equal(input.limit,29);
assert.equal(el('limitUnit').textContent,'ex');
assert.match(el('rateInfo').textContent,/enter the amount again/);
console.log('Crafting unit, conversion, override and expiry tests passed.');
