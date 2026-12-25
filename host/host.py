"""One per-user, on-demand instance. Public CLI output never includes credentials."""
from __future__ import annotations

import argparse
import ctypes
from ctypes import wintypes as win
from datetime import datetime
import hashlib
from http.client import HTTPConnection, HTTPException
from http.server import ThreadingHTTPServer
import json
import logging
from logging.handlers import RotatingFileHandler
from multiprocessing import AuthenticationError
from multiprocessing.connection import Client, Listener
import msvcrt
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import gateway
import winports
from usage import server as stats

VERSION = '2.8.2'
CORE_SHA = '46a65b26f63b013087af8e00924fedf2c3e1cf3b909d133dbc7dd7996eabe1c8'
PANEL_VERSION = '1.29.9'
PANEL_SHA = '63930daf9177d0796772922d5192db6db75cada7b6415b529a4a21c0fb5e675a'
DEFAULT_HOME = Path(os.environ['LOCALAPPDATA']) / 'CodexLanSwitcher' / 'Host'
PYTHON = HERE / 'runtime/python.exe'
CORE = HERE / 'core/cli-proxy-api.exe'
PANEL = HERE / 'core/management.html'


# Translate at the CLI boundary so a running instance can serve either console language.
def language():
    choice = os.environ.get('CODEX_LAN_LANGUAGE')
    if choice in ('en', 'zh'):
        return choice
    try:
        choice = (DEFAULT_HOME.parent / 'language.txt').read_text(encoding='utf-8-sig').strip()
        if choice in ('en', 'zh'):
            return choice
    except (OSError, ValueError):
        pass
    return 'zh' if ctypes.windll.kernel32.GetUserDefaultUILanguage() & 0x3ff == 4 else 'en'


ERRORS_EN = {
    "组件缺失或校验失败，请重新解压完整主机包。": "Host files failed verification. Extract the complete host ZIP again.",
    "主机包不完整，请先全部解压。": "Incomplete host package. Extract all files first.",
    "端口冲突或无效。请为新实例指定两个不同的空闲端口（1024–65535）。": "Port invalid or already in use. Choose two different free ports between 1024 and 65535 for a new instance.",
    "目标目录已存在且不属于本工具，未写入。请选择新的数据目录。": "The folder belongs to another application. No files changed. Select a new data folder.",
    "实例信息损坏。请恢复原备份，工具不会覆盖密钥。": "Instance settings are damaged. Restore the original backup. Existing keys were left intact.",
    "原配置缺失，请先恢复备份。": "The original configuration is missing. Restore a backup first.",
    "既有实例保留原端口，请勿在启动时覆盖。": "Existing instances keep their ports. Do not override the ports at startup.",
    "无法建立进程监管，未启动中转。请在普通 Windows 用户环境运行。": "Process supervision is unavailable. Run the host under a standard Windows user account.",
    "后台没有及时响应，请稍后刷新。": "The service did not respond in time. Refresh shortly.",
    "本实例端口已被占用，未修改或结束其他服务。": "A port is in use. No other services were changed or stopped.",
    "中转程序已退出，请检查端口和本实例配置。": "Relay exited. Check the ports and instance settings.",
    "本机管理接口未就绪，请检查端口、管理密码和配置。": "The local management API is not ready. Check the ports, admin key and configuration.",
    "未知操作。": "Unknown action.",
    "操作未完成。请检查所选私有地址、端口和目录权限。": "Action failed. Check your private IP address, ports and folder permissions.",
    "主进程异常退出。请检查本实例配置后再启动。": "The core exited unexpectedly. Check the instance settings before starting again.",
    "启动失败，请检查本地权限与完整性。": "Startup failed. Check local permissions and file integrity. ",
    "启动超时，请确认组件完整并检查端口。": "Startup timed out. Check the package contents and ports.",
    "请先启动主机。": "Start the host first.",
    "主机未运行。": "Host is not running.",
    "请先在主机上选择网卡并开启局域网。": "Select an adapter and enable LAN access on the host first.",
    "请在本机选择一个不存在的 .json 文件。": "Choose a new local file name ending in .json.",
    "主机未启动或正在退出，请稍后再试。": "The host has not started or is shutting down. Try again shortly.",
    "仍在等待退出，请稍后再次检查状态。": "Shutdown is still in progress. Check the status again shortly.",
    "操作失败，请检查安装包、实例配置和访问权限。": "Operation failed. Check the installation, instance settings and permissions. ",
    "请选择当前主机的私有 IPv4 地址。": "Select a private IPv4 address on this host."
}


def localized_error(error):
    if language() == 'en':
        for prefix, translated in ERRORS_EN.items():
            if error.startswith(prefix):
                return translated + error[len(prefix):]
    return error


class UserError(Exception):
    pass


def atomic(path, data):
    tmp = path.with_name('.' + path.name + '.' + secrets.token_hex(6))
    try:
        with tmp.open('x', encoding='utf-8') as f:
            json.dump(data, f, ensure_ascii=False, indent=2)
            f.flush()
            os.fsync(f.fileno())
        os.replace(tmp, path)
    finally:
        tmp.unlink(missing_ok=True)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def check_bundle():
    for path, digest in [(CORE, CORE_SHA), (PANEL, PANEL_SHA)]:
        if not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise UserError('组件缺失或校验失败，请重新解压完整主机包。')
    for name in ('runtime/python.exe', 'usage/index.html', 'usage/style.css', 'usage/app.js'):
        if not (HERE / name).is_file():
            raise UserError('主机包不完整，请先全部解压。')


def available(port):
    if not 1024 <= port <= 65535:
        return False
    if any(number == port for _,number,_ in winports.listeners()):
        return False
    with socket.socket() as test:
        test.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        try:
            test.bind(('127.0.0.1', port))
            return True
        except OSError:
            return False


def choose_port(explicit, default, exclude=None):
    for port in [explicit] if explicit is not None else [default, default+10000, default+20000, default+30000, default+40000]:
        if port != exclude and available(port):
            return port
    raise UserError('端口冲突或无效。请为新实例指定两个不同的空闲端口（1024–65535）。')


def prepare(home, relay=None, dashboard=None):
    # Keep configuration and auth outside the portable bundle, including after upgrades.
    if home.exists():
        if not (home / 'private.json').is_file():
            raise UserError('目标目录已存在且不属于本工具，未写入。请选择新的数据目录。')
        try:
            s = read(home / 'private.json')
            if s['schema'] != 1 or not all(len(s[k]) == 64 for k in ('local_key','admin_key','lan_key','control')):
                raise ValueError
        except (ValueError, KeyError, TypeError):
            raise UserError('实例信息损坏。请恢复原备份，工具不会覆盖密钥。')
        if not (home / 'core/config.yaml').is_file():
            raise UserError('原配置缺失，请先恢复备份。')
        if any(v is not None and v != s[k] for v, k in [(relay,'relay'),(dashboard,'dashboard')]):
            raise UserError('既有实例保留原端口，请勿在启动时覆盖。')
        return s
    relay = choose_port(relay, 8317)
    dashboard = choose_port(dashboard, 8318, relay)
    s = dict(schema=1, relay=relay, dashboard=dashboard, quota=False,
             **{k:secrets.token_hex(32) for k in ('local_key','admin_key','lan_key','control')})
    home.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=home.parent, prefix='.lan-init-') as d:
        stage = Path(d) / 'stage'
        for folder in ('core/static','auth','logs','data'):
            (stage / folder).mkdir(parents=True)
        config = f"""config-version: 8
server:
  host: "127.0.0.1"
  port: {relay}
  trusted-proxies: ["127.0.0.1"]
management:
  allow-remote: false
  secret-key: "{s['admin_key']}"
  disable-auto-update-panel: true
access:
  api-keys:
    - "{s['local_key']}"
oauth:
  auth-dir: {json.dumps((home / 'auth').as_posix(), ensure_ascii=False)}
requests:
  streaming:
    keepalive-seconds: 15
    bootstrap-retries: 1
observability:
  logs:
    request-log: false
    logging-to-file: false
    error-logs-max-files: 1
  usage:
    usage-statistics-enabled: true
    redis-usage-queue-retention-seconds: 3600
"""
        (stage / 'core/config.yaml').write_text(config, encoding='utf-8')
        atomic(stage / 'private.json', s)
        stage.rename(home)
    return s


def put_in_job():
    """The job contains this supervisor and its future child only. The last handle closes on exit."""
    class BasicLimits(ctypes.Structure):
        _fields_ = [('per_process', ctypes.c_int64), ('per_job', ctypes.c_int64),
                    ('flags', win.DWORD), ('working_min', ctypes.c_size_t), ('working_max', ctypes.c_size_t),
                    ('count', win.DWORD), ('mask', ctypes.c_size_t), ('priority', win.DWORD), ('order', win.DWORD)]

    class Limits(ctypes.Structure):
        _fields_ = [('basic', BasicLimits), ('io', ctypes.c_uint64 * 6), ('memory', ctypes.c_size_t * 4)]

    k = ctypes.WinDLL('kernel32', use_last_error=True)
    k.CreateJobObjectW.restype = win.HANDLE
    k.GetCurrentProcess.restype = win.HANDLE
    k.SetInformationJobObject.argtypes = [win.HANDLE, ctypes.c_int, ctypes.c_void_p, win.DWORD]
    k.AssignProcessToJobObject.argtypes = [win.HANDLE, win.HANDLE]
    job = k.CreateJobObjectW(None, None)
    limits = Limits()
    limits.basic.flags = 0x2000  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    if not job or not k.SetInformationJobObject(job, 9, ctypes.byref(limits), ctypes.sizeof(limits)) or \
            not k.AssignProcessToJobObject(job, k.GetCurrentProcess()):
        raise UserError('无法建立进程监管，未启动中转。请在普通 Windows 用户环境运行。')
    return job


def log_access(stream, home):
    # Reduce stdout to the small allow-list used for IP attribution; discard all other text.
    out = RotatingFileHandler(home / 'logs/access.log', maxBytes=8_000_000, backupCount=2, encoding='utf-8')
    try:
        for raw in stream:
            line = raw.decode('utf-8', 'replace').strip()
            match = stats.LOG_RE.match(line)
            if not match or match['path'] not in stats.INFERENCE:
                continue
            ip, rid = match['ip'].strip(), match['rid']
            if not (gateway.private(ip) or ip in ('127.0.0.1', '::1')):
                ip = ''
            if not rid.replace('-', '').isalnum() or len(rid)>40:
                rid = '--------'
            # The proxy timestamps its access log in the Windows local timezone.
            stamp = datetime.strptime(match['time'], '%Y-%m-%d %H:%M:%S').astimezone(stats.TZ)
            msg = (f"[{stamp:%Y-%m-%d %H:%M:%S}] [{rid}] [gin_logger.go:0] {match['status']} | - | "
                   f"{ip} | {match['method']} \"{match['path']}\"")
            out.emit(logging.LogRecord('access', logging.INFO, '', 0, msg, (), None))
    finally:
        out.close()


def local_json(port, key, path, timeout=3):
    conn = HTTPConnection('127.0.0.1', port, timeout=timeout)
    try:
        headers = {'Authorization':'Bearer ' + key} if key else {}
        conn.request('GET', path, headers=headers)
        response = conn.getresponse()
        if response.status != 200:
            raise ValueError
        return json.loads(response.read(8*1024*1024))
    finally:
        conn.close()


def pipe_name(home):
    name = hashlib.sha256(str(home).casefold().encode()).hexdigest()[:24]
    return r'\\.\pipe\CodexLanHost-' + name


def rpc(home, s, cmd, value=''):
    try:
        with Client(pipe_name(home), family='AF_PIPE', authkey=bytes.fromhex(s['control'])) as conn:
            conn.send_bytes(json.dumps([cmd,value]).encode())
            if not conn.poll(12):
                raise UserError('后台没有及时响应，请稍后刷新。')
            return json.loads(conn.recv_bytes(16384))
    except (OSError, EOFError):
        return None


def daemon(fn, *args):
    t = threading.Thread(target=fn, args=args, daemon=True)
    t.start()
    return t


class Service:
    def __init__(self, home, s):
        self.home, self.s = home, s
        self.bridge = self.core = self.collector = self.web = None
        self.stop = threading.Event()

    def launch(self):
        h, s = self.home, self.s
        if not available(s['relay']) or not available(s['dashboard']):
            raise UserError('本实例端口已被占用，未修改或结束其他服务。')
        self.job = put_in_job()
        self.web = ThreadingHTTPServer(('127.0.0.1', s['dashboard']), stats.BaseHTTPRequestHandler, bind_and_activate=False)
        self.web.allow_reuse_address = False
        self.web.server_bind()
        self.web.server_activate()
        store = stats.Store(h / 'data/usage.sqlite3')
        self.web.RequestHandlerClass = stats.make_handler(store, s['dashboard'], s['relay'])
        panel = h / 'core/static/management.html'
        if not panel.exists() or hashlib.sha256(panel.read_bytes()).hexdigest() != PANEL_SHA:
            shutil.copyfile(PANEL, panel)
        # Do not inherit credentials, discovery parameters or a different provider from the caller.
        env = {k:v for k,v in os.environ.items() if k.upper() in {
            'SYSTEMROOT','WINDIR','SYSTEMDRIVE','PROGRAMDATA','PROGRAMFILES','LOCALAPPDATA','APPDATA',
            'USERPROFILE','TEMP','TMP','COMSPEC','NUMBER_OF_PROCESSORS','PROCESSOR_ARCHITECTURE'}}
        env['PATH'] = os.path.join(env['SYSTEMROOT'],'System32')
        env['MANAGEMENT_STATIC_PATH'] = str(panel.parent)
        self.core = subprocess.Popen([CORE, '-local-model', '-config', h/'core/config.yaml'],
                cwd=h/'core', env=env, creationflags=subprocess.CREATE_NO_WINDOW,
                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
        daemon(log_access, self.core.stdout, h)
        self.collector = stats.Collector(h, store, s['relay'], s['admin_key'])
        self.collector.owns_endpoint = self.owns_endpoint
        for attempt in range(75):
            if self.core.poll() is not None:
                raise UserError('中转程序已退出，请检查端口和本实例配置。')
            try:
                if not self.owns_endpoint():
                    time.sleep(0.16)
                    continue
                self.collector.api('auth-files', timeout=1)
                self.collector.collect()
                break
            except (OSError, ValueError, HTTPException):
                time.sleep(0.16)
        else:
            raise UserError('本机管理接口未就绪，请检查端口、管理密码和配置。')
        self.collector.set_quota(s['quota'])
        daemon(self.collector.run)
        daemon(self.collector.run_quota)
        daemon(self.web.serve_forever, 0.2)
        self.listening = True

    def owns_endpoint(self):
        return self.core.poll() is None and winports.owns_local(self.s['relay'], self.core.pid)

    def report(self):
        s = self.s
        healthy, count, ready = False, 0, False
        try:
            healthy = local_json(s['dashboard'], None, '/api/health')['ok']
            if not self.owns_endpoint():
                raise OSError('Relay ownership changed')
            models = local_json(s['relay'], s['local_key'], '/v1/models?client_version=0.177.1')
            count = len(models.get('models') or models.get('data') or [])
            ready = True
        except (OSError, ValueError, HTTPException, KeyError, AttributeError):
            pass
        try:
            ips = gateway.addresses()
        except OSError:
            ips = []
        return dict(ok=True, running=True, version=VERSION, panel_version=PANEL_VERSION,
                    relay=s['relay'], dashboard=s['dashboard'],
                    models=count, api=ready, usage=healthy, quota=s['quota'], addresses=ips,
                    lan=self.bridge.server_address[0] if self.bridge else '')

    def close_bridge(self):
        if self.bridge:
            self.bridge.shutdown()
            self.bridge.server_close()
            self.bridge = None

    def handle(self, cmd, value):
        s = self.s
        if cmd == 'stop':
            return dict(ok=True, running=False)
        if cmd == 'lan':
            if value == 'off':
                self.close_bridge()
            elif not self.bridge or value != self.bridge.server_address[0]:
                new = gateway.Gateway(value, s['relay'], s['relay'], s['lan_key'], s['local_key'])
                new.owns_endpoint = self.owns_endpoint
                self.close_bridge()
                self.bridge = new
                daemon(new.serve_forever, 0.2)
        elif cmd == 'rotate':
            changed = dict(s, lan_key=secrets.token_hex(32))
            atomic(self.home/'private.json', changed)
            self.s = changed
            if self.bridge:
                self.bridge.lan_key = changed['lan_key']
        elif cmd == 'quota' and value in ('on','off'):
            changed = dict(s, quota=value=='on')
            atomic(self.home/'private.json', changed)
            self.s = changed
            self.collector.set_quota(self.s['quota'])
        elif cmd not in ('status','start'):
            raise UserError('未知操作。')
        return self.report()

    def control(self):
        with Listener(pipe_name(self.home), family='AF_PIPE', authkey=bytes.fromhex(self.s['control'])) as listener:
            while not self.stop.is_set():
                try:
                    with listener.accept() as conn:
                        if not conn.poll(4):
                            continue
                        cmd, value = json.loads(conn.recv_bytes(1024))
                        try:
                            reply = self.handle(cmd, value)
                        except (OSError, ValueError, UserError):
                            reply = dict(ok=False, error='操作未完成。请检查所选私有地址、端口和目录权限。')
                        conn.send_bytes(json.dumps(reply).encode())
                        if cmd=='stop':
                            self.stop.set()
                            return
                except (OSError, EOFError, ValueError, AuthenticationError):
                    continue

    def run(self):
        try:
            self.launch()
            controller = daemon(self.control)
            while not self.stop.wait(0.35):
                if not self.owns_endpoint() or not controller.is_alive():
                    raise UserError('主进程异常退出。请检查本实例配置后再启动。')
        finally:
            self.close_bridge()
            if self.collector:
                self.collector.stopped.set()
                self.collector.quota_changed.set()
            if self.web:
                if getattr(self,'listening',False):
                    self.web.shutdown()
                self.web.server_close()
            if self.core and self.core.poll() is None:
                try:
                    self.collector.collect()
                except Exception:
                    pass
                self.core.terminate()
                self.core.wait(timeout=5)


def stopped(home):
    try:
        with (home/'instance.lock').open('a+b') as lock:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
            return True
    except OSError:
        return False


def serve(home, s):
    with (home/'instance.lock').open('a+b') as lock:
        lock.seek(0)
        try:
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            return
        try:
            Service(home,s).run()
        except Exception as e:
            message = str(e) if isinstance(e,UserError) else '启动失败，请检查本地权限与完整性。' + type(e).__name__
            atomic(home/'last-error.json', {'error':message, 'stage':'host'})
            raise


def start(home, s):
    if running := rpc(home, s, 'status'):
        return running
    (home/'last-error.json').unlink(missing_ok=True)
    child = subprocess.Popen([PYTHON, '-I', '-B', HERE/'host.py', '--home', home, '_serve'],
                        cwd=HERE, creationflags=subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP,
                        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        deadline = time.monotonic()+36
        while time.monotonic()<deadline:
            if result := rpc(home, s, 'status'):
                return result
            if child.poll() is not None and stopped(home):
                break
            time.sleep(0.2)
    except BaseException:
        if child.poll() is None:
            child.terminate()
        raise
    if child.poll() is None:
        child.terminate()
        child.wait(timeout=5)
    if (home/'last-error.json').is_file():
        raise UserError(read(home/'last-error.json')['error'])
    raise UserError('启动超时，请确认组件完整并检查端口。')


def main():
    parser = argparse.ArgumentParser(description='Codex LAN Host · Windows x64')
    parser.add_argument('--home', type=Path, default=DEFAULT_HOME)
    parser.add_argument('--relay-port', type=int)
    parser.add_argument('--stats-port', type=int)
    parser.add_argument('command', choices=['check','start','status','stop','lan','rotate','quota','export','local','_serve'])
    parser.add_argument('value', nargs='?', default='')
    args = parser.parse_args()
    home = args.home.resolve()
    cmd = args.command
    if cmd == 'check':
        check_bundle()
        return dict(ok=True, version=VERSION, panel_version=PANEL_VERSION, installed=(home/'private.json').is_file())
    if cmd in ('start','_serve'):
        check_bundle()
        s = prepare(home, args.relay_port, args.stats_port)
        if cmd=='_serve':
            serve(home,s)
            return
        return start(home,s)
    if not (home/'private.json').is_file():
        if cmd in ('stop','status'):
            return dict(ok=True, running=False)
        raise UserError('请先启动主机。')
    s = read(home/'private.json')
    if cmd in ('local','export'):
        current = rpc(home, s, 'status')
        if not current or not current.get('running'):
            raise UserError('主机未运行。')
        ip = '127.0.0.1' if cmd=='local' else current['lan']
        if not ip:
            raise UserError('请先在主机上选择网卡并开启局域网。')
        path = Path(args.value).resolve()
        if path.suffix.lower() != '.json' or str(path).startswith('\\\\') or path.exists():
            raise UserError('请在本机选择一个不存在的 .json 文件。')
        key = s['local_key' if cmd=='local' else 'lan_key']
        with path.open('x',encoding='utf-8') as f:
            json.dump(dict(format='codex-lan-v1',base_url=f"http://{ip}:{s['relay']}/v1",client_key=key),f,indent=2)
        return dict(ok=True, exported=True)
    reply = rpc(home, s, cmd, args.value)
    if not reply:
        if cmd in ('status','stop') and stopped(home):
            return dict(ok=True, running=False)
        raise UserError('主机未启动或正在退出，请稍后再试。')
    if cmd=='stop':
        for _ in range(100):
            if stopped(home):
                return reply
            time.sleep(.1)
        raise UserError('仍在等待退出，请稍后再次检查状态。')
    return reply


if __name__ == '__main__':
    if sys.stdout:
        sys.stdout.reconfigure(encoding='utf-8')
    try:
        result = main()
    except Exception as exc:
        result = dict(ok=False,error=str(exc) if isinstance(exc,UserError) else
                      '操作失败，请检查安装包、实例配置和访问权限。' + type(exc).__name__)
    if result is not None:
        if 'error' in result:
            result['error'] = localized_error(result['error'])
        print(json.dumps(result, ensure_ascii=True),flush=True)
        sys.exit(0 if result['ok'] else 1)

