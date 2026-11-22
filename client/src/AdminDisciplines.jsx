
import { useEffect, useState } from "react";

const API = "http://localhost:5013";

export default function AdminDisciplines({
  getCsrfToken,
  onChanged,
}) {
  const [disciplines, setDisciplines] = useState([]);
  const [code, setCode] = useState("");
  const [name, setName] = useState("");

  const [loading, setLoading] = useState(true);
  const [creating, setCreating] = useState(false);
  const [busyId, setBusyId] = useState(null);
  const [revision, setRevision] = useState(0);

  const [error, setError] = useState("");
  const [message, setMessage] = useState("");

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);

    fetch(`${API}/api/disciplines?includeInactive=true`, {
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
      .catch((err) => {
        if (err.name !== "AbortError") setError(err.message);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [revision]);

  function refresh() {
    setRevision((value) => value + 1);
    onChanged();
  }

  async function handleCreate(event) {
    event.preventDefault();

    setCreating(true);
    setError("");
    setMessage("");

    try {
      const token = await getCsrfToken();

      const response = await fetch(`${API}/api/disciplines`, {
        method: "POST",
        credentials: "include",
        headers: {
          "Content-Type": "application/json",
          "X-CSRF-TOKEN": token,
        },
        body: JSON.stringify({
          code: code.trim().toUpperCase(),
          name: name.trim(),
        }),
      });

      const data = await response.json().catch(() => ({}));

      if (!response.ok) {
        const details = data.errors
          ? Object.values(data.errors).flat().join(" ")
          : "";

        throw new Error(
          data.message || details || "Помилка створення."
        );
      }

      setCode("");
      setName("");
      setMessage("Дисципліну успішно додано.");
      refresh();
    } catch (err) {
      setError(err.message);
    } finally {
      setCreating(false);
    }
  }

  async function changeActive(discipline) {
    setBusyId(discipline.id);
    setError("");
    setMessage("");

    try {
      const token = await getCsrfToken();

      const response = await fetch(
        `${API}/api/disciplines/${discipline.id}/active`,
        {
          method: "PATCH",
          credentials: "include",
          headers: {
            "Content-Type": "application/json",
            "X-CSRF-TOKEN": token,
          },
          body: JSON.stringify({
            active: !discipline.active,
          }),
        }
      );

      if (!response.ok) {
        throw new Error("Не вдалося змінити стан дисципліни.");
      }

      setMessage("Стан дисципліни змінено.");
      refresh();
    } catch (err) {
      setError(err.message);
    } finally {
      setBusyId(null);
    }
  }

  return (
    <section className="admin-disciplines">
      <h2>Керування дисциплінами</h2>

      <form onSubmit={handleCreate} className="admin-form">
        <h3>Нова дисципліна</h3>

        <label htmlFor="discipline-code">Код</label>
        <input
          id="discipline-code"
          value={code}
          onChange={(e) => setCode(e.target.value)}
          placeholder="Наприклад: JAVA"
          minLength={2}
          maxLength={30}
          pattern="[A-Za-z0-9_-]+"
          required
        />

        <label htmlFor="discipline-name">Назва</label>
        <input
          id="discipline-name"
          value={name}
          onChange={(e) => setName(e.target.value)}
          placeholder="Наприклад: Програмування мовою Java"
          minLength={2}
          maxLength={200}
          required
        />

        <button type="submit" disabled={creating}>
          {creating ? "Створення..." : "Додати дисципліну"}
        </button>
      </form>

      {error && (
        <p className="error" role="alert">{error}</p>
      )}

      {message && (
        <p className="success" role="status">{message}</p>
      )}

      <h3>Список дисциплін</h3>

      {loading ? (
        <p role="status">Завантаження...</p>
      ) : (
        <div className="admin-discipline-list">
          {disciplines.map((discipline) => (
            <div className="admin-discipline" key={discipline.id}>
              <div>
                <strong>{discipline.name}</strong>
                <p>
                  {discipline.code} ·{" "}
                  {discipline.active
                    ? "Активна"
                    : "Неактивна"}
                </p>
              </div>

              <button
                type="button"
                disabled={busyId === discipline.id}
                onClick={() => changeActive(discipline)}
              >
                {discipline.active
                  ? "Деактивувати"
                  : "Активувати"}
              </button>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}
