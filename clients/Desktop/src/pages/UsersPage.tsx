import {
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  Github,
  Loader2,
  Pencil,
  RefreshCw,
  Shield,
  Trash2,
  X
} from "lucide-react";
import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { deleteUser, listUsers, updateUser, updateUserRole } from "../api/adminUsersApi";
import { formatApiError } from "../api/errors";
import { Avatar } from "../components/Avatar";
import { PageHeader } from "../components/PageHeader";
import type { PagedResultDto, UserDto } from "../types/api";

interface UsersPageProps {
  currentUser: UserDto;
  onToast: (message: string) => void;
}

const USERS_PAGE_SIZE = 20;
const FALLBACK_ADMIN_ROLE_ID = 1;
const FALLBACK_USER_ROLE_ID = 2;

export function UsersPage({ currentUser, onToast }: UsersPageProps) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResultDto<UserDto> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [editingUser, setEditingUser] = useState<UserDto | null>(null);
  const [roleUser, setRoleUser] = useState<UserDto | null>(null);
  const [deletingUser, setDeletingUser] = useState<UserDto | null>(null);

  const loadUsers = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await listUsers({ page, pageSize: USERS_PAGE_SIZE });
      setResult(data);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [page]);

  useEffect(() => {
    void loadUsers();
  }, [loadUsers]);

  const items = result?.items ?? [];
  const totalCount = result?.totalCount ?? 0;
  const pageSize = result?.pageSize ?? USERS_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  const roleOptions = useMemo(() => {
    const discovered = new Map<string, number>();
    for (const u of items) {
      if (u.roleName && u.roleId > 0) {
        discovered.set(u.roleName, u.roleId);
      }
    }
    const adminId = discovered.get("Admin") ?? FALLBACK_ADMIN_ROLE_ID;
    const userId = discovered.get("User") ?? FALLBACK_USER_ROLE_ID;
    return [
      { roleName: "Admin", roleId: adminId },
      { roleName: "User", roleId: userId }
    ];
  }, [items]);

  return (
    <>
      <PageHeader
        title="Пользователи"
        description="Управление учётными записями, именами и ролями пользователей NetScope."
        action={
          <button
            type="button"
            className="gh-button"
            onClick={() => void loadUsers()}
            disabled={loading}
          >
            <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
          </button>
        }
      />

      {error && (
        <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
          <AlertCircle size={16} />
          <span>{error}</span>
        </div>
      )}

      <div className="standard-panel">
        <div className="panel-toolbar">
          <div>
            <b>Список пользователей</b>
            <small>Всего учётных записей: {totalCount}</small>
          </div>
        </div>

        {loading && !result ? (
          <div className="loading-panel" style={{ border: 0, borderRadius: 0 }}>
            <Loader2 size={18} className="spin" />
            <span>Загрузка пользователей…</span>
          </div>
        ) : (
          <>
            {items.map((u) => {
              const isSelf = u.id === currentUser.id;
              return (
                <div className="member-row admin-member-row" key={u.id}>
                  <Avatar initials={u.username.slice(0, 2).toUpperCase()} />
                  <div className="member-main">
                    <div className="rule-name-row">
                      <b>{u.username}</b>
                      <span className="visibility">#{u.id}</span>
                      {isSelf && <span className="visibility">Вы</span>}
                    </div>
                    <small>
                      Проектов: <b>{u.projectsCount}</b>
                      {u.isGitHubConnected && (
                        <span className="member-github-flag">
                          {" "}· <Github size={11} /> GitHub подключён
                        </span>
                      )}
                    </small>
                  </div>
                  <span className={`role-pill ${u.roleName === "Admin" ? "admin" : ""}`}>
                    {u.roleName}
                  </span>
                  <div className="member-actions">
                    <button
                      type="button"
                      className="gh-button compact"
                      onClick={() => setEditingUser(u)}
                    >
                      <Pencil size={12} /> Изменить имя
                    </button>
                    <button
                      type="button"
                      className="gh-button compact"
                      onClick={() => setRoleUser(u)}
                    >
                      <Shield size={12} /> Сменить роль
                    </button>
                    <button
                      type="button"
                      className="gh-button compact danger"
                      onClick={() => setDeletingUser(u)}
                    >
                      <Trash2 size={12} /> Удалить
                    </button>
                  </div>
                </div>
              );
            })}

            {items.length === 0 && (
              <div className="empty-state">Пользователи не найдены.</div>
            )}

            <div className="pagination-bar">
              <span className="pagination-info">
                Всего: <b>{totalCount}</b> · Страница <b>{page}</b> из <b>{totalPages}</b>
              </span>
              <div className="pagination-actions">
                <button
                  type="button"
                  className="gh-button compact"
                  disabled={page <= 1 || loading}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  <ChevronLeft size={13} /> Назад
                </button>
                <button
                  type="button"
                  className="gh-button compact"
                  disabled={page >= totalPages || loading}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  Вперёд <ChevronRight size={13} />
                </button>
              </div>
            </div>
          </>
        )}
      </div>

      {editingUser && (
        <EditUsernameModal
          user={editingUser}
          onClose={() => setEditingUser(null)}
          onSaved={(updated) => {
            setEditingUser(null);
            setResult((prev) =>
              prev
                ? {
                    ...prev,
                    items: prev.items.map((item) => (item.id === updated.id ? updated : item))
                  }
                : prev
            );
            onToast(`Имя пользователя #${updated.id} изменено на «${updated.username}».`);
          }}
        />
      )}

      {roleUser && (
        <ChangeRoleModal
          user={roleUser}
          roleOptions={roleOptions}
          onClose={() => setRoleUser(null)}
          onSaved={(updated) => {
            setRoleUser(null);
            setResult((prev) =>
              prev
                ? {
                    ...prev,
                    items: prev.items.map((item) => (item.id === updated.id ? updated : item))
                  }
                : prev
            );
            onToast(`Роль пользователя «${updated.username}» изменена на ${updated.roleName}.`);
          }}
        />
      )}

      {deletingUser && (
        <DeleteUserModal
          user={deletingUser}
          onClose={() => setDeletingUser(null)}
          onDeleted={() => {
            const removedName = deletingUser.username;
            setDeletingUser(null);
            void loadUsers();
            onToast(`Пользователь «${removedName}» удалён.`);
          }}
        />
      )}
    </>
  );
}

function EditUsernameModal({
  user,
  onClose,
  onSaved
}: {
  user: UserDto;
  onClose: () => void;
  onSaved: (updated: UserDto) => void;
}) {
  const [username, setUsername] = useState(user.username);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const trimmed = username.trim();
    if (trimmed.length < 3 || trimmed.length > 50) {
      setError("Имя пользователя должно содержать от 3 до 50 символов.");
      return;
    }

    setSubmitting(true);
    try {
      const updated = await updateUser(user.id, { username: trimmed });
      onSaved(updated);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">ПОЛЬЗОВАТЕЛЬ #{user.id}</span>
            <h2>Изменить имя</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            disabled={submitting}
            onClick={onClose}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          <label>
            Имя пользователя (3–50 символов)
            <input
              className="field"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              disabled={submitting}
              autoFocus
            />
          </label>

          <div className="modal-actions">
            <button type="button" className="gh-button" disabled={submitting} onClick={onClose}>
              Отмена
            </button>
            <button type="submit" className="gh-button primary" disabled={submitting}>
              {submitting && <Loader2 size={13} className="spin" />}
              Сохранить
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

function ChangeRoleModal({
  user,
  roleOptions,
  onClose,
  onSaved
}: {
  user: UserDto;
  roleOptions: Array<{ roleName: string; roleId: number }>;
  onClose: () => void;
  onSaved: (updated: UserDto) => void;
}) {
  const [selectedRoleId, setSelectedRoleId] = useState<number>(user.roleId);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      const updated = await updateUserRole(user.id, { roleId: selectedRoleId });
      onSaved(updated);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">ПОЛЬЗОВАТЕЛЬ #{user.id}</span>
            <h2>Сменить роль «{user.username}»</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            disabled={submitting}
            onClick={onClose}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          <label>
            Новая роль
            <select
              className="select-field"
              style={{ width: "100%", marginTop: 6 }}
              value={selectedRoleId}
              onChange={(e) => setSelectedRoleId(Number(e.target.value))}
              disabled={submitting}
            >
              {roleOptions.map((opt) => (
                <option key={opt.roleId} value={opt.roleId}>
                  {opt.roleName} (ID: {opt.roleId})
                </option>
              ))}
            </select>
          </label>

          <p className="helper">
            Последнего администратора в системе нельзя понизить до роли User.
          </p>

          <div className="modal-actions">
            <button type="button" className="gh-button" disabled={submitting} onClick={onClose}>
              Отмена
            </button>
            <button type="submit" className="gh-button primary" disabled={submitting}>
              {submitting && <Loader2 size={13} className="spin" />}
              Сохранить роль
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

function DeleteUserModal({
  user,
  onClose,
  onDeleted
}: {
  user: UserDto;
  onClose: () => void;
  onDeleted: () => void;
}) {
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleConfirm = async () => {
    setSubmitting(true);
    setError(null);
    try {
      await deleteUser(user.id);
      onDeleted();
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">УДАЛЕНИЕ ПОЛЬЗОВАТЕЛЯ</span>
            <h2>Удалить «{user.username}»?</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            disabled={submitting}
            onClick={onClose}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <p className="helper" style={{ fontSize: 12 }}>
          Учётная запись <b>{user.username}</b> (#{user.id}) будет удалена. Пользователя с
          существующими проектами или последнего администратора удалить нельзя.
        </p>

        {error && (
          <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
            <AlertCircle size={16} />
            <span>{error}</span>
          </div>
        )}

        <div className="modal-actions">
          <button type="button" className="gh-button" disabled={submitting} onClick={onClose}>
            Отмена
          </button>
          <button
            type="button"
            className="gh-button danger-solid"
            disabled={submitting}
            onClick={() => void handleConfirm()}
          >
            {submitting && <Loader2 size={13} className="spin" />}
            Удалить
          </button>
        </div>
      </div>
    </div>
  );
}
