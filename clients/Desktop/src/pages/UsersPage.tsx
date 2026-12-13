import { Plus, X } from "lucide-react";
import { useState } from "react";
import { Avatar } from "../components/Avatar";
import { PageHeader } from "../components/PageHeader";
import type { DemoUserItem } from "../types/ui";

interface UsersPageProps {
  users: DemoUserItem[];
  onAddUser: (u: DemoUserItem) => void;
  onToggleRole: (login: string) => void;
}

export function UsersPage({ users, onAddUser, onToggleRole }: UsersPageProps) {
  const [showInvite, setShowInvite] = useState(false);
  const [inviteName, setInviteName] = useState("");
  const [inviteLogin, setInviteLogin] = useState("");

  return (
    <>
      <PageHeader title="Пользователи" description="Управление учётными записями и ролями." />
      <div className="standard-panel">
        <div className="panel-toolbar">
          <div>
            <b>Пользователи</b>
            <small>Участники рабочего пространства</small>
          </div>
          <button className="gh-button primary" onClick={() => setShowInvite(true)}>
            <Plus size={14} /> Пригласить
          </button>
        </div>
        {users.map((u) => (
          <div className="member-row" key={u.login}>
            <Avatar initials={u.name.split(" ").map((x) => x[0]).join("").slice(0, 2).toUpperCase()} />
            <div>
              <b>{u.name}</b>
              <small>@{u.login}</small>
            </div>
            <span className="role-pill">{u.role}</span>
            <button className="gh-button compact" onClick={() => onToggleRole(u.login)}>
              Сменить роль
            </button>
          </div>
        ))}
      </div>

      {showInvite && (
        <div className="modal-backdrop" onMouseDown={() => setShowInvite(false)}>
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">ПОЛЬЗОВАТЕЛИ</span>
                <h2>Пригласить участника</h2>
              </div>
              <button className="header-icon" onClick={() => setShowInvite(false)}><X size={18} /></button>
            </div>
            <label>
              Имя
              <input className="field" value={inviteName} onChange={(e) => setInviteName(e.target.value)} placeholder="Имя участника" />
            </label>
            <div style={{ height: 10 }} />
            <label>
              Логин
              <input className="field" value={inviteLogin} onChange={(e) => setInviteLogin(e.target.value)} placeholder="username" />
            </label>
            <p className="helper">Демо-режим: участник будет добавлен только в локальный список.</p>
            <div className="modal-actions">
              <button className="gh-button" onClick={() => setShowInvite(false)}>Отмена</button>
              <button
                className="gh-button primary"
                onClick={() => {
                  const name = inviteName.trim() || "New Member";
                  const login = inviteLogin.trim() || `user-${Date.now().toString().slice(-4)}`;
                  onAddUser({ name, login, role: "User" });
                  setInviteName("");
                  setInviteLogin("");
                  setShowInvite(false);
                }}
              >
                Добавить
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
