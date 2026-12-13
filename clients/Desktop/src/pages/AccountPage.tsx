import { Github } from "lucide-react";
import { useState } from "react";
import { Avatar } from "../components/Avatar";
import { PageHeader } from "../components/PageHeader";

interface AccountPageProps {
  displayName: string;
  username: string;
  githubConnected: boolean;
  onSave: (name: string, login: string) => void;
  onToggleGithub: () => void;
}

export function AccountPage({
  displayName,
  username,
  githubConnected,
  onSave,
  onToggleGithub
}: AccountPageProps) {
  const [nameInput, setNameInput] = useState(displayName);
  const [loginInput, setLoginInput] = useState(username);

  return (
    <>
      <PageHeader title="Аккаунт" description="Личная информация и подключение GitHub." />
      <div className="account-grid">
        <section className="standard-panel account-card">
          <div className="account-user">
            <Avatar initials={nameInput.split(" ").map((x) => x[0]).join("").slice(0, 2).toUpperCase()} />
            <div>
              <h2>{displayName}</h2>
              <p>@{username}</p>
            </div>
            <span className="demo-badge">Демо-профиль</span>
          </div>
          <div className="account-fields">
            <label>
              Отображаемое имя
              <input className="field" value={nameInput} onChange={(e) => setNameInput(e.target.value)} />
            </label>
            <label>
              Имя пользователя
              <input className="field" value={loginInput} onChange={(e) => setLoginInput(e.target.value)} />
            </label>
            <button className="gh-button primary" onClick={() => onSave(nameInput.trim() || displayName, loginInput.trim() || username)}>
              Сохранить
            </button>
          </div>
        </section>
        <section className="standard-panel account-card">
          <div className="panel-toolbar">
            <div>
              <b>Подключённые сервисы</b>
              <small>Связанные учётные записи</small>
            </div>
          </div>
          <div className="connected-service">
            <div className="github-service"><Github size={25} /></div>
            <div>
              <b>GitHub</b>
              <small>{githubConnected ? username : "Не подключён"}</small>
            </div>
            <span className="connected-label" style={{ color: githubConnected ? "var(--green)" : "var(--muted)" }}>
              {githubConnected ? "Подключён" : "Отключён"}
            </span>
            <button className="gh-button" onClick={onToggleGithub}>
              {githubConnected ? "Отключить" : "Подключить"}
            </button>
          </div>
        </section>
      </div>
    </>
  );
}
