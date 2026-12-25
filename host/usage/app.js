'use strict';
const $ = id => document.getElementById(id);
// Translate only known UI labels. Model names, IPs, dates and numeric records stay intact.
const url = new URL(location.href);
let preference;
try { preference = localStorage.getItem('codex-lan-usage-language'); } catch {}
const preferred = [url.searchParams.get('lang'), preference].find(code => code === 'zh' || code === 'en');
let english = preferred ? preferred === 'en' : !navigator.language.toLowerCase().startsWith('zh');
const labels = {
  "中转站 · 用量统计": "Codex LAN · Usage",
  "跳到用量总览": "Skip to usage",
  "中转站": "Codex LAN",
  "页面导航": "Navigation",
  "用量总览": "Overview",
  "IP 分布": "By IP",
  "周额度": "Weekly quota",
  "调用明细": "Details",
  "正在连接采集器": "Connecting",
  "每 5 秒自动刷新": "Refreshes every 5 seconds",
  "管理面板 ↗": "Admin panel ↗",
  "正在读取所选时段": "Loading date range…",
  "日期快捷选择": "Date presets",
  "今天": "Today",
  "近 7 天": "7 days",
  "近 30 天": "30 days",
  "自定义日期": "Custom dates",
  "选择日期范围": "Choose a date range",
  "开始日期": "Start date",
  "结束日期": "End date",
  "上个月": "Previous month",
  "下个月": "Next month",
  "一": "Mo",
  "二": "Tu",
  "三": "We",
  "四": "Th",
  "五": "Fr",
  "六": "Sa",
  "日": "Su",
  "取消": "Cancel",
  "应用": "Apply",
  "导出按日汇总的 CSV": "Download daily totals as CSV",
  "↓  导出 CSV": "↓  Export CSV",
  "已采集 Token": "Tokens recorded",
  "等待读取": "Loading…",
  "调用记录": "Requests",
  "输入 / 输出 Token": "Input / output tokens",
  "含缓存与推理 Token": "Includes cached and reasoning tokens",
  "缓存命中 Token": "Cached tokens",
  "来源 IP 用量": "Usage by IP",
  "来源 IP": "Source IP",
  "总 Token / 占比": "Tokens / share",
  "输入 Token": "Input",
  "输出 Token": "Output",
  "调用": "Requests",
  "有 Token 明细的调用次数 / 全部调用次数": "Requests with token counts / all requests",
  "采集覆盖": "Coverage",
  "正在读取来源 IP…": "Loading IPs…",
  "调用趋势": "Request trend",
  "调用记录趋势": "Requests over time",
  "各 IP 周额度估算": "Estimated weekly quota by IP",
  "账号用量时段": "Account usage period",
  "本额度周期": "This cycle",
  "占完整周额度（估算）": "Est. share of weekly quota",
  "用量记录": "Coverage",
  "模型用量": "Usage by model",
  "模型": "Model",
  "总 Token": "Total tokens",
  "账号额度": "Account quotas",
  "按账号计费窗口统计": "Based on each account’s usage window",
  "最近调用": "Recent requests",
  "按完成时间排序，最多 30 条": "Last 30 requests by completion time",
  "北京时间": "UTC+8",
  "完成时间": "Completed",
  "状态": "Status",
  "本地采集": "Collected locally",
  "返回顶部 ↑": "Back to top ↑",
  "每小时": "Hourly",
  "每 ": "Every ",
  " 天": " days",
  "每天": "Daily",
  " 起": " onward",
  " 次": " requests",
  "峰值 ": "Peak of ",
  "所选时段暂无调用": "No requests in this period",
  "今天合计": "Today’s total",
  "近 7 天合计": "7-day total",
  " · 时段内已用 ": " · Quota used in period ",
  "占所列 Token": "Share of listed tokens",
  "来源未知": "Unknown source",
  "无法归属": "Unassigned",
  "此时段暂无记录": "No data for this period",
  "正在核对账号用量": "Checking account usage…",
  "本周期已用 ": "Used this cycle ",
  " · 剩余 ": " · Remaining ",
  "截至 ": "As of ",
  "（北京时间）。按账号额度增量和同期 Token 估算。用量记录为有 Token 的调用数 / 总调用数。缺少匹配依据的增量单列，— 表示暂无估算。": " (UTC+8). Estimates use changes in account quota and tokens recorded over the same period. Coverage shows requests with token data out of all requests. Unmatched usage is listed separately. A dash means there is no estimate.",
  "尚无账号额度数据": "No account quota data yet",
  "5 小时额度": "5-hour quota",
  "月度额度": "Monthly quota",
  " 小时额度": "-hour quota",
  "剩余": "left",
  "已用 ": "Used ",
  "重置时间未知": "Reset time unavailable",
  "更新于 ": "Updated ",
  "数据可能已过期": "Data may be stale",
  "每 5 分钟更新": "Updates every 5 minutes",
  " 至 ": " to ",
  " · 北京时间": " · UTC+8",
  "Token 覆盖 ": "Coverage ",
  "推理 Token：": "Reasoning tokens · ",
  "所选时段暂无调用记录。采集器会在请求完成后自动保存用量。": "No requests yet for this period. Usage is recorded when requests finish.",
  "仅统计本实例的中转调用。来源 IP 取自访问日志，无法确认时单列。": "Only requests handled by this relay are included. IPs come from access logs. Unknown sources are listed separately.",
  "输入": "Input",
  "输出": "Output",
  "所选时段没有调用记录": "No requests in this period",
  "这个时段还没有模型用量": "No model usage in this period",
  "失败": "Failed",
  "已完成": "Completed",
  "历史记录 · 未知": "Unknown model",
  "这个时段还没有调用记录": "No requests in this period",
  "采集器运行中": "Collecting",
  "采集需要检查": "Check collector",
  "最近采集 ": "Last poll ",
  "等待首次采集": "Waiting for first poll",
  "中转采集始于 ": "Collecting since ",
  "；": " · ",
  "自动查询已关闭。可在主机端开启，历史快照仍会保留。": "Automatic checks are off. Enable them on the host. Previous snapshots are retained.",
  "如需按 IP 估算，请在主机端开启账号额度查询。": "Enable quota checks on the host for per-IP estimates.",
  "开始日期不能晚于结束日期": "Start date must be on or before the end date.",
  "读取失败": "Could not load usage",
  "统计页面暂时无法更新：": "Could not update usage. ",
  "。将在下一次刷新重试。": ". Retrying on the next refresh.",
  "连接中断": "Disconnected",
  "请输入有效日期，格式为 YYYY-MM-DD": "Enter a valid date in YYYY-MM-DD format.",
  "结束日期需在开始日期之后或同一天": "End date must be on or after the start date.",
  "日期跨度最多为 3660 天": "The range cannot exceed 3,660 days."
};
const t = value => english && Object.hasOwn(labels, value) ? labels[value] : value;
const bindings = [];
function bindLabels(root) {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  while (walker.nextNode()) {
    const node = walker.currentNode;
    const key = node.nodeValue.trim();
    if (Object.hasOwn(labels, key)) bindings.push(() => { node.nodeValue = t(key); });
  }
  for (const item of root.querySelectorAll('[title],[aria-label]')) {
    for (const attr of ['title','aria-label']) {
      const key = item.getAttribute(attr);
      if (key && Object.hasOwn(labels, key)) bindings.push(() => item.setAttribute(attr,t(key)));
    }
  }
}
bindLabels(document);
bindLabels($('usage-period').content);
function localize() {
  document.documentElement.lang = english ? 'en' : 'zh-CN';
  bindings.forEach(fn => fn());
  $('language').textContent = english ? '简体中文' : 'English';
  $('language').lang = english ? 'zh-CN' : 'en';
  $('language').setAttribute('aria-label',english ? 'Switch to Simplified Chinese' : '切换到英文');
}
localize();
const locale = () => english ? 'en-US' : 'zh-CN';
const numbers = {en:new Intl.NumberFormat('en-US'),zh:new Intl.NumberFormat('zh-CN')};
const fmt = value => numbers[english?'en':'zh'].format(value ?? 0);
const requestCount = value => fmt(value) + (english && value === 1 ? ' request' : t(' 次'));
const date = value => new Intl.DateTimeFormat('sv-SE', {timeZone:'Asia/Shanghai',year:'numeric',month:'2-digit',day:'2-digit'}).format(value);
const stamp = value => new Intl.DateTimeFormat(locale(), {timeZone:'Asia/Shanghai',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',hourCycle:'h23'}).format(new Date(value));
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
function range() { return new URLSearchParams({start:$('start').value,end:$('end').value,lang:english?'en':'zh'}); }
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
  $('trend-sub').textContent = oneDay ? t('每小时') : step > 1 ? t('每 ') + step + t(' 天') : t('每天');
  const grouped=[]; for(let i=0;i<entries.length;i+=step) grouped.push([entries[i][0],entries.slice(i,i+step).reduce((s,e)=>s+e[1],0)]);
  const signature = JSON.stringify([english, data.start, data.end, grouped]);
  if (signature === chartSignature) return;
  chartSignature = signature;
  const focusedBar = [...$('chart').children].indexOf(document.activeElement);
  const tabIndex = focusedBar >= 0 && focusedBar < grouped.length ? focusedBar : 0;
  const maximum = Math.max(1,...grouped.map(e=>e[1]));
  const oldHeights = [...$('chart').querySelectorAll('.bar')].map(bar => parseFloat(bar.style.height));
  $('chart').replaceChildren();
  grouped.forEach(([label,value], index) => {
    const col = el('div', undefined, 'column');
    const caption = (oneDay ? label + ':00' : label) + (step > 1 ? t(' 起') : '') + ' · ' + requestCount(value);
    col.dataset.caption = caption;
    const anchor = grouped.length > 1 ? index / (grouped.length - 1) : 0.5;
    col.style.setProperty('--anchor', (100 * anchor) + '%');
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
  $('chart-note').textContent = peak?.[1] ? t('峰值 ') + requestCount(peak[1]) + ' · ' +
    (oneDay ? peak[0] + ':00–' + peak[0] + ':59' : peak[0] + (step > 1 ? t(' 起') : '')) : t('所选时段暂无调用');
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
  summary.querySelector('strong').textContent = combined ? (usageView === 'today' ? t('今天合计') : t('近 7 天合计')) :
    stamp(part.since * 1000) + ' – ' + stamp(part.until * 1000);
  const account = combined ? '' : t(' · 时段内已用 ') + quotaPercent(part.used_percent);
  summary.querySelector('span').textContent = fmt(total) + (english?' tokens':' Token') + account;
  if (combined) block.querySelectorAll('th')[1].textContent = t('占所列 Token');
  const body = block.querySelector('tbody');
  for (const client of part.clients) {
    const name = (client.ip || t('来源未知'));
    const percent = combined ? (total ? 100 * client.total_tokens / total : null) : client.estimated_percent;
    const records = fmt(client.known) + ' / ' + requestCount(client.requests);
    const tr = row([name, quotaPercent(percent), client.known ? fmt(client.total_tokens) : '—', records]);
    body.append(tr);
  }
  if (part.unassigned_percent > 0) {
    const unknown = row([t('无法归属'), quotaPercent(part.unassigned_percent), '—', '—']);
    unknown.className = 'unknown';
    body.append(unknown);
  }
  if (!body.children.length) body.append(emptyRow(4, t('此时段暂无记录')));
  return block;
}
function renderWeeklyIp(week) {
  lastWeek = week;
  const signature = JSON.stringify([english, usageView,week]);
  if (signature === weeklySignature) return;
  weeklySignature = signature;
  const container = $('weekly-breakdown');
  if (!week?.at) {
    $('weekly-period').textContent = week?.message || t('正在核对账号用量');
    $('weekly-note').textContent = '';
    container.replaceChildren();
    return;
  }
  $('weekly-period').textContent = t('本周期已用 ') + quotaPercent(week.used_percent) +
    t(' · 剩余 ') + quotaPercent(100 - week.used_percent) + ' · ' + (english?'Resets ':'') + stamp(week.reset_at * 1000) + (english?'':' 重置');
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
  $('weekly-note').textContent = t('截至 ') + stamp(week.at) + t('（北京时间）。按账号额度增量和同期 Token 估算。用量记录为有 Token 的调用数 / 总调用数。缺少匹配依据的增量单列，— 表示暂无估算。');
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
  if(!data.quota || !data.quota.accounts.length) $('quotas').append(el('p',t('尚无账号额度数据'),'empty'));
  for(const account of data.quota?.accounts||[]) {
    for(const w of account.windows) {
      if(w.used_percent == null) continue;
      const used=Math.min(100,Math.max(0,w.used_percent));
      const duration=w.limit_window_seconds;
      const label=duration===604800?t('周额度'):duration===18000?t('5 小时额度'):duration>=2419200?t('月度额度'):Math.round(duration/3600)+t(' 小时额度');
      const box=el('div',undefined,'quota-account'); const title=el('div',undefined,'quota-label'); title.append(el('span',account.name+' · '+label),el('b',(account.plan||'Codex').toUpperCase()));
      const amount=el('div',fmt(Math.round((100-used)*10)/10)+'%','quota-number'); amount.append(el('small',t('剩余')));
      const meter=el('div',undefined,'meter'); const fill=el('div',undefined,used>=80?'low':''); fill.style.width=(100-used)+'%'; meter.append(fill);
      const detail=el('div',undefined,'quota-detail'); detail.append(el('span',t('已用 ')+fmt(used)+'%'),el('span',w.reset_at?(english?'Resets ':'')+stamp(w.reset_at*1000)+(english?'':' 重置'):t('重置时间未知'))); box.append(title,amount,meter,detail); $('quotas').append(box);
    }
  }
  const stale = data.quota && Date.now()-new Date(data.quota.at).getTime()>660000;
  $('quota-note').textContent=(data.quota?t('更新于 ')+stamp(data.quota.at)+' · ':'')+(data.meta.quota_error|| (stale?t('数据可能已过期'):t('每 5 分钟更新')));
}
function render(data) {
  const s=data.summary; const hasTokens=s.known>0;
  const period = data.start === data.end ? data.start : data.start + t(' 至 ') + data.end;
  $('period').textContent = period + t(' · 北京时间');
  $('date-label').textContent = activeDays == null ? period : t('自定义日期');
  updateMetric('requests', fmt(s.requests));
  $('success').textContent = english ? 'Failed · ' + fmt(s.failed) : '中转 ' + fmt(s.requests) + ' 次（失败 ' + fmt(s.failed) + '）';
  updateMetric('tokens',hasTokens?fmt(s.total_tokens):'—');
  $('coverage').textContent=t('Token 覆盖 ')+fmt(s.known)+' / '+fmt(s.requests)+(english?'':' 条');
  updateMetric('io',hasTokens?fmt(s.input_tokens)+' / '+fmt(s.output_tokens):'— / —');
  updateMetric('cached',hasTokens?fmt(s.cached_tokens):'—');
  $('reasoning').textContent=t('推理 Token：')+(hasTokens?fmt(s.reasoning_tokens):'—');
  const missing=s.requests-s.known;
  $('notice').textContent=missing>0?(english?'Requests without token counts · '+fmt(missing)+'. Totals and shares use recorded tokens only.':'有 '+fmt(missing)+' 次调用缺少 Token 明细。各项用量与占比按已采集 Token 计算。'):'';
  if(!s.requests) $('notice').textContent=t('所选时段暂无调用记录。采集器会在请求完成后自动保存用量。');
  const clients = data.clients;
  $('ip-count').textContent = fmt(clients.filter(client => client.ip).length) + (english ? ' IP' + (clients.filter(client => client.ip).length===1?'':'s') : ' 个 IP');
  $('direct-note').textContent = t('仅统计本实例的中转调用。来源 IP 取自访问日志，无法确认时单列。');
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
    const address = el('span', client.ip || t('来源未知'));
    const tr = row([address, amount,
      client.known ? fmt(client.input_tokens) : '—',
      client.known ? fmt(client.output_tokens) : '—',
      fmt(client.requests), fmt(client.known) + ' / ' + fmt(client.requests)]);
    [t('输入'),t('输出'),t('调用'),t('采集覆盖')].forEach((label, i) => {
      tr.cells[i + 2].dataset.label = label;
    });
    tr.style.setProperty('--row-delay', Math.min(index * 24, 144) + 'ms');
    return tr;
  });
  $('clients').replaceChildren(...(clientRows.length ? clientRows : [emptyRow(6, t('所选时段没有调用记录'))]));
  $('models').replaceChildren(...data.models.map(m=>row([m.model,fmt(m.requests),m.known?fmt(m.input_tokens):'—',m.known?fmt(m.output_tokens):'—',m.known?fmt(m.total_tokens):'—'])));
  if(!data.models.length) $('models').append(emptyRow(5,t('这个时段还没有模型用量')));
  $('model-count').textContent=(english?'With token data · ':'')+fmt(data.models.filter(m=>m.known).length)+(english?'':' 个已采集模型');
  $('recent').replaceChildren(...data.recent.map(r => {
    const label = r.failed ? t('失败') : r.status ? 'HTTP ' + r.status : t('已完成');
    const state = el('span', label, 'status-tag' + (r.failed ? ' failed' : !r.tokens_known ? ' neutral' : ''));
    return row([stamp(r.time), r.model || t('历史记录 · 未知'), state, r.tokens_known ? fmt(r.total_tokens) : '—', r.client || '—']);
  }));
  if(!data.recent.length) $('recent').append(emptyRow(5,t('这个时段还没有调用记录')));
  const healthy=data.meta.queue_last_ok && Date.now()-new Date(data.meta.queue_last_ok).getTime()<30000 && !data.meta.queue_error;
  $('indicator').className=healthy?'good':'bad';
  $('status').textContent=healthy?t('采集器运行中'):t('采集需要检查');
  $('updated').textContent=data.meta.queue_last_ok?t('最近采集 ')+stamp(data.meta.queue_last_ok):t('等待首次采集');
  $('tracking').textContent = t('中转采集始于 ') + stamp(data.meta.tracking_started);
  $('error').hidden=!data.meta.queue_error&&!data.meta.log_error;
  $('error').textContent=[data.meta.queue_error,data.meta.log_error].filter(Boolean).join(t('；'));
  renderChart(data); renderQuota(data); renderWeeklyIp(data.weekly_ip);
  if (data.meta.quota_enabled !== '1') {
    $('quota-note').textContent = t('自动查询已关闭。可在主机端开启，历史快照仍会保留。');
    if(!data.quota) $('weekly-period').textContent=t('如需按 IP 估算，请在主机端开启账号额度查询。');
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
  if($('start').value>$('end').value) { $('error').hidden=false; $('error').textContent=t('开始日期不能晚于结束日期'); return; }
  displayedRange=selected;
  try { const response=await fetch('/api/stats?'+selected,{signal:AbortSignal.timeout(8000)}); const data=await response.json(); if(mine!==sequence)return; if(!response.ok) throw Error(data.error||t('读取失败')); render(data); displayedRange=selected; $('export').href='/api/export?'+selected; }
  catch(error) { if(mine!==sequence)return; $('error').hidden=false; $('error').textContent=t('统计页面暂时无法更新：')+error.message+t('。将在下一次刷新重试。'); $('indicator').className='bad'; $('status').textContent=t('连接中断'); }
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
  $('month').textContent = english ? monthStart.toLocaleDateString('en-US',{month:'long',year:'numeric',timeZone:'UTC'}) : year + ' 年 ' + (month + 1) + ' 月';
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
    $('date-error').textContent = t('请输入有效日期，格式为 YYYY-MM-DD');
    return;
  }
  const days = (Date.parse(toDate.value) - Date.parse(fromDate.value)) / 86400000;
  if (days < 0 || days > 3660) {
    $('date-error').textContent = days < 0 ? t('结束日期需在开始日期之后或同一天') : t('日期跨度最多为 3660 天');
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
$('language').addEventListener('click', () => {
  english = !english;
  const code = english ? 'en' : 'zh';
  try { localStorage.setItem('codex-lan-usage-language', code); } catch {}
  const address = new URL(location.href);
  address.searchParams.set('lang',code);
  history.replaceState(null,'',address);
  localize();
  $('date-error').textContent = '';
  if (!calendar.hidden) drawMonth();
  $('export').href = '/api/export?' + range();
  load();
});
updateNavigation();
preset(1);load();setInterval(()=>{if(!document.hidden && displayedRange===range().toString()){if(activeDays!==null)preset(activeDays);load();}},5000);
