'use strict';
(()=>{
 const items=new Map(),selected=new Set(),progress=new Map(),incoming=new Map(),quickSending=new Map();
 let peer=null,found=[],remembered=[],filter='all',visible=[],detail=null,scanning=false,frame;
 let inboxItems=[],trustedPeers=[],inboxFilter='all',receiverInfo=null,inboxFrame,pendingIncoming=null,pendingTarget=null;
 const active=m=>['queued','waiting','sending'].includes(m.state);
 const failed=m=>['error','interrupted','cancelled'].includes(m.state)||m.missing||!!(m.state==='sent'&&m.message);
 const sameFp=(a,b)=>!!a&&!!b&&a.toLowerCase()===b.toLowerCase();
 const already=m=>peer&&m.history.some(r=>sameFp(r.fingerprint,peer.fingerprint));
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
 function pane(mode){
  $('libraryPane').hidden=mode!=='library';
  $('inboxPane').hidden=mode!=='inbox';
  $('queuePane').hidden=mode!=='queue';
  $('showLibrary').setAttribute('aria-pressed',mode==='library');
  $('showInbox').setAttribute('aria-pressed',mode==='inbox');
  $('showQueue').setAttribute('aria-pressed',mode==='queue');
  if(mode==='library')send('library_refresh');
  if(mode==='inbox')send('inbox_refresh');
 }
 $('showQueue').onclick=()=>pane('queue');
 $('showLibrary').onclick=()=>pane('library');
 $('showInbox').onclick=()=>pane('inbox');
 $('addVideo').onclick=()=>{pane('queue');$('pick').click()};
 $('openBox').onclick=()=>$('out').click();
 $('openInbox').onclick=$('openInboxEmpty').onclick=()=>send('open_inbox');
 $('refreshMedia').onclick=()=>send('library_refresh');
 $('refreshInbox').onclick=()=>send('inbox_refresh');
 $('hideMedia').onclick=()=>$('mediaDialog').close();
 $('mediaDialog').onclose=()=>detail=null;
 $('hideDevices').onclick=$('doneDevices').onclick=()=>$('deviceDialog').close();
 // Quick drag-and-drop anywhere on the Library tab (or Quick Drop bar) to send 1 or many files immediately.
 const quickZone=$('quickDrop'),libPane=$('libraryPane');
 let dragDepth=0;
 libPane.ondragenter=e=>{if(e.dataTransfer?.types?.includes('Files')){e.preventDefault();dragDepth++;quickZone.classList.add('drag')}};
 libPane.ondragover=e=>{if(e.dataTransfer?.types?.includes('Files')){e.preventDefault();quickZone.classList.add('drag')}};
 libPane.ondragleave=()=>{dragDepth=Math.max(0,dragDepth-1);if(!dragDepth)quickZone.classList.remove('drag')};
 libPane.ondrop=e=>{
  e.preventDefault();dragDepth=0;quickZone.classList.remove('drag');
  const files=Array.from(e.dataTransfer?.files||[]);
  if(files.length)window.chrome?.webview?.postMessageWithAdditionalObjects({type:'quick_drop_files',pin:$('sendPin').value.trim()},files);
 };
 $('quickPick').onclick=()=>send('quick_pick_files',{pin:$('sendPin').value.trim()});
 function renderQuickSends(){
  const host=$('quickSendList');
  host.hidden=!quickSending.size;
  host.replaceChildren();
  for(const x of quickSending.values()){
   const row=el('div','qsItem');
   const text=x.status==='waiting'
    ?t('quickDrop.waiting',{alias:x.alias,n:x.count})
    :t('quickDrop.sending',{alias:x.alias,index:x.index,n:x.count,name:x.name,percent:x.percent,mbps:x.mbps});
   const bar=document.createElement('progress');bar.max=100;bar.value=x.percent||0;
   row.append(el('span','',text),bar,button(t('job.cancel'),()=>send('quick_send_cancel',{id:x.id})));
   host.append(row);
  }
 }
 function showTargetPicker(m){
  pendingTarget=m;
  $('targetPickSummary').textContent=t('targetPick.summary',{n:m.count,size:size(m.totalBytes)});
  const extra=m.count>m.names.length?' '+t('incoming.more',{n:m.count-m.names.length}):'';
  $('targetPickFiles').textContent=m.names.join(', ')+extra;
  const list=$('targetPickList');
  list.replaceChildren();
  for(const p of m.peers||[]){
   const b=button('',()=>{
    const id=pendingTarget?.batchId;
    pendingTarget=null;
    if($('pickTargetDialog').open)$('pickTargetDialog').close();
    if(id)send('quick_send_confirm_target',{batchId:id,fingerprint:p.fingerprint});
   },'peer');
   b.append(el('strong','',p.alias),el('small','',p.ip+':'+p.port+' · '+(p.protocol||'https').toUpperCase()));
   list.append(b);
  }
  if(!$('pickTargetDialog').open)$('pickTargetDialog').showModal();
 }
 function cancelTargetPick(){
  if(pendingTarget){
   send('quick_send_cancel_target',{batchId:pendingTarget.batchId});
   pendingTarget=null;
  }
  if($('pickTargetDialog').open)$('pickTargetDialog').close();
 }
 $('closeTargetPick').onclick=$('cancelTargetPick').onclick=cancelTargetPick;
 $('pickTargetDialog').oncancel=e=>{e.preventDefault();cancelTargetPick()};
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
  b.setAttribute('aria-pressed',sameFp(peer?.fingerprint,p.fingerprint));
  b.append(el('strong','',p.alias),el('small','',p.ip+':'+p.port+' · '+(p.protocol||'https').toUpperCase()+' · '+p.fingerprint.slice(0,12)));
  return b;
 }
 function forgetDevice(p){
  if(p&&window.confirm(t('device.confirmForget',{alias:p.alias})))send('forget_peer',{fingerprint:p.fingerprint});
 }
 $('forgetCurrent').onclick=()=>forgetDevice(peer);
 function renderDevices(){
  $('paired').replaceChildren();
  if(peer){
    const seen=found.some(x=>sameFp(x.fingerprint,peer.fingerprint));
    const box=el('div','pairedText');
    box.append(el('strong','',peer.alias),el('small',seen?'ok':'warn',peer.ip+':'+peer.port+' · '+peer.protocol.toUpperCase()+' · '+(seen?t('device.online'):t('device.rememberedTag'))));
    const acts=el('div','pairedActions');
    const del=button('✕',()=>forgetDevice(peer),'forgetBtn');
    del.title=t('device.forgetTitle');del.setAttribute('aria-label',t('device.forgetAria',{alias:peer.alias}));
    acts.append(button(t('device.deselect'),()=>send('select_peer',{fingerprint:''})),del);
    $('paired').append(box,acts);
  }
  $('foundTitle').hidden=!found.length;
  $('results').replaceChildren();
  for(const p of found){
    const row=el('div','rememberedRow');
    row.append(peerButton(p,()=>{send('select_peer',{fingerprint:p.fingerprint});$('deviceDialog').close()}));
    if(remembered.some(k=>sameFp(k.fingerprint,p.fingerprint))||sameFp(peer?.fingerprint,p.fingerprint)){
      const x=button('✕',()=>forgetDevice(p),'forget');
      x.title=t('device.forgetTitle');x.setAttribute('aria-label',t('device.forgetAria',{alias:p.alias}));
      row.append(x);
    }
    $('results').append(row);
  }
  const saved=remembered.filter(k=>!found.some(p=>sameFp(p.fingerprint,k.fingerprint)));
  $('rememberedTitle').hidden=!saved.length;
  $('remembered').replaceChildren();
  for(const p of saved){
    const row=el('div','rememberedRow');
    const b=button('',()=>{send('select_peer',{fingerprint:p.fingerprint});$('deviceDialog').close()},'peer');
    b.setAttribute('aria-pressed',sameFp(peer?.fingerprint,p.fingerprint));
    b.append(el('strong','',p.alias),el('small','',p.ip+':'+p.port+' · '+p.protocol.toUpperCase()+(p.seen?' · '+ago(p.seen):'')));
    const x=button('✕',()=>forgetDevice(p),'forget');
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
  if(!sameFp(peer?.fingerprint,m.selected?.fingerprint)){selected.clear();$('sendPin').value=''}
  peer=m.selected;found=m.peers||[];remembered=m.known||[];scanning=!!m.scanning;
  $('autoSend').checked=m.auto;$('autoSend').disabled=!peer;
  $('forgetCurrent').hidden=!peer;
  if(peer)$('forgetCurrent').setAttribute('aria-label',t('device.forgetAria',{alias:peer.alias}));
  $('deviceName').textContent=peer?peer.alias:t('receiver.empty');
  $('localTransport').textContent=peer?.protocol==='http'?t('transport.http'):peer?t('transport.https'):'LOCALSEND';
  $('localTransport').classList.toggle('warn',peer?.protocol==='http');
  const seen=peer&&found.some(x=>sameFp(x.fingerprint,peer.fingerprint));
  $('receiverCard').classList.toggle('connected',!!seen);
  $('deviceMeta').textContent=deviceMeta(seen);
  $('devices').querySelector('span').textContent=peer?t('receiver.device'):t('receiver.find');
  renderDevices();
  renderTrusted();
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
 function renderReceiverStatus(){
  if(!receiverInfo)return;
  const mode=receiverInfo.mode||'ask';
  const off=mode==='off';
  const ok=!off&&!!receiverInfo.running;
  const pinTag=receiverInfo.pinSet?' · PIN':'';
  $('inboxReceiver').classList.toggle('connected',ok);
  $('inboxServerTag').textContent=(off?'LOCALSEND':'LOCALSEND · HTTPS')+pinTag;
  $('inboxServerTag').classList.toggle('warn',!ok&&!off);
  $('inboxServerTitle').textContent=off?t('inbox.statusOff'):
   ok?t('inbox.statusReady',{port:receiverInfo.port||53317}):t('inbox.statusBusy',{port:receiverInfo.port||53317});
  $('inboxServerHint').textContent=off?t('inbox.statusHintOff'):
   receiverInfo.ip?t('inbox.statusHint',{alias:receiverInfo.alias||'iSyncDrop HYDB',ip:receiverInfo.ip}):t('inbox.statusHintNoIp');
 }
 function renderTrusted(){
  const list=$('trustedList');
  list.replaceChildren();
  for(const p of trustedPeers){
   const chip=el('div','trustedChip');
   chip.append(el('span','',p.alias),el('small','',p.ip));
   const x=button('✕',()=>{if(window.confirm(t('inbox.confirmUntrust',{alias:p.alias})))send('untrust_peer',{fingerprint:p.fingerprint})});
   x.title=t('inbox.untrustTitle');x.setAttribute('aria-label',t('inbox.untrustTitle'));
   chip.append(x);
   list.append(chip);
  }
  $('trustedEmpty').hidden=!!trustedPeers.length;
  const candidate=peer&&!trustedPeers.some(x=>x.fingerprint.toLowerCase()===peer.fingerprint.toLowerCase())?peer:null;
  const btn=$('trustCurrentPeer');
  btn.hidden=!candidate;
  if(candidate){
   btn.textContent=t('inbox.trustQuick',{alias:candidate.alias});
   btn.onclick=()=>send('trust_peer',{fingerprint:candidate.fingerprint});
  }
 }
 function syncSecurityInputs(cfg){
  if(!cfg)return;
  if(cfg.receiveMode)$('receiveMode').value=cfg.receiveMode;
  if(typeof cfg.receivePin==='string')$('receivePin').value=cfg.receivePin;
 }
 $('saveReceiveSecurity').onclick=()=>send('save_receive_security',{
  receiveMode:$('receiveMode').value,
  receivePin:$('receivePin').value.trim()
 });
 function showIncoming(req){
  pendingIncoming=req;
  $('incomingSender').textContent=t('incoming.summary',{sender:req.senderAlias,ip:req.remoteIp,n:req.fileCount,size:size(req.totalBytes)});
  const list=$('incomingFiles');
  list.replaceChildren();
  for(const f of req.files||[]){
   const row=el('div','inFile');
   row.append(el('span','',f.name),el('small','',size(f.size)));
   list.append(row);
  }
  if(req.fileCount>(req.files||[]).length)
   list.append(el('small','',t('incoming.more',{n:req.fileCount-req.files.length})));
  if(!$('incomingDialog').open)$('incomingDialog').showModal();
 }
 function decideIncoming(decision){
  if(!pendingIncoming)return;
  const id=pendingIncoming.id;
  pendingIncoming=null;
  if($('incomingDialog').open)$('incomingDialog').close();
  send('incoming_decision',{id,decision});
 }
 $('acceptOnceIncoming').onclick=()=>decideIncoming('once');
 $('acceptTrustIncoming').onclick=()=>decideIncoming('trust');
 $('rejectIncoming').onclick=()=>decideIncoming('reject');
 $('incomingDialog').oncancel=e=>{e.preventDefault();decideIncoming('reject')};
 function renderIncoming(){
  const host=$('incomingList');
  host.hidden=!incoming.size;
  host.replaceChildren();
  for(const x of incoming.values()){
   const row=el('div','incomingItem');
   const label=el('span','',t('inbox.receiving',{name:x.name,sender:x.sender||'iPhone',percent:x.percent,mbps:x.mbps}));
   const bar=document.createElement('progress');bar.max=100;bar.value=x.percent;
   row.append(label,bar);
   host.append(row);
  }
 }
 function inboxSource(m){
  if(m.via==='LocalSend')return t('inbox.fromLocalSend',{sender:m.sender||'iPhone'});
  if(m.via==='API')return t('inbox.fromApi');
  return date(m.modified);
 }
 function inboxExt(name){
  const i=name.lastIndexOf('.');
  return i>0&&i<name.length-1?name.slice(i+1).toUpperCase().slice(0,5):'FILE';
 }
 function inboxCard(m){
  const c=el('article','mediaCard');
  const frameBox=el('div','cover');
  if(m.previewImage){
   const img=el('img','');img.loading='lazy';img.alt=m.name;
   img.src='https://inbox.local/'+encodeURIComponent(m.name)+'?t='+Date.parse(m.modified);
   frameBox.append(img);
  }else if(m.thumb){
   const img=el('img','');img.loading='lazy';img.alt=m.name;
   img.src='https://previews.local/'+m.id+'.jpg';
   frameBox.append(img);
  }else{
   frameBox.append(el('span','placeholder',inboxExt(m.name)));
  }
  const chipText=m.via==='LocalSend'?'LocalSend':m.via==='API'?'API':inboxExt(m.name);
  frameBox.append(el('span','chip '+(m.via?'good':''),chipText));
  const openCover=button('',()=>send('inbox_open',{name:m.name}),'showInfo');
  openCover.title=m.name;openCover.append(frameBox);
  c.append(openCover);
  const d=el('div','description');
  const nameBtn=button(m.name,()=>send('inbox_open',{name:m.name}),'mediaName');nameBtn.title=m.name;
  const sub=el('small','meta',size(m.bytes)+' · '+date(m.modified));
  const note=el('small','note',inboxSource(m));note.title=note.textContent;
  d.append(nameBtn,sub,note);
  const actions=el('div','actions');
  actions.append(button(t('inbox.openFile'),()=>send('inbox_open',{name:m.name}),'openOne'));
  actions.append(button(t('inbox.reveal'),()=>send('inbox_reveal',{name:m.name})));
  if(m.canConvert)actions.append(button(t('inbox.convert'),()=>{send('inbox_convert',{name:m.name});pane('queue')},'sendOne'));
  const del=button('✕',()=>{if(window.confirm(t('inbox.confirmDelete',{name:m.name})))send('inbox_delete',{name:m.name})},'delBtn');
  del.title=t('inbox.deleteTitle');del.setAttribute('aria-label',t('inbox.deleteTitle'));
  actions.append(del);
  d.append(actions);c.append(d);return c;
 }
 function renderInbox(){
  inboxFrame=null;
  renderReceiverStatus();
  renderTrusted();
  renderIncoming();
  const q=$('searchInbox').value.trim().toLocaleLowerCase();
  const shown=inboxItems.filter(m=>{
   const match=inboxFilter==='all'||(inboxFilter==='image'&&m.kind==='image')||(inboxFilter==='video'&&m.kind==='video')||(inboxFilter==='other'&&m.kind!=='image'&&m.kind!=='video');
   return match&&(m.name+' '+(m.sender||'')+' '+(m.via||'')).toLocaleLowerCase().includes(q);
  });
  $('inboxGallery').replaceChildren(...shown.map(inboxCard));
  $('inboxTotal').textContent=inboxItems.length;
  $('inboxSummary').textContent=t('inbox.summary',{n:shown.length,size:size(shown.reduce((a,m)=>a+m.bytes,0))});
  $('noInbox').hidden=!!shown.length;
  $('noInbox').querySelector('h2').textContent=inboxItems.length?t('inbox.emptyNoMatch'):t('inbox.emptyTitle');
  $('noInbox').querySelector('p').hidden=!!inboxItems.length;
  $('openInboxEmpty').hidden=!!inboxItems.length;
 }
 function redrawInbox(){if(!inboxFrame)inboxFrame=requestAnimationFrame(renderInbox)}
 // Called by app.js after a language switch so dynamic text is rebuilt in the new language.
 window.onLibraryLanguageChanged=()=>{
  devices({selected:peer,peers:found,known:remembered,auto:$('autoSend').checked,scanning});
  if(detail&&items.has(detail))info(items.get(detail));
  redrawInbox();
 };
 $('searchInbox').oninput=redrawInbox;
 for(const b of $('inboxFilters').children)b.onclick=()=>{
  inboxFilter=b.dataset.filter;
  for(const x of $('inboxFilters').children)x.setAttribute('aria-pressed',x===b);
  redrawInbox();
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
   case 'init_state':
    if(m.config)syncSecurityInputs(m.config);
    if(m.receiver){receiverInfo=m.receiver;renderReceiverStatus()}
    break;
   case 'network':
    if(m.receiver){receiverInfo=m.receiver;renderReceiverStatus()}
    break;
   case 'inbox':
    inboxItems=m.items||[];
    trustedPeers=m.trusted||[];
    if(m.receiver)receiverInfo=m.receiver;
    redrawInbox();
    break;
   case 'incoming_request':
    showIncoming(m.request);
    break;
   case 'incoming_closed':
    if(pendingIncoming&&pendingIncoming.id===m.id){
     pendingIncoming=null;
     if($('incomingDialog').open)$('incomingDialog').close();
    }
    break;
   case 'pick_send_target':
    showTargetPicker(m);
    break;
   case 'open_devices':
    openDevices();
    break;
   case 'quick_send_progress':
    if(m.done)quickSending.delete(m.id);else quickSending.set(m.id,m);
    renderQuickSends();
    break;
   case 'receive_progress':
    if(m.done)incoming.delete(m.id);else incoming.set(m.id,m);
    renderIncoming();
    break;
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
