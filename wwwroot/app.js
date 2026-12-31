'use strict';
const $=id=>document.getElementById(id);
const bridge=window.chrome?.webview;
const send=(type,data={})=>bridge?.postMessage({type,...data});
const icons=()=>window.lucide?.createIcons();
let config, timer, ratio='iOS';
const preset=()=>({ratio,fit:$('fit').value,gpu:$('gpu').checked,light:$('light').checked});
const update=()=>send('preset',{preset:preset()});
const options=[
 ['iOS',()=>t('preset.ios.title'),()=>t('preset.ios.desc'),16,26],
 ['9:16',()=>'9:16',()=>t('preset.916.desc'),15,27],
 ['16:9',()=>'16:9',()=>t('preset.169.desc'),27,15],
 ['4:5',()=>'4:5',()=>t('preset.45.desc'),20,25],
 ['1:1',()=>'1:1',()=>t('preset.11.desc'),22,22]
];
function buildRatios(){
 $('ratios').replaceChildren();
 for(const [id,title,desc,w,h] of options){
  const b=document.createElement('button');
  b.innerHTML='<span class="frame"><b style="width:'+w+'px;height:'+h+'px"></b></span><span><span class="ratioTitle"></span><small></small></span>';
  b.dataset.id=id;
  b.querySelector('.ratioTitle').textContent=title();
  b.querySelector('small').textContent=desc();
  b.onclick=()=>{select(id);update()};
  $('ratios').append(b);
 }
 select(ratio);
}
function select(id){
 ratio=id;
 for(const b of $('ratios').children)b.setAttribute('aria-pressed',b.dataset.id===ratio);
 $('fit').disabled=ratio==='iOS';
}
// Language switch: re-render the dynamic lists and labels built at runtime.
function onLanguage(){
 buildRatios();
 buildLanguageOptions();
 const sel=$('language');if(sel&&config&&config.language)sel.value=config.language;
 for(const b of document.querySelectorAll('#paths button'))b.textContent=t('btn.pick');
 if(current)network(current);
 stateText();
 if(typeof window.onLibraryLanguageChanged==='function')window.onLibraryLanguageChanged();
}
window.onLanguageChanged=onLanguage;
function buildLanguageOptions(){
 const sel=$('language');
 if(!sel||sel.options.length)return;
 for(const l of window.I18N_LANGUAGES||[]){const o=document.createElement('option');o.value=l.code;o.textContent=l.name;sel.append(o)}
}
let current,serverRunning=false;
function stateText(){
 $('start').textContent=serverRunning?t('btn.stop'):t('btn.start');
 $('status').textContent=serverRunning?t('status.running'):t('status.stopped');
 $('status').title=t('status.title');
 $('status').classList.toggle('on',serverRunning);
}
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
function renderPaths(){
 for(const [field,label] of Object.entries(paths)){
  const row=document.createElement('label');
  row.innerHTML=label+'<div class="line"><input required readonly id="'+field+'"><button type="button"></button></div>';
  row.querySelector('button').textContent=t('btn.pick');
  row.querySelector('button').onclick=()=>send('pick_folder',{field,path:$(field).value});
  $('paths').append(row);
 }
}
$('settings').onclick=()=>{
 if(!config)return;
 buildLanguageOptions();
 for(const [key,value] of Object.entries(config)){const el=$(key);if(el)el[typeof value==='boolean'?'checked':'value']=value}
 $('port').oninput();$('drawer').showModal();send('refresh');
};
$('close').onclick=()=>$('drawer').close();
$('form').onsubmit=e=>{
 e.preventDefault();
 const next={...config};
 for(const k of Object.keys(next)){const el=$(k);if(el)next[k]=typeof config[k]==='boolean'?el.checked:el.value}
 next.port=Number(next.port);
 send('save_config',{config:next});
};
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
 status.className='badge '+j.status;status.textContent=t('job.'+j.status);
 size.textContent=(j.bytes/1048576).toFixed(1)+' MB';
 const [type,title]=['waiting','running'].includes(j.status)?['cancel_job',t('job.cancel')]:
 ['cancelled','error'].includes(j.status)?['retry_job',t('job.retry')]:['open_folder',t('job.openFolder')];
 action.textContent=title;action.onclick=()=>send(type,{id:j.id});
 $('count').textContent=$('jobs').childElementCount;
 $('working').textContent=$('jobs').querySelectorAll('.running,.waiting').length||'';
 $('empty').hidden=true;
}
$('quick').onclick=()=>{if(current){$('connect').showModal();send('refresh')}};
$('dismiss').onclick=()=>$('connect').close();
$('lanLink').onclick=()=>send('copy_text',{text:current.lanUrl});
$('toggleQuick').onclick=()=>send('quick_connect',{enable:!current.quick,url:current.lanUrl});
function network(n){
 current=n;
 $('warning').hidden=n.tailscale&&!n.quick;
 $('warning').textContent=n.quick?t('net.quickOn',{adapter:n.adapter}):
  n.url?t('net.noTailscale'):t('net.noIp');
 $('url').disabled=!n.url;
 $('url').querySelector('span').textContent=n.url||t('url.noIp');
 $('quick').classList.toggle('ok',n.quick);
 $('quick').querySelector('span').textContent=n.quick?t('quick.qrOn'):t('quick.label');
 $('qr').hidden=!n.quick;
 if(n.qr)$('qr').src=n.qr;else $('qr').removeAttribute('src');
 $('instruction').textContent=n.quick?t('net.scanQr'):
  n.lanUrl?t('net.connectSame',{adapter:n.adapter}):t('net.noLan');
 $('lanLink').hidden=!n.lanUrl;
 $('lanLink').textContent=n.lanUrl||'';
 $('localName').textContent=n.lanUrl?t('net.localName',{host:n.hostname}):'';
 $('toggleQuick').textContent=n.quick?t('net.toggleOff'):t('net.toggleOn');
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
   if(!config||config.port!==m.config.port){$('fire').textContent=t('settings.checking');$('unlock').hidden=true}
   config=m.config;
   if(config.language&&window.setLanguage)setLanguage(config.language);
   network(m.network);
   $('ffmpegWarning').hidden=m.ffmpeg!==false;
   select(m.preset.ratio);$('fit').value=m.preset.fit;$('gpu').checked=m.preset.gpu;$('light').checked=m.preset.light;
   serverRunning=!!m.running;stateText();
   m.jobs.forEach(render);break;
  case 'network':network(m.network);break;
  case 'job_updated':render(m.job);break;
  case 'folder':$(m.field).value=m.path;break;
  case 'saved':$('drawer').close();break;
  case 'busy':for(const k of ['save','unlock','start','port','toggleQuick'])$(k).disabled=m.value;if(!m.value)$('port').oninput();break;
  case 'firewall':
   if(config?.port!==m.port)break;
   $('fire').className=m.open?'ok':'warn';
   $('fire').textContent=t(m.open?'fw.open':m.open===false?'fw.closed':'fw.unknown',{port:m.port});
   $('unlock').hidden=m.open!==false;break;
  case 'toast':toast(m.text);break;
 }
});
window.addEventListener('load',icons);
window.addEventListener('focus',()=>{if(config)send('refresh')});
buildRatios();
buildLanguageOptions();
renderPaths();
icons();
