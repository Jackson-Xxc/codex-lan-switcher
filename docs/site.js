'use strict';

const select = s => document.querySelector(s);
const all = s => Array.from(document.querySelectorAll(s));
const commands = JSON.parse(select('#commands').textContent);
const shots = {
  switcher:'切换器首页，展示地址导入、模式切换和排查入口',
  host:'主机控制台的演示状态，地址与数量均为示例',
  cpamc:'CPAMC 管理面板，新建主机的仪表盘，尚无账号和请求',
  usage:'用量统计，虚构请求和设备数据',
  repair:'模拟发生 Windows 1920 时的修复选择'
};
const display = select('#display');
const viewer = select('#viewer');
const reader = select('#reader');
const textarea = reader.querySelector('textarea');
const copyButton = select('#copy-btn');
let current = 'client';
let reset;

function switchView(id) {
  if (!Object.hasOwn(shots,id)) return;
  all('[data-view]').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.view===id)));
  display.src = 'media/' + id + '.png';
  display.dataset.id = id;
  display.alt = shots[id];
  display.parentElement.href = display.src;
  display.parentElement.setAttribute('aria-label','放大查看'+shots[id]);
}

function chooseRole(id) {
  current = id;
  const client = id==='client';
  all('[data-role]').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.role===id)));
  all('[data-panel]').forEach(el=>el.hidden=el.dataset.panel!==id);
  select('#prompt-name').textContent=client?'客户端配置指令':'主机部署指令';
  select('#preview').textContent=commands[id].split('\n')[0];
  select('#scope').textContent=client?
    '检查已有安装，校验客户端并打开切换器。可导入文件或手动填写，确认前不会切换账号。':
    '检查端口，校验主机包并启动本机服务。核对统计状态，保留现有实例。账号授权和网卡选择由你完成。';
  resetButton();
  switchView(client?'switcher':'host');
}

function resetButton() {
  clearTimeout(reset);
  copyButton.querySelector('span').textContent=current==='client'?'复制客户端指令':'复制主机指令';
  copyButton.querySelector('use').setAttribute('href','#copy');
  select('#result').textContent='粘贴到 Codex 对话';
  select('#full-result').textContent='';
}

function showReader() {
  textarea.value=commands[current];
  select('#reader-title').textContent=select('#prompt-name').textContent;
  select('#full-result').textContent='';
  if (!reader.open)reader.showModal();
  textarea.scrollTop=0;
}

async function copyCommand() {
  const requested=current;
  try {
    if (!navigator.clipboard?.writeText)throw new Error('manual copy');
    await navigator.clipboard.writeText(commands[requested]);
    if(requested!==current)return;
    copyButton.querySelector('span').textContent='已复制完整指令';
    copyButton.querySelector('use').setAttribute('href','#ok');
    select('#result').textContent='请到目标电脑粘贴';
    select('#full-result').textContent='已复制';
    clearTimeout(reset);
    reset=setTimeout(resetButton,3600);
  } catch {
    showReader();
    textarea.focus();
    textarea.select();
    select('#full-result').textContent='已选中全文，请手动复制';
  }
}

all('[data-view]').forEach(b=>b.addEventListener('click',()=>switchView(b.dataset.view)));
all('[data-role]').forEach(b=>b.addEventListener('click',()=>chooseRole(b.dataset.role)));
all('[data-zoom]').forEach(a=>a.addEventListener('click',e=>{
  if(e.metaKey || e.ctrlKey || e.shiftKey || typeof viewer.showModal!=='function')return;
  e.preventDefault();
  const img=viewer.querySelector('img');
  img.src=a.href;
  img.alt=a.querySelector('img')?.alt || a.textContent.trim();
  viewer.showModal();
}));
all('dialog').forEach(dialog=>{
  dialog.querySelector('.x').addEventListener('click',()=>dialog.close());
  dialog.addEventListener('click',e=>{if(e.target===dialog)dialog.close();});
});
select('#read').addEventListener('click',showReader);
copyButton.addEventListener('click',copyCommand);
select('#copy-full').addEventListener('click',copyCommand);
const options = new URLSearchParams(location.search);
chooseRole(options.get('role')==='host'?'host':'client');
if (options.has('view')) switchView(options.get('view'));
