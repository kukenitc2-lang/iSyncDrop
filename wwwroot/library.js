'use strict';
(()=>{
 const items=new Map(),selected=new Set(),progress=new Map();
 let peer=null,found=[],remembered=[],filter='all',visible=[],detail=null,scanning=false,frame;
 const active=m=>['queued','waiting','sending'].includes(m.state);
 const failed=m=>['error','interrupted','cancelled'].includes(m.state)||m.missing||!!(m.state==='sent'&&m.message);
 const already=m=>peer&&m.history.some(r=>r.fingerprint===peer.fingerprint);
 const canSelect=m=>!m.missing&&!active(m)&&!already(m)&&m.state!=='interrupted'&&!m.archived;
 const states={ready:'Chờ gửi',archived:'Trong Done',downloaded:'Đã tải qua API',sent:'Đã gửi',waiting:'Chờ xác nhận',sending:'Đang gửi',queued:'Trong hàng gửi',interrupted:'Cần kiểm tra',error:'Gửi lỗi',cancelled:'Đã hủy'};
 const size=b=>b>=1073741824?(b/1073741824).toFixed(2)+' GB':b<1048576?Math.ceil(b/1024)+' KB':(b/1048576).toFixed(1)+' MB';
 const date=s=>new Date(s).toLocaleString('vi-VN',{day:'2-digit',month:'2-digit',year:'numeric',hour:'2-digit',minute:'2-digit'});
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
  if(m<1)return 'vừa xong';
  if(m<60)return m+' phút trước';
  const h=Math.floor(m/60);
  return h<24?h+' giờ trước':Math.floor(h/24)+' ngày trước';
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
  if($('autoSend').checked&&!window.confirm('Tự gửi mọi video mới chuyển đổi trong phiên này, kể cả Hot Folder, tới '+peer.alias+'?'+(peer.protocol==='http'?' HTTP không mã hóa.':''))){
   $('autoSend').checked=false;return;
  }
  send('auto_send',{enabled:$('autoSend').checked});
 };
 function deviceMeta(seen){
  if(peer)return peer.ip+' · '+(seen?'Đã tìm thấy · Không cần bấm Start':'Đã ghi nhớ · Chưa thấy trên mạng');
  if(scanning)return 'Đang quét thiết bị LocalSend trên mạng LAN…';
  if(found.length)return 'Tìm thấy '+found.length+' thiết bị LocalSend · Bấm Tìm thiết bị để chọn.';
  return 'Mở LocalSend trên iPhone cùng Wi-Fi.';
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
    box.append(el('strong','',peer.alias),el('small',seen?'ok':'warn',peer.ip+':'+peer.port+' · '+peer.protocol.toUpperCase()+(seen?' · Đang online':' · Đã ghi nhớ')));
    $('paired').append(box,button('Bỏ chọn',()=>send('select_peer',{fingerprint:''})));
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
    const x=button('✕',()=>{if(window.confirm('Xóa '+p.alias+' khỏi danh sách ghi nhớ?'))send('forget_peer',{fingerprint:p.fingerprint})},'forget');
    x.title='Xóa khỏi ghi nhớ';x.setAttribute('aria-label','Xóa '+p.alias+' khỏi ghi nhớ');
    row.append(b,x);
    $('remembered').append(row);
  }
  $('scanNote').textContent=scanning?'Đang tìm thiết bị LocalSend trên mạng LAN…':
   found.length?'Chọn thiết bị nhận. Thiết bị đã ghi nhớ được ưu tiên kết nối lại.':'Không tìm thấy thiết bị. Kiểm tra Wi-Fi hoặc nhập IP iPhone rồi bấm Tìm.';
  $('discover').disabled=scanning;
  $('discover').textContent=scanning?'Đang tìm…':'Tìm';
  $('devices').classList.toggle('scanning',scanning);
 }
 function devices(m){
  if(peer?.fingerprint!==m.selected?.fingerprint){selected.clear();$('sendPin').value=''}
  peer=m.selected;found=m.peers||[];remembered=m.known||[];scanning=!!m.scanning;
  $('autoSend').checked=m.auto;$('autoSend').disabled=!peer;
  $('deviceName').textContent=peer?peer.alias:'Chưa chọn thiết bị';
  $('localTransport').textContent=peer?.protocol==='http'?'LOCALSEND · HTTP KHÔNG MÃ HÓA':peer?'LOCALSEND · HTTPS':'LOCALSEND';
  $('localTransport').classList.toggle('warn',peer?.protocol==='http');
  const seen=peer&&found.some(x=>x.fingerprint===peer.fingerprint);
  $('receiverCard').classList.toggle('connected',!!seen);
  $('deviceMeta').textContent=deviceMeta(seen);
  $('devices').querySelector('span').textContent=peer?'Thiết bị':'Tìm thiết bị';
  renderDevices();
  redraw();
 }
 function dispatch(list,repeat){
  if(!peer){openDevices();return}
  if(!list.length)return;
  const message=(repeat?'Gửi lại ':'Gửi ')+list.length+' video ('+size(list.reduce((a,m)=>a+m.bytes,0))+') tới '+peer.alias+' · '+peer.ip+'?'+(peer.protocol==='http'?' Kết nối HTTP không mã hóa.':'');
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
  if(m.missing)return 'Không tìm thấy file trên PC';
  if(m.message)return m.message;
  const last=m.history.at(-1);
  return last?last.device+' · '+date(last.time):date(m.modified);
 }
 function info(m){
  detail=m.id;
  const body=$('infoBody');
  body.replaceChildren(preview(m),el('h3','',m.name),el('p','',[m.resolution,size(m.bytes),date(m.modified)].filter(Boolean).join(' · ')),el('p','filepath',m.path));
  if(m.message)body.append(el('p','warn',m.message));
  body.append(el('h3','', 'Lịch sử gửi · '+m.history.length));
  if(!m.history.length)body.append(el('p','',m.archived?'Tệp đã có trong Done, chưa có lịch sử xác nhận.':'Chưa ghi nhận lượt gửi thành công.'));
  for(const r of [...m.history].reverse()){
   body.append(el('strong','historyName',r.device),el('small','',date(r.time)+(r.fingerprint?' · ID '+r.fingerprint.slice(0,12):'')));
  }
  if(!m.missing)body.append(button('Hiện trong Explorer',()=>send('media_folder',{id:m.id})));
  if(!$('mediaDialog').open)$('mediaDialog').showModal();
 }
 function card(m){
  const c=el('article','mediaCard');c.dataset.key=m.id;
  const cover=preview(m);
  const show=button('',()=>info(m),'showInfo');show.title='Xem lịch sử gửi';show.append(cover);
  const badge=el('span','chip '+(failed(m)?'bad':active(m)?'busy':m.history.length?'good':''),m.missing?'Thiếu file':states[m.state]);
  cover.append(badge);c.append(show);
  if(canSelect(m)){
   const pick=el('input','pickMedia');pick.type='checkbox';pick.checked=selected.has(m.id);pick.setAttribute('aria-label','Chọn '+m.name);
   pick.onchange=()=>{if(pick.checked)selected.add(m.id);else selected.delete(m.id);selection()};
   c.append(pick);
  }
  const d=el('div','description');
  const name=button(m.name,()=>info(m),'mediaName');name.title=m.name;
  const sub=el('small','meta',[m.resolution,size(m.bytes),m.history.length?m.history.length+' lần gửi':''].filter(Boolean).join(' · '));
  const note=el('small','note'+(failed(m)?' warn':''),transferLabel(m));note.title=note.textContent;
  d.append(name,sub,note);
  const actions=el('div','actions');
  actions.append(button('Chi tiết',()=>info(m)));
  if(active(m))actions.append(button('Hủy gửi',()=>send('cancel_transfer',{id:m.id})));
  else if(!m.missing){
   const repeat=!!already(m)||m.state==='interrupted'||m.archived;
   actions.append(button(repeat?'Gửi lại':'Gửi',()=>dispatch([m],repeat),'sendOne'));
  }
  d.append(actions);c.append(d);return c;
 }
 function selection(){
  const eligible=visible.filter(canSelect),chosen=eligible.filter(m=>selected.has(m.id));
  $('selectAll').checked=!!eligible.length&&eligible.length===chosen.length;
  $('selectAll').disabled=!eligible.length;
  $('selectAll').indeterminate=chosen.length>0&&chosen.length<eligible.length;
  $('sendSelected').disabled=!chosen.length;
  $('sendSelected').textContent=chosen.length?'Gửi '+chosen.length+' video':'Gửi đã chọn';
  $('summary').textContent=visible.length+' video · '+size(visible.reduce((a,m)=>a+m.bytes,0));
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
  $('noMedia').querySelector('h2').textContent=list.length?'Không có video phù hợp':'Thư viện chưa có video';
  $('noMedia').querySelector('p').hidden=!!list.length;
  $('openBox').hidden=!!list.length;
  selection();
 }
 function redraw(){if(!frame)frame=requestAnimationFrame(render)}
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
