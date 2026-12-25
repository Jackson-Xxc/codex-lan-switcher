"""Restricted HTTP bridge for the optional, explicitly selected private IPv4 interface."""
from __future__ import annotations

from http.client import HTTPConnection, HTTPException
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from ipaddress import IPv4Address, IPv4Network
import re
import secrets
import socket
import threading

PRIVATE = tuple(map(IPv4Network, ('10.0.0.0/8', '172.16.0.0/12', '192.168.0.0/16')))
POST_ROUTES = frozenset(('/v1/responses', '/v1/responses/compact', '/v1/chat/completions',
                         '/v1/completions', '/v1/messages', '/v1/images/generations', '/v1/images/edits'))
PASS = frozenset(('accept', 'content-type', 'content-encoding', 'user-agent', 'openai-beta',
                  'session_id', 'conversation_id', 'version', 'originator', 'x-codex-turn-metadata',
                  'x-codex-turn-state', 'x-client-request-id', 'x-codex-beta-features'))
LIMIT = 64 * 1024 * 1024


def private(addr):
    try:
        ip = IPv4Address(addr)
        return any(ip in network for network in PRIVATE)
    except ValueError:
        return False


def addresses():
    return sorted(set(ip for ip in socket.gethostbyname_ex(socket.gethostname())[2] if private(ip)))


class Bridge(BaseHTTPRequestHandler):
    # Never relay arbitrary destinations, admin pages, forwarded identities, cookies or hop-by-hop fields.
    protocol_version = 'HTTP/1.1'
    server_version = 'LAN'
    sys_version = ''
    timeout = 35

    def log_message(self, *_):
        pass

    def reject(self, status):
        self.close_connection = True
        self.send_response(status)
        self.send_header('Connection', 'close')
        self.send_header('Content-Length', '0')
        self.end_headers()

    def read_body(self):
        lengths = self.headers.get_all('Content-Length') or []
        encodings = self.headers.get_all('Transfer-Encoding') or []
        if encodings:
            if lengths or len(encodings) != 1 or encodings[0].lower() != 'chunked':
                raise ValueError
            data = bytearray()
            for _ in range(131072):
                size = self.rfile.readline(64)
                if not re.fullmatch(rb'[0-9a-fA-F]{1,12}\r\n', size):
                    raise ValueError
                n = int(size, 16)
                if len(data) + n > LIMIT:
                    raise OverflowError
                if not n:
                    if self.rfile.read(2) != b'\r\n':
                        raise ValueError
                    return data
                data.extend(self.rfile.read(n))
                if self.rfile.read(2) != b'\r\n':
                    raise ValueError
            raise ValueError
        if not lengths:
            return None
        if len(lengths) != 1 or not re.fullmatch('[0-9]{1,12}', lengths[0]):
            raise ValueError
        n = int(lengths[0])
        if n > LIMIT:
            raise OverflowError
        data = self.rfile.read(n)
        if len(data) != n:
            raise ValueError
        return data

    def forward(self):
        self.close_connection = True
        path, _, query = self.path.partition('?')
        if self.command == 'GET':
            if path != '/v1/models' or (query and not re.fullmatch(r'client_version=[0-9.]{1,32}', query)):
                return self.reject(404)
        elif path not in POST_ROUTES or query:
            return self.reject(404)
        if self.headers.get('Origin') or self.headers.get('Upgrade') or self.headers.get('Sec-Fetch-Site'):
            return self.reject(403)
        keys = self.headers.get_all('Authorization') or []
        if len(keys) != 1 or not keys[0].isascii() or not secrets.compare_digest(keys[0], 'Bearer ' + self.server.lan_key):
            return self.reject(401)
        try:
            body = self.read_body()
        except OverflowError:
            return self.reject(413)
        except (ValueError, OSError):
            return self.reject(400)
        if (self.command == 'GET' and body) or (self.command == 'POST' and not body):
            return self.reject(400)
        headers = {k: v for k, v in self.headers.items() if k.lower() in PASS}
        if any('\n' in v or '\r' in v for v in headers.values()):
            return self.reject(400)
        headers.update({'Authorization': 'Bearer ' + self.server.local_key, 'Accept-Encoding': 'identity',
                        'X-Forwarded-For': self.client_address[0], 'X-Real-IP': self.client_address[0],
                        'Connection': 'close'})
        if not self.server.owns_endpoint or not self.server.owns_endpoint():
            return self.reject(503)
        core = HTTPConnection('127.0.0.1', self.server.core_port, timeout=330)
        started = False
        try:
            core.request(self.command, self.path, body=body, headers=headers)
            result = core.getresponse()
            started = True
            self.send_response(result.status)
            for k, value in result.getheaders():
                if k.lower() in ('content-type','content-encoding','retry-after','x-request-id',
                                  'x-codex-turn-state','openai-version') and '\r' not in value and '\n' not in value:
                    self.send_header(k, value)
            self.send_header('X-Content-Type-Options', 'nosniff')
            self.send_header('Cache-Control', 'no-store')
            self.send_header('Connection', 'close')
            self.send_header('Transfer-Encoding', 'chunked')
            self.end_headers()
            # HTTPResponse.read1 preserves SSE first-byte latency even on long streams.
            while chunk := result.read1(64 * 1024):
                self.wfile.write(b'%x\r\n' % len(chunk) + chunk + b'\r\n')
            if result.length in (None, 0):
                self.wfile.write(b'0\r\n\r\n')
        except (OSError, HTTPException):
            if not started:
                self.reject(502)
        finally:
            core.close()

    do_POST = do_GET = forward


class Gateway(ThreadingHTTPServer):
    allow_reuse_address = False
    daemon_threads = True

    def __init__(self, host, port, core_port, lan_key, local_key):
        if not private(host) or host not in addresses():
            raise ValueError('请选择当前主机的私有 IPv4 地址。')
        self.core_port, self.lan_key, self.local_key = core_port, lan_key, local_key
        self.owns_endpoint = None
        self.slots = threading.BoundedSemaphore(16)
        super().__init__((host, port), Bridge)

    def verify_request(self, request, client_address):
        return private(client_address[0])

    def process_request(self, request, client_address):
        if self.slots.acquire(blocking=False):
            try:
                return super().process_request(request, client_address)
            except Exception:
                self.slots.release()
                raise
        self.shutdown_request(request)

    def process_request_thread(self, request, client_address):
        try:
            super().process_request_thread(request, client_address)
        finally:
            self.slots.release()

    def handle_error(self, *_):
        # Do not log headers, request bodies or exception representations.
        pass

