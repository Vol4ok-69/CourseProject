import { Activity, ChevronDown, Code2, Command, LayoutGrid, LogOut, Moon, Plus, Search, Settings, ShieldCheck, Sun, Users } from "lucide-react";
import type { RefObject } from "react";
import logoIcon from "../assets/netscope-logo-icon.svg";
import { useAppearance } from "../state/AppearanceContext";
import type { UserDto } from "../types/api";
import type { Page } from "../types/ui";
import { Avatar } from "./Avatar";

interface TopbarProps {
  user: UserDto;
  page: Page;
  query: string;
  profileMenu: boolean;
  searchInputRef: RefObject<HTMLInputElement>;
  onNavigate: (page: Page) => void;
  onQueryChange: (value: string) => void;
  onOpenNewProject: () => void;
  onToggleProfileMenu: () => void;
  onCloseProfileMenu: () => void;
  onLogout: () => void;
}

const topLinks: { id: Page; label: string; icon: typeof LayoutGrid }[] = [
  { id: "overview", label: "Главная", icon: LayoutGrid },
  { id: "projects", label: "Проекты", icon: Code2 },
  { id: "analyses", label: "Анализы", icon: Activity },
  { id: "rules", label: "Правила", icon: ShieldCheck }
];

export function Topbar({
  user,
  page,
  query,
  profileMenu,
  searchInputRef,
  onNavigate,
  onQueryChange,
  onOpenNewProject,
  onToggleProfileMenu,
  onCloseProfileMenu,
  onLogout
}: TopbarProps) {
  const { resolvedTheme, setThemeMode } = useAppearance();
  const isAdmin = user.roleName === "Admin";
  const initials = user.username.slice(0, 2).toUpperCase();

  return (
    <header className="global-header">
      <div className="global-header-inner">
        <button className="brand-mark" onClick={() => onNavigate("overview")} aria-label="NetScope – главная">
          <img src={logoIcon} alt="NetScope" width={20} height={20} />
        </button>
        <button className="brand-name" onClick={() => onNavigate("overview")}>NetScope</button>
        <span className="header-divider" />
        <nav className="global-nav">
          {topLinks.map((item) => {
            const Icon = item.icon;
            return (
              <button
                key={item.id}
                className={page === item.id ? "active" : ""}
                onClick={() => onNavigate(item.id)}
              >
                <Icon size={16} />
                {item.label}
              </button>
            );
          })}
        </nav>
        <div className="global-search">
          <Search size={16} />
          <input
            ref={searchInputRef}
            value={query}
            onChange={(e) => onQueryChange(e.target.value)}
            placeholder="Поиск проектов…"
          />
          <kbd><Command size={10} /> K</kbd>
        </div>
        <div className="header-actions">
          <button className="header-icon" title="Создать проект" onClick={onOpenNewProject}>
            <Plus size={17} />
          </button>
          <span className="header-divider" />
          <div className="profile-wrap">
            <button className="profile-trigger" onClick={onToggleProfileMenu} aria-label="Меню профиля">
              <Avatar initials={initials} />
              <ChevronDown size={13} />
            </button>
            {profileMenu && (
              <div className="profile-menu">
                <div className="profile-menu-user">
                  <Avatar initials={initials} />
                  <span>
                    <b>@{user.username}</b>
                    <small>{user.roleName}</small>
                  </span>
                </div>
                <div className="menu-separator" />
                <button onClick={() => onNavigate("account")}>Ваш аккаунт</button>
                {isAdmin && (
                  <button onClick={() => onNavigate("users")}><Users size={14} /> Пользователи</button>
                )}
                <button onClick={() => onNavigate("settings")}><Settings size={14} /> Настройки</button>
                <button
                  onClick={() => {
                    setThemeMode(resolvedTheme === "light" ? "dark" : "light");
                    onCloseProfileMenu();
                  }}
                >
                  {resolvedTheme === "light" ? <Moon size={14} /> : <Sun size={14} />}
                  {resolvedTheme === "light" ? "Тёмная тема" : "Светлая тема"}
                </button>
                <div className="menu-separator" />
                <button
                  onClick={() => {
                    onCloseProfileMenu();
                    onLogout();
                  }}
                >
                  <LogOut size={14} /> Выйти
                </button>
              </div>
            )}
          </div>
        </div>
      </div>
    </header>
  );
}
