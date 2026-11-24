#!/usr/bin/env python3
"""Local EduCatalog authenticated API load / data-volume benchmark.

Standard-library only. Run against your own local test database and API.
Each simulated user has an independent cookie jar; all share one demo identity.
"""

import argparse
import csv
import getpass
import json
import math
import statistics
import time
from concurrent.futures import ThreadPoolExecutor
from http.cookiejar import CookieJar
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import HTTPCookieProcessor, Request, build_opener

SEARCH_PATHS = (
    "/api/materials?q=EDUCATALOG_BENCH_2026&page=1",
    "/api/materials?q=EDUCATALOG_BENCH_2026&page=20",
    "/api/materials?q=EDUCATALOG_BENCH_2026_00&page=1",
    "/api/materials?q=NEEXISTING_SEARCH_TERM_2026&page=1",
)


def read_json(opener, base, path, method="GET", payload=None, token=None):
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    headers = {"Accept": "application/json"}
    if data is not None:
        headers["Content-Type"] = "application/json"
    if token is not None:
        headers["X-CSRF-TOKEN"] = token
    req = Request(base + path, data=data, headers=headers, method=method)
    with opener.open(req, timeout=10) as response:
        body = response.read()
        return response.status, json.loads(body) if body else {}


def login(base, email, password):
    opener = build_opener(HTTPCookieProcessor(CookieJar()))
    _, csrf = read_json(opener, base, "/api/auth/csrf")
    token = csrf.get("requestToken")
    if not token:
        raise RuntimeError("GET /api/auth/csrf did not return requestToken")
    status, _ = read_json(opener, base, "/api/auth/login", "POST", {"email": email, "password": password}, token)
    if status != 200:
        raise RuntimeError(f"Login HTTP {status}")
    status, _ = read_json(opener, base, "/api/auth/me")
    if status != 200:
        raise RuntimeError(f"Session check HTTP {status}")
    return opener


def run_worker(opener, base, deadline, pause, collect, worker_id):
    samples = []
    i = 0
    while time.monotonic() < deadline:
        path = SEARCH_PATHS[(worker_id + i) % len(SEARCH_PATHS)]
        start = time.perf_counter()
        status = 0
        error = ""
        try:
            status, data = read_json(opener, base, path)
            if status != 200:
                error = f"HTTP {status}"
            elif not isinstance(data, dict) or "items" not in data or "total" not in data:
                error = "Unexpected response structure"
        except HTTPError as exc:
            status = exc.code
            error = f"HTTP {exc.code}"
        except (URLError, TimeoutError, ValueError, OSError) as exc:
            error = str(exc)[:160]
        elapsed_ms = (time.perf_counter() - start) * 1000
        if collect:
            samples.append((worker_id, path, status, round(elapsed_ms, 3), error))
        i += 1
        if pause:
            time.sleep(pause)
    return samples


def percentile(values, fraction):
    if not values:
        return float("nan")
    numbers = sorted(values)
    position = (len(numbers) - 1) * fraction
    left, right = math.floor(position), math.ceil(position)
    return numbers[left] + (position - left) * (numbers[right] - numbers[left])


def stage(openers, base, seconds, pause, collect):
    deadline = time.monotonic() + seconds
    with ThreadPoolExecutor(max_workers=len(openers)) as pool:
        futures = [pool.submit(run_worker, op, base, deadline, pause, collect, i) for i, op in enumerate(openers)]
        return [row for f in futures for row in f.result()]


def main():
    p = argparse.ArgumentParser(description="Local EduCatalog benchmark (GET /api/materials)")
    p.add_argument("--base", default="http://localhost:5013")
    p.add_argument("--email", default="teacher@educatalog.test")
    p.add_argument("--users", nargs="+", type=int, default=[5, 10, 25])
    p.add_argument("--warmup", type=int, default=10, help="Warm-up seconds per run")
    p.add_argument("--duration", type=int, default=30, help="Measured seconds per run")
    p.add_argument("--pause", type=float, default=0.2, help="Pause per virtual user after each request, seconds")
    p.add_argument("--label", default="dataset_500")
    p.add_argument("--out", default="tests/extended_benchmark_results")
    a = p.parse_args()
    if any(n < 1 or n > 50 for n in a.users):
        p.error("For a local benchmark, users must be between 1 and 50")
    if a.warmup < 0 or a.duration < 1 or a.pause < 0:
        p.error("Invalid warmup, duration, or pause")
    base = a.base.rstrip("/")
    password = getpass.getpass("Demo user password (not saved): ")
    if not password:
        raise SystemExit("Password is required")
    output_dir = Path(a.out)
    output_dir.mkdir(parents=True, exist_ok=True)
    summaries = []
    for user_count in a.users:
        print(f"\nPreparing {user_count} independent authorized sessions...")
        openers = [login(base, a.email, password) for _ in range(user_count)]
        if a.warmup:
            print(f"Warm-up: {a.warmup}s")
            stage(openers, base, a.warmup, a.pause, False)
        print(f"Measurement: {a.duration}s with {user_count} virtual users")
        started = time.monotonic()
        samples = stage(openers, base, a.duration, a.pause, True)
        wall_time = time.monotonic() - started
        milliseconds = [s[3] for s in samples]
        failed = [s for s in samples if s[4] or s[2] != 200]
        count = len(samples)
        summary = {
            "label": a.label, "virtual_users": user_count,
            "warmup_seconds": a.warmup, "measured_seconds": round(wall_time, 3),
            "think_time_seconds": a.pause, "requests": count,
            "errors": len(failed), "error_rate_pct": round(100 * len(failed) / count, 2) if count else None,
            "requests_per_second": round(count / wall_time, 2) if wall_time else None,
            "mean_ms": round(statistics.mean(milliseconds), 2) if count else None,
            "p50_ms": round(percentile(milliseconds, .5), 2),
            "p95_ms": round(percentile(milliseconds, .95), 2),
            "p99_ms": round(percentile(milliseconds, .99), 2),
            "max_ms": round(max(milliseconds), 2) if count else None,
            "under_2sec_pct": round(100 * sum(m < 2000 for m in milliseconds) / count, 2) if count else None,
        }
        summaries.append(summary)
        name = f"{a.label}_users_{user_count}"
        with (output_dir / f"{name}.csv").open("w", newline="", encoding="utf-8") as f:
            writer = csv.writer(f)
            writer.writerow(["virtual_user", "path", "http_status", "elapsed_ms", "error"])
            writer.writerows(samples)
        with (output_dir / f"{name}.json").open("w", encoding="utf-8") as f:
            json.dump(summary, f, ensure_ascii=False, indent=2)
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        if summary["error_rate_pct"] is not None and summary["error_rate_pct"] > 5:
            print("ERROR RATE ABOVE 5%: stopping further higher-load runs.")
            break
    with (output_dir / f"{a.label}_summary.json").open("w", encoding="utf-8") as f:
        json.dump(summaries, f, ensure_ascii=False, indent=2)
    print(f"\nResults saved in: {output_dir}")


if __name__ == "__main__":
    main()
