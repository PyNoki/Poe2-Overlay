// Currency artwork © Grinding Gear Games. Original vectors keep the guide
// usable offline and while the game art is still loading.
const CraftArt = (() => {
  'use strict';
  const images=typeof module!=='undefined'?require('./currencyIcons'):CraftCurrencyIcons;
  // Capture load before rendering any rows, including images in the browser
  // cache. Failed and blocked requests simply leave the illustration visible.
  if (typeof document!=='undefined') document.addEventListener('load',event=>{
    const img=event.target;
    if (img.matches?.('.currencyArt > img') && img.naturalWidth)
      img.parentElement.classList.add('hasImage');
  },true);
  const ink='#0b1017', deep='#36313a', brass='#ad6d32', gold='#f2be68', ivory='#fff0bb';
  const steel='#9fbace', snow='#e4fbff', slate='#4f667e', indigo='#263549';
  const colors={
    teal:['#bcffee','#4acebd','#105461','#0d2635'],
    blue:['#d9faff','#68b0f4','#284fa2','#0a2241'],
    frost:['#fafffa','#9dd9e9','#386585','#152543'],
    violet:['#ffedff','#c19aff','#743cba','#25153d'],
    rose:['#ffe8d6','#fb8270','#ac3041','#410e27'],
    jade:['#eaffcc','#8fdf94','#1a9067','#0b373c'],
    amber:['#fff5bb','#f6be58','#be5c20','#422022']
  };
  const path=(d,fill,stroke='none',w=1.5)=>
    `<path d="${d}" fill="${fill}" stroke="${stroke}" stroke-width="${w}"/>`;
  const line=(d,stroke,w=1.5)=>path(d,'none',stroke,w);
  const dot=(x,y,r,fill,stroke='none',w=1)=>
    `<circle cx="${x}" cy="${y}" r="${r}" fill="${fill}" stroke="${stroke}" stroke-width="${w}"/>`;
  const group=(transform,s)=>`<g transform="${transform}">${s}</g>`;
  const mirror=s=>s+group('translate(64 0) scale(-1 1)',s);
  const gem=(x,y,r,c)=>group(`translate(${x} ${y}) scale(${r/10})`,
    path('M0 -12L9 0 0 12 -9 0Z',c[2],ink,2)+path('M0 -11L8 0 -8 0Z',c[1])+
    path('M0 -11L0 3 -8 0Z',c[0])+path('M0 2L8 0 0 11Z',c[3]));
  const star=(x,y,r,fill)=>group(`translate(${x} ${y}) scale(${r/6})`,
    path('M0 -7L1.4 -1.4 6 0 1.4 1.4 0 7 -1.4 1.4 -6 0 -1.4 -1.4Z',fill));

  // Each instance owns its gradient ids even when a page shows many copies.
  // No pool name, currency name or pasted text goes into the SVG.
  let serial=0;
  function icon(c,draw) {
    const key='craftIcon'+(++serial);
    const metal='url(#'+key+'m)', glass='url(#'+key+'g)', silver='url(#'+key+'s)';
    const stops=palette=>palette.map((color,i)=>
      `<stop offset="${i/(palette.length-1)}" stop-color="${color}"/>`).join('');
    const body=draw({metal,glass,silver});
    const gradient=(id,inks)=>`<linearGradient id="${key+id}" x2="75%" y2="95%">${stops(inks)}</linearGradient>`;
    const defs=(body.includes(metal)?gradient('m',[brass,ivory,gold,'#824127','#e89c44','#6a3424']):'')+
      (body.includes(silver)?gradient('s',[slate,snow,steel,'#3b5370','#7e95a9',indigo]):'')+
      (body.includes(glass)?`<radialGradient id="${key}g" cx="33%" cy="23%" r="80%">${stops(c)}</radialGradient>`:'');
    return '<svg xmlns="http://www.w3.org/2000/svg" class="craftArt" width="56" height="56" viewBox="0 0 64 64" aria-hidden="true" focusable="false" stroke-linejoin="round" stroke-linecap="round">'+
      (defs?'<defs>'+defs+'</defs>':'')+body+'</svg>';
  }

  function grade(name) {
    if (/^(Perfect|Ancient|Sovereign|Undying|Eternal)/.test(name)) return 3;
    if (/^(Greater|Preserved|Sanguine|Incurable|Auric)/.test(name)) return 2;
    return name.startsWith('Lesser') ? 0 : 1;
  }
  function rank(n) {
    if (!n) return '';
    const r=2+n*4;
    let s=path(`M${32-r} 49H${32+r}l3 5 -5 6H${34-r}l-5 -6Z`,ink,n===3?gold:slate);
    for (let i=0;i<n;i++) s+=group(`translate(${32+(2*i-n+1)*4} 54.5)`,
      path('M0 -4L3 0 0 4 -3 0Z',n===3?gold:snow)+path('M0 -4V0H-3Z',ivory));
    return s;
  }

  // Glyphs are cut into the illuminated center of an orb or omen.
  function glyph(kind,fill,shade) {
    let d;
    switch (kind) {
      case 'Transmutation': d='M21 29Q24 18 37 21L34 17 44 23 34 27 36 24Q27 22 21 29ZM43 35Q40 46 27 43L30 47 20 41 30 37 28 40Q37 42 43 35ZM32 26L36 32 32 38 28 32Z';break;
      case 'Augmentation': d='M32 17L35 28 47 32 35 35 32 47 28 35 17 32 28 28Z';break;
      case 'Regal':case 'Coronation':d='M18 24L27 31 32 19 37 31 46 24 41 38H23ZM24 41H40V44H24Z';break;
      case 'Exalted':case 'Exaltation':d='M32 17L45 33 33 27 44 40 35 35 32 47 29 35 20 40 31 27 19 33Z';break;
      case 'Chaos':case 'Erasure':d='M23 18L33 26 42 20 38 31 46 41 33 37 21 46 26 34 18 24 29 29ZM32 29L29 33 33 35 36 32Z';break;
      case 'Annulment':return dot(32,32,10,'none',shade,6)+dot(32,32,10,'none',fill,3)+line('M22 43L42 21',shade,6)+line('M22 43L42 21',fill,3);
      case 'Necromancy':d='M22 33V24L27 20H37L42 24V33L37 36V42H34V37H30V42H27V36ZM25 27L27 32H30V29ZM39 27L34 29V32H37Z';break;
      case 'Crystallisation':d='M32 17L43 28 32 47 21 28ZM32 23L27 29 32 39 37 29Z';break;
      case 'Whittling':d='M24 44L30 33 19 32 36 18 33 28 45 29Z';break;
      case 'Echoes':return line('M23 22Q14 32 23 42 M41 22Q50 32 41 42 M28 26Q22 32 28 38 M36 26Q42 32 36 38',fill,3)+dot(32,32,2,fill);
      case 'Light':d='M32 16L35 26 44 20 38 29 48 32 38 35 44 44 35 38 32 48 29 38 20 44 26 35 16 32 26 29 20 20 29 26Z';break;
      default:return star(32,32,14,fill);
    }
    return path(d,fill,shade,1.4);
  }
  function orb(kind,n) {
    const c=colors[({Transmutation:'blue',Augmentation:'teal',Regal:'violet',Exalted:'amber',Chaos:'rose',Annulment:'frost'})[kind]||'jade'];
    return icon(c,({metal,glass,silver})=>{
      const rim=n===1?silver:metal;
      const spikes=n===3?mirror(path('M7 35L4 18 15 24 12 9 24 16 32 2V35Z',metal,ink,2))+
        path('M18 10L26 14 32 2 38 14 46 10 41 19H23Z',metal,ink):'';
      let s=spikes+dot(32,32,24,rim,ink,2)+dot(32,32,21,c[3],ink)+
        dot(32,32,19,glass,n===1?steel:gold,1.6);
      s+=line('M17 30Q21 17 33 17',c[0],2)+line('M48 35Q46 45 36 48',c[1],1.4);
      const stud=path('M8 26L14 32 8 38 4 32Z',rim,ink,1.2)+dot(9,32,1.8,c[0]);
      if (n>=2) s+=mirror(stud)+gem(32,10,5,c);
      s+=glyph(kind,ivory,c[3])+star(19,17,5,snow);
      return s+rank(n);
    });
  }

  function omen(name,kind) {
    const left=name.includes('Sinistral'), right=name.includes('Dextral');
    const c=left?colors.teal:right?colors.violet:kind==='Light'?colors.amber:colors.frost;
    return icon(c,({glass,metal})=>{
      const wing=path('M27 21L8 11 14 28 5 25 12 39 8 42 24 46Z',metal,ink,2)+
        path('M14 19L17 28 24 30ZM10 30L15 37 23 36Z',c[2]);
      const face=path('M32 3L51 27 44 44 32 60 20 44 13 27Z',metal,ink,2)+
        path('M32 9L48 28 42 42 32 53 22 42 16 28Z',c[3],ink)+
        path('M32 15L46 29 32 44 18 29Z',glass,c[1])+
        group('translate(6.4 3.4) scale(.8)',glyph(kind,ivory,c[3]))+
        gem(32,10,3,c)+gem(32,52,4,c);
      const arrow=path('M2 31L20 17 16 26H24V36H16L20 45Z',c[1],ink,2)+
        path('M4 31L18 20 13 28H22V31Z',c[0]);
      return mirror(wing)+face+(left?arrow:right?group('translate(64 0) scale(-1 1)',arrow):
        name.includes('Greater')?star(12,35,7,ivory)+star(52,35,7,ivory):star(48,18,5,c[0]));
    });
  }

  function essence(name,n) {
    const color=/Ice|Thawing|Mind/.test(name)?'frost':/Body|Flames|Battle/.test(name)?'rose':
      /Alacrity|Haste|Seeking/.test(name)?'jade':/Ruin|Sorcery|Command/.test(name)?'violet':
      /Electricity|Grounding/.test(name)?'blue':/Opulence|Abrasion/.test(name)?'amber':'teal';
    const c=colors[color];
    return icon(c,({glass,metal})=>{
      const crystal=path('M32 5L43 24 38 45 32 53 24 42 21 24Z',glass,ink,2)+
        path('M32 6L28 28 22 24Z',c[0])+path('M32 6L42 24 35 27Z',c[2])+
        path('M28 28L35 27 32 51Z',c[1])+path('M35 27L42 24 37 44 32 51Z',c[3])+
        line('M22 24L28 28 35 27 42 24',c[0]);
      return mirror(group('translate(4 23) rotate(-32 21 24) scale(.64)',crystal))+
        (n>1?mirror(group('translate(-3 6) rotate(-17 26 38) scale(.8)',crystal)):'')+
        crystal+mirror(path('M5 34L23 46 32 41V56L14 49Z',metal,ink))+
        gem(32,45,5,c)+star(27,18,6,snow)+rank(n);
    });
  }

  function bone(kind,n) {
    const c=[null,colors.teal,colors.violet,colors.rose][n]||colors.teal;
    return icon(c,({metal})=>{
      const shade='#98724e', bone='#e4d1a8';
      let shape;
      if (kind==='Rib') {
        shape=path('M11 46C4 29 18 10 38 9Q43 3 48 9Q57 8 54 17Q54 24 44 21C21 18 12 39 20 52Z',bone,ink,2)+
          path('M18 48Q12 18 42 15L51 18Q39 22 27 27Q16 37 20 51Z',shade)+line('M12 36Q16 13 42 11',ivory,3);
      } else if (kind==='Collarbone') {
        shape=path('M8 39Q4 31 13 30Q21 32 28 24Q36 15 47 14Q53 8 57 15Q62 22 55 26Q48 28 45 22Q39 22 35 32Q30 44 18 43Q13 52 8 47Q4 43 8 39Z',bone,ink,2)+
          line('M9 43Q14 37 23 39Q28 39 33 30Q38 20 46 20L53 24',shade,3)+line('M11 34Q24 37 31 24L45 16',ivory,2);
      } else {
        shape=path('M5 18L13 13 18 23 23 14 23 30 29 35 32 26 36 34 41 24 44 31 50 19 52 28 59 15Q59 47 36 48L17 43Z',bone,ink,2)+
          path('M12 22L22 36Q44 47 55 29Q49 46 34 46L19 41Z',shade)+
          line('M25 35L35 40 46 37',ivory,2);
      }
      return shape+path('M32 24L42 34 32 46 22 34Z',metal,ink)+gem(32,34,7,c)+star(47,10,5,c[0])+rank(n);
    });
  }
  function mark(kind,n) {
    const c=colors.rose;
    return icon(c,({silver,metal,glass})=>{
      const base=kind==='Hide'?'M8 10L26 15 32 9 38 15 56 10 50 30 57 49 38 45 32 55 26 45 7 49 14 30Z':
        'M8 38L14 19 45 8 56 23 52 43 20 53Z';
      return path(base,kind==='Iron'?silver:metal,ink,2)+
        path('M15 32L32 12 49 32 32 50Z',c[3],gold)+
        path('M32 17Q49 34 39 40Q31 46 24 39Q18 32 32 17Z',glass,ink)+star(29,29,5,ivory)+rank(n);
    });
  }
  function illustration(name) {
    const kind=name.replace(/ Orb$/,'').split(' ').pop(), n=grade(name);
    if (name.startsWith('Omen ')) return omen(name,kind);
    if (name.includes('Essence')) return essence(name,n);
    if (/Rib|Jawbone|Collarbone/.test(kind)) return bone(kind,n);
    if (/Hide|Gold|Iron|Bloodstone/.test(kind)) return mark(kind,n);
    return orb(kind,n);
  }

  function currency(name) {
    // Only fixed catalogue paths can be requested. A pasted item, freeform
    // text or a history entry such as "Item updated" never supplies a URL.
    if (!Object.hasOwn(images,name)) return '';
    const path=images[name];
    const base=name.replace(/^(Greater|Perfect) /,'');
    const shared=base!==name && images[base]===path;
    const tier=shared?' data-grade="'+(name.startsWith('Perfect ')?'III':'II')+'"':'';
    return `<span class="craftArt currencyArt" aria-hidden="true"${tier}>
      ${illustration(name)}
      <img alt="" loading="lazy" referrerpolicy="no-referrer" src="https://web.poecdn.com/gen/image/${path}">
    </span>`;
  }

  function item(name) {
    const c=colors[/Fire|STR/.test(name)?'rose':/Cold/.test(name)?'frost':/DEX/.test(name)?'teal':
      /INT|Lightning/.test(name)?'blue':/Chaos/.test(name)?'violet':'jade'];
    return icon(c,({silver,metal,glass})=>{
      const plate=d=>path(d,silver,ink,2), trim=d=>path(d,metal,ink,1.5);
      const hide=d=>path(d,'#804539',ink,2);
      const badge=(x,y,r)=>dot(x,y,r+1,metal,ink)+gem(x,y,r,c);
      if (/Armour|Mail/.test(name)) return (
        path('M9 21L19 8 45 8 55 21 47 26 45 46 48 53 32 59 16 53 19 46 17 26Z',c[2],ink,2)+
        mirror(plate('M32 17L21 10 14 24 20 39 32 46Z')+path('M31 34L17 26 21 38 31 44Z',indigo)+
          plate('M4 22L8 12 20 6 24 15 18 24 7 28Z')+line('M5 22L16 19 22 12',gold,3))+
        trim('M20 7L32 15 44 7 40 17 32 24 24 17Z')+
        line('M21 40L32 47 43 40 M18 50L32 55 46 50',gold,3)+badge(32,25,6));
      if (/Helmet/.test(name)) return (
        plate('M10 33Q8 8 32 7Q56 8 54 34L48 52 38 57 40 40H24L26 57 16 52Z')+
        path('M12 27L32 32 52 27 46 40 38 43 34 53H30L26 43 18 40Z',ink)+
        mirror(path('M14 32L28 36 23 39Z',c[1])+line('M12 24L29 30 M17 42L23 47',gold,2))+
        trim('M26 9L32 4 38 9 35 28 38 36 32 54 26 36 29 28Z')+gem(32,22,5,c)+star(19,14,4,snow));
      if (/Boot/.test(name)) {
        const boot=hide('M17 10H39L36 39 51 45 54 54 14 54 13 43 19 37Z')+
          plate('M14 10L41 9 38 31 33 39 20 35Z')+path('M21 16L33 15 29 34 24 31Z',c[2])+
          trim('M13 8L42 7 42 15 15 17Z')+plate('M25 42L34 36 41 42 49 43 54 49 30 50Z')+
          line('M15 51H52 M19 32L36 27',gold,3)+gem(28,22,4,c);
        return group('translate(-5 -2) scale(.88)',boot)+group('translate(11 9) scale(.91)',boot);
      }
      if (/Glove/.test(name)) return group('rotate(19 32 32)',
        plate('M18 45L7 29 10 23 18 27 16 12 22 9 26 23 26 6 33 5 35 22 38 8 44 10 43 25 49 15 54 19 49 35 42 46Z')+
        line('M20 30L43 28 M21 38L39 36',slate,3)+trim('M15 40L45 39 48 55 14 58Z')+
        path('M18 44L43 43 44 51 18 53Z',indigo)+gem(31,47,7,c)+gem(32,30,7,c));
      if (/Ring/.test(name)) return group('rotate(24 32 32)',
        dot(32,36,20,'none',ink,12)+dot(32,36,20,'none',metal,9)+
        line('M14 34Q14 54 36 54',ivory,2)+trim('M8 23L15 11 49 11 56 23 42 28H22Z')+
        gem(32,17,12,c)+star(23,10,7,snow));
      if (/Belt/.test(name)) return group('rotate(-17 32 32)',
        hide('M5 22H59V43H5Z')+line('M5 26H59 M5 39H59',brass)+
        mirror(dot(11,32,2,gold)+dot(17,32,2,gold))+
        trim('M18 19L32 14 46 19V44L32 50 18 44Z')+dot(32,32,11,indigo,ink)+gem(32,32,9,c));
      if (/Talisman/.test(name)) return (
        mirror(trim('M4 6L19 14 32 12V59L15 42 12 30Z')+
          path('M9 12L21 20 29 17 26 37 21 47 14 27Z',indigo)+
          path('M14 24L27 29 25 34 18 31Z',c[0])+
          plate('M12 32L21 43 16 52Z'))+
        trim('M32 6L41 14 35 34 42 41 32 53 22 41 29 34 23 14Z')+
        gem(32,18,6,c)+path('M25 41H39L32 48Z',ink));
      if (/Amulet/.test(name)) return (
        mirror(line('M7 7Q12 25 32 32',ink,6)+line('M7 7Q12 25 32 32',metal,4)+
          dot(12,18,3,ivory,brass)+dot(20,26,3,gold,brass))+
        trim('M32 18L49 32 43 47 32 59 21 47 15 32Z')+dot(32,37,12,c[3],ink)+gem(32,37,10,c)+star(25,29,5,snow));
      if (/Tower Shield/.test(name)) return (
        plate('M12 8L32 3 52 8 49 54 32 61 15 54Z')+
        path('M16 12L32 8 48 12 45 51 32 56 19 51Z',c[3],gold,2)+
        trim('M32 7L38 24 46 29 37 33 32 55 27 33 18 29 26 24Z')+badge(32,29,7));
      if (/Shield|Targe|Buckler|Foci/.test(name)) {
        const round=/Buckler|Foci/.test(name);
        return (round?dot(32,32,25,silver,ink,2):plate('M32 4L56 13 53 37 45 50 32 60 19 50 11 37 8 13Z'))+
          path('M32 10L51 17 47 37 32 53 17 37 13 17Z',c[3],gold,2)+
          path('M32 11V51L18 36 15 18Z',c[2])+mirror(line('M17 20L32 33 21 37',gold,2))+
          (name==='Foci'?dot(32,31,13,glass,ivory,2)+star(29,28,7,snow):badge(32,31,9));
      }
      if (/Quiver/.test(name)) {
        const shaft=line('M21 13L21 39',gold,3)+path('M16 7L21 12 26 7V16L21 22 16 16Z',c[1],ink);
        return group('rotate(24 32 32)',shaft+group('translate(11 -5)',shaft)+group('translate(22 0)',shaft)+
          hide('M15 22H49L43 57 22 57Z')+trim('M14 22H50V29H14Z')+line('M22 52H43',gold,3)+badge(32,38,7));
      }
      if (/Bow|bow/.test(name)) {
        const cross=/Cross/.test(name);
        const bow=line('M8 6Q27 10 35 29Q56 37 58 56',ink,8)+
          line('M8 6Q27 10 35 29Q56 37 58 56',metal,5)+line('M8 6L8 56 58 56',steel,1.5);
        const shaft=line('M8 56L52 12',ink,5)+line('M8 56L52 12',ivory,2.5)+
          plate('M57 7L53 22 48 16 42 11Z');
        return (cross?group('translate(11 -1) scale(.9)',bow)+hide('M5 48L14 59 48 18 42 13Z'):bow)+
          shaft+(cross?badge(34,30,6):line('M7 47V57H17',c[1],4));
      }
      if (/Trap/.test(name)) return (
        mirror(plate('M32 25L16 6 18 25 6 20 21 39 13 49 32 55Z')+
          line('M17 45L28 33 12 25 M17 49L29 40',indigo,3))+
        dot(32,36,12,metal,ink,2)+dot(32,36,9,c[3],gold)+gem(32,36,7,c)+star(33,30,4,snow));
      if (/Claw/.test(name)) return group('rotate(32 32 32)',
        mirror(plate('M17 42Q10 18 24 8L21 35 26 41Z'))+plate('M28 43L30 4 36 17 37 43Z')+
        trim('M10 35H54L44 51 32 58 20 51Z')+badge(32,45,8));
      if (/Cannon/.test(name)) return group('rotate(43 32 32)',
        hide('M24 34H40L38 52 48 61 42 67 28 55 20 58Z')+
        plate('M20 5H44L41 45 32 53 23 45Z')+path('M28 15L37 15 35 40 29 40Z',slate)+
        trim('M17 3H47V12H17Z')+trim('M20 30H44V39H20Z')+gem(32,34,6,c));
      if (/Flail/.test(name)) return (
        line('M10 55L32 13',ink,11)+line('M10 55L32 13','#8c5040',7)+
        line('M13 40L20 43 M17 33L24 36 M25 17L32 20',gold,3)+
        dot(32,13,6,metal,ink)+dot(40,10,5,'none',steel,3)+dot(49,12,5,'none',steel,3)+dot(51,20,5,'none',steel,3)+
        plate('M50 21L51 29 60 29 55 35 61 42 51 42 48 51 44 43 34 46 38 36 32 29 42 30Z')+
        badge(47,36,7));
      const grip=hide('M28 22H36V66H28Z')+line('M29 52L35 48 M29 58L35 54 M29 64L35 60',gold,2)+
        trim('M25 66L32 62 39 66 32 71Z');
      let head;
      if (/Axes/.test(name)) head=mirror(plate('M32 11Q13 14 10 6Q1 21 14 36Q17 25 32 23Z')+
        line('M10 11Q6 22 14 31',snow,2))+badge(32,17,7);
      else if (/Mace/.test(name)) head=plate('M21 6L32 0 43 6 49 20 39 30 32 35 25 30 15 20Z')+
        trim('M16 14L32 5 48 14 48 21 32 28 16 21Z')+badge(32,17,8);
      else if (/Quarterstaves/.test(name)) head=hide('M28 0H36V26H28Z')+
        trim('M24 -3H40V14H24Z')+line('M27 20H37 M27 25H37 M27 30H37',ivory,2)+gem(32,6,5,c);
      else if (/Wand/.test(name)) head=plate('M32 1L36 32H28Z')+
        trim('M19 19L32 27 45 19 37 34H27Z')+gem(32,29,6,c)+star(32,4,8,c[0])+star(20,9,4,gold);
      else if (/Staves|Sceptre/.test(name)) head=
        mirror(trim('M12 4L20 8 24 20 32 24V34L19 26Z'))+gem(32,13,10,c)+star(27,8,6,snow);
      else if (/Spear/.test(name)) head=plate('M32 -5L43 23 32 34 21 23Z')+
        path('M32 0L32 31 41 23Z',slate)+line('M25 30H39',gold,3);
      else {
        const dagger=/Dagger/.test(name);
        head=(dagger?plate('M32 8L44 32 38 43H26L20 32Z'):plate('M32 -5L40 9 38 41H26L24 9Z'))+
          path(dagger?'M32 12V41H37L42 32Z':'M32 -1V40H37L38 10Z',slate)+
          line(dagger?'M32 12V37':'M32 0V39',snow,1.4)+
          trim('M15 35L27 40H37L49 35 46 45 32 49 18 45Z')+badge(32,44,6)+star(26,17,5,snow);
      }
      const wide=name.startsWith('Two Hand');
      return group('rotate(43 32 32)',grip+(wide?group('translate(-8 0) scale(1.25 1)',head):head));
    });
  }
  return {currency,item};
})();
if (typeof module!=='undefined') module.exports=CraftArt;
