
import getpass
import json
import sys

from http.cookiejar import CookieJar
from urllib.request import Request, build_opener, HTTPCookieProcessor
from urllib.error import HTTPError, URLError

API = "http://localhost:5013"
passed = 0


class Client:
    def __init__(self):
        self.opener = build_opener(
            HTTPCookieProcessor(CookieJar())
        )

    def send(self, method, path, data=None, headers=None):
        request = Request(
            API + path,
            data=data,
            headers=headers or {},
            method=method
        )

        try:
            with self.opener.open(request, timeout=15) as response:
                return response.status, response.read()
        except HTTPError as error:
            return error.code, error.read()
        except URLError as error:
            sys.exit(f"Сервер недоступний: {error}")


def check(name, result, expected):
    global passed

    status, body = result

    if status != expected:
        print(f"[FAIL] {name}: HTTP {status}, очікується {expected}")
        print(body[:300])
        sys.exit(1)

    passed += 1
    print(f"[OK] {name}: HTTP {status}")
    return body


def as_json(body):
    return json.loads(body.decode("utf-8"))


def login(client, email, password):
    body = check(
        "Отримання CSRF-токена",
        client.send("GET", "/api/auth/csrf"),
        200
    )

    token = as_json(body)["requestToken"]

    payload = json.dumps({
        "email": email,
        "password": password
    }).encode("utf-8")

    body = check(
        f"Вхід {email}",
        client.send(
            "POST",
            "/api/auth/login",
            payload,
            {
                "Content-Type": "application/json",
                "X-CSRF-TOKEN": token
            }
        ),
        200
    )

    return as_json(body)


def main():
    password = getpass.getpass(
        "Пароль демонстраційних користувачів: "
    )

    student = Client()
    teacher = Client()
    admin = Client()
    anonymous = Client()

    print("\n=== Авторизація ===")

    login(student, "student@educatalog.test", password)
    login(teacher, "teacher@educatalog.test", password)
    login(admin, "admin@educatalog.test", password)

    print("\n=== Перевірка каталогу ===")

    student_catalog = as_json(check(
        "Каталог студента",
        student.send("GET", "/api/materials"),
        200
    ))

    teacher_catalog = as_json(check(
        "Каталог викладача",
        teacher.send("GET", "/api/materials"),
        200
    ))

    admin_catalog = as_json(check(
        "Каталог адміністратора",
        admin.send("GET", "/api/materials"),
        200
    ))

    print(
        "Кількість матеріалів:",
        f"студент={student_catalog['total']},",
        f"викладач={teacher_catalog['total']},",
        f"адміністратор={admin_catalog['total']}"
    )

    print("\n=== Захист файлів ===")

    # Вибираємо матеріал із доступного студенту каталогу.
    public = next(
        (
            m for m in student_catalog["items"]
            if m["accessCategory"] == "AUTHENTICATED"
        ),
        None
    )

    if public is None:
        sys.exit(
            "Немає доступного студенту матеріалу для перевірки."
        )

    material_id = public["id"]

    check(
        "Анонімний доступ до історії заборонений",
        anonymous.send(
            "GET",
            f"/api/materials/{material_id}/versions"
        ),
        401
    )

    versions = as_json(check(
        "Студент може переглядати дозволені версії",
        student.send(
            "GET",
            f"/api/materials/{material_id}/versions"
        ),
        200
    ))

    if versions:
        version_id = versions[0]["id"]

        body = check(
            "Студент може завантажити дозволений файл",
            student.send(
                "GET",
                f"/api/materials/{material_id}/versions/"
                f"{version_id}/download"
            ),
            200
        )

        if not body:
            sys.exit("Помилка: завантажений файл порожній.")

        print(f"[OK] Отримано {len(body)} байтів файлу")

        check(
            "Анонімне завантаження заборонене",
            anonymous.send(
                "GET",
                f"/api/materials/{material_id}/versions/"
                f"{version_id}/download"
            ),
            401
        )
    else:
        print(
            "[SKIP] У вибраного матеріалу немає файлів. "
            "Перевірку завантаження пропущено."
        )

    # Знаходимо закритий матеріал у каталозі адміністратора.
    staff_material = next(
        (
            m for m in admin_catalog["items"]
            if m["accessCategory"] == "STAFF"
        ),
        None
    )

    if staff_material:
        check(
            "Студент не може переглянути закриті версії",
            student.send(
                "GET",
                f"/api/materials/{staff_material['id']}/versions"
            ),
            404
        )
    else:
        print("[SKIP] Закритого опублікованого матеріалу немає.")

    print("\n=== Заборона завантаження студентом ===")

    csrf_data = as_json(check(
        "CSRF-токен студента",
        student.send("GET", "/api/auth/csrf"),
        200
    ))
    token = csrf_data["requestToken"]

    boundary = "EduCatalogTestBoundary"

    multipart = (
        f"--{boundary}\r\n"
        'Content-Disposition: form-data; '
        'name="file"; filename="test.txt"\r\n'
        "Content-Type: text/plain\r\n\r\n"
        "test content\r\n"
        f"--{boundary}--\r\n"
    ).encode("utf-8")

    check(
        "Студент не може додати версію",
        student.send(
            "POST",
            f"/api/materials/{material_id}/versions",
            multipart,
            {
                "Content-Type":
                    f"multipart/form-data; boundary={boundary}",
                "X-CSRF-TOKEN": token
            }
        ),
        403
    )

    print("\n=================================")
    print(f"УСПІШНО ПРОЙДЕНО: {passed} перевірок")
    print("=================================")


if __name__ == "__main__":
    main()
