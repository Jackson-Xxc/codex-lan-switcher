"""Windows listener inventory. A successful bind alone doesn't exclude an IPv6 dual-stack service."""
import ctypes
from ctypes import wintypes
import socket
import struct

_table = ctypes.WinDLL('iphlpapi').GetExtendedTcpTable
_table.argtypes = (ctypes.c_void_p, ctypes.POINTER(wintypes.DWORD), wintypes.BOOL,
                   wintypes.ULONG, ctypes.c_int, wintypes.ULONG)
_table.restype = wintypes.DWORD


def listeners():
    # TCP_TABLE_OWNER_PID_LISTENER returns MIB_TCP[6]ROW_OWNER_PID, not connection history.
    rows = set()
    for family, stride, addr_at, addr_len, port_at in ((socket.AF_INET, 24, 4, 4, 8),
                                                       (socket.AF_INET6, 56, 0, 16, 20)):
        size = wintypes.DWORD(16384)
        for _ in range(5):
            buffer = ctypes.create_string_buffer(size.value)
            status = _table(buffer, ctypes.byref(size), False, family, 3, 0)
            if status == 122:  # ERROR_INSUFFICIENT_BUFFER
                continue
            if status:
                raise ctypes.WinError(status)
            count, = struct.unpack_from('<I', buffer)
            if 4 + count * stride > len(buffer):
                raise OSError('Unexpected TCP listener table size')
            for i in range(count):
                start = 4 + i * stride
                addr = start + addr_at
                ip = socket.inet_ntop(family, buffer[addr:addr+addr_len])
                port, = struct.unpack_from('>H', buffer, start + port_at)
                pid, = struct.unpack_from('<I', buffer, start + stride - 4)
                rows.add((ip, port, pid))
            break
        else:
            raise OSError('Unstable TCP listener table')
    return rows


def owns_local(port, pid):
    owners = {(ip, owner) for ip, number, owner in listeners()
              if number == port and ip in ('127.0.0.1','0.0.0.0','::','::1')}
    return owners == {('127.0.0.1', pid)}

