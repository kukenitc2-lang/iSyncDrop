'use strict';
(()=>{
 const items=new Map(),selected=new Set(),progress=new Map();
 let peer=null,found=[],remembered=[],filter='all',visible=[],detail=null,scanning=false,frame;
 const active=m=>['queued','waiting','sending'].includes(m.state);
 const failed=m=>['error','interrupted','cancelled'].includes(m.state)||m.missing||!!(m.state==='sent'&&m.message);
 const already=m=>peer&&m.history.some(r=>r.fingerprint===peer.fingerprint);
 const canSelect=m=>!m.missing&&!active(m)&&!already(m)&&m.state!=='interrupted'&&!m.archived;
 const stateLabel=m=>m.missing?t('card.missing'):t('state.'+m.state);
 const size=b=>b>=1073741824?(b/1073741824).toFixed(2)+' GB':b<1048576?Math.ceil(b/1024)+' KB':(b/1048576).toFixed(1)+' MB';
 const date=s=>new Date(s).toLocaleString(dateLocale(),{day:'2-digit',month:'2-digit',year:'numeric',hour:'2-digit',minute:'2-digit'});
 const time=s=>Math.floor(s/60)+':'+String(Math.floor(s%60)).padStart(2,'0');
 function el(tag,cls,txt){
  const x=document.createElement(tag);x.className=cls;if(txt!=null)x.textContent=txt;return x;
 }
 function button(txt,action,cls=''){
  const b=el('button',cls,txt);b.onclick=action;return b;
 }
 function pane(library){
  $('libraryPane').hidden=!library;$('queuePane').hidden=library;
  $('showLibrary').setAttribute('aria-pressed',library);$('showQueue').setAttribute('aria-pressed',!library);
  if(library)send('library_refresh');
 }
 $('showQueue').onclick=()=>pane(false);
 $('showLibrary').onclick=()=>pane(true);
 $('addVideo').onclick=()=>{pane(false);$('pick').click()};
 $('openBox').onclick=()=>$('out').click();
 $('refreshMedia').onclick=()=>send('library_refresh');
 $('hideMedia').onclick=()=>$('mediaDialog').close();
 $('mediaDialog').onclose=()=>detail=null;
 $('hideDevices').onclick=$('doneDevices').onclick=()=>$('deviceDialog').close();
 function ago(s){
  if(!s)return '';
  const m=Math.floor((Date.now()-Date.parse(s))/60000);
  if(m<1)return t('time.now');
  if(m<60)return t('time.minutes',{n:m});
  const h=Math.floor(m/60);
  return h<24?t('time.hours',{n:h}):t('time.days',{n:Math.floor(h/24)});
 }
 function scan(){
  if(scanning)return;
  scanning=true;
  renderDevices();
  send('discover',{address:$('manualIp').value.trim()});
 }
 function openDevices(){
  $('deviceDialog').showModal();
  renderDevices();
  scan();
 }
 $('devices').onclick=openDevices;
 $('discover').onclick=scan;
 $('manualIp').onkeydown=e=>{if(e.key==='Enter')scan()};
 $('autoSend').onchange=()=>{
  if($('autoSend').checked&&!window.confirm(t('confirm.autoSend',{alias:peer.alias,insecure:peer.protocol==='http'?t('insecure.suffix'):''}))){
   $('autoSend').checked=false;return;
  }
  send('auto_send',{enabled:$('autoSend').checked});
 };
 function deviceMeta(seen){
  if(peer)return peer.ip+' · '+(seen?t('device.found'):t('device.rememberedOffline'));
  if(scanning)return t('device.scanning');
  if(found.length)return t('device.foundCount',{n:found.length});
  return t('device.emptyHint');
 }
 function peerButton(p,onPick){
  const b=button('',onPick,'peer');
  b.setAttribute('aria-pressed',peer?.fingerprint===p.fingerprint);
  b.append(el('strong','',p.alias),el('small','',p.ip+':'+p.port+' · '+(p.protocol||'https').toUpperCase()+' · '+p.fingerprint.slice(0,12)));
  return b;
 }
 function renderDevices(){
  $('paired').replaceChildren();
  if(peer){
    const seen=found.some(x=>x.fingerprint===peer.fingerprint);
    const box=el('div','pairedText');
    box.append(el('strong','',peer.alias),el('small',seen?'ok':'warn',peer.ip+':'+peer.port+' · '+peer.protocol.toUpperCase()+' · '+(seen?t('device.online'):t('device.rememberedTag'))));
    $('paired').append(box,button(t('device.deselect'),()=>send('select_peer',{fingerprint:''})));
  }
  $('foundTitle').hidden=!found.length;
  $('results').replaceChildren();
  for(const p of found)$('results').append(peerButton(p,()=>{send('select_peer',{fingerprint:p.fingerprint});$('deviceDialog').close()}));
  const saved=remembered.filter(k=>!found.some(p=>p.fingerprint===k.fingerprint));
  $('rememberedTitle').hidden=!saved.length;
  $('remembered').replaceChildren();
  for(const p of saved){
    const row=el('div','rememberedRow');
    const b=button('',()=>{send('select_peer',{fingerprint:p.fingerprint});$('deviceDialog').close()},'peer');
    b.setAttribute('aria-pressed',peer?.fingerprint===p.fingerprint);
    b.append(el('strong','',p.alias),el('small','',p.ip+':'+p.port+' · '+p.protocol.toUpperCase()+(p.seen?' · '+ago(p.seen):'')));
    const x=button('✕',()=>{if(window.confirm(t('device.confirmForget',{alias:p.alias})))send('forget_peer',{fingerprint:p.fingerprint})},'forget');
    x.title=t('device.forgetTitle');x.setAttribute('aria-label',t('device.forgetAria',{alias:p.alias}));
    row.append(b,x);
    $('remembered').append(row);
  }
  $('scanNote').textContent=scanning?t('device.scanningNote'):
   found.length?t('device.chooseNote'):t('device.notFoundNote');
  $('discover').disabled=scanning;
  $('discover').textContent=scanning?t('device.finding'):t('device.find');
  $('devices').classList.toggle('scanning',scanning);
 }
 function devices(m){
  if(peer?.fingerprint!==m.selected?.fingerprint){selected.clear();$('sendPin').value=''}
  peer=m.selected;found=m.peers||[];remembered=m.known||[];scanning=!!m.scanning;
  $('autoSend').checked=m.auto;$('autoSend').disabled=!peer;
  $('deviceName').textContent=peer?peer.alias:t('receiver.empty');
  $('localTransport').textContent=peer?.protocol==='http'?t('transport.http'):peer?t('transport.https'):'LOCALSEND';
  $('localTransport').classList.toggle('warn',peer?.protocol==='http');
  const seen=peer&&found.some(x=>x.fingerprint===peer.fingerprint);
  $('receiverCard').classList.toggle('connected',!!seen);
  $('deviceMeta').textContent=deviceMeta(seen);
  $('devices').querySelector('span').textContent=peer?t('receiver.device'):t('receiver.find');
  renderDevices();
  redraw();
 }
 function dispatch(list,repeat){
  if(!peer){openDevices();return}
  if(!list.length)return;
  const total=size(list.reduce((a,m)=>a+m.bytes,0));
  const insecure=peer.protocol==='http'?t('insecure.suffix'):'';
  const message=t(repeat?'confirm.resend':'confirm.send',{n:list.length,size:total,alias:peer.alias,ip:peer.ip,insecure});
  if(!window.confirm(message))return;
  send('transfer_files',{ids:list.map(x=>x.id),fingerprint:peer.fingerprint,pin:$('sendPin').value.trim(),repeat});
  selected.clear();redraw();
 }
 function preview(m){
  const frame=el('div','cover');
  if(m.thumb){
   const img=el('img','');img.loading='lazy';img.alt=m.name;
   img.src='https://previews.local/'+m.id+'.jpg';frame.append(img);
  }else frame.append(el('span','placeholder','MP4'));
  if(m.duration)frame.append(el('span','duration',time(m.duration)));
  return frame;
 }
 function transferLabel(m){
  const p=progress.get(m.id);
  if(m.state==='sending'&&p)return p.percent+'% · '+p.mbps+' MB/s · '+time(p.eta);
  if(m.missing)return t('media.missingFile');
  if(m.message)return m.message;
  const last=m.history.at(-1);
  return last?last.device+' · '+date(last.time):date(m.modified);
 }
 function info(m){
  detail=m.id;
  const body=$('infoBody');
  body.replaceChildren(preview(m),el('h3','',m.name),el('p','',[m.resolution,size(m.bytes),date(m.modified)].filter(Boolean).join(' · ')),el('p','filepath',m.path));
  if(m.message)body.append(el('p','warn',m.message));
  body.append(el('h3','', t('media.history',{n:m.history.length})));
  if(!m.history.length)body.append(el('p','',m.archived?t('media.noHistoryArchived'):t('media.noHistory')));
  for(const r of [...m.history].reverse()){
   body.append(el('strong','historyName',r.device),el('small','',date(r.time)+(r.fingerprint?' · ID '+r.fingerprint.slice(0,12):'')));
  }
  if(!m.missing)body.append(button(t('media.reveal'),()=>send('media_folder',{id:m.id})));
  if(!$('mediaDialog').open)$('mediaDialog').showModal();
 }
 function card(m){
  const c=el('article','mediaCard');c.dataset.key=m.id;
  const cover=preview(m);
  const show=button('',()=>info(m),'showInfo');show.title=t('media.historyTooltip');show.append(cover);
  const badge=el('span','chip '+(failed(m)?'bad':active(m)?'busy':m.history.length?'good':''),stateLabel(m));
  cover.append(badge);c.append(show);
  if(canSelect(m)){
   const pick=el('input','pickMedia');pick.type='checkbox';pick.checked=selected.has(m.id);pick.setAttribute('aria-label',t('card.selectAria',{name:m.name}));
   pick.onchange=()=>{if(pick.checked)selected.add(m.id);else selected.delete(m.id);selection()};
   c.append(pick);
  }
  const d=el('div','description');
  const name=button(m.name,()=>info(m),'mediaName');name.title=m.name;
  const sub=el('small','meta',[m.resolution,size(m.bytes),m.history.length?t('card.sentTimes',{n:m.history.length}):''].filter(Boolean).join(' · '));
  const note=el('small','note'+(failed(m)?' warn':''),transferLabel(m));note.title=note.textContent;
  d.append(name,sub,note);
  const actions=el('div','actions');
  actions.append(button(t('card.details'),()=>info(m)));
  if(active(m))actions.append(button(t('card.cancelSend'),()=>send('cancel_transfer',{id:m.id})));
  else if(!m.missing){
   const repeat=!!already(m)||m.state==='interrupted'||m.archived;
   actions.append(button(repeat?t('card.resend'):t('card.send'),()=>dispatch([m],repeat),'sendOne'));
  }
  d.append(actions);c.append(d);return c;
 }
 function selection(){
  const eligible=visible.filter(canSelect),chosen=eligible.filter(m=>selected.has(m.id));
  $('selectAll').checked=!!eligible.length&&eligible.length===chosen.length;
  $('selectAll').disabled=!eligible.length;
  $('selectAll').indeterminate=chosen.length>0&&chosen.length<eligible.length;
  $('sendSelected').disabled=!chosen.length;
  $('sendSelected').textContent=chosen.length?t('selection.sendCount',{n:chosen.length}):t('selection.selected');
  $('summary').textContent=t('selection.summary',{n:visible.length,size:size(visible.reduce((a,m)=>a+m.bytes,0))});
 }
 function render(){
  frame=null;
  const q=$('searchMedia').value.trim().toLocaleLowerCase();
  const list=Array.from(items.values());
  visible=list.filter(m=>{
   const match=filter==='all'||(filter==='sent'&&m.history.length)||(filter==='ready'&&!m.archived&&!m.history.length&&!failed(m))||(filter==='error'&&failed(m));
   return match&&(m.name+' '+m.history.map(r=>r.device).join(' ')).toLocaleLowerCase().includes(q);
  }).sort((a,b)=>Number(active(b))-Number(active(a))||Date.parse(b.history.at(-1)?.time||b.modified)-Date.parse(a.history.at(-1)?.time||a.modified));
  $('gallery').replaceChildren(...visible.map(card));
  $('total').textContent=list.length;
  $('noMedia').hidden=!!visible.length;
  $('noMedia').querySelector('h2').textContent=list.length?t('empty.noMatch'):t('empty.title');
  $('noMedia').querySelector('p').hidden=!!list.length;
  $('openBox').hidden=!!list.length;
  selection();
 }
 function redraw(){if(!frame)frame=requestAnimationFrame(render)}
 // Called by app.js after a language switch so dynamic text is rebuilt in the new language.
 window.onLibraryLanguageChanged=()=>{
  devices({selected:peer,peers:found,known:remembered,auto:$('autoSend').checked,scanning});
  if(detail&&items.has(detail))info(items.get(detail));
 };
 $('selectAll').onchange=()=>{selected.clear();if($('selectAll').checked)visible.filter(canSelect).forEach(m=>selected.add(m.id));redraw()};
 $('sendSelected').onclick=()=>dispatch(visible.filter(m=>selected.has(m.id)&&canSelect(m)),false);
 $('searchMedia').oninput=()=>{selected.clear();redraw()};
 for(const b of $('filters').children)b.onclick=()=>{
  filter=b.dataset.filter;selected.clear();
  for(const x of $('filters').children)x.setAttribute('aria-pressed',x===b);
  redraw();
 };
 bridge?.addEventListener('message',({data:m})=>{
  switch(m.type){
   case 'library':items.clear();for(const i of m.items)items.set(i.id,i);redraw();break;
   case 'media':
    items.set(m.item.id,m.item);
    if(active(m.item))selected.delete(m.item.id);
    if(detail===m.item.id)info(m.item);
    redraw();break;
   case 'devices':devices(m);break;
   case 'discovery_done':break;
   case 'transfer':{
    progress.set(m.id,m);
    const note=document.querySelector('[data-key="'+m.id+'"] .note');
    if(note&&items.has(m.id))note.textContent=transferLabel(items.get(m.id));
    break;
   }
  }
 });
 send('ready');
})();
