#!/usr/bin/env python3
"""Read-only Linux metrics. Python 3.8+, no pip dependencies."""
import hmac
import ipaddress
import json
import os
import re
import ssl
import sys
import time
from http.server import BaseHTTPRequestHandler, HTTPServer

def cpu_times():
    with open("/proc/stat", encoding="ascii") as handle:
        fields = [int(n) for n in handle.readline().split()[1:9]]
    return fields[3] + fields[4], sum(fields)

def memory_usage():
    counters = {}
    with open("/proc/meminfo", encoding="ascii") as handle:
        for row in handle:
            key, value = row.split(":", 1)
            if key in ("MemTotal", "MemAvailable", "MemFree", "Buffers", "Cached"):
                counters[key] = int(value.split()[0])
    total = counters["MemTotal"]
    available = counters.get("MemAvailable", sum(counters.get(k, 0) for k in ("MemFree", "Buffers", "Cached")))
    return round(100 * (1 - min(available, total) / total), 1)

def mounted_paths():
    # Linux mountinfo reports the mount point in field 5; octal escapes include spaces.
    with open("/proc/self/mountinfo", encoding="utf-8", errors="surrogateescape") as handle:
        return {re.sub(r"\\([0-7]{3})", lambda m: chr(int(m.group(1), 8)), row.split()[4])
                for row in handle if len(row.split()) >= 6}

def disk_usage(path, mounts=None):
    try:
        # A disconnected mount may leave a directory behind: never measure its parent volume.
        if mounts is None:
            mounts = mounted_paths()
        if os.path.normpath(path) not in mounts:
            raise ValueError("mount point unavailable")
        stats = os.statvfs(path)
        capacity = stats.f_blocks * stats.f_frsize
        available = stats.f_bavail * stats.f_frsize
        if capacity < 1 or available < 0 or available > capacity:
            raise ValueError("capacity")
        return dict(path=path, capacity=capacity, available=available, used=round(100 * (1 - available / capacity), 1))
    except (OSError, ValueError):
        return dict(path=path, unavailable=True)

def sample(paths):
    idle, total = cpu_times()
    time.sleep(0.3)
    second_idle, second_total = cpu_times()
    if second_total <= total or second_idle < idle or second_idle-idle > second_total-total:
        raise ValueError("CPU sample unavailable")
    with open("/proc/uptime", encoding="ascii") as handle:
        uptime = int(float(handle.readline().split()[0]))
    try:
        mounts = mounted_paths()
    except OSError:
        mounts = set()
    return dict(cpu=round(100 * (1 - (second_idle-idle)/(second_total-total)), 1), memory=memory_usage(),
                uptime=uptime, disks=[disk_usage(path, mounts) for path in paths])

def settings(env):
    bind = ipaddress.IPv4Address(env.get("INSPECTION_BIND", "127.0.0.1"))
    if bind.is_unspecified or bind.is_multicast or (not bind.is_loopback and not bind.is_private):
        raise ValueError("use an explicit internal IPv4 address")
    port = int(env.get("INSPECTION_AGENT_PORT", "8766"))
    if not 1024 <= port <= 65535:
        raise ValueError("agent port must be between 1024 and 65535")
    name = env.get("INSPECTION_AGENT_HOST", str(bind))
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9.-]{0,252}", name):
        raise ValueError("invalid agent host")
    token = env.get("INSPECTION_AGENT_TOKEN", "")
    if not re.fullmatch(r"[!-~]{32,256}", token):
        raise ValueError("set a high-entropy token of 32–256 ASCII characters")
    paths = json.loads(env.get("INSPECTION_DISKS_JSON", '["/"]'))
    if not isinstance(paths, list) or not 1 <= len(paths) <= 12 or not all(isinstance(p, str) and 1 <= len(p) <= 250 and p.startswith("/") and "\x00" not in p for p in paths) or len(set(paths)) != len(paths):
        raise ValueError("invalid disks: use 1–12 distinct absolute mount paths")
    cert = env.get("INSPECTION_TLS_CERT")
    key = env.get("INSPECTION_TLS_KEY")
    if bool(cert) != bool(key) or (not bind.is_loopback and not cert):
        raise ValueError("TLS certificate and key are required for non-loopback binding")
    return str(bind), port, name, token, paths, cert, key

def handler(hosts, token, paths):
    expected = ("Bearer " + token).encode("ascii")
    class Metrics(BaseHTTPRequestHandler):
        server_version = "InspectionAgent"
        sys_version = ""
        cached = None
        cache_until = 0.0
        def setup(self):
            self.request.settimeout(5)
            super().setup()
        def log_message(self, *args):
            return
        def respond(self, status, body=b""):
            self.send_response(status)
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Content-Type-Options", "nosniff")
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            if body:
                self.wfile.write(body)
        def do_GET(self):
            if self.path != "/metrics":
                return self.respond(404)
            if (len(self.headers.get_all("Host", []))!=1 or self.headers.get("Host", "").lower() not in hosts or self.headers.get("Origin")):
                return self.respond(403)
            supplied_headers = self.headers.get_all("Authorization", [])
            if len(supplied_headers)!=1 or not hmac.compare_digest(supplied_headers[0].encode("iso-8859-1"), expected):
                return self.respond(401)
            try:
                cls = type(self)
                if cls.cached is None or time.monotonic() >= cls.cache_until:
                    cls.cached = json.dumps(sample(paths), ensure_ascii=True).encode("ascii")
                    cls.cache_until = time.monotonic() + 2
            except (OSError, ValueError, KeyError, ZeroDivisionError):
                return self.respond(503)
            return self.respond(200, cls.cached)
        def do_POST(self):
            return self.respond(405)
    return Metrics

class MetricsServer(HTTPServer):
    def get_request(self):
        sock, addr = super().get_request()
        sock.settimeout(5)
        if self.context is not None:
            try:
                sock = self.context.wrap_socket(sock, server_side=True)
            except (ssl.SSLError, OSError):
                sock.close()
                raise
        return sock, addr

def main():
    if sys.platform != "linux":
        raise ValueError("Linux is required")
    bind, port, name, token, paths, cert, key = settings(os.environ)
    allowed = {name.lower() + ":" + str(port), bind + ":" + str(port)}
    if port in (80,443):
        allowed.add(name.lower())
        allowed.add(bind)
    with MetricsServer((bind, port), handler(allowed, token, paths)) as server:
        server.context = None
        if cert:
            ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
            ctx.minimum_version = ssl.TLSVersion.TLSv1_2
            ctx.load_cert_chain(cert, key)
            server.context = ctx
        print("Read-only metrics agent ready on %s:%d" % (bind, port), flush=True)
        server.serve_forever()

if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
    except (OSError, ValueError) as exc:
        print("Agent start failed: %s" % exc, file=sys.stderr)
        sys.exit(1)
