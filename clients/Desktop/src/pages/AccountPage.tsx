import { Github } from "lucide-react";
import { Avatar } from "../components/Avatar";
import { PageHeader } from "../components/PageHeader";
import type { UserDto } from "../types/api";

interface AccountPageProps {
  user: UserDto;
}

export function AccountPage({ user }: AccountPageProps) {
  const initials = user.username.slice(0, 2).toUpperCase();

  return (
    <>
      <PageHeader title="Аккаунт" description="Личная информация и подключение интеграций." />
      <div className="account-grid">
        <section className="standard-panel account-card">
          <div className="account-user">
            <Avatar initials={initials} />
            <div>
              <h2>{user.username}</h2>
              <p>Роль: {user.roleName}</p>
            </div>
            <span className="visibility">#{user.id}</span>
          </div>
          <p className="helper" style={{ marginTop: 14 }}>
            Управление именем пользователя, паролем, GitHub PAT и Telegram-ботом будет подключено на Этапе 6.
          </p>
        </section>
        <section className="standard-panel account-card">
          <div className="panel-toolbar">
            <div>
              <b>Подключённые сервисы</b>
              <small>Связанные учётные записи</small>
            </div>
          </div>
          <div className="connected-service">
            <div className="github-service">
              <Github size={25} />
            </div>
            <div>
              <b>GitHub</b>
              <small>{user.isGitHubConnected ? "Токен подключён" : "Не подключён"}</small>
            </div>
            <span
              className="connected-label"
              style={{ color: user.isGitHubConnected ? "var(--green)" : "var(--muted)" }}
            >
              {user.isGitHubConnected ? "Подключён" : "Отключён"}
            </span>
          </div>
        </section>
      </div>
    </>
  );
}
