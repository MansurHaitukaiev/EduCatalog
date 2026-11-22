
import { useEffect, useState } from "react";

const API = "http://localhost:5013";

const roleNames = {
  STUDENT: "Студент",
  TEACHER: "Викладач",
  ADMIN: "Адміністратор",
};

export default function AdminUsers({
  getCsrfToken,
  currentUserId,
}) {
  const [users, setUsers] = useState([]);
  const [selectedRoles, setSelectedRoles] = useState({});
  const [loading, setLoading] = useState(true);
  const [busyId, setBusyId] = useState(null);
  const [revision, setRevision] = useState(0);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");

  useEffect(() => {
    const controller = new AbortController();

    setLoading(true);
    setError("");

    fetch(`${API}/api/admin/users`, {
      credentials: "include",
      signal: controller.signal,
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error("Не вдалося отримати користувачів.");
        }

        return response.json();
      })
      .then((data) => {
        setUsers(data);

        setSelectedRoles(
          Object.fromEntries(
            data.map((user) => [
              user.id,
              user.roles[0] || "STUDENT",
            ])
          )
        );
      })
      .catch((err) => {
        if (err.name !== "AbortError") {
          setError(err.message);
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setLoading(false);
        }
      });

    return () => controller.abort();
  }, [revision]);

  async function changeRole(user) {
    const newRole = selectedRoles[user.id];

    setBusyId(user.id);
    setError("");
    setMessage("");

    try {
      const token = await getCsrfToken();

      const response = await fetch(
        `${API}/api/admin/users/${user.id}/role`,
        {
          method: "PATCH",
          credentials: "include",
          headers: {
            "Content-Type": "application/json",
            "X-CSRF-TOKEN": token,
          },
          body: JSON.stringify({ role: newRole }),
        }
      );

      const data = await response.json().catch(() => ({}));

      if (!response.ok) {
        throw new Error(
          data.message || "Не вдалося змінити роль."
        );
      }

      setMessage(
        `Роль користувача ${user.email} змінено на ` +
        `${roleNames[newRole]}.`
      );

      setRevision((value) => value + 1);
    } catch (err) {
      setError(err.message);
    } finally {
      setBusyId(null);
    }
  }

  return (
    <section className="admin-users">
      <h2>Керування користувачами</h2>

      <p className="muted">
        Перегляд зареєстрованих користувачів
        і призначення ролей доступу.
      </p>

      {error && (
        <p className="error" role="alert">{error}</p>
      )}

      {message && (
        <p className="success" role="status">{message}</p>
      )}

      {loading ? (
        <p role="status">Завантаження користувачів...</p>
      ) : users.length === 0 ? (
        <p>Користувачів не знайдено.</p>
      ) : (
        <div className="admin-user-list">
          {users.map((user) => {
            const isSelf = user.id === currentUserId;
            const currentRole = user.roles[0] || "";
            const selectedRole =
              selectedRoles[user.id] || currentRole;

            return (
              <div className="admin-user" key={user.id}>
                <div className="admin-user-info">
                  <strong>{user.displayName}</strong>
                  <span>{user.email}</span>
                  <small>
                    Поточна роль:{" "}
                    {user.roles
                      .map((role) => roleNames[role] || role)
                      .join(", ") || "Не призначено"}
                  </small>

                  {isSelf && (
                    <small>
                      Це ваш обліковий запис.
                    </small>
                  )}
                </div>

                <div className="admin-user-actions">
                  <select
                    aria-label={`Роль користувача ${user.email}`}
                    value={selectedRole}
                    disabled={isSelf || busyId === user.id}
                    onChange={(event) =>
                      setSelectedRoles((previous) => ({
                        ...previous,
                        [user.id]: event.target.value,
                      }))
                    }
                  >
                    <option value="STUDENT">Студент</option>
                    <option value="TEACHER">Викладач</option>
                    <option value="ADMIN">Адміністратор</option>
                  </select>

                  <button
                    type="button"
                    disabled={
                      isSelf ||
                      busyId !== null ||
                      selectedRole === currentRole
                    }
                    onClick={() => changeRole(user)}
                  >
                    {busyId === user.id
                      ? "Збереження..."
                      : "Зберегти роль"}
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </section>
  );
}
