
import { useState } from "react";

export default function EditMaterialForm({
  material,
  disciplines,
  onSave,
  onCancel,
}) {
  const [title, setTitle] = useState(material.title);
  const [description, setDescription] =
    useState(material.description);
  const [keywords, setKeywords] =
    useState(material.keywords || "");
  const [disciplineId, setDisciplineId] =
    useState(material.disciplineId);

  const [categoryId, setCategoryId] = useState(
    material.accessCategory === "STAFF" ? "2" : "1"
  );

  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  async function handleSubmit(event) {
    event.preventDefault();
    setSaving(true);
    setError("");

    try {
      await onSave({
        title: title.trim(),
        description: description.trim(),
        keywords: keywords.trim(),
        disciplineId,
        accessCategoryId: Number(categoryId),
      });
    } catch (err) {
      setError(err.message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <form className="edit-form" onSubmit={handleSubmit}>
      <h4>Редагування матеріалу</h4>

      <label htmlFor={`edit-title-${material.id}`}>
        Назва
      </label>
      <input
        id={`edit-title-${material.id}`}
        value={title}
        onChange={(e) => setTitle(e.target.value)}
        required
        minLength={3}
        maxLength={200}
      />

      <label htmlFor={`edit-description-${material.id}`}>
        Опис
      </label>
      <textarea
        id={`edit-description-${material.id}`}
        rows={4}
        value={description}
        onChange={(e) => setDescription(e.target.value)}
        required
        maxLength={2000}
      />

      <label htmlFor={`edit-keywords-${material.id}`}>
        Ключові слова
      </label>
      <input
        id={`edit-keywords-${material.id}`}
        value={keywords}
        onChange={(e) => setKeywords(e.target.value)}
        maxLength={300}
      />

      <label htmlFor={`edit-discipline-${material.id}`}>
        Дисципліна
      </label>
      <select
        id={`edit-discipline-${material.id}`}
        value={disciplineId}
        onChange={(e) => setDisciplineId(e.target.value)}
        required
      >
        {disciplines.map((discipline) => (
          <option key={discipline.id} value={discipline.id}>
            {discipline.name}
          </option>
        ))}
      </select>

      <label htmlFor={`edit-access-${material.id}`}>
        Категорія доступу
      </label>
      <select
        id={`edit-access-${material.id}`}
        value={categoryId}
        onChange={(e) => setCategoryId(e.target.value)}
      >
        <option value="1">
          Усі авторизовані користувачі
        </option>
        <option value="2">
          Лише викладачі та адміністратори
        </option>
      </select>

      {error && (
        <p className="error" role="alert">{error}</p>
      )}

      <div className="edit-actions">
        <button type="submit" disabled={saving}>
          {saving ? "Збереження..." : "Зберегти зміни"}
        </button>

        <button
          type="button"
          className="cancel-button"
          onClick={onCancel}
          disabled={saving}
        >
          Скасувати
        </button>
      </div>
    </form>
  );
}
