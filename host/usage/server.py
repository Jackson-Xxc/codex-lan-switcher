"""Local CLIProxyAPI usage collector. Python standard library only."""
from __future__ import annotations

from collections import Counter
import csv
from contextlib import contextmanager
import hashlib
import io
import json
import logging
import os
from pathlib import Path
import re
import sqlite3
import threading
from datetime import datetime, timedelta, timezone
from http.server import BaseHTTPRequestHandler
from urllib.parse import parse_qs, urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener, ProxyHandler

TZ = timezone(timedelta(hours=8))
LOG_RE = re.compile(r'^\[(?P<time>[\d-]+ [\d:]+)\] \[(?P<rid>[^\]]+)\].*?gin_logger\.go:\d+\]\s+(?P<status>\d+)\s*\|\s*(?P<duration>[^|]+)\|\s*(?P<ip>[^|]+)\|\s*(?P<method>POST|GET)\s+"(?P<path>[^"?]+)(?:\?[^\"]*)?"')
INFERENCE = {'/v1/responses', '/v1/responses/compact', '/v1/chat/completions', '/v1/completions', '/v1/messages', '/v1/images/generations', '/v1/images/edits'}


def now():
    return datetime.now(TZ).isoformat(timespec='seconds')


def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(',', ':')).encode()).hexdigest()


def normalize(raw):
    """Whitelist telemetry; never persist API keys, OAuth tokens or response headers."""
    stamp = datetime.fromisoformat(raw['timestamp'].replace('Z', '+00:00'))
    if stamp.tzinfo is None:
        stamp = stamp.replace(tzinfo=TZ)
    latency = max(0, int(raw.get('latency_ms') or 0))
    completed = (stamp + timedelta(milliseconds=latency)).astimezone(TZ)
    tokens = raw.get('tokens') or {}
    clean = {
        'request_id': str(raw.get('request_id') or ''),
        'ts': completed.timestamp(), 'time': completed.isoformat(timespec='seconds'),
        'day': completed.date().isoformat(), 'hour': completed.hour,
        'model': str(raw.get('model') or '未知模型'),
        'provider': str(raw.get('provider') or ''),
        'endpoint': str(raw.get('endpoint') or '').partition('?')[0],
        'latency_ms': latency, 'failed': bool(raw.get('failed')),
        'tokens_known': any(k in tokens for k in ('total_tokens', 'input_tokens', 'output_tokens')),
    }
    for field in ('input_tokens', 'output_tokens', 'cached_tokens', 'reasoning_tokens'):
        clean[field] = max(0, int(tokens.get(field) or 0))
    clean['total_tokens'] = max(0, int(tokens.get('total_tokens') if tokens.get('total_tokens') is not None else clean['input_tokens'] + clean['output_tokens']))
    # Auth index distinguishes upstream attempts, without retaining account identity.
    clean['event_id'] = digest([raw.get('timestamp'), raw.get('auth_index'), clean])
    return clean


class Store:
    def __init__(self, path):
        self.path = Path(path)
        self.path.parent.mkdir(parents=True, exist_ok=True)
        with self.connect() as db:
            db.executescript('''
                PRAGMA journal_mode=WAL;
                CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS requests (
                    id TEXT PRIMARY KEY, request_id TEXT, ts REAL, time TEXT, day TEXT, hour INTEGER,
                    endpoint TEXT, status INTEGER, client TEXT, log_seen INTEGER DEFAULT 0,
                    model TEXT, provider TEXT, latency_ms REAL, failed INTEGER DEFAULT 0,
                    sampled INTEGER DEFAULT 0, tokens_known INTEGER DEFAULT 0,
                    input_tokens INTEGER DEFAULT 0, output_tokens INTEGER DEFAULT 0,
                    cached_tokens INTEGER DEFAULT 0, reasoning_tokens INTEGER DEFAULT 0,
                    total_tokens INTEGER DEFAULT 0);
                CREATE INDEX IF NOT EXISTS requests_day ON requests(day);
                CREATE INDEX IF NOT EXISTS requests_rid ON requests(request_id, ts);
                CREATE TABLE IF NOT EXISTS events (id TEXT PRIMARY KEY, request_key TEXT, payload TEXT);
                CREATE TABLE IF NOT EXISTS quota (at TEXT PRIMARY KEY, payload TEXT NOT NULL);
            ''')
            db.execute('INSERT OR IGNORE INTO meta VALUES (?,?)', ('tracking_started', now()))

    @contextmanager
    def connect(self):
        db = sqlite3.connect(self.path, timeout=20)
        db.row_factory = sqlite3.Row
        db.execute('PRAGMA busy_timeout=20000')
        db.execute('PRAGMA synchronous=FULL')
        try:
            with db:
                yield db
        finally:
            db.close()

    def meta(self, **values):
        with self.connect() as db:
            db.executemany('INSERT OR REPLACE INTO meta VALUES (?,?)', [(k, str(v)) for k, v in values.items()])

    @staticmethod
    def request_key(db, rid, ts, fallback):
        if rid and rid != '--------':
            row = db.execute('SELECT id FROM requests WHERE request_id=? AND ABS(ts-?)<86400 ORDER BY ABS(ts-?) LIMIT 1', (rid, ts, ts)).fetchone()
            if row:
                return row['id']
        return digest([rid, fallback])

    def ingest(self, items):
        with self.connect() as db:
            for item in items:
                if db.execute('SELECT 1 FROM events WHERE id=?', (item['event_id'],)).fetchone():
                    continue
                key = self.request_key(db, item['request_id'], item['ts'], item['event_id'])
                db.execute('INSERT OR IGNORE INTO requests (id,request_id,ts,time,day,hour,endpoint) VALUES (?,?,?,?,?,?,?)', (key, item['request_id'], item['ts'], item['time'], item['day'], item['hour'], item['endpoint']))
                db.execute('''UPDATE requests SET model=?,provider=?,sampled=1,
                    tokens_known=MAX(tokens_known,?),latency_ms=?,failed=?,
                    input_tokens=input_tokens+?,output_tokens=output_tokens+?,cached_tokens=cached_tokens+?,
                    reasoning_tokens=reasoning_tokens+?,total_tokens=total_tokens+? WHERE id=?''',
                    (item['model'], item['provider'], int(item['tokens_known']), item['latency_ms'], int(item['failed']),
                     item['input_tokens'], item['output_tokens'], item['cached_tokens'], item['reasoning_tokens'], item['total_tokens'], key))
                db.execute('INSERT INTO events VALUES (?,?,?)', (item['event_id'], key, json.dumps(item, ensure_ascii=False)))

    def import_log(self, path, checkpoint_key='log_checkpoint'):
        """Incremental checkpoint and request rows commit together; safe on log truncation/restart."""
        path = Path(path)
        if not path.exists():
            return
        with self.connect() as db, path.open('rb') as stream:
            checkpoint = db.execute('SELECT value FROM meta WHERE key=?', (checkpoint_key,)).fetchone()
            old = json.loads(checkpoint['value']) if checkpoint else {}
            stat = path.stat()
            prefix = stream.read(256)
            identity = digest([str(path.resolve()), stat.st_ino, prefix.hex()])
            offset = old.get('offset', 0) if old.get('identity') == identity else 0
            if stat.st_size < offset:
                offset = 0
            stream.seek(offset)
            for _ in range(50000):
                start = stream.tell()
                line = stream.readline()
                if not line:
                    break
                if not line.endswith(b'\n'):
                    stream.seek(start)
                    break
                match = LOG_RE.match(line.decode('utf-8', errors='replace'))
                if not match or match['path'] not in INFERENCE:
                    continue
                stamp = datetime.strptime(match['time'], '%Y-%m-%d %H:%M:%S').replace(tzinfo=TZ)
                rid, endpoint = match['rid'], match['method'] + ' ' + match['path']
                key = self.request_key(db, rid, stamp.timestamp(), [match['time'], endpoint])
                db.execute('INSERT OR IGNORE INTO requests (id,request_id,ts,time,day,hour,endpoint) VALUES (?,?,?,?,?,?,?)',
                           (key, rid, stamp.timestamp(), stamp.isoformat(), stamp.date().isoformat(), stamp.hour, endpoint))
                # A queue failure is more informative than an HTTP 200 streaming response.
                db.execute('UPDATE requests SET status=?,client=?,log_seen=1,failed=CASE WHEN sampled=0 THEN ? ELSE failed END WHERE id=?',
                           (int(match['status']), match['ip'].strip(), int(int(match['status']) >= 400), key))
            db.execute('INSERT OR REPLACE INTO meta VALUES (?,?)', (checkpoint_key, json.dumps({'identity': identity, 'offset': stream.tell()})))
            db.execute('INSERT OR REPLACE INTO meta VALUES (?,?)', ('log_last_ok', now()))

    @staticmethod
    def prepare_report_rows(db, args):
        # Recent proxy versions print the final eight UUID digits in access logs.
        # Keep raw records intact. Join unique pairs on endpoint and completion
        # time, including across midnight, then use one snapshot for every panel.
        db.execute('CREATE TEMP TABLE pairs (sample_id TEXT PRIMARY KEY, log_id TEXT UNIQUE)')
        db.execute("""INSERT INTO pairs
            WITH candidates AS (
                SELECT s.id sample_id, l.id log_id,
                       COUNT(*) OVER (PARTITION BY s.id) sample_matches,
                       COUNT(*) OVER (PARTITION BY l.id) log_matches
                FROM requests s JOIN requests l ON l.request_id=substr(s.request_id,-8)
                    AND l.endpoint=s.endpoint AND l.ts BETWEEN s.ts-900 AND s.ts+900
                WHERE s.day BETWEEN date(?, '-1 day') AND date(?, '+1 day')
                    AND length(s.request_id)=36 AND s.sampled AND NOT s.log_seen
                    AND l.log_seen AND NOT l.sampled
            )
            SELECT sample_id,log_id FROM candidates WHERE sample_matches=1 AND log_matches=1
            """, args)
        db.execute("""CREATE TEMP TABLE report_rows AS
            SELECT r.day,r.hour,r.ts,r.time,r.model,r.provider,r.sampled,r.failed,r.tokens_known,
                   r.input_tokens,r.output_tokens,r.cached_tokens,r.reasoning_tokens,r.total_tokens,
                   COALESCE(l.client,r.client) client, COALESCE(l.status,r.status) status
            FROM requests r LEFT JOIN pairs p ON p.sample_id=r.id
            LEFT JOIN requests l ON l.id=p.log_id
            WHERE r.day BETWEEN ? AND ? AND NOT EXISTS (SELECT 1 FROM pairs WHERE log_id=r.id)
            """, args)
        db.execute('DROP TABLE temp.pairs')

    def report(self, start, end):
        with self.connect() as db:
            # Keep totals and breakdowns on the same snapshot during collection.
            db.execute('BEGIN')
            where = ' WHERE day BETWEEN ? AND ? '
            args = (start, end)
            self.prepare_report_rows(db, args)
            summary = dict(db.execute('''SELECT COUNT(*) requests,COALESCE(SUM(failed),0) failed,
                COALESCE(SUM(sampled),0) sampled,COALESCE(SUM(tokens_known),0) known,
                COALESCE(SUM(input_tokens),0) input_tokens,COALESCE(SUM(output_tokens),0) output_tokens,
                COALESCE(SUM(cached_tokens),0) cached_tokens,COALESCE(SUM(reasoning_tokens),0) reasoning_tokens,
                COALESCE(SUM(total_tokens),0) total_tokens FROM report_rows''' + where, args).fetchone())
            daily = [dict(r) for r in db.execute('SELECT day,COUNT(*) requests,SUM(failed) failed,SUM(tokens_known) known,SUM(total_tokens) total_tokens FROM report_rows GROUP BY day ORDER BY day')]
            hourly = [dict(r) for r in db.execute('SELECT hour,COUNT(*) requests,SUM(total_tokens) total_tokens FROM report_rows GROUP BY hour ORDER BY hour')]
            models = [dict(r) for r in db.execute("SELECT COALESCE(model,'历史记录 · 模型未知') model,COUNT(*) requests,SUM(tokens_known) known,SUM(input_tokens) input_tokens,SUM(output_tokens) output_tokens,SUM(cached_tokens) cached_tokens,SUM(reasoning_tokens) reasoning_tokens,SUM(total_tokens) total_tokens FROM report_rows GROUP BY model ORDER BY total_tokens DESC,requests DESC")]
            clients = [dict(r) for r in db.execute("""
                SELECT NULLIF(TRIM(client), '') AS ip, COUNT(*) AS requests,
                       SUM(tokens_known) AS known, SUM(input_tokens) AS input_tokens,
                       SUM(output_tokens) AS output_tokens, SUM(total_tokens) AS total_tokens
                FROM report_rows WHERE day BETWEEN ? AND ?
                GROUP BY ip ORDER BY total_tokens DESC, requests DESC, ip
                """, args)]
            recent = [dict(r) for r in db.execute("""SELECT time,model,status,failed,tokens_known,total_tokens,client FROM report_rows ORDER BY ts DESC LIMIT 30""")]
            metadata = dict(db.execute("SELECT key,value FROM meta WHERE key NOT LIKE '%checkpoint'").fetchall())
            quota = db.execute('SELECT at,payload FROM quota ORDER BY at DESC LIMIT 1').fetchone()
            quota_data = {'at': quota['at'], 'accounts': json.loads(quota['payload'])} if quota else None
            return {'start': start, 'end': end, 'timezone': 'Asia/Shanghai', 'summary': summary, 'daily': daily,
                    'hourly': hourly, 'models': models, 'clients': clients, 'recent': recent, 'meta': metadata,
                    'quota': quota_data, 'weekly_ip': self.weekly_ip_estimate(db, quota_data, args)}

    def weekly_ip_estimate(self, db, quota, selected_days):
        if not quota or not quota['accounts']:
            return {'message': '等待账号周额度数据'}
        if len(quota['accounts']) != 1:
            return {'message': '当前有多个账号，现有请求记录无法区分各账号的周额度。'}
        windows = [w for w in quota['accounts'][0]['windows'] if w.get('limit_window_seconds') == 604800]
        if len(windows) != 1 or windows[0].get('used_percent') is None or not windows[0].get('reset_at'):
            return {'message': '等待上游返回完整的周额度窗口'}
        window = windows[0]
        reset = window['reset_at']
        since = reset - window['limit_window_seconds']
        as_of = datetime.fromisoformat(quota['at'])
        if not since <= as_of.timestamp() < reset or datetime.now(TZ).timestamp() >= reset:
            return {'message': '周额度窗口已切换，等待最新额度快照'}
        midnight = as_of.astimezone(TZ).replace(hour=0, minute=0, second=0, microsecond=0)
        seven_days = (midnight - timedelta(days=6)).timestamp()
        first = min(since, seven_days)
        first_day = datetime.fromtimestamp(first, TZ).date().isoformat()
        last_day = midnight.date().isoformat()
        if first_day < selected_days[0] or last_day > selected_days[1]:
            db.execute('DROP TABLE temp.report_rows')
            self.prepare_report_rows(db, (first_day, last_day))

        # The announced reset time sometimes moves by a second between polls.
        # A real reset starts a separate series, including early resets.
        cycles = []
        start_at = datetime.fromtimestamp(first - 660, TZ).isoformat(timespec='seconds')
        for at, payload in db.execute('SELECT at,payload FROM quota WHERE at BETWEEN ? AND ? ORDER BY at',
                                      (start_at, quota['at'])):
            accounts = json.loads(payload)
            weekly = [w for a in accounts for w in a['windows'] if w.get('limit_window_seconds') == 604800]
            if len(accounts) != 1 or len(weekly) != 1:
                continue
            end = datetime.fromisoformat(at).timestamp() + 1
            target = weekly[0].get('reset_at')
            level = weekly[0].get('used_percent')
            if not target or level is None or end > target:
                continue
            if (cycles and abs(cycles[-1]['reset'] - target) <= 180
                    and cycles[-1]['samples'][-1][1] == level == 0):
                cycles[-1]['reset'] = target
            if not cycles or abs(cycles[-1]['reset'] - target) > 5:
                cycles.append({'reset': target, 'samples': []})
            cycles[-1]['samples'].append((end, level))

        events = [(ts, ('relay', ip), tokens, known) for ts, ip, tokens, known in db.execute("""
            SELECT ts, NULLIF(TRIM(client),''), total_tokens, tokens_known FROM report_rows
            WHERE ts >= ? AND ts < ? AND (provider='codex' OR sampled=0)
            """, (first, as_of.timestamp() + 1))]
        events.sort(key=lambda item: item[0])

        def period(cycle, start, stop):
            samples = cycle['samples']
            earlier = [(t, value) for t, value in samples if t <= start]
            observed = [(t, value) for t, value in samples if start < t <= stop]
            if not observed:
                return None
            baseline = earlier[-1][1] if earlier else 0
            if earlier and observed[0][0] - earlier[-1][0] <= 660:
                observed.insert(0, (start, baseline))
            used = max(0, observed[-1][1] - baseline)
            clients = {}
            activity = []
            for ts, key, tokens, known in events:
                if not start <= ts < stop:
                    continue
                counts = clients.setdefault(key, [0, 0, 0])
                counts[0] += 1
                counts[1] += known
                counts[2] += tokens
                if tokens > 0:
                    activity.append((ts, key if key[1] else None, tokens))
            weights = self.allocate_quota(observed, activity)
            rows = []
            for (source, ip), (count, known, tokens) in clients.items():
                rows.append({'source': source, 'ip': ip, 'requests': count, 'known': known,
                             'total_tokens': tokens, 'estimated_percent': weights.get((source, ip))})
            rows.sort(key=lambda c: (c['estimated_percent'] or 0, c['total_tokens']), reverse=True)
            return {'since': start, 'until': stop - 1, 'reset_at': cycle['reset'], 'clients': rows,
                    'used_percent': used, 'unassigned_percent': round(max(0, used - sum(weights.values())), 8)}

        if not cycles:
            return {'message': '正在等待本周期额度快照'}
        current = cycles[-1]
        week = period(current, since, as_of.timestamp() + 1)
        week.update(at=quota['at'], reset_at=reset)
        week['today'] = []
        week['seven_days'] = []
        for i, cycle in enumerate(cycles):
            start = max(seven_days, cycle['reset'] - 604800)
            stop = min(cycle['reset'], as_of.timestamp() + 1)
            if i + 1 < len(cycles):
                stop = min(stop, cycles[i+1]['reset'] - 604800)
            if start < stop:
                part = period(cycle, start, stop)
                if part:
                    week['seven_days'].append(part)
                today_start = max(start, midnight.timestamp())
                if today_start < stop:
                    today_part = period(cycle, today_start, stop)
                    if today_part:
                        week['today'].append(today_part)
        return week

    @staticmethod
    def allocate_quota(snapshots, requests):
        """Allocate increases only within uninterrupted relay activity."""
        # A downward correction invalidates earlier increases above the corrected level.
        ceiling = snapshots[-1][1]
        floor = min(snapshots[0][1], ceiling)
        levels = []
        for end, value in reversed(snapshots):
            ceiling = max(floor, min(ceiling, value))
            levels.append((end, ceiling))
        levels.reverse()

        estimates = Counter()
        pending = Counter()
        events = iter(requests)
        event = next(events, None)
        for (start, before), (end, after) in zip(levels, levels[1:]):
            current = Counter()
            while event is not None and event[0] < end:
                if event[0] >= start:
                    current[event[1]] += event[2]
                event = next(events, None)
            # Two missed five-minute polls, an idle interval, or a different
            # quota window breaks the link between calls and the next increase.
            if end - start > 660 or not current:
                pending.clear()
                continue
            pending.update(current)
            if after > before:
                total = sum(pending.values())
                for ip, tokens in pending.items():
                    if ip:
                        estimates[ip] += (after - before) * tokens / total
                pending.clear()
        return estimates


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class Collector:
    def __init__(self, root, store, relay_port=8317, key=None):
        self.root, self.store = Path(root), store
        self.relay_port = relay_port
        self.key = key
        self.owns_endpoint = None
        self.quota_enabled = threading.Event()
        self.quota_changed = threading.Event()
        self.stopped = threading.Event()
        self.opener = build_opener(ProxyHandler({}), NoRedirect())
        self.spool = store.path.parent / 'pending.json'
        self.lock = threading.Lock()

    def api(self, path, body=None, timeout=20):
        if not self.key or not self.owns_endpoint or not self.owns_endpoint():
            raise OSError("未能确认本实例的管理接口")
        data = json.dumps(body).encode() if body is not None else None
        req = Request(f'http://127.0.0.1:{self.relay_port}/v0/management/' + path, data=data,
                      headers={'Authorization': 'Bearer ' + self.key, 'Content-Type': 'application/json'})
        with self.opener.open(req, timeout=timeout) as response:
            return json.load(response)

    def collect(self):
        # Do not drain another batch until the last durable spool has committed.
        with self.lock:
            if self.spool.exists():
                self.store.ingest(json.loads(self.spool.read_text(encoding='utf-8')))
                self.spool.unlink()
            for _ in range(20):
                raw = self.api('usage-queue?count=200')
                if not isinstance(raw, list):
                    raise ValueError('用量队列返回格式异常')
                cleaned = [normalize(item) for item in raw]
                if cleaned:
                    temp = self.spool.with_suffix('.tmp')
                    with temp.open('w', encoding='utf-8') as stream:
                        json.dump(cleaned, stream, ensure_ascii=False)
                        stream.flush()
                        os.fsync(stream.fileno())
                    os.replace(temp, self.spool)
                    self.store.ingest(cleaned)
                    self.spool.unlink()
                    self.store.meta(last_event=now())
                if len(raw) < 200:
                    break
            self.store.meta(queue_last_ok=now(), queue_error='')

    def quota(self):
        files = self.api('auth-files').get('files', [])
        accounts = []
        for index, auth in enumerate(f for f in files if f.get('provider') == 'codex' and not f.get('disabled')):
            headers = {'Authorization': 'Bearer $TOKEN$', 'User-Agent': 'codex-tui/0.149.1', 'Content-Type': 'application/json'}
            credential = self.root / 'auth' / Path(auth['name']).name
            if not self.quota_enabled.is_set() or self.stopped.is_set():
                return
            if credential.is_file():
                account = json.loads(credential.read_text(encoding='utf-8-sig')).get('account_id')
                if account:
                    headers['Chatgpt-Account-Id'] = account
            response = self.api('api-call', {'authIndex': auth['auth_index'], 'method': 'GET',
                                           'url': 'https://chatgpt.com/backend-api/wham/usage', 'header': headers}, timeout=35)
            if response.get('status_code') != 200:
                raise RuntimeError('账号额度查询失败 HTTP ' + str(response.get('status_code')))
            body = response.get('body')
            data = json.loads(body) if isinstance(body, str) else body
            limits = data.get('rate_limit') or {}
            windows = []
            for name in ('primary_window', 'secondary_window'):
                value = limits.get(name)
                if value:
                    windows.append({k: value.get(k) for k in ('used_percent', 'limit_window_seconds', 'reset_at')})
            accounts.append({'name': 'Codex 账号 ' + str(index + 1), 'plan': data.get('plan_type'), 'windows': windows})
        captured = now()
        with self.store.connect() as db:
            db.execute('INSERT OR REPLACE INTO quota VALUES (?,?)', (captured, json.dumps(accounts)))
        self.store.meta(quota_error='')

    def set_quota(self, enabled):
        if enabled:
            self.quota_enabled.set()
        else:
            self.quota_enabled.clear()
        self.store.meta(quota_enabled=int(enabled), quota_error='')
        self.quota_changed.set()

    def run_quota(self):
        while not self.stopped.is_set():
            self.quota_changed.clear()
            if self.quota_enabled.is_set():
                try:
                    self.quota()
                except Exception as exc:
                    self.store.meta(quota_error=type(exc).__name__ + '：额度暂时无法更新')
                    logging.warning('Quota refresh failed: %s', type(exc).__name__)
            self.quota_changed.wait(300)

    def run(self):
        while not self.stopped.is_set():
            try:
                self.collect()
            except Exception as exc:
                self.store.meta(queue_error=type(exc).__name__ + '：采集暂时失败，正在重试')
                logging.warning('Usage collection failed: %s', type(exc).__name__)
            try:
                self.store.import_log(self.root / 'logs' / 'access.log')
                self.store.meta(log_error='')
            except Exception as exc:
                self.store.meta(log_error=type(exc).__name__ + '：请求日志暂时无法读取')
                logging.warning('Log import failed: %s', type(exc).__name__)
            self.stopped.wait(5)


def date_range(query):
    today = datetime.now(TZ).date()
    start = query.get('start', [str(today)])[0]
    end = query.get('end', [start])[0]
    a, b = datetime.strptime(start, '%Y-%m-%d').date(), datetime.strptime(end, '%Y-%m-%d').date()
    if a > b or (b - a).days > 3660:
        raise ValueError('日期范围无效')
    return str(a), str(b)


# Localize the response only. Existing statistics and quota history are never rewritten.
UI_EN = {
    '未知模型': 'Unknown model',
    '历史记录 · 模型未知': 'Unknown model (older records)',
    '等待账号周额度数据': 'Waiting for weekly quota data',
    '当前有多个账号，现有请求记录无法区分各账号的周额度。': 'Several accounts are connected. Requests cannot be attributed to individual quota windows.',
    '等待上游返回完整的周额度窗口': 'Waiting for the provider to report a full weekly window',
    '周额度窗口已切换，等待最新额度快照': 'A new quota window has started. Waiting for a fresh snapshot.',
    '正在等待本周期额度快照': 'Waiting for a snapshot in this cycle',
    '仅允许本机访问': 'Local access only',
    '禁止跨站读取': 'Cross-site access denied',
    '页面不存在': 'Page not found',
    '日期格式或范围无效': 'Invalid date format or range',
    '统计数据暂时不可用': 'Usage data temporarily unavailable',
}


def as_english(report):
    # Only generated labels can change. Preserve user-supplied model identifiers.
    week = report.get('weekly_ip')
    if week and 'message' in week:
        week['message'] = UI_EN.get(week['message'], week['message'])
    for account in (report.get('quota') or {}).get('accounts', []):
        if account.get('name', '').startswith('Codex 账号 '):
            account['name'] = account['name'].replace('Codex 账号 ', 'Codex account ', 1)
    for key, message in [('log_error', 'Request logs temporarily unavailable'),
                         ('queue_error', 'Collection failed. Retrying shortly.'),
                         ('quota_error', 'Quota refresh failed')]:
        if report['meta'].get(key):
            report['meta'][key] = message
    for record in report['models'] + report['recent']:
        if record.get('model') in ('未知模型', '历史记录 · 模型未知'):
            record['model'] = UI_EN[record['model']]
    return report


def make_handler(store, port, relay_port=8317):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def send(self, data, content_type='application/json; charset=utf-8', status=200, filename=None):
            if self.english and isinstance(data, dict) and 'error' in data:
                data['error'] = UI_EN.get(data['error'], data['error'])
            if not isinstance(data, bytes):
                data = json.dumps(data, ensure_ascii=False).encode()
            self.send_response(status)
            self.send_header('Content-Type', content_type)
            self.send_header('Content-Length', str(len(data)))
            self.send_header('Cache-Control', 'no-store')
            self.send_header('X-Content-Type-Options', 'nosniff')
            self.send_header('Content-Security-Policy', "default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'")
            if filename:
                self.send_header('Content-Disposition', f'attachment; filename="{filename}"')
            self.end_headers()
            self.wfile.write(data)

        def do_GET(self):
            url = urlsplit(self.path)
            query = parse_qs(url.query)
            self.english = query.get('lang', ['zh'])[0] == 'en'
            if self.headers.get('Host') not in (f'127.0.0.1:{port}', f'localhost:{port}'):
                return self.send({'error': '仅允许本机访问'}, status=403)
            if self.headers.get('Sec-Fetch-Site') in ('cross-site','same-site') and self.path.startswith('/api/'):
                return self.send({'error': '禁止跨站读取'}, status=403)
            try:
                if url.path in ('/', '/app.js', '/style.css'):
                    file, mime = {'/': ('index.html', 'text/html'), '/app.js': ('app.js', 'text/javascript'), '/style.css': ('style.css', 'text/css')}[url.path]
                    content = (Path(__file__).parent / file).read_bytes()
                    if file == 'index.html':
                        content = content.replace(b'__RELAY_PORT__', str(relay_port).encode())
                    return self.send(content, mime + '; charset=utf-8')
                if url.path in ('/api/stats', '/api/export', '/api/health'):
                    start, end = date_range(query)
                    report = store.report(start, end)
                    if url.path == '/api/health':
                        last = report['meta'].get('queue_last_ok')
                        healthy = bool(last and (datetime.now(TZ) - datetime.fromisoformat(last)).total_seconds() < 30 and not report['meta'].get('queue_error'))
                        return self.send({'service': 'cliproxy-usage-stats', 'ok': healthy, 'last_poll': last})
                    if url.path == '/api/export':
                        output = io.StringIO(newline='')
                        writer = csv.writer(output)
                        writer.writerow(['Date (UTC+8)', 'Requests', 'Failed requests', 'Requests with token data', 'Recorded tokens'] if self.english else
                                        ['日期（北京时间）', '调用次数', '失败次数', '已采集Token的请求数', '已采集Token数'])
                        for row in report['daily']:
                            writer.writerow([row['day'], row['requests'], row['failed'], row['known'], row['total_tokens'] if row['known'] else ''])
                        return self.send(('\ufeff' + output.getvalue()).encode(), 'text/csv; charset=utf-8', filename=f'usage-{start}-{end}.csv')
                    return self.send(as_english(report) if self.english else report)
                self.send({'error': '页面不存在'}, status=404)
            except ValueError:
                self.send({'error': '日期格式或范围无效'}, status=400)
            except (BrokenPipeError, ConnectionResetError):
                pass
            except Exception:
                logging.exception('Dashboard request failed')
                self.send({'error': '统计数据暂时不可用'}, status=500)
    return Handler
