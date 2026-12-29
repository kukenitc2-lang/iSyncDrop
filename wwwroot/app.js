'use strict';
const $=id=>document.getElementById(id);
const bridge=window.chrome?.webview;
const send=(type,data={})=>bridge?.postMessage({type,...data});
const icons=()=>window.lucide?.createIcons();
let config, timer, ratio='iOS';
const preset=()=>({ratio,fit:$('fit').value,gpu:$('gpu').checked,light:$('light').checked});
const update=()=>send('preset',{preset:preset()});
const options=[
 ['iOS','Chuẩn iOS','Giữ tỉ lệ gốc',16,26],
 ['9:16','9:16','TikTok / Reels',15,27],
 ['16:9','16:9','YouTube',27,15],
 ['4:5','4:5','Instagram / FB',20,25],
 ['1:1','1:1','Vuông',22,22]
];
for(const [id,title,desc,w,h] of options){
 const b=document.createElement('button');
 b.innerHTML='<span class="frame"><b style="width:'+w+'px;height:'+h+'px"></b></span><span>'+title+'<small>'+desc+'</small></span>';
 b.dataset.id=id;
 b.onclick=()=>{select(id);update()};
 $('ratios').append(b);
}
function select(id){
 ratio=id;
 for(const b of $('ratios').children)b.setAttribute('aria-pressed',b.dataset.id===ratio);
 $('fit').disabled=ratio==='iOS';
}
select(ratio);
for(const k of ['fit','gpu','light'])$(k).onchange=update;
$('pick').onclick=()=>send('pick_files',{preset:preset()});
$('out').onclick=()=>send('open_folder');
$('start').onclick=()=>send('toggle_server');
$('unlock').onclick=()=>send('open_firewall');
$('port').oninput=()=>{$('unlock').disabled=Number($('port').value)!==config.port};
$('url').onclick=()=>send('copy_text',{text:$('url').querySelector('span').textContent});
$('key').onclick=()=>send('copy_text',{text:$('secretKey').value});
const zone=$('drop');
window.ondragover=e=>e.preventDefault();
window.ondrop=e=>e.preventDefault();
zone.ondragover=e=>{e.preventDefault();zone.classList.add('drag')};
zone.ondragleave=e=>{if(!zone.contains(e.relatedTarget))zone.classList.remove('drag')};
zone.ondrop=e=>{
 e.preventDefault();zone.classList.remove('drag');
 const files=Array.from(e.dataTransfer.files);
 if(files.length)window.chrome.webview.postMessageWithAdditionalObjects({type:'drop_files',preset:preset()},files);
};
const paths={outbox:'Outbox',done:'Done',inbox:'Inbox',hotFolder:'Hot Folder'};
for(const [field,label] of Object.entries(paths)){
 const row=document.createElement('label');
 row.innerHTML=label+'<div class="line"><input required readonly id="'+field+'"><button type="button">Chọn</button></div>';
 row.querySelector('button').onclick=()=>send('pick_folder',{field,path:$(field).value});
 $('paths').append(row);
}
$('settings').onclick=()=>{
 if(!config)return;
 for(const [key,value] of Object.entries(config))$(key)[typeof value==='boolean'?'checked':'value']=value;
 $('port').oninput();$('drawer').showModal();send('refresh');
};
$('close').onclick=()=>$('drawer').close();
$('form').onsubmit=e=>{
 e.preventDefault();
 const next={...config};
 for(const k of Object.keys(next))next[k]=typeof config[k]==='boolean'?$(k).checked:$(k).value;
 next.port=Number(next.port);
 send('save_config',{config:next});
};
const labels={waiting:'Đang chờ',running:'Đang xử lý',ready:'Sẵn sàng tải',sent:'Đã gửi LocalSend',downloaded:'Đã tải về iPhone',error:'Lỗi',cancelled:'Đã hủy'};
function render(j){
 let row=$(j.id);
 if(!row){
  row=document.createElement('div');row.className='job';row.id=j.id;
  row.innerHTML='<div class="file"><strong></strong><small></small><small class="error"></small></div><span></span><progress max="100"></progress><span></span><span></span><span></span><button></button>';
  $('jobs').prepend(row);
 }
 const [file,target,bar,percent,status,size,action]=row.children;
 file.firstChild.textContent=j.name;file.title=j.source;
 file.children[1].textContent=j.info;file.lastChild.textContent=j.error||'';
 target.textContent=j.preset.ratio;
 bar.value=j.progress;percent.textContent=j.progress+'%';
 status.className='badge '+j.status;status.textContent=labels[j.status];
 size.textContent=(j.bytes/1048576).toFixed(1)+' MB';
 const [type,title]=['waiting','running'].includes(j.status)?['cancel_job','Hủy']:
 ['cancelled','error'].includes(j.status)?['retry_job','Chạy lại']:['open_folder','Mở thư mục'];
 action.textContent=title;action.onclick=()=>send(type,{id:j.id});
 $('count').textContent=$('jobs').childElementCount;
 $('working').textContent=$('jobs').querySelectorAll('.running,.waiting').length||'';
 $('empty').hidden=true;
}
let current;
$('quick').onclick=()=>{if(current){$('connect').showModal();send('refresh')}};
$('dismiss').onclick=()=>$('connect').close();
$('lanLink').onclick=()=>send('copy_text',{text:current.lanUrl});
$('toggleQuick').onclick=()=>send('quick_connect',{enable:!current.quick,url:current.lanUrl});
function network(n){
 current=n;
 $('warning').hidden=n.tailscale&&!n.quick;
 $('warning').textContent=n.quick?'Đang mở kết nối LAN không cần khóa · '+n.adapter:
  n.url?'Chưa thấy Tailscale. Đang dùng địa chỉ mạng cục bộ.':'Chưa có IP khả dụng. Hãy kết nối Wi-Fi hoặc Ethernet.';
 $('url').disabled=!n.url;
 $('url').querySelector('span').textContent=n.url||'Chưa có IP';
 $('quick').classList.toggle('ok',n.quick);
 $('quick').querySelector('span').textContent=n.quick?'QR · Không khóa':'Kết nối nhanh';
 $('qr').hidden=!n.quick;
 if(n.qr)$('qr').src=n.qr;else $('qr').removeAttribute('src');
 $('instruction').textContent=n.quick?'Dùng Camera iPhone quét mã trên cùng mạng Wi-Fi':
  n.lanUrl?'Kết nối iPhone với cùng mạng · '+n.adapter:'Chưa có địa chỉ LAN. Hãy kiểm tra Wi-Fi hoặc Ethernet.';
 $('lanLink').hidden=!n.lanUrl;
 $('lanLink').textContent=n.lanUrl||'';
 $('localName').textContent=n.lanUrl?'Nếu mạng hỗ trợ .local, có thể dùng '+n.hostname:'';
 $('toggleQuick').textContent=n.quick?'Tắt kết nối nhanh':'Bật kết nối không cần khóa';
 $('toggleQuick').disabled=!n.lanUrl;
}
function toast(text){
 $('toast').textContent=text;
 $('toast').showPopover();
 clearTimeout(timer);timer=setTimeout(()=>$('toast').hidePopover(),4300);
}
bridge?.addEventListener('message',({data:m})=>{
 switch(m.type){
  case 'init_state':
   if(!config||config.port!==m.config.port){$('fire').textContent='Đang kiểm tra…';$('unlock').hidden=true}
   config=m.config;network(m.network);
   $('ffmpegWarning').hidden=m.ffmpeg!==false;
   select(m.preset.ratio);$('fit').value=m.preset.fit;$('gpu').checked=m.preset.gpu;$('light').checked=m.preset.light;
   $('start').textContent=m.running?'Stop':'Start';
   $('status').textContent=m.running?'API đang chạy':'API đã dừng';
   $('status').title='Máy chủ cho QR và Phím tắt. LocalSend hoạt động độc lập.';
   $('status').classList.toggle('on',m.running);
   m.jobs.forEach(render);break;
  case 'network':network(m.network);break;
  case 'job_updated':render(m.job);break;
  case 'folder':$(m.field).value=m.path;break;
  case 'saved':$('drawer').close();break;
  case 'busy':for(const k of ['save','unlock','start','port','toggleQuick'])$(k).disabled=m.value;if(!m.value)$('port').oninput();break;
  case 'firewall':
   if(config?.port!==m.port)break;
   $('fire').className=m.open?'ok':'warn';
   $('fire').textContent='Firewall: '+(m.open?'Đã mở':m.open===false?'Chưa mở cổng':'Không xác định')+' · '+m.port;
   $('unlock').hidden=m.open!==false;break;
  case 'toast':toast(m.text);break;
 }
});
window.addEventListener('load',icons);
window.addEventListener('focus',()=>{if(config)send('refresh')});
icons();
