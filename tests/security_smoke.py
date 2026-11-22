
import json
import getpass
import sys

from http.cookiejar import CookieJar
from urllib.request import Request, build_opener, HTTPCookieProcessor
from urllib.error import HTTPError, URLError

API = "http://localhost:5013"
passed = []


class ApiClient:
    def __init__(self):
        self.opener = build_opener(
            HTTPCookieProcessor(CookieJar())
        )

    def send(self, method, path, payload=None, token=None):
        headers = {"Accept": "application/json"}
        body = None

        if payload is not None:
            body = json.dumps(payload).encode("utf-8")
            headers["Content-Type"] = "application/json"

        if token is not None:
            headers["X-CSRF-TOKEN"] = token

        request = Request(
            API + path,
            data=body,
            headers=headers,
            method=method
        )

        try:
            with self.opener.open(request, timeout=10) as response:
                status = response.status
                raw = response.read()
        except HTTPError as error:
            status = error.code
            raw = error.read()
        except URLError as error:
            sys.exit(f"Сервер недоступний: {error}")

        try:
            data = json.loads(raw) if raw else {}
        except (ValueError, UnicodeDecodeError):
            data = {"raw": raw[:200].decode(
                "utf-8", errors="replace"
            )}

        return status, data


def expect(label, result, expected):
    status, data = result

    if status != expected:
        print(f"ПОМИЛКА: {label}")
        print(f"Очікувався HTTP {expected}, отримано {status}")
        print(data)
        sys.exit(1)

    passed.append(label)
    print(f"[OK] {label}: HTTP {status}")
    return data


def csrf(client):
    data = expect(
        "Отримання CSRF-токена",
        client.send("GET", "/api/auth/csrf"),
        200
    )
    return data["requestToken"]


def login(client, email, password):
    token = csrf(client)

    return expect(
        f"Вхід: {email}",
        client.send(
            "POST",
            "/api/auth/login",
            {"email": email, "password": password},
            token
        ),
        200
    )


def check_role(user, role):
    if role not in user.get("roles", []):
        sys.exit(
            f"ПОМИЛКА: очікувалася роль {role}, "
            f"отримано {user.get('roles')}"
        )

    passed.append(f"Роль {role}")
    print(f"[OK] Правильна роль: {role}")


def main():
    password = getpass.getpass(
        "Пароль демонстраційних користувачів: "
    )

    if not password:
        sys.exit("Пароль не введено.")

    print("\n=== 1. Неавторизований користувач ===")

    student = ApiClient()

    expect(
        "Профіль без входу",
        student.send("GET", "/api/auth/me"),
        401
    )

    expect(
        "Каталог без входу",
        student.send("GET", "/api/materials"),
        401
    )

    csrf(student)

    expect(
        "Вхід без CSRF-токена",
        student.send(
            "POST",
            "/api/auth/login",
            {
                "email": "student@educatalog.test",
                "password": password
            }
        ),
        400
    )

    print("\n=== 2. Права студента ===")

    user = login(
        student, "student@educatalog.test", password
    )
    check_role(user, "STUDENT")

    expect(
        "Перегляд каталогу",
        student.send("GET", "/api/materials"),
        200
    )

    expect(
        "Заборона режиму керування",
        student.send("GET", "/api/materials?manage=true"),
        403
    )

    expect(
        "Заборона адміністративного списку",
        student.send("GET", "/api/admin/users"),
        403
    )

    expect(
        "Заборона перегляду неактивних дисциплін",
        student.send(
            "GET", "/api/disciplines?includeInactive=true"
        ),
        403
    )

    token = csrf(student)

    expect(
        "Студент не може створити матеріал",
        student.send(
            "POST",
            "/api/materials",
            {
                "title": "Тестовий матеріал",
                "description": "Заборонена операція",
                "disciplineId":
                    "00000000-0000-0000-0000-000000000000",
                "accessCategoryId": 1
            },
            token
        ),
        403
    )

    expect(
        "Некоректний номер сторінки",
        student.send("GET", "/api/materials?page=0"),
        400
    )

    expect(
        "Надто довгий пошуковий запит",
        student.send("GET", "/api/materials?q=" + "x" * 101),
        400
    )

    print("\n=== 3. Вихід із системи ===")

    expect(
        "Вихід без CSRF заборонений",
        student.send("POST", "/api/auth/logout"),
        400
    )

    expect(
        "Сеанс збережений після відхиленого виходу",
        student.send("GET", "/api/auth/me"),
        200
    )

    token = csrf(student)

    expect(
        "Успішний вихід",
        student.send("POST", "/api/auth/logout", token=token),
        204
    )

    expect(
        "Сеанс завершено",
        student.send("GET", "/api/auth/me"),
        401
    )

    print("\n=== 4. Права викладача ===")

    teacher = ApiClient()

    user = login(
        teacher, "teacher@educatalog.test", password
    )
    check_role(user, "TEACHER")

    expect(
        "Викладач бачить власні матеріали",
        teacher.send("GET", "/api/materials?manage=true"),
        200
    )

    expect(
        "Викладач не бачить адміністративних даних",
        teacher.send("GET", "/api/admin/users"),
        403
    )

    print("\n=== 5. Права адміністратора ===")

    admin = ApiClient()

    user = login(
        admin, "admin@educatalog.test", password
    )
    check_role(user, "ADMIN")

    expect(
        "Список користувачів",
        admin.send("GET", "/api/admin/users"),
        200
    )

    expect(
        "Керування всіма матеріалами",
        admin.send("GET", "/api/materials?manage=true"),
        200
    )

    expect(
        "Перегляд усіх дисциплін",
        admin.send(
            "GET", "/api/disciplines?includeInactive=true"
        ),
        200
    )

    token = csrf(admin)

    expect(
        "Заборона зміни власної ролі",
        admin.send(
            "PATCH",
            f"/api/admin/users/{user['id']}/role",
            {"role": "TEACHER"},
            token
        ),
        409
    )

    print("\n======================================")
    print(f"УСПІШНО ПРОЙДЕНО: {len(passed)} перевірок")
    print("======================================")


if __name__ == "__main__":
    main()
