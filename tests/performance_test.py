
import csv
import getpass
import math
import statistics
import time
import os

from http.cookiejar import CookieJar
from urllib.request import (
    build_opener, HTTPCookieProcessor, Request
)

API = os.getenv("EDUCATALOG_BENCH_API", "http://localhost:5013")
MARKER = "EDUCATALOG_BENCH_2026"

opener = build_opener(
    HTTPCookieProcessor(CookieJar())
)


def api_request(path, payload=None, token=None):
    headers = {}
    method = "GET"

    if payload is not None:
        import json
        payload = json.dumps(payload).encode("utf-8")
        headers["Content-Type"] = "application/json"
        method = "POST"

    if token:
        headers["X-CSRF-TOKEN"] = token

    request = Request(
        API + path,
        data=payload,
        headers=headers,
        method=method
    )

    start = time.perf_counter()

    with opener.open(request, timeout=10) as response:
        body = response.read()
        if response.status != 200:
            raise RuntimeError(f"HTTP {response.status}")

    elapsed = (time.perf_counter() - start) * 1000

    import json
    return json.loads(body), elapsed


def main():
    expected_count = int(
    os.getenv("EDUCATALOG_BENCH_COUNT", "500")
    )
    password = getpass.getpass(
        "Пароль демонстраційних користувачів: "
    )

    csrf_data, _ = api_request("/api/auth/csrf")

    user, _ = api_request(
        "/api/auth/login",
        {
            "email": "student@educatalog.test",
            "password": password
        },
        csrf_data["requestToken"]
    )

    if "STUDENT" not in user["roles"]:
        raise RuntimeError("Не вдалося увійти як студент.")

    catalog, _ = api_request(
        f"/api/materials?q={MARKER}"
    )

    if catalog["total"] != expected_count:
        raise RuntimeError(
            f"Очікувалося {expected_count} тестових матеріалів, "
            f"знайдено {catalog['total']}."
        )

    print(f"Знайдено {expected_count} тестових матеріалів.")
    print("Починаємо вимірювання...\n")

    paths = [
        f"/api/materials?q={MARKER}&page=1",
        f"/api/materials?q={MARKER}&page=2",
        f"/api/materials?q={MARKER}_00&page=1",
        "/api/materials?q=NEEXISTING_SEARCH_TERM_2026"
    ]

    # Попередні запити для прогрівання.
    for i in range(20):
        api_request(paths[i % len(paths)])

    measurements = []

    # 200 вимірюваних запитів.
    for i in range(200):
        path = paths[i % len(paths)]
        _, elapsed = api_request(path)
        measurements.append((i + 1, path, elapsed))

    times = sorted(item[2] for item in measurements)

    average = statistics.mean(times)
    median = statistics.median(times)
    p95 = times[math.ceil(0.95 * len(times)) - 1]
    maximum = max(times)

    successful = sum(t < 2000 for t in times)
    percent = successful / len(times) * 100

    with open(
        f"tests/performance_results_{expected_count}.csv",
        "w",
        newline="",
        encoding="utf-8"
    ) as file:
        writer = csv.writer(file)
        writer.writerow(["Request", "Path", "Milliseconds"])
        writer.writerows(
            (number, path, round(elapsed, 3))
            for number, path, elapsed in measurements
        )

    print("=== РЕЗУЛЬТАТИ ===")
    print(f"Кількість матеріалів: {expected_count}")
    print(f"Кількість запитів: {len(times)}")
    print(f"Середній час: {average:.2f} мс")
    print(f"Медіана: {median:.2f} мс")
    print(f"95-й перцентиль: {p95:.2f} мс")
    print(f"Максимальний час: {maximum:.2f} мс")
    print(f"Запитів швидше 2 с: {percent:.1f}%")

    if percent >= 95:
        print("NFR-07: ПРОЙДЕНО")
    else:
        print("NFR-07: НЕ ПРОЙДЕНО")


if __name__ == "__main__":
    main()
