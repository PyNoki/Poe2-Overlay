// Read only the app's latest explicit roll paste. A sandboxed sibling file
// is sufficient for opaque file:// origins, with no localhost service.
const CraftHandoff = (() => {
  'use strict';
  function start(session,receive) {
    if (!/^[0-9a-f]{32}$/.test(session || '') || location.protocol!=='file:' || window.top!==window) return;
    const storageKey='poe2.craft.lastHandoff';
    let frame=null,timer=0,last=0,stopped=false;
    // Save only the message identifier, never the pasted item. If storage
    // is disabled, baseline the first read to avoid replay on reload.
    try {
      const [previous,id]=(sessionStorage.getItem(storageKey)||'').split('.');
      if (previous===session && Number.isSafeInteger(+id)) last=+id;
      sessionStorage.setItem(storageKey,session+'.'+last);
    } catch { last=null; }

    function pause() {
      clearTimeout(timer);
      if (frame) frame.remove();
      frame=null;
    }
    function poll() {
      pause();
      if (stopped || document.hidden) return;
      frame=document.createElement('iframe');
      frame.hidden=true;
      frame.title='Local crafting roll';
      frame.setAttribute('sandbox','allow-scripts');
      frame.src='MasterCrafter.Roll.html?v='+Date.now()+'#'+session;
      document.body.appendChild(frame);
      timer=setTimeout(poll,10000);
    }
    function onMessage(event) {
      if (!frame || event.source!==frame.contentWindow || event.origin!=='null') return;
      const m=event.data;
      if (!m || m.session!==session) return;
      pause();
      if (m.closed) {stop();return;}
      // Check again immediately on focus. While the dashboard is visible
      // on another screen the player can still paste into the native tab.
      timer=setTimeout(poll,document.hasFocus()?6000:2000);
      if (!Number.isSafeInteger(m.id) || m.id<=0 || m.id<=last) return;
      const age=Date.now()-Date.parse(m.at);
      if (last!==null && age>=0 && age<=600000 && typeof m.text==='string' && m.text && m.text.length<=65536) {
        if (receive(m.text)===false) return;
      }
      last=m.id;
      try {sessionStorage.setItem(storageKey,session+'.'+last);} catch {}
    }
    function stop() {
      stopped=true;
      pause();
      window.removeEventListener('message',onMessage);
      window.removeEventListener('focus',poll);
      window.removeEventListener('pagehide',pause);
      window.removeEventListener('pageshow',poll);
      document.removeEventListener('visibilitychange',poll);
    }
    window.addEventListener('message',onMessage);
    window.addEventListener('focus',poll);
    window.addEventListener('pagehide',pause);
    window.addEventListener('pageshow',poll);
    document.addEventListener('visibilitychange',poll);
    poll();
    return stop;
  }
  return {start};
})();
