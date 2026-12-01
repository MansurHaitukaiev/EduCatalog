#!/usr/bin/env python3
"""Concurrent material version uploads on an ISOLATED EduCatalog API (port 5091).

Creates one disposable DRAFT material in an isolated test database, launches
pairs of simultaneous TXT uploads, and checks version numbering and file bytes.
Do not point at a live or shared database.
"""

import argparse
import getpass
import json
import sys
import uuid
from concurrent.futures import ThreadPoolExecutor
from http.cookiejar import CookieJar
from threading import Barrier
from urllib.error import HTTPError, URLError
from urllib.request import HTTPCookieProcessor, Request, build_opener

URL = "http://localhost:5091"

class Client:
    def __init__(self):
        self.opener = build_opener(HTTPCookieProcessor(CookieJar()))
        self.csrf = None

    def send(self, method, path, body=None, content_type=None, with_csrf=False):
        headers = {}
        if content_type:
            headers["Content-Type"] = content_type
        if with_csrf:
            if not self.csrf:
                raise RuntimeError("CSRF token not initialized")
            headers["X-CSRF-TOKEN"] = self.csrf
        req = Request(URL + path, data=body, headers=headers, method=method)
        try:
            with self.opener.open(req, timeout=30) as resp:
                return resp.status, resp.read()
        except HTTPError as exc:
            return exc.code, exc.read()
        except URLError as exc:
            raise RuntimeError(f"Isolated API unavailable at {URL}: {exc}") from exc

    def json(self, method, path, data=None, with_csrf=False):
        body = json.dumps(data).encode("utf-8") if data is not None else None
        code, raw = self.send(method, path, body,
                              "application/json" if body is not None else None,
                              with_csrf)
        try:
            parsed = json.loads(raw.decode("utf-8")) if raw else None
        except (ValueError, UnicodeDecodeError):
            parsed = raw[:400].decode("utf-8", "replace")
        return code, parsed

    def login(self, password):
        code, value = self.json("GET", "/api/auth/csrf")
        if code != 200:
            raise RuntimeError(f"CSRF init: HTTP {code}, {value}")
        self.csrf = value["requestToken"]
        code, value = self.json("POST", "/api/auth/login", {
            "email": "teacher@educatalog.test", "password": password
        }, with_csrf=True)
        if code != 200 or "TEACHER" not in value.get("roles", []):
            raise RuntimeError(f"Teacher login failed: HTTP {code}, {value}")
        # Refresh the anti-CSRF token after authentication.
        code, value = self.json("GET", "/api/auth/csrf")
        if code != 200:
            raise RuntimeError(f"CSRF refresh: HTTP {code}, {value}")
        self.csrf = value["requestToken"]


def multipart_txt(filename, content):
    boundary = "EduRace" + uuid.uuid4().hex
    before = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'
        "Content-Type: text/plain\r\n\r\n"
    ).encode("utf-8")
    after = f"\r\n--{boundary}--\r\n".encode("utf-8")
    return before + content + after, f"multipart/form-data; boundary={boundary}"


def require_status(client, method, path, expected, data=None, with_csrf=False):
    code, value = client.json(method, path, data, with_csrf)
    if code != expected:
        raise RuntimeError(f"{method} {path}: HTTP {code} != {expected}; {value}")
    return value


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pairs", type=int, default=5,
                        help="Number of pairs of simultaneous uploads (default 5)")
    parser.add_argument("--confirm-isolated", action="store_true", required=True,
                        help="Confirm that port 5091 uses a disposable, isolated DB")
    args = parser.parse_args()
    if not 1 <= args.pairs <= 30:
        parser.error("--pairs must be 1..30")

    password = getpass.getpass("Password of the ISOLATED demo teacher: ")
    clients = [Client(), Client()]
    for client in clients:
        client.login(password)

    discs = require_status(clients[0], "GET", "/api/disciplines", 200)
    disc = next((d for d in discs if d.get("code") == "WEB"),
                discs[0] if discs else None)
    if not disc:
        raise RuntimeError("No active discipline in isolated DB")

    marker = "RACE_TEST_" + uuid.uuid4().hex[:12]
    material = require_status(clients[0], "POST", "/api/materials", 201, {
        "title": marker,
        "description": "Disposable material for concurrent version uploads",
        "keywords": marker,
        "disciplineId": disc["id"],
        "accessCategoryId": 1,
    }, with_csrf=True)
    mid = material["id"]
    endpoint = f"/api/materials/{mid}/versions"
    print(f"Created DRAFT test material: {mid} ({marker})")

    expected_files = {}
    successes = 0
    conflicts = 0
    for run in range(1, args.pairs + 1):
        gate = Barrier(2)
        def upload(which):
            name = f"concurrent_{run}_{which}.txt"
            content = f"EduCatalog isolated race run={run} client={which} {marker}\n".encode()
            body, content_type = multipart_txt(name, content)
            gate.wait(timeout=10)
            code, raw = clients[which].send(
                "POST", endpoint, body, content_type, with_csrf=True)
            try:
                value = json.loads(raw.decode("utf-8"))
            except (ValueError, UnicodeDecodeError):
                value = raw[:300].decode("utf-8", "replace")
            return code, value, name, content

        with ThreadPoolExecutor(max_workers=2) as pool:
            a = pool.submit(upload, 0)
            b = pool.submit(upload, 1)
            results = (a.result(), b.result())

        codes = []
        for code, value, name, content in results:
            codes.append(code)
            if code == 201:
                expected_files[value["id"]] = (name, content, value["versionNumber"])
                successes += 1
            elif code == 409:
                conflicts += 1
            else:
                print(f"FAIL: unexpected HTTP {code} for {name}: {value}")
                sys.exit(1)
        print(f"Pair {run}: HTTP {codes[0]} / HTTP {codes[1]}")

    versions = require_status(clients[0], "GET", endpoint, 200)
    actual_numbers = [v["versionNumber"] for v in versions]
    if len(versions) != successes or sorted(actual_numbers) != list(range(1, successes + 1)):
        raise RuntimeError(
            f"FAIL: persisted versions={len(versions)}, HTTP 201={successes}, "
            f"version numbers={actual_numbers}")

    for version_id, (filename, expected_content, expected_num) in expected_files.items():
        code, content = clients[0].send("GET", f"{endpoint}/{version_id}/download")
        if code != 200 or content != expected_content:
            raise RuntimeError(f"FAIL: downloaded bytes mismatch: {filename} HTTP {code}")
    print(f"PASS: {successes} versions saved with unique consecutive numbers")
    print(f"PASS: all {successes} successful uploads were downloaded byte-for-byte")
    print(f"HTTP 409 responses: {conflicts}")
    print("NOTE: HTTP 409 is only meaningful if it actually occurred. Never invent it.")
    print(f"Test material was kept for inspection: {mid}")

if __name__ == "__main__":
    main()
