"""Offline end-to-end checks. No GUI, logins, private LAN bindings, or paid requests."""
from __future__ import annotations

import argparse
import base64
from contextlib import contextmanager
import hashlib
from http.client import HTTPConnection
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
from tempfile import TemporaryDirectory
import threading
import time
from unittest.mock import patch
from zipfile import ZipFile

REPO = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(REPO / 'host'))
import gateway
import host

COUNT = 0
FLAGS = subprocess.CREATE_NO_WINDOW


def check(value, name):
    global COUNT
    if not value:
        raise AssertionError(name)
    COUNT += 1
    print('PASS', name, flush=True)


class Echo(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_POST(self):
        n = int(self.headers.get('Content-Length',0))
        self.rfile.read(n)
        if self.path == '/v1/images/generations':
            result = {'data':[{'b64_json':base64.b64encode((REPO/'assets/codex-lan-switcher-icon.png').read_bytes()).decode()}]}
        elif self.path == '/v1/responses':
            self.send_response(200)
            self.send_header('Content-Type','text/event-stream')
            self.end_headers()
            self.wfile.write(b'data: one\n\n')
            self.wfile.flush()
            self.server.ready.wait(4)
            self.wfile.write(b'data: two\n\n')
            return
        else:
            result = {'id':'chatcmpl-demo','object':'chat.completion','created':int(time.time()), 'model':'demo-model',
                      'choices':[{'index':0,'message':{'role':'assistant','content':'ok'},'finish_reason':'stop'}],
                      'usage':{'prompt_tokens':17,'completion_tokens':5,'total_tokens':22}}
        data = json.dumps(result).encode()
        self.send_response(200)
        self.send_header('Content-Type','application/json')
        self.send_header('Content-Length',str(len(data)))
        self.end_headers()
        self.wfile.write(data)


@contextmanager
def running(server):
    if isinstance(server, gateway.Gateway):
        server.owns_endpoint = lambda: True
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    try:
        yield server.server_address[1]
    finally:
        server.shutdown()
        server.server_close()
        thread.join(5)


def fetch(port, path, key=None, body=None, more=None):
    conn = HTTPConnection('127.0.0.1',port,timeout=8)
    try:
        headers = {'Authorization':'Bearer '+key} if key else {}
        if body is not None:
            headers['Content-Type']='application/json'
        headers.update(more or {})
        conn.request('GET' if body is None else 'POST', path, body, headers)
        r=conn.getresponse()
        return r.status, r.read()
    finally:
        conn.close()


def test_bridge(port, settings, mock):
    key = settings['lan_key']
    # Test HTTP transport strictly on loopback. No public or private network listener in tests.
    with patch.object(gateway,'private',lambda ip: ip=='127.0.0.1'), patch.object(gateway,'addresses',lambda:['127.0.0.1']):
        with running(gateway.Gateway('127.0.0.1',0,port,key,settings['local_key'])) as lan:
            check(fetch(lan, '/v1/models', key)[0]==200,'model catalog through gateway')
            check(fetch(lan, '/v1/models', settings['local_key'])[0]==401,'separate LAN secret')
            for path in ('/management.html','/v0/management/auth-files','/api/stats'):
                check(fetch(lan, path, key)[0]==404,'not exposed '+path)
            check(fetch(lan, '/v1/models', key,more={'Origin':'http://example.org'})[0]==403,'browser origins rejected')
            body=json.dumps({'model':'demo-model','messages':[{'role':'user','content':'local-fixture'}]})
            def as_private_device(handler):
                handler.client_address = ('10.0.0.42', handler.client_address[1])
                handler.forward()
            with patch.object(gateway.Bridge,'do_POST',as_private_device):
                status, data=fetch(lan,'/v1/chat/completions',key,body,{'X-Forwarded-For':'203.0.113.77'})
            check(status==200 and json.loads(data)['usage']['total_tokens']==22,'local provider → real relay → bridge')
        with running(gateway.Gateway('127.0.0.1',0,mock.server_port,key,settings['local_key'])) as port:
            conn=HTTPConnection('127.0.0.1',port,timeout=3)
            try:
                conn.request('POST','/v1/responses',iter([b'{',b'}']),{'Authorization':'Bearer '+key},encode_chunked=True)
                r=conn.getresponse()
                check(r.status==200 and r.readline()==b'data: one\n','first SSE event before second is produced')
                mock.ready.set()
                check(r.read()==b'\ndata: two\n\n','chunked request and SSE completion')
            finally:
                conn.close()
    check(not any(gateway.private(ip) for ip in ('0.0.0.0','127.0.0.1','203.0.113.9','::1')),'invalid bind candidates rejected')


def test_cli(client, scratch, mock_port, connection):
    def exe(*args):
        return subprocess.run([client,*args],cwd=scratch,timeout=35,creationflags=FLAGS).returncode
    temporary = scratch/'mock-codex'
    check(exe('--self-test',temporary)==0, 'isolated provider switch and restore')
    check(exe('--self-test',temporary)==39,'self-test refuses existing directories')
    helper = next((temporary/'lan-image-tools').glob('*.exe'))
    output = scratch/'images'
    payload = [dict(jsonrpc='2.0', id=1, method='tools/list'),
               dict(jsonrpc='2.0', id=2, method='tools/call',
                    params={'name':'generate_or_edit_image','arguments':{'prompt':'local-fixture','use_references':False,'size':'auto'}})]
    call = subprocess.run([helper, f'http://127.0.0.1:{mock_port}/v1', output],
                          input=''.join(json.dumps(r)+'\n' for r in payload), text=True, encoding='utf-8',capture_output=True,
                          env=dict(os.environ,CLIPROXY_API_KEY='mock-only'),creationflags=FLAGS,timeout=30)
    tools, response = [json.loads(s)['result'] for s in call.stdout.splitlines()]
    language = os.environ.get('CODEX_LAN_LANGUAGE')
    if language in ('zh','en'):
        description = tools['tools'][0]['description']
        receipt = response['content'][0]['text']
        assert ('Generate one image' if language=='en' else '生图') in description
        assert ('PNG saved and verified' if language=='en' else 'PNG 已保存并回读核对') in receipt
    check(tools['tools'][0]['name']=='generate_or_edit_image','embedded stdio MCP tool list')
    check(not response.get('isError') and any(x['type']=='image' for x in response['content']) and
          next(output.glob('*.png')).read_bytes()==(REPO/'assets/codex-lan-switcher-icon.png').read_bytes(),
          'fixture PNG saved byte-for-byte with preview')
    check(exe('--check-connection',connection)==0 and exe('--probe-connection',connection)==0,'client imports and probes file')
    data=host.read(connection)
    bad=scratch/'invalid.json'
    for name,change in [('public address',dict(base_url='http://203.0.113.8:8317/v1')),
                        ('unexpected field',dict(command='ignored')),('missing key',dict(client_key=''))]:
        host.atomic(bad,dict(data,**change))
        check(exe('--check-connection',bad)==41,'file rejects '+name)
    host.atomic(bad,dict(data,client_key=secrets.token_hex(32)))
    check(exe('--probe-connection',bad)==43,'invalid client key')
    check(exe('--check-connection',bad)==0,'offline syntax check sends no request')


def smoke(work, server, client):
    home=work/'private instance'
    def command(*args, expect=True, target=home):
        result=subprocess.run([server/'runtime/python.exe','-I','-B',server/'host.py','--home',target,*args],
                              capture_output=True,timeout=58,creationflags=FLAGS,cwd=server)
        reply=json.loads(result.stdout)
        if (result.returncode==0)!=expect or reply['ok']!=expect:
            raise RuntimeError(f"failed {args[0]}: {reply.get('error','unexpected success')}")
        return reply

    bundle=command('check')
    check(bundle['installed']==False, 'bundle integrity and clean home')
    check(bundle['version']==host.VERSION and bundle['panel_version']==host.PANEL_VERSION,
          'bundle reports the reviewed host and CPAMC versions')
    check(not home.exists(), 'check did not create state')
    foreign=work/'not empty'
    foreign.mkdir()
    (foreign/'sentinel').write_text('keep')
    command('start',target=foreign,expect=False)
    check([p.name for p in foreign.iterdir()]==['sentinel'],'unrelated directory preserved')
    mock=ThreadingHTTPServer(('127.0.0.1',0), Echo)
    mock.ready=threading.Event()
    with running(mock) as port:
        with socket.socket() as busy:
            busy.bind(('127.0.0.1',0))
            busy.listen()
            command('--relay-port',str(busy.getsockname()[1]),'start',expect=False)
            check(not home.exists(),'occupied port rejected before installation')
        with socket.socket(socket.AF_INET6) as dual:
            dual.setsockopt(socket.IPPROTO_IPV6,socket.IPV6_V6ONLY,1)
            dual.bind(('::1',0))
            dual.listen()
            port6 = dual.getsockname()[1]
            check(not host.available(port6),'IPv6 listener protects corresponding IPv4 port')
        with socket.socket() as a,socket.socket() as b:
            a.bind(('127.0.0.1',0)); b.bind(('127.0.0.1',0))
            relay, dashboard = a.getsockname()[1], b.getsockname()[1]
        s=host.prepare(home,relay,dashboard)
        check(len({s['admin_key'],s['local_key'],s['lan_key'],s['control']})==4,'independent random keys')
        try:
            status=command('start')
            check(status['running'] and status['usage'] and status['api'] and status['models']==0 and not status['lan'],
                  'empty account pool, localhost only, usage ready')
            check(status['panel_version']==host.PANEL_VERSION,'running instance identifies CPAMC version')
            check(command('start')['relay']==relay,'idempotent start')
            check(not host.winports.owns_local(relay,os.getpid()),'foreign listener ownership rejected')
            for path in ('/v1/models','/v0/management/auth-files'):
                check(fetch(relay,path)[0]==401, 'requires credentials '+path)
            check(hashlib.sha256(fetch(relay,'/management.html')[1]).hexdigest()==host.PANEL_SHA, 'pinned management panel')
            check(fetch(dashboard,'/api/health',more={'Host':'example.org'})[0]==403,'statistics host check')
            check(fetch(dashboard,'/api/stats',more={'Sec-Fetch-Site':'cross-site'})[0]==403,'cross-site statistics blocked')
            check(f'127.0.0.1:{relay}/management.html'.encode() in fetch(dashboard,'/')[1],'dashboard follows instance port')
            check(json.loads(fetch(dashboard,'/api/stats')[1])['summary']['requests']==0,'clean statistics store')
            check(fetch(dashboard,'/api/export?lang=en')[1].decode('utf-8-sig').startswith('Date (UTC+8),Requests,')
                  and fetch(dashboard,'/api/export?lang=zh')[1].decode('utf-8-sig').startswith('日期（北京时间）,'),
                  'CSV headings follow the requested language')
            check(json.loads(fetch(dashboard,'/api/stats?lang=en&start=invalid')[1])['error']=='Invalid date format or range',
                  'dashboard reports date errors in English')
            command('lan','0.0.0.0',expect=False)
            command('export',work/'no-export.json',expect=False)
            check(not (work/'no-export.json').exists(), 'no LAN export when disabled')
            check(command('quota','on')['quota'] and not command('quota','off')['quota'], 'optional quota toggle with empty pool')
            command('rotate')
            new=host.read(home/'private.json')
            check(s['lan_key']!=new['lan_key'] and all(s[k]==new[k] for k in ('admin_key','local_key','control')),
                  'rotate LAN credential only')
            command('stop')
            check(not command('status')['running'], 'confirmed first shutdown')
            # Emulate the cached static file left by an earlier install.
            (home/'core/static/management.html').write_text('previous panel',encoding='utf-8')
            cfg=home/'core/config.yaml'
            with cfg.open('a', encoding='utf-8') as f:
                f.write(f'''
api-keys:
  openai-compatibility:
    - name: "fixture"
      base-url: "http://127.0.0.1:{port}/v1"
      keys:
        - api-key: "mock-only"
          proxy-url: "direct"
      models:
        - name: "demo-model"
          alias: "demo-model"
''')
            status=command('start')
            check(status['models']>0 and status['usage'], 'model list after adding offline provider')
            check(hashlib.sha256(fetch(relay,'/management.html?v='+host.PANEL_VERSION)[1]).hexdigest()==host.PANEL_SHA
                  and host.read(home/'private.json')==new,'refresh stale CPAMC on restart without replacing keys')
            path=work/'device connection.json'
            command('local',path)
            command('local',path,expect=False)
            link=host.read(path)
            check(set(link)=={'format','base_url','client_key'} and link['client_key']==s['local_key'],
                  'private connection schema, no overwrite')
            test_cli(client,work,port,path)
            test_bridge(relay,new,mock)
            for _ in range(19):
                report=json.loads(fetch(dashboard,'/api/stats')[1])
                if report['summary']['known'] and any(c['ip'] for c in report['clients']):
                    break
                time.sleep(.55)
            check(report['summary']['requests']==1 and report['summary']['total_tokens']==22,'queue and log reconcile to one request')
            check(len(report['clients'])==1 and report['clients'][0]['ip']=='10.0.0.42','gateway device IP, not supplied forwarding headers')
            check(b',1,0,1,22' in fetch(dashboard,'/api/export')[1],'CSV matches API')
            check(fetch(dashboard,'/api/export?lang=en')[1].splitlines()[1:]==fetch(dashboard,'/api/export?lang=zh')[1].splitlines()[1:]
                  and json.loads(fetch(dashboard,'/api/stats?lang=en')[1])['summary']==report['summary'],
                  'same usage totals and CSV data in both languages')
            check(fetch(dashboard,'/api/stats?start=invalid')[0]==400,'date validation')
            for p in [*list((home/'data').glob('*')),*list((home/'logs').glob('*'))]:
                if p.is_file():
                    check(not any(v.encode() in p.read_bytes() for v in (s['admin_key'],new['lan_key'],s['local_key'],'local-fixture','mock-only')),
                          'no prompt or credential in '+p.name)
        finally:
            command('stop')
        check(not command('status')['running'] and host.available(relay) and host.available(dashboard),'clean shutdown and ports released')


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--host',type=Path,help='Extracted host directory')
    parser.add_argument('--client',type=Path,help='Extracted client EXE')
    args=parser.parse_args()
    (REPO/'out').mkdir(exist_ok=True)
    with TemporaryDirectory(dir=REPO/'out',prefix='offline-test-') as folder:
        work=Path(folder)
        if not args.host or not args.client:
            for role in ('Host','Client'):
                with ZipFile(REPO/f'dist/CodexLan{role}-v2.8.2-win-x64.zip') as archive:
                    archive.extractall(work/role)
        smoke(work, (args.host or work/'Host').resolve(),(args.client or work/'Client/CodexLanSwitcher.exe').resolve())
    print('Verified', COUNT, 'checks')

