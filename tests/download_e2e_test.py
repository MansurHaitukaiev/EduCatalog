#!/usr/bin/env python3
"""EduCatalog end-to-end file transfer and ACL test (ISOLATED API ONLY).

Runs only against http://localhost:5091. Creates disposable materials and files
in the isolated database. It NEVER deletes existing records and NEVER accesses
port 5013. Use --confirm-isolated only after verifying the server at port 5091
is running from the disposable EduCatalogTest.* directory.

Python 3 standard library only.
"""

import argparse
import getpass
import hashlib
import json
import sys
import uuid
from http.cookiejar import CookieJar
from urllib.error import HTTPError, URLError
from urllib.request import HTTPCookieProcessor, Request, build_opener

BASE_URL = "http://localhost:5091"


class ApiClient:
    def __init__(self):
        self.opener = build_opener(HTTPCookieProcessor(CookieJar()))
        self.csrf = None

    def send(self, method, path, body=None, content_type=None, csrf=False):
        headers = {}
        if content_type:
            headers["Content-Type"] = content_type
        if csrf:
            if not self.csrf:
                raise RuntimeError("CSRF token not initialized")
            headers["X-CSRF-TOKEN"] = self.csrf
        req = Request(BASE_URL + path, data=body, headers=headers, method=method)
        try:
            with self.opener.open(req, timeout=20) as res:
                return res.status, res.read()
        except HTTPError as exc:
            return exc.code, exc.read()
        except URLError as exc:
            raise RuntimeError(
                f"Isolated API unavailable at {BASE_URL}; start the test server: {exc}"
            ) from exc

    def json(self, method, path, data=None, csrf=False):
        body = json.dumps(data, ensure_ascii=False).encode("utf-8") if data is not None else None
        code, raw = self.send(method, path, body,
                              "application/json" if body is not None else None,
                              csrf=csrf)
        try:
            value = json.loads(raw.decode("utf-8")) if raw else None
        except (ValueError, UnicodeDecodeError):
            value = raw[:350].decode("utf-8", "replace")
        return code, value

    def login(self, email, password, required_role):
        code, data = self.json("GET", "/api/auth/csrf")
        must(code == 200 and isinstance(data, dict) and "requestToken" in data,
             f"CSRF initialization: HTTP {code}, {data}")
        self.csrf = data["requestToken"]
        code, data = self.json("POST", "/api/auth/login",
                               {"email": email, "password": password}, csrf=True)
        must(code == 200 and isinstance(data, dict)
             and required_role in data.get("roles", []),
             f"Login {required_role}: HTTP {code}, {data}")
        code, data = self.json("GET", "/api/auth/csrf")
        must(code == 200 and isinstance(data, dict) and "requestToken" in data,
             f"CSRF refresh: HTTP {code}, {data}")
        self.csrf = data["requestToken"]


def must(condition, error):
    if not condition:
        raise RuntimeError("FAIL: " + error)


def status(client, method, path, expected, data=None, csrf=False):
    got, body = client.json(method, path, data, csrf=csrf)
    must(got == expected,
         f"{method} {path}: HTTP {got}, expected {expected}; response: {body}")
    return body


def get_file(client, path, expected_status, expected_content=None):
    got, raw = client.send("GET", path)
    must(got == expected_status,
         f"GET {path}: HTTP {got}, expected {expected_status}; body: {raw[:250]!r}")
    if expected_content is not None:
        must(raw == expected_content,
             f"GET {path}: downloaded content differs "
             f"(actual SHA-256={hashlib.sha256(raw).hexdigest()}, "
             f"expected SHA-256={hashlib.sha256(expected_content).hexdigest()})")
    return raw


def upload_txt(client, material_id, name, content):
    boundary = "EduE2E" + uuid.uuid4().hex
    before = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="file"; filename="{name}"\r\n'
        "Content-Type: text/plain\r\n\r\n"
    ).encode("utf-8")
    after = f"\r\n--{boundary}--\r\n".encode("utf-8")
    code, raw = client.send(
        "POST", f"/api/materials/{material_id}/versions",
        before + content + after,
        f"multipart/form-data; boundary={boundary}",
        csrf=True,
    )
    try:
        response = json.loads(raw.decode("utf-8")) if raw else None
    except (ValueError, UnicodeDecodeError):
        response = raw[:250].decode("utf-8", "replace")
    must(code == 201 and isinstance(response, dict) and response.get("id"),
         f"Upload {name}: HTTP {code}, response: {response}")
    return response


def create_material(teacher, discipline_id, category_id, marker):
    value = status(teacher, "POST", "/api/materials", 201, {
        "title": marker,
        "description": "Disposable isolated E2E download test material",
        "keywords": marker,
        "disciplineId": discipline_id,
        "accessCategoryId": category_id,
    }, csrf=True)
    must(value.get("status") == "DRAFT" and value.get("id"),
         f"Material creation returned unexpected data: {value}")
    return value["id"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--confirm-isolated", required=True, action="store_true",
                        help="I verified port 5091 is an isolated disposable EduCatalogTest.* server")
    args = parser.parse_args()
    del args

    print("Target: http://localhost:5091 (isolated test server only)")
    password = getpass.getpass("Password of ISOLATED demo users: ")
    teacher, student, anonymous = ApiClient(), ApiClient(), ApiClient()
    teacher.login("teacher@educatalog.test", password, "TEACHER")
    student.login("student@educatalog.test", password, "STUDENT")
    print("PASS: teacher and student authenticated in separate sessions")

    disciplines = status(teacher, "GET", "/api/disciplines", 200)
    must(isinstance(disciplines, list) and bool(disciplines),
         "Isolated DB has no disciplines")
    discipline = next((d for d in disciplines if d.get("code") == "WEB"),
                      disciplines[0])
    disc_id = discipline["id"]
    marker = "E2E_DOWNLOAD_" + uuid.uuid4().hex[:12]

    public_id = create_material(teacher, disc_id, 1, marker + "_PUBLIC")
    print(f"Created DRAFT public material in isolated DB: {public_id}")
    route = f"/api/materials/{public_id}/versions"

    first_bytes = (f"EduCatalog E2E version 1 / {marker}\n"
                   "Український текст: перевірка байтів ✓\n").encode("utf-8")
    version_one = upload_txt(teacher, public_id, "e2e_v1.txt", first_bytes)
    one = f"{route}/{version_one['id']}/download"
    must(version_one.get("versionNumber") == 1, "First version number is not 1")
    get_file(teacher, one, 200, first_bytes)
    get_file(student, one, 404)  # DRAFT is hidden from students
    print("PASS: teacher uploaded v1 and fetched identical bytes; DRAFT hidden from student")

    status(teacher, "PATCH", f"/api/materials/{public_id}/status", 200,
           {"status": "PUBLISHED"}, csrf=True)
    get_file(student, one, 200, first_bytes)
    get_file(anonymous, one, 401)
    print("PASS: after publication student downloads identical v1; anonymous denied (401)")

    second_bytes = (f"EduCatalog E2E version 2 / {marker}\n"
                    "Відмінний вміст другої редакції.\n").encode("utf-8")
    version_two = upload_txt(teacher, public_id, "e2e_v2.txt", second_bytes)
    two = f"{route}/{version_two['id']}/download"
    must(version_two.get("versionNumber") == 2, "Second version number is not 2")
    versions = status(student, "GET", route, 200)
    must(isinstance(versions, list) and len(versions) == 2
         and sorted(v.get("versionNumber") for v in versions) == [1, 2],
         f"Version history is not [1,2]: {versions}")
    get_file(student, one, 200, first_bytes)
    get_file(student, two, 200, second_bytes)
    print("PASS: two versions in history; both downloads match original bytes")

    # A student must not be able to upload to a teacher-owned material.
    boundary = "EduE2E" + uuid.uuid4().hex
    forbidden_body = (
        f"--{boundary}\r\n"
        'Content-Disposition: form-data; name="file"; filename="not_allowed.txt"\r\n'
        "Content-Type: text/plain\r\n\r\n"
        "not permitted\r\n"
        f"--{boundary}--\r\n"
    ).encode("utf-8")
    code, _ = student.send("POST", route, forbidden_body,
                          f"multipart/form-data; boundary={boundary}", csrf=True)
    must(code == 403, f"Student upload was HTTP {code}; expected 403")
    get_file(student, f"{route}/{uuid.uuid4()}/download", 404)
    print("PASS: student cannot upload a version (403); nonexistent version is 404")

    private_id = create_material(teacher, disc_id, 2, marker + "_STAFF")
    private_route = f"/api/materials/{private_id}/versions"
    private_bytes = (f"EduCatalog STAFF only / {marker}\n").encode("utf-8")
    private_version = upload_txt(teacher, private_id, "e2e_staff.txt", private_bytes)
    status(teacher, "PATCH", f"/api/materials/{private_id}/status", 200,
           {"status": "PUBLISHED"}, csrf=True)
    protected = f"{private_route}/{private_version['id']}/download"
    get_file(teacher, protected, 200, private_bytes)
    get_file(student, protected, 404)  # Mask unauthorized resource existence
    status(student, "GET", private_route, 404)
    print("PASS: STAFF document downloaded by teacher; inaccessible to student (404)")

    print("\n=== ALL E2E CHECKS PASSED ===")
    print(f"Public material: {public_id}; restricted material: {private_id}")
    print("2 public versions + 1 STAFF version uploaded, then downloaded/checked as allowed")
    print("Student, teacher and anonymous access policies verified")
    print("SHA-256 public v1:", hashlib.sha256(first_bytes).hexdigest())
    print("SHA-256 public v2:", hashlib.sha256(second_bytes).hexdigest())
    print("Test data remains ONLY in the isolated database for inspection")


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, ValueError, KeyError) as err:
        print(str(err), file=sys.stderr)
        sys.exit(1)
