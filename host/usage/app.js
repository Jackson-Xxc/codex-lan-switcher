'use strict';
const $ = id => document.getElementById(id);
const numbers = new Intl.NumberFormat('zh-CN');
const fmt = value => numbers.format(value ?? 0);
const date = value => new Intl.DateTimeFormat('sv-SE', {timeZone:'Asia/Shanghai',year:'numeric',month:'2-digit',day:'2-digit'}).format(value);
const stamp = value => new Intl.DateTimeFormat('zh-CN', {timeZone:'Asia/Shanghai',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',hour12:false}).format(new Date(value));
let sequence = 0;
let displayedRange = null;
let activeDays = 1;
let renderedPeriod = '';
let motionTimer;
let chartSignature = '';
const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
function updateMetric(id, value) {
  const metric = $(id);
  if (metric.textContent === value) return;
  metric.textContent = value;
  if (!reducedMotion.matches) {
    metric.getAnimations().forEach(animation => animation.cancel());
    metric.animate([{opacity:0.4, transform:'translateY(5px)'}, {opacity:1, transform:'translateY(0)'}],
                   {duration:320, easing:'cubic-bezier(.2,.75,.2,1)'});
  }
}
function selectPreset(days) {
  activeDays = days;
  const buttons = [...document.querySelectorAll('[data-days]')];
  buttons.forEach(button => {
    const selected = Number(button.dataset.days) === days;
    button.classList.toggle('active', selected);
    button.setAttribute('aria-pressed', String(selected));
  });
  const selectedIndex = buttons.findIndex(button => Number(button.dataset.days) === days);
  const marker = document.querySelector('.selection');
  marker.style.opacity = selectedIndex >= 0 ? '1' : '0';
  if (selectedIndex >= 0) marker.style.transform = 'translateX(' + selectedIndex * 100 + '%)';
}
function el(tag, text, cls) { const item = document.createElement(tag); if(text !== undefined) item.textContent = text; if(cls) item.className = cls; return item; }
function preset(days) { selectPreset(days); const today = new Date(); $('end').value = date(today); $('start').value = date(new Date(today.getTime()-(days-1)*86400000)); }
function range() { return new URLSearchParams({start:$('start').value,end:$('end').value}); }
function row(values) { const tr = el('tr'); values.forEach(value => { const td = el('td'); if(value instanceof Node) td.append(value); else td.textContent = value; tr.append(td); }); return tr; }
function emptyRow(columns, message) { const tr = el('tr'); const td = el('td',message,'empty'); td.colSpan = columns; tr.append(td); return tr; }
function renderChart(data) {
  const oneDay = data.start === data.end;
  const source = new Map((oneDay?data.hourly:data.daily).map(r=>[oneDay?r.hour:r.day,r.requests]));
  const entries = [];
  if(oneDay) { for(let i=0;i<24;i++) entries.push([String(i).padStart(2,'0'),source.get(i)||0]); }
  else { for(let t=new Date(data.start+'T00:00:00+08:00').getTime(), end=new Date(data.end+'T00:00:00+08:00').getTime();t<=end;t+=86400000) { const day=date(new Date(t)); entries.push([day,source.get(day)||0]); } }
  // Long custom ranges are grouped into weeks/months to keep the plot readable.
  const step = Math.max(1, Math.ceil(entries.length/40));
  $('trend-sub').textContent = oneDay ? '每小时' : step > 1 ? '每 ' + step + ' 天' : '每天';
  const grouped=[]; for(let i=0;i<entries.length;i+=step) grouped.push([entries[i][0],entries.slice(i,i+step).reduce((s,e)=>s+e[1],0)]);
  const signature = JSON.stringify([data.start, data.end, grouped]);
  if (signature === chartSignature) return;
  chartSignature = signature;
  const focusedBar = [...$('chart').children].indexOf(document.activeElement);
  const tabIndex = focusedBar >= 0 && focusedBar < grouped.length ? focusedBar : 0;
  const maximum = Math.max(1,...grouped.map(e=>e[1]));
  const oldHeights = [...$('chart').querySelectorAll('.bar')].map(bar => parseFloat(bar.style.height));
  $('chart').replaceChildren();
  grouped.forEach(([label,value], index) => {
    const col = el('div', undefined, 'column');
    const caption = (oneDay ? label + ':00' : label) + (step > 1 ? ' 起' : '') + ' · ' + fmt(value) + ' 次';
    col.dataset.caption = caption;
    col.setAttribute('role', 'img');
    col.setAttribute('aria-label', caption);
    col.tabIndex = index === tabIndex ? 0 : -1;
    const bar = el('div', undefined, 'bar');
    if (value === maximum) bar.classList.add('peak');
    const height = value ? Math.max(2, value / maximum * 92) : 0;
    bar.style.height = height + '%';
    if (oldHeights.length === grouped.length && height && oldHeights[index] !== height && !reducedMotion.matches) {
      bar.animate([{transform:'scaleY(' + oldHeights[index] / height + ')'}, {transform:'scaleY(1)'}],
                  {duration:380, easing:'cubic-bezier(.2,.75,.2,1)'});
    }
    bar.style.setProperty('--delay', Math.min(index * 9, 150) + 'ms');
    const showTick = grouped.length <= 7 || index % Math.ceil(grouped.length / 5) === 0;
    const tick = el('span', showTick ? (oneDay ? label : label.slice(5)) : '', 'tick');
    if (grouped.length <= 7 && value) bar.append(el('span', fmt(value), 'bar-value'));
    col.append(bar, tick);
    $('chart').append(col);
  });
  if (focusedBar >= 0) $('chart').children[tabIndex].focus({preventScroll:true});
  const peak = grouped.reduce((best, point) => point[1] > best[1] ? point : best, grouped[0]);
  $('chart-note').textContent = peak?.[1] ? '峰值 ' + fmt(peak[1]) + ' 次 · ' +
    (oneDay ? peak[0] + ':00–' + peak[0] + ':59' : peak[0] + (step > 1 ? ' 起' : '')) : '所选时段暂无调用';
}
let usageView = 'cycle';
let lastWeek;
let weeklySignature;
function quotaPercent(value) {
  if (value == null) return '—';
  return value > 0 && value < 0.01 ? '<0.01%' : fmt(Math.round(value * 100) / 100) + '%';
}
function usageTable(part, combined = false) {
  const block = $('usage-period').content.firstElementChild.cloneNode(true);
  const summary = block.querySelector('.usage-summary');
  const total = part.clients.reduce((sum, c) => sum + c.total_tokens, 0);
  summary.querySelector('strong').textContent = combined ? (usageView === 'today' ? '今天合计' : '近 7 天合计') :
    stamp(part.since * 1000) + ' – ' + stamp(part.until * 1000);
  const account = combined ? '' : ' · 时段内已用 ' + quotaPercent(part.used_percent);
  summary.querySelector('span').textContent = fmt(total) + ' Token' + account;
  if (combined) block.querySelectorAll('th')[1].textContent = '占所列 Token';
  const body = block.querySelector('tbody');
  for (const client of part.clients) {
    const name = (client.ip || '来源未知');
    const percent = combined ? (total ? 100 * client.total_tokens / total : null) : client.estimated_percent;
    const records = fmt(client.known) + ' / ' + fmt(client.requests) + ' 次';
    const tr = row([name, quotaPercent(percent), client.known ? fmt(client.total_tokens) : '—', records]);
    body.append(tr);
  }
  if (part.unassigned_percent > 0) {
    const unknown = row(['无法归属', quotaPercent(part.unassigned_percent), '—', '—']);
    unknown.className = 'unknown';
    body.append(unknown);
  }
  if (!body.children.length) body.append(emptyRow(4, '此时段暂无记录'));
  return block;
}
function renderWeeklyIp(week) {
  lastWeek = week;
  const signature = JSON.stringify([usageView,week]);
  if (signature === weeklySignature) return;
  weeklySignature = signature;
  const container = $('weekly-breakdown');
  if (!week?.at) {
    $('weekly-period').textContent = week?.message || '正在核对账号用量';
    $('weekly-note').textContent = '';
    container.replaceChildren();
    return;
  }
  $('weekly-period').textContent = '本周期已用 ' + quotaPercent(week.used_percent) +
    ' · 剩余 ' + quotaPercent(100 - week.used_percent) + ' · ' + stamp(week.reset_at * 1000) + ' 重置';
  const periods = usageView === 'cycle' ? [week] : [...(week[usageView] || [])].reverse();
  const blocks = [];
  if (periods.length > 1) {
    const totals = new Map();
    for (const part of periods) {
      for (const c of part.clients) {
        const key = c.source + '/' + c.ip;
        const sum = totals.get(key) || {...c, requests:0, known:0, total_tokens:0};
        sum.requests += c.requests;
        sum.known += c.known;
        sum.total_tokens += c.total_tokens;
        totals.set(key, sum);
      }
    }
    const clients = [...totals.values()].sort((a,b) => b.total_tokens - a.total_tokens);
    blocks.push(usageTable({clients}, true));
  }
  for (const part of periods) blocks.push(usageTable(part));
  container.replaceChildren(...blocks);
  $('weekly-note').textContent = '截至 ' + stamp(week.at) + '（北京时间）。按账号额度增量和同期 Token 估算。用量记录为有 Token 的调用数 / 总调用数。缺少匹配依据的增量单列，— 表示暂无估算。';
}
document.querySelectorAll('[data-usage]').forEach(button => button.addEventListener('click', () => {
  usageView = button.dataset.usage;
  document.querySelectorAll('[data-usage]').forEach(b => b.setAttribute('aria-pressed', String(b === button)));
  renderWeeklyIp(lastWeek);
  if (!reducedMotion.matches) $('weekly-breakdown').animate(
    [{opacity:.35,transform:'translateY(4px)'},{opacity:1,transform:'translateY(0)'}],
    {duration:260,easing:'ease-out'});
}));
function renderQuota(data) {
  $('quotas').replaceChildren();
  if(!data.quota || !data.quota.accounts.length) $('quotas').append(el('p','尚无账号额度数据','empty'));
  for(const account of data.quota?.accounts||[]) {
    for(const w of account.windows) {
      if(w.used_percent == null) continue;
      const used=Math.min(100,Math.max(0,w.used_percent));
      const duration=w.limit_window_seconds;
      const label=duration===604800?'周额度':duration===18000?'5 小时额度':duration>=2419200?'月度额度':Math.round(duration/3600)+' 小时额度';
      const box=el('div',undefined,'quota-account'); const title=el('div',undefined,'quota-label'); title.append(el('span',account.name+' · '+label),el('b',(account.plan||'Codex').toUpperCase()));
      const amount=el('div',fmt(Math.round((100-used)*10)/10)+'%','quota-number'); amount.append(el('small','剩余'));
      const meter=el('div',undefined,'meter'); const fill=el('div',undefined,used>=80?'low':''); fill.style.width=(100-used)+'%'; meter.append(fill);
      const detail=el('div',undefined,'quota-detail'); detail.append(el('span','已用 '+fmt(used)+'%'),el('span',w.reset_at?stamp(w.reset_at*1000)+' 重置':'重置时间未知')); box.append(title,amount,meter,detail); $('quotas').append(box);
    }
  }
  const stale = data.quota && Date.now()-new Date(data.quota.at).getTime()>660000;
  $('quota-note').textContent=(data.quota?'更新于 '+stamp(data.quota.at)+' · ':'')+(data.meta.quota_error|| (stale?'数据可能已过期':'每 5 分钟更新'));
}
function render(data) {
  const s=data.summary; const hasTokens=s.known>0;
  const period = data.start === data.end ? data.start : data.start + ' 至 ' + data.end;
  $('period').textContent = period + ' · 北京时间';
  $('date-label').textContent = activeDays == null ? period : '自定义日期';
  updateMetric('requests', fmt(s.requests));
  $('success').textContent = '中转 ' + fmt(s.requests) + ' 次（失败 ' + fmt(s.failed) + '）';
  updateMetric('tokens',hasTokens?fmt(s.total_tokens):'—');
  $('coverage').textContent='Token 覆盖 '+fmt(s.known)+' / '+fmt(s.requests)+' 条';
  updateMetric('io',hasTokens?fmt(s.input_tokens)+' / '+fmt(s.output_tokens):'— / —');
  updateMetric('cached',hasTokens?fmt(s.cached_tokens):'—');
  $('reasoning').textContent='推理 Token：'+(hasTokens?fmt(s.reasoning_tokens):'—');
  const missing=s.requests-s.known;
  $('notice').textContent=missing>0?'有 '+fmt(missing)+' 次调用缺少 Token 明细。各项用量与占比按已采集 Token 计算。':'';
  if(!s.requests) $('notice').textContent='所选时段暂无调用记录。采集器会在请求完成后自动保存用量。';
  const clients = data.clients;
  $('ip-count').textContent = fmt(clients.filter(client => client.ip).length) + ' 个 IP';
  $('direct-note').textContent = '仅统计本实例的中转调用。来源 IP 取自访问日志，无法确认时单列。';
  const clientRows = clients.map((client, index) => {
    const amount = el('div', client.known ? fmt(client.total_tokens) : '—');
    if (client.known && s.total_tokens > 0) {
      const ratio = client.total_tokens / s.total_tokens;
      const track = el('span', undefined, 'track');
      const fill = el('i');
      fill.style.setProperty('--share', ratio);
      track.append(fill);
      const share = el('div', undefined, 'ip-share');
      const percent = ratio > 0 && ratio < 0.001 ? '<0.1' : fmt(Math.round(ratio * 1000) / 10);
      share.append(track, percent + '%');
      amount.append(share);
    }
    const address = el('span', client.ip || '来源未知');
    const tr = row([address, amount,
      client.known ? fmt(client.input_tokens) : '—',
      client.known ? fmt(client.output_tokens) : '—',
      fmt(client.requests), fmt(client.known) + ' / ' + fmt(client.requests)]);
    ['输入','输出','调用','采集覆盖'].forEach((label, i) => {
      tr.cells[i + 2].dataset.label = label;
    });
    tr.style.setProperty('--row-delay', Math.min(index * 24, 144) + 'ms');
    return tr;
  });
  $('clients').replaceChildren(...(clientRows.length ? clientRows : [emptyRow(6, '所选时段没有调用记录')]));
  $('models').replaceChildren(...data.models.map(m=>row([m.model,fmt(m.requests),m.known?fmt(m.input_tokens):'—',m.known?fmt(m.output_tokens):'—',m.known?fmt(m.total_tokens):'—'])));
  if(!data.models.length) $('models').append(emptyRow(5,'这个时段还没有模型用量'));
  $('model-count').textContent=fmt(data.models.filter(m=>m.known).length)+' 个已采集模型';
  $('recent').replaceChildren(...data.recent.map(r => {
    const label = r.failed ? '失败' : r.status ? 'HTTP ' + r.status : '已完成';
    const state = el('span', label, 'status-tag' + (r.failed ? ' failed' : !r.tokens_known ? ' neutral' : ''));
    return row([stamp(r.time), r.model || '历史记录 · 未知', state, r.tokens_known ? fmt(r.total_tokens) : '—', r.client || '—']);
  }));
  if(!data.recent.length) $('recent').append(emptyRow(5,'这个时段还没有调用记录'));
  const healthy=data.meta.queue_last_ok && Date.now()-new Date(data.meta.queue_last_ok).getTime()<30000 && !data.meta.queue_error;
  $('indicator').className=healthy?'good':'bad';
  $('status').textContent=healthy?'采集器运行中':'采集需要检查';
  $('updated').textContent=data.meta.queue_last_ok?'最近采集 '+stamp(data.meta.queue_last_ok):'等待首次采集';
  $('tracking').textContent = '中转采集始于 ' + stamp(data.meta.tracking_started);
  $('error').hidden=!data.meta.queue_error&&!data.meta.log_error;
  $('error').textContent=[data.meta.queue_error,data.meta.log_error].filter(Boolean).join('；');
  renderChart(data); renderQuota(data); renderWeeklyIp(data.weekly_ip);
  if (data.meta.quota_enabled !== '1') {
    $('quota-note').textContent = '自动查询已关闭。可在主机端开启，历史快照仍会保留。';
    if(!data.quota) $('weekly-period').textContent='如需按 IP 估算，请在主机端开启账号额度查询。';
  }
  if (period !== renderedPeriod) {
    renderedPeriod = period;
    clearTimeout(motionTimer);
    const main = $('overview');
    main.classList.remove('range-change');
    void main.offsetWidth;
    main.classList.add('range-change');
    motionTimer = setTimeout(() => main.classList.remove('range-change'), 650);
  }
}
async function load() {
  const mine=++sequence; const selected=range().toString();
  if($('start').value>$('end').value) { $('error').hidden=false; $('error').textContent='开始日期不能晚于结束日期'; return; }
  displayedRange=selected;
  try { const response=await fetch('/api/stats?'+selected,{signal:AbortSignal.timeout(8000)}); const data=await response.json(); if(mine!==sequence)return; if(!response.ok) throw Error(data.error||'读取失败'); render(data); displayedRange=selected; $('export').href='/api/export?'+selected; }
  catch(error) { if(mine!==sequence)return; $('error').hidden=false; $('error').textContent='统计页面暂时无法更新：'+error.message+'。将在下一次刷新重试。'; $('indicator').className='bad'; $('status').textContent='连接中断'; }
}
document.querySelectorAll('[data-days]').forEach(button=>button.addEventListener('click',()=>{preset(Number(button.dataset.days));load();}));
const navLinks = [...document.querySelectorAll('nav a')];
const calendar = $('calendar');
const fromDate = $('from-date');
const toDate = $('to-date');
let monthStart;
let pickingEnd = false;
function validDate(value) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const day = new Date(value + 'T00:00:00Z');
  return Number.isFinite(day.getTime()) && day.toISOString().slice(0,10) === value && day.getUTCFullYear() >= 1000;
}
function drawMonth() {
  const year = monthStart.getUTCFullYear();
  const month = monthStart.getUTCMonth();
  $('month').textContent = year + ' 年 ' + (month + 1) + ' 月';
  const first = (monthStart.getUTCDay() + 6) % 7;
  const today = date(new Date());
  const days = document.createDocumentFragment();
  for (let i = 0; i < 42; i++) {
    const day = new Date(Date.UTC(year,month,1 + i - first));
    const key = day.toISOString().slice(0,10);
    const button = el('button',day.getUTCDate());
    button.type = 'button';
    button.dataset.date = key;
    button.setAttribute('aria-label',key);
    if (day.getUTCMonth() !== month) button.classList.add('outside');
    if (key === today) button.setAttribute('aria-current','date');
    if (key > fromDate.value && key < toDate.value) button.classList.add('between');
    if (key === fromDate.value || key === toDate.value) button.setAttribute('aria-pressed','true');
    days.append(button);
  }
  $('days').replaceChildren(days);
}
function showMonth(day) {
  monthStart = new Date(day.slice(0,7) + '-01T00:00:00Z');
  drawMonth();
}
function closeCalendar(restoreFocus = true) {
  calendar.hidden = true;
  $('date-open').setAttribute('aria-expanded','false');
  if (restoreFocus) $('date-open').focus({preventScroll:true});
}
$('date-open').addEventListener('click', () => {
  if (!calendar.hidden) return closeCalendar();
  fromDate.value = $('start').value;
  toDate.value = $('end').value;
  $('date-error').textContent = '';
  pickingEnd = false;
  showMonth(toDate.value);
  calendar.hidden = false;
  $('date-open').setAttribute('aria-expanded','true');
  $('days').querySelector('[data-date="' + toDate.value + '"]')?.focus({preventScroll:true});
});
$('date-cancel').addEventListener('click', () => closeCalendar());
document.addEventListener('pointerdown', event => {
  if (!calendar.hidden && !event.target.closest('.date-control')) closeCalendar(false);
});
document.addEventListener('keydown', event => {
  if (event.key === 'Escape' && !calendar.hidden) closeCalendar();
});
for (const [id,delta] of [['prev-month',-1],['next-month',1]]) {
  $(id).addEventListener('click', () => {
    monthStart.setUTCMonth(monthStart.getUTCMonth()+delta);
    drawMonth();
  });
}
for (const input of [fromDate,toDate]) {
  input.addEventListener('focus', () => {
    pickingEnd = input === toDate;
    if (validDate(input.value)) showMonth(input.value);
  });
  input.addEventListener('input', () => {
    $('date-error').textContent = '';
    if (validDate(input.value)) showMonth(input.value);
  });
}
$('days').addEventListener('keydown', event => {
  const delta = {ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7}[event.key];
  if (!delta) return;
  event.preventDefault();
  const day = new Date(event.target.dataset.date + 'T00:00:00Z');
  day.setUTCDate(day.getUTCDate() + delta);
  const key = day.toISOString().slice(0,10);
  showMonth(key);
  $('days').querySelector('[data-date="' + key + '"]').focus();
});
$('days').addEventListener('click', event => {
  const key = event.target.dataset.date;
  if (!key) return;
  if (pickingEnd && validDate(fromDate.value)) {
    [fromDate.value,toDate.value] = [fromDate.value,key].sort();
    pickingEnd = false;
  } else {
    fromDate.value = key;
    toDate.value = key;
    pickingEnd = true;
  }
  $('date-error').textContent = '';
  showMonth(key);
  $('days').querySelector('[data-date="' + key + '"]').focus({preventScroll:true});
});
$('go-today').addEventListener('click', () => {
  fromDate.value = toDate.value = date(new Date());
  pickingEnd = false;
  $('date-error').textContent = '';
  showMonth(toDate.value);
});
calendar.addEventListener('submit', event => {
  event.preventDefault();
  if (!validDate(fromDate.value) || !validDate(toDate.value)) {
    $('date-error').textContent = '请输入有效日期，格式为 YYYY-MM-DD';
    return;
  }
  const days = (Date.parse(toDate.value) - Date.parse(fromDate.value)) / 86400000;
  if (days < 0 || days > 3660) {
    $('date-error').textContent = days < 0 ? '结束日期需在开始日期之后或同一天' : '日期跨度最多为 3660 天';
    return;
  }
  $('start').value = fromDate.value;
  $('end').value = toDate.value;
  selectPreset(null);
  closeCalendar();
  load();
});
function updateNavigation() {
  const current = [...navLinks].reverse().find(link =>
    document.querySelector(link.hash).getBoundingClientRect().top <= 100) || navLinks[0];
  navLinks.forEach(link => {
    if (link === current) link.setAttribute('aria-current', 'location');
    else link.removeAttribute('aria-current');
  });
}
window.addEventListener('scroll', updateNavigation, {passive:true});
$('chart').addEventListener('keydown', event => {
  if (!['ArrowLeft', 'ArrowRight'].includes(event.key)) return;
  event.preventDefault();
  const current = event.target;
  const next = event.key === 'ArrowRight' ? current.nextElementSibling : current.previousElementSibling;
  if (next) {
    current.tabIndex = -1;
    next.tabIndex = 0;
    next.focus({preventScroll:true});
  }
});
updateNavigation();
preset(1);load();setInterval(()=>{if(!document.hidden && displayedRange===range().toString()){if(activeDays!==null)preset(activeDays);load();}},5000);
