import EditMaterialForm from "./EditMaterialForm";
import { useEffect, useRef, useState } from "react";
import "./index.css";
import "./version-preview.css";
import AdminDisciplines from "./AdminDisciplines";
import AdminUsers from "./AdminUsers";

const API = import.meta.env.VITE_API_URL || "http://localhost:5013";

const roleNames = {
  STUDENT: "Студент",
  TEACHER: "Викладач",
  ADMIN: "Адміністратор",
};

async function getCsrfToken() {
  const response = await fetch(`${API}/api/auth/csrf`, {
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Не вдалося отримати захисний токен.");
  }

  const data = await response.json();
  return data.requestToken;
}

export default function App() {
  const [user, setUser] = useState(null);
  const [checking, setChecking] = useState(true);
  const [busy, setBusy] = useState(false);
  const [authError, setAuthError] = useState("");

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");

  const [disciplines, setDisciplines] = useState([]);
  const [disciplineError, setDisciplineError] = useState("");

  const [materials, setMaterials] = useState([]);
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [disciplineId, setDisciplineId] = useState("");
  const [fileType, setFileType] = useState("");
  const [accessCategory, setAccessCategory] = useState("");
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [pageSize, setPageSize] = useState(20);

  const [loading, setLoading] = useState(false);
  const [catalogError, setCatalogError] = useState("");
  const [showCreate, setShowCreate] = useState(false);
  const [createTitle, setCreateTitle] = useState("");
  const [createDescription, setCreateDescription] = useState("");
  const [createKeywords, setCreateKeywords] = useState("");
  const [createDisciplineId, setCreateDisciplineId] = useState("");
  const [createCategoryId, setCreateCategoryId] = useState("1");
  const [creating, setCreating] = useState(false);
  const [createError, setCreateError] = useState("");
  const [createMessage, setCreateMessage] = useState("");
  const [catalogRevision, setCatalogRevision] = useState(0);
  const [openMaterialId, setOpenMaterialId] = useState(null);
  const [versions, setVersions] = useState([]);
  const [versionsLoading, setVersionsLoading] = useState(false);
  const [versionError, setVersionError] = useState("");
  const [versionMessage, setVersionMessage] = useState("");
  const [selectedFiles, setSelectedFiles] = useState([]);
  const [uploading, setUploading] = useState(false);
  const [versionRevision, setVersionRevision] = useState(0);
  const [fileInputKey, setFileInputKey] = useState(0);

  // Локальний попередній перегляд тільки дозволених PDF.
  const [previewVersion, setPreviewVersion] = useState(null);
  const [previewUrl, setPreviewUrl] = useState(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const [previewError, setPreviewError] = useState("");
  const previewAbortRef = useRef(null);
  const previewUrlRef = useRef(null);
  const [showManage, setShowManage] = useState(false);
  const [statusBusyId, setStatusBusyId] = useState(null);
  const [showAdminUsers, setShowAdminUsers] = useState(false);
  const [editingMaterialId, setEditingMaterialId] = useState(null);
  const [showAdminDisciplines, setShowAdminDisciplines] =
  useState(false);
  const [disciplinesRevision, setDisciplinesRevision] =
  useState(0);
  // Очищення тимчасового PDF і скасування запиту при виході з компонента.
  useEffect(() => () => {
    previewAbortRef.current?.abort();
    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
    }
  }, []);

  // Перевірка збереженого сеансу.
  useEffect(() => {
    let active = true;

    fetch(`${API}/api/auth/me`, {
      credentials: "include",
    })
      .then(async (response) => {
        if (response.status === 401) return null;
        if (!response.ok) throw new Error("Не вдалося перевірити сеанс.");
        return response.json();
      })
      .then((data) => {
        if (active) setUser(data);
      })
      .catch((error) => {
        if (active) setAuthError(error.message);
      })
      .finally(() => {
        if (active) setChecking(false);
      });

    return () => {
      active = false;
    };
  }, []);

  // Отримання дисциплін.
  useEffect(() => {
    if (!user) return;

    const controller = new AbortController();
    setDisciplineError("");

    fetch(`${API}/api/disciplines`, {
      credentials: "include",
      signal: controller.signal,
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error("Не вдалося завантажити дисципліни.");
        }
        return response.json();
      })
      .then(setDisciplines)
      .catch((error) => {
        if (error.name !== "AbortError") {
          setDisciplineError(error.message);
        }
      });

    return () => controller.abort();
  }, [user, disciplinesRevision]);


  // Завантаження історії версій вибраного матеріалу.
  useEffect(() => {
    if (!user || !openMaterialId) return;

    const controller = new AbortController();

    setVersionsLoading(true);
    setVersionError("");
    setVersions([]);

    fetch(`${API}/api/materials/${openMaterialId}/versions`, {
      credentials: "include",
      signal: controller.signal,
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error("Не вдалося отримати історію версій.");
        }

        return response.json();
      })
      .then((data) => {
        if (!controller.signal.aborted) {
          setVersions(data);
        }
      })
      .catch((error) => {
        if (error.name !== "AbortError") {
          setVersionError(error.message);
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setVersionsLoading(false);
        }
      });

    return () => controller.abort();
  }, [user, openMaterialId, versionRevision]);


  // Отримання матеріалів з урахуванням фільтрів.
  useEffect(() => {
    if (!user) return;

    const controller = new AbortController();
    const params = new URLSearchParams();

    if (showManage) {
      params.set("manage", "true");
    }

    if (search) params.set("q", search);
    if (disciplineId) params.set("disciplineId", disciplineId);
    if (fileType) params.set("type", fileType);
    if (accessCategory) params.set("accessCategory", accessCategory);
    params.set("page", String(page));

    setLoading(true);
    setCatalogError("");

    fetch(`${API}/api/materials?${params.toString()}`, {
      credentials: "include",
      signal: controller.signal,
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error("Не вдалося завантажити каталог.");
        }
        return response.json();
      })
      .then((data) => {
        setMaterials(data.items);
        setTotal(data.total);
        setPageSize(data.pageSize);
      })
      .catch((error) => {
        if (error.name !== "AbortError") {
          setCatalogError(error.message);
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setLoading(false);
        }
      });

    return () => controller.abort();
  }, [user, search, disciplineId, fileType, accessCategory, page, catalogRevision, showManage]);

  async function handleLogin(event) {
    event.preventDefault();
    setBusy(true);
    setAuthError("");

    try {
      const token = await getCsrfToken();

      const response = await fetch(`${API}/api/auth/login`, {
        method: "POST",
        credentials: "include",
        headers: {
          "Content-Type": "application/json",
          "X-CSRF-TOKEN": token,
        },
        body: JSON.stringify({ email, password }),
      });

      const data = await response.json();

      if (!response.ok) {
        throw new Error(data.message || "Помилка входу.");
      }

      setUser(data);
      setPassword("");
    } catch (error) {
      setAuthError(error.message);
    } finally {
      setBusy(false);
    }
  }

  async function handleLogout() {
    setBusy(true);
    setAuthError("");

    try {
      const token = await getCsrfToken();

      const response = await fetch(`${API}/api/auth/logout`, {
        method: "POST",
        credentials: "include",
        headers: { "X-CSRF-TOKEN": token },
      });

      if (!response.ok) {
        throw new Error("Не вдалося завершити сеанс.");
      }

      closePreview();
      setOpenMaterialId(null);
      setUser(null);
      setMaterials([]);
      setDisciplines([]);
      setEmail("");
      setPassword("");
      setSearch("");
      setSearchInput("");
      setDisciplineId("");
      setFileType("");
      setAccessCategory("");
      setPage(1);
      setTotal(0);
    } catch (error) {
      setAuthError(error.message);
    } finally {
      setBusy(false);
    }
  }


  function closePreview() {
    previewAbortRef.current?.abort();
    previewAbortRef.current = null;

    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
      previewUrlRef.current = null;
    }

    setPreviewUrl(null);
    setPreviewVersion(null);
    setPreviewLoading(false);
    setPreviewError("");
  }

  async function handlePreviewPdf(materialId, version) {
    // Повторне натискання приховує вже відкритий документ.
    if (previewVersion?.id === version.id) {
      closePreview();
      return;
    }

    closePreview();
    const controller = new AbortController();
    previewAbortRef.current = controller;
    setPreviewVersion({
      id: version.id,
      materialId,
      number: version.versionNumber,
      fileName: version.fileName,
    });
    setPreviewLoading(true);

    try {
      // Використовуємо чинний захищений маршрут завантаження.
      // Авторизація виконується сервером, не в React.
      const response = await fetch(
        `${API}/api/materials/${materialId}/versions/${version.id}/download`,
        { credentials: "include", signal: controller.signal }
      );

      if (!response.ok) {
        throw new Error(
          response.status === 401 || response.status === 403 || response.status === 404
            ? "Немає доступу до PDF або файл не знайдено."
            : "Не вдалося отримати PDF для перегляду."
        );
      }

      const fileBlob = await response.blob();
      if (fileBlob.size === 0) {
        throw new Error("Отримано порожній файл PDF.");
      }

      // Blob URL дає змогу показати PDF, навіть якщо сервер пропонує завантаження.
      const objectUrl = URL.createObjectURL(
        new Blob([fileBlob], { type: "application/pdf" })
      );
      if (controller.signal.aborted) {
        URL.revokeObjectURL(objectUrl);
        return;
      }

      previewUrlRef.current = objectUrl;
      setPreviewUrl(objectUrl);
    } catch (error) {
      if (error.name !== "AbortError" && !controller.signal.aborted) {
        setPreviewError(error.message);
      }
    } finally {
      if (previewAbortRef.current === controller) {
        previewAbortRef.current = null;
        setPreviewLoading(false);
      }
    }
  }

  function toggleVersions(materialId) {
    closePreview();
    setOpenMaterialId((current) =>
      current === materialId ? null : materialId
    );

    setSelectedFiles([]);
    setVersionError("");
    setVersionMessage("");
  }

  async function handleUploadVersion(event, materialId) {
    event.preventDefault();
    if (uploading) return;

    if (selectedFiles.length < 1 || selectedFiles.length > 2) {
      setVersionError("Оберіть один або два файли для завантаження.");
      return;
    }

    const invalid = selectedFiles.find(
      (file) =>
        file.size === 0 ||
        file.size > 10 * 1024 * 1024 ||
        !/\.(pdf|docx|txt)$/i.test(file.name)
    );
    if (invalid) {
      setVersionError(
        `Файл «${invalid.name}» має бути PDF, DOCX або TXT розміром до 10 МіБ і не порожнім.`
      );
      return;
    }

    setUploading(true);
    setVersionError("");
    setVersionMessage("");
    const files = [...selectedFiles];

    try {
      const token = await getCsrfToken();
      const url = `${API}/api/materials/${materialId}/versions`;

      // Обидва HTTP-запити стартують одночасно. Кожний файл — окрема версія.
      // Promise.allSettled дозволяє повідомити і про частковий успіх.
      const results = await Promise.allSettled(
        files.map(async (file) => {
          const formData = new FormData();
          formData.append("file", file);
          const response = await fetch(url, {
            method: "POST",
            credentials: "include",
            headers: { "X-CSRF-TOKEN": token },
            body: formData,
          });
          const data = await response.json().catch(() => ({}));
          if (!response.ok) {
            throw new Error(
              `${file.name}: ${data.message || `HTTP ${response.status}`}`
            );
          }
          return { name: file.name, number: data.versionNumber };
        })
      );

      const succeeded = results
        .filter((result) => result.status === "fulfilled")
        .map((result) => result.value);
      const failed = results
        .filter((result) => result.status === "rejected")
        .map((result) => result.reason?.message || "Невідома помилка");

      if (succeeded.length) {
        const numbers = succeeded
          .map(({ number }) => `№${number}`)
          .join(", ");
        setVersionMessage(
          `Завантажено ${succeeded.length} із ${files.length} файлів. Нові версії: ${numbers}.`
        );
        setVersionRevision((value) => value + 1);
        setMaterials((items) =>
          items.map((item) =>
            item.id === materialId
              ? { ...item, versionCount: item.versionCount + succeeded.length }
              : item
          )
        );
      }
      if (failed.length) {
        setVersionError(`Не завантажено: ${failed.join("; ")}`);
      }

      setSelectedFiles([]);
      setFileInputKey((value) => value + 1);
    } catch (error) {
      setVersionError(error.message || "Не вдалося завантажити файли.");
    } finally {
      setUploading(false);
    }
  }

  async function handleCreateMaterial(event) {
    event.preventDefault();

    setCreating(true);
    setCreateError("");
    setCreateMessage("");

    try {
      const token = await getCsrfToken();

      const response = await fetch(`${API}/api/materials`, {
        method: "POST",
        credentials: "include",
        headers: {
          "Content-Type": "application/json",
          "X-CSRF-TOKEN": token,
        },
        body: JSON.stringify({
          title: createTitle.trim(),
          description: createDescription.trim(),
          keywords: createKeywords.trim(),
          disciplineId: createDisciplineId,
          accessCategoryId: Number(createCategoryId),
        }),
      });

      const data = await response.json().catch(() => ({}));

      if (!response.ok) {
        const validationMessage = data.errors
          ? Object.values(data.errors).flat().join(" ")
          : "";

        throw new Error(
          data.message ||
          validationMessage ||
          "Не вдалося створити матеріал."
        );
      }

      setCreateMessage(
        `Чернетку «${data.title}» створено. ` +
        "Додайте файл, а потім опублікуйте матеріал."
      );

      setCreateTitle("");
      setCreateDescription("");
      setCreateKeywords("");
      setCreateDisciplineId("");
      setCreateCategoryId("1");
      setShowCreate(false);
      setShowManage(true);
      setOpenMaterialId(data.id);

      setSearch("");
      setSearchInput("");
      setDisciplineId("");
      setFileType("");
      setAccessCategory("");
      setPage(1);
      setCatalogRevision((value) => value + 1);
    } catch (error) {
      setCreateError(error.message);
    } finally {
      setCreating(false);
    }
  }



async function handleChangeStatus(materialId, newStatus) {
  setStatusBusyId(materialId);
  setCatalogError("");

  try {
    const token = await getCsrfToken();

    const response = await fetch(
      `${API}/api/materials/${materialId}/status`,
      {
        method: "PATCH",
        credentials: "include",
        headers: {
          "Content-Type": "application/json",
          "X-CSRF-TOKEN": token,
        },
        body: JSON.stringify({ status: newStatus }),
      }
    );

    const data = await response.json().catch(() => ({}));

    if (!response.ok) {
      throw new Error(
        data.message || "Не вдалося змінити стан матеріалу."
      );
    }

    setCatalogRevision((value) => value + 1);
  } catch (error) {
    setCatalogError(error.message);
  } finally {
    setStatusBusyId(null);
  }
}



async function handleUpdateMaterial(materialId, payload) {
  const token = await getCsrfToken();

  const response = await fetch(
    `${API}/api/materials/${materialId}`,
    {
      method: "PATCH",
      credentials: "include",
      headers: {
        "Content-Type": "application/json",
        "X-CSRF-TOKEN": token,
      },
      body: JSON.stringify(payload),
    }
  );

  const data = await response.json().catch(() => ({}));

  if (!response.ok) {
    const validationMessage = data.errors
      ? Object.values(data.errors).flat().join(" ")
      : "";

    throw new Error(
      data.message ||
      validationMessage ||
      "Не вдалося зберегти зміни."
    );
  }

  setEditingMaterialId(null);
  setCatalogRevision((value) => value + 1);

  return data;
}

  function handleSearch(event) {
    event.preventDefault();
    setPage(1);
    setSearch(searchInput.trim());
  }

  if (checking) {
    return (
      <main className="auth-shell">
        <p>Перевірка сеансу...</p>
      </main>
    );
  }

  if (!user) {
    return (
      <main className="auth-shell">
        <section className="login-card">
          <div className="brand">EduCatalog</div>
          <p className="muted">
            Електронний каталог навчальних матеріалів
          </p>

          <h1>Вхід до системи</h1>

          <form onSubmit={handleLogin} className="login-form">
            <label htmlFor="email">Електронна пошта</label>
            <input
              id="email"
              type="email"
              autoComplete="username"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              required
              placeholder="student@educatalog.test"
            />

            <label htmlFor="password">Пароль</label>
            <input
              id="password"
              type="password"
              autoComplete="current-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
            />

            <button type="submit" disabled={busy}>
              {busy ? "Вхід..." : "Увійти"}
            </button>
          </form>

          {authError && (
            <p className="error" role="alert">{authError}</p>
          )}
        </section>
      </main>
    );
  }

  const roleLabel = user.roles
    .map((role) => roleNames[role] || role)
    .join(", ");

  const totalPages = Math.ceil(total / pageSize);

  return (
    <div className="app-shell">
      <header className="site-header">
        <div className="header-inner">
          <div className="brand">EduCatalog</div>

          <div className="account">
            <div className="account-info">
              <strong>{user.displayName}</strong>
              <span>{roleLabel}</span>
            </div>
            <button
              className="logout-button"
              onClick={handleLogout}
              disabled={busy}
            >
              Вийти
            </button>
          </div>
        </div>
      </header>

      <main className="main-content">
        <section className="intro">
          <p className="eyebrow">Навчальна платформа</p>
          <h1>Каталог навчальних матеріалів</h1>
          <p className="muted">
            Знаходьте конспекти, методичні матеріали та інші
            навчальні ресурси.
          </p>
        </section>

        {(user.roles.includes("TEACHER") ||
          user.roles.includes("ADMIN")) && (
          <section className="create-section">
            <button
              type="button"
              className="create-toggle"
              onClick={() => {
                setShowCreate((value) => !value);
                setCreateError("");
              }}
              aria-expanded={showCreate}
            >
              {showCreate
                ? "Скасувати створення"
                : "+ Додати навчальний матеріал"}
            </button>

            {createMessage && (
              <p className="success" role="status">
                {createMessage}
              </p>
            )}

            {showCreate && (
              <form
                className="create-form"
                onSubmit={handleCreateMaterial}
              >
                <h2>Новий навчальний матеріал</h2>

                <label htmlFor="create-title">Назва</label>
                <input
                  id="create-title"
                  type="text"
                  minLength={3}
                  maxLength={200}
                  required
                  value={createTitle}
                  onChange={(e) => setCreateTitle(e.target.value)}
                  placeholder="Наприклад: Вступ до JavaScript"
                />

                <label htmlFor="create-description">Опис</label>
                <textarea
                  id="create-description"
                  required
                  maxLength={2000}
                  rows={4}
                  value={createDescription}
                  onChange={(e) => setCreateDescription(e.target.value)}
                  placeholder="Короткий опис навчального матеріалу"
                />

                <label htmlFor="create-keywords">Ключові слова</label>
                <input
                  id="create-keywords"
                  type="text"
                  maxLength={300}
                  value={createKeywords}
                  onChange={(e) => setCreateKeywords(e.target.value)}
                  placeholder="JavaScript, програмування, основи"
                />

                <label htmlFor="create-discipline">Дисципліна</label>
                <select
                  id="create-discipline"
                  required
                  value={createDisciplineId}
                  onChange={(e) => setCreateDisciplineId(e.target.value)}
                >
                  <option value="">Оберіть дисципліну</option>
                  {disciplines.map((discipline) => (
                    <option key={discipline.id} value={discipline.id}>
                      {discipline.name}
                    </option>
                  ))}
                </select>

                <label htmlFor="create-category">Категорія доступу</label>
                <select
                  id="create-category"
                  value={createCategoryId}
                  onChange={(e) => setCreateCategoryId(e.target.value)}
                >
                  <option value="1">
                    Усі авторизовані користувачі
                  </option>
                  <option value="2">
                    Лише викладачі та адміністратори
                  </option>
                </select>

                <button type="submit" disabled={creating}>
                  {creating ? "Створення..." : "Створити матеріал"}
                </button>

                {createError && (
                  <p className="error" role="alert">{createError}</p>
                )}
              </form>
            )}
          </section>
        )}

        {(user.roles.includes("TEACHER") ||
          user.roles.includes("ADMIN")) && (
          <div className="mode-switch">
            <button
              type="button"
              className={!showManage ? "active" : ""}
              aria-pressed={!showManage}
              onClick={() => {
                setShowManage(false);
                setPage(1);
                setOpenMaterialId(null);
              }}
            >
              Загальний каталог
            </button>

            <button
              type="button"
              className={showManage ? "active" : ""}
              aria-pressed={showManage}
              onClick={() => {
                setShowManage(true);
                setPage(1);
                setOpenMaterialId(null);
              }}
            >
              {user.roles.includes("ADMIN")
                ? "Керування всіма матеріалами"
                : "Мої матеріали"}
            </button>
          </div>
        )}

        {user.roles.includes("ADMIN") && (
          <section className="admin-section">
            <button
              type="button"
              className="admin-toggle"
              aria-expanded={showAdminDisciplines}
              onClick={() =>
                setShowAdminDisciplines((value) => !value)
              }
            >
              {showAdminDisciplines
                ? "Закрити керування дисциплінами"
                : "Керування дисциплінами"}
            </button>

            {showAdminDisciplines && (
              <AdminDisciplines
                getCsrfToken={getCsrfToken}
                onChanged={() =>
                  setDisciplinesRevision((value) => value + 1)
                }
              />
            )}
          </section>
        )}

        {user.roles.includes("ADMIN") && (
          <section className="admin-section">
            <button
              type="button"
              className="admin-toggle"
              aria-expanded={showAdminUsers}
              onClick={() =>
                setShowAdminUsers((value) => !value)
              }
            >
              {showAdminUsers
                ? "Закрити керування користувачами"
                : "Керування користувачами"}
            </button>

            {showAdminUsers && (
              <AdminUsers
                getCsrfToken={getCsrfToken}
                currentUserId={user.id}
              />
            )}
          </section>
        )}

        <section className="filters" aria-label="Пошук і фільтри">
          <form className="search-form" onSubmit={handleSearch}>
            <label htmlFor="search">Пошук матеріалів</label>

            <div className="search-row">
              <input
                id="search"
                type="search"
                placeholder="Назва або ключове слово"
                maxLength={100}
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
              />
              <button type="submit">Знайти</button>
            </div>
          </form>

          <div className="discipline-filter">
            <label htmlFor="discipline">Дисципліна</label>
            <select
              id="discipline"
              value={disciplineId}
              onChange={(e) => {
                setDisciplineId(e.target.value);
                setPage(1);
              }}
            >
              <option value="">Усі дисципліни</option>

              {disciplines.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name}
                </option>
              ))}
            </select>
          </div>

          <div className="discipline-filter">
            <label htmlFor="file-type">Тип документа</label>
            <select
              id="file-type"
              value={fileType}
              onChange={(event) => {
                setFileType(event.target.value);
                setPage(1);
              }}
            >
              <option value="">Усі формати</option>
              <option value="pdf">PDF</option>
              <option value="docx">DOCX</option>
              <option value="txt">TXT</option>
            </select>
          </div>

          <div className="discipline-filter">
            <label htmlFor="access-category">Категорія доступу</label>
            <select
              id="access-category"
              value={accessCategory}
              onChange={(event) => {
                setAccessCategory(event.target.value);
                setPage(1);
              }}
            >
              <option value="">Усі доступні категорії</option>
              <option value="AUTHENTICATED">Усі авторизовані</option>
              {(user.roles.includes("ADMIN") ||
                user.roles.includes("TEACHER")) && (
                <option value="STAFF">Викладачі та адміністратори</option>
              )}
            </select>
          </div>

          {disciplineError && (
            <p className="error" role="alert">
              {disciplineError}
            </p>
          )}
        </section>

        <section aria-label="Результати пошуку">
          <div className="results-heading">
            <h2>Навчальні матеріали</h2>
            <span className="result-count">
              Знайдено: {total}
            </span>
          </div>

          {authError && (
            <p className="error" role="alert">{authError}</p>
          )}

          {catalogError && (
            <p className="error" role="alert">{catalogError}</p>
          )}

          {loading ? (
            <p className="status-message" role="status">
              Завантаження матеріалів...
            </p>
          ) : catalogError ? null : materials.length === 0 ? (
            <div className="empty-state">
              <h3>Матеріалів не знайдено</h3>
              <p>Спробуйте змінити пошук або дисципліну.</p>
            </div>
          ) : (
            <div className="material-grid">
              {materials.map((material) => (
                <article className="material-card" key={material.id}>
                  {showManage && (
                    <div className="management-panel">
                      <p>
                        <strong>Стан:</strong>{" "}
                        {material.status === "DRAFT"
                          ? "Чернетка"
                          : material.status === "PUBLISHED"
                          ? "Опубліковано"
                          : "Архів"}
                      </p>

                      <div className="status-actions">
                        {material.status !== "PUBLISHED" && (
                          <button
                            type="button"
                            disabled={statusBusyId === material.id}
                            onClick={() =>
                              handleChangeStatus(material.id, "PUBLISHED")
                            }
                          >
                            Опублікувати
                          </button>
                        )}

                        {material.status === "PUBLISHED" && (
                          <button
                            type="button"
                            disabled={statusBusyId === material.id}
                            onClick={() =>
                              handleChangeStatus(material.id, "DRAFT")
                            }
                          >
                            Зняти з публікації
                          </button>
                        )}

                        {material.status === "DRAFT" && (
                          <button
                            type="button"
                            disabled={statusBusyId === material.id}
                            onClick={() =>
                              handleChangeStatus(material.id, "ARCHIVED")
                            }
                          >
                            Архівувати
                          </button>
                        )}

                        {material.status === "ARCHIVED" && (
                          <button
                            type="button"
                            disabled={statusBusyId === material.id}
                            onClick={() =>
                              handleChangeStatus(material.id, "DRAFT")
                            }
                          >
                            Відновити чернетку
                          </button>
                        )}
                      </div>
                    </div>
                  )}

                  <div className="card-top">
                    <span className="discipline-badge">
                      {material.disciplineName}
                    </span>
                    {material.accessCategory === "STAFF" && (
                      <span className="staff-badge">
                        Для викладачів
                      </span>
                    )}
                  </div>

                  <h3>{material.title}</h3>
                  <p className="description">
                    {material.description}
                  </p>

                  {material.keywords && (
                    <p className="keywords">
                      {material.keywords}
                    </p>
                  )}

                  {showManage &&
                    (user.roles.includes("ADMIN") ||
                      (user.roles.includes("TEACHER") &&
                        material.authorId === user.id)) && (
                      <div className="edit-material-section">
                        <button
                          type="button"
                          className="edit-toggle"
                          aria-expanded={editingMaterialId === material.id}
                          onClick={() =>
                            setEditingMaterialId((current) =>
                              current === material.id ? null : material.id
                            )
                          }
                        >
                          {editingMaterialId === material.id
                            ? "Закрити редагування"
                            : "Редагувати матеріал"}
                        </button>

                        <div
                          className={`edit-collapse ${
                            editingMaterialId === material.id ? "is-open" : ""
                          }`}
                          aria-hidden={editingMaterialId !== material.id}
                          inert={editingMaterialId !== material.id}
                        >
                          <div className="edit-collapse-inner">
                            <EditMaterialForm
                              material={material}
                              disciplines={disciplines}
                              onSave={(payload) =>
                                handleUpdateMaterial(material.id, payload)
                              }
                              onCancel={() => setEditingMaterialId(null)}
                            />
                          </div>
                        </div>

                      </div>
                    )}

                  <div className="card-footer">
                    <span>Автор: {material.authorName}</span>
                    <span>
                      {material.versionCount === 0
                        ? "Файл ще не додано"
                        : `Версій: ${material.versionCount}`}
                    </span>
                  </div>

                  <div className="material-actions">
                    <button
                      type="button"
                      onClick={() => toggleVersions(material.id)}
                      aria-expanded={openMaterialId === material.id}
                    >
                      {openMaterialId === material.id
                        ? "Приховати версії"
                        : "Історія версій"}
                    </button>
                  </div>

                  <div
                    className={`versions-collapse ${
                      openMaterialId === material.id ? "is-open" : ""
                    }`}
                    aria-hidden={openMaterialId !== material.id}
                    inert={openMaterialId !== material.id}
                  >
                    <div className="versions-collapse-inner">
                      <div className="versions-panel">
                        <h4>Версії документа</h4>

                        {versionsLoading ? (
                          <p role="status">Завантаження версій...</p>
                        ) : versions.length === 0 && !versionError ? (
                          <p>До цього матеріалу ще не прикріплено файлів.</p>
                        ) : (
                          <ul className="version-list">
                            {versions.map((version) => (
                              <li className="version-entry" key={version.id}>
                                <div className="version-entry-info">
                                  <strong>Версія №{version.versionNumber}</strong>
                                  <span className="version-entry-name">
                                    {version.fileName}
                                  </span>
                                  <small className="version-entry-meta">
                                    Додано: {new Date(version.uploadedAt)
                                      .toLocaleDateString("uk-UA")}
                                    {" · Формат: "}
                                    {version.fileName?.split(".").pop()?.toUpperCase() || "невідомий"}
                                    {" · Розмір: "}
                                    {typeof version.sizeBytes === "number"
                                      ? version.sizeBytes < 1024
                                        ? `${version.sizeBytes} Б`
                                        : `${(version.sizeBytes / 1024).toFixed(1)} КіБ`
                                      : "не вказано"}
                                  </small>
                                </div>

                                <div className="version-entry-actions">
                                  {/\.pdf$/i.test(version.fileName || "") && (
                                    <button
                                      type="button"
                                      className="version-action version-action--preview"
                                      aria-pressed={previewVersion?.id === version.id}
                                      disabled={previewVersion?.id === version.id}
                                      onClick={() =>
                                        handlePreviewPdf(material.id, version)
                                      }
                                    >
                                      {previewVersion?.id === version.id
                                        ? "PDF відкрито"
                                        : "Переглянути PDF"}
                                    </button>
                                  )}
                                  <a
                                    href={`${API}/api/materials/${material.id}/versions/${version.id}/download`}
                                    className="version-action version-action--download"
                                  >
                                    Завантажити
                                  </a>
                                </div>
                              </li>
                            ))}
                          </ul>
                        )}

                        {previewVersion?.materialId === material.id && (
                          <section
                            className="version-preview-panel"
                            aria-label="Попередній перегляд PDF"
                          >
                            <div className="version-preview-header">
                              <div className="version-preview-title">
                                <span className="version-preview-eyebrow">
                                  Попередній перегляд · Версія №{previewVersion.number}
                                </span>
                                <strong>{previewVersion.fileName}</strong>
                              </div>
                              <button
                                type="button"
                                className="version-preview-close"
                                onClick={closePreview}
                              >
                                Закрити
                              </button>
                            </div>

                            {previewLoading && (
                              <p role="status" className="version-preview-status">
                                Завантаження PDF для перегляду...
                              </p>
                            )}
                            {previewError && (
                              <p role="alert" className="error">{previewError}</p>
                            )}
                            {previewUrl && (
                              <iframe
                                className="version-preview-frame"
                                title={`Перегляд PDF, версія №${previewVersion.number}`}
                                src={previewUrl}
                              />
                            )}
                          </section>
                        )}

                        {(user.roles.includes("ADMIN") ||
                          (user.roles.includes("TEACHER") &&
                          user.id === material.authorId)) && (
                          <form
                            className="upload-form"
                            onSubmit={(event) =>
                              handleUploadVersion(event, material.id)
                            }
                          >
                            <label htmlFor={`file-${material.id}`}>
                              Додати одну або дві версії одночасно (PDF, DOCX, TXT)
                            </label>

                            <input
                              key={fileInputKey}
                              id={`file-${material.id}`}
                              type="file"
                              multiple
                              accept=".pdf,.docx,.txt"
                              onChange={(event) => {
                                const files = Array.from(event.target.files || []);
                                if (files.length > 2) {
                                  setSelectedFiles([]);
                                  setVersionError("Можна обрати не більше двох файлів.");
                                  setFileInputKey((value) => value + 1);
                                } else {
                                  setSelectedFiles(files);
                                  setVersionError("");
                                }
                              }}
                            />

                            {selectedFiles.length > 0 && (
                              <small>Обрано файлів: {selectedFiles.length} із 2</small>
                            )}

                            <button
                              type="submit"
                              disabled={uploading || selectedFiles.length === 0}
                            >
                              {uploading ? "Завантаження..." : "Завантажити версії"}
                            </button>
                          </form>
                        )}

                        {versionError && (
                          <p className="error" role="alert">{versionError}</p>
                        )}

                        {versionMessage && (
                          <p className="success" role="status">
                            {versionMessage}
                          </p>
                        )}
                      </div>
                    </div>
                  </div>

                </article>
              ))}
            </div>
          )}

          {totalPages > 1 && !loading && !catalogError && (
            <nav className="pagination" aria-label="Сторінки каталогу">
              <button
                disabled={page === 1}
                onClick={() => setPage((p) => p - 1)}
              >
                Назад
              </button>

              <span>Сторінка {page} із {totalPages}</span>

              <button
                disabled={page >= totalPages}
                onClick={() => setPage((p) => p + 1)}
              >
                Далі
              </button>
            </nav>
          )}
        </section>
      </main>
    </div>
  );
}
