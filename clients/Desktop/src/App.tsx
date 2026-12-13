import { AlertCircle, ChevronRight, Loader2, LogOut, RefreshCw } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { normalizeApiBaseUrl } from "./api/storage";
import { NewProjectModal } from "./components/NewProjectModal";
import { ToastHost } from "./components/ToastHost";
import { Topbar } from "./components/Topbar";
import { AccountPage } from "./pages/AccountPage";
import { AnalysesPage } from "./pages/AnalysesPage";
import { AuthPage } from "./pages/AuthPage";
import { OverviewPage } from "./pages/OverviewPage";
import { ProjectDetailPage } from "./pages/ProjectDetailPage";
import { ProjectsPage } from "./pages/ProjectsPage";
import { RulesPage } from "./pages/RulesPage";
import { SettingsPage } from "./pages/SettingsPage";
import { UsersPage } from "./pages/UsersPage";
import { AppearanceProvider, useAppearance } from "./state/AppearanceContext";
import { AuthProvider, useAuth } from "./state/AuthContext";
import { ToastProvider, useToast } from "./state/ToastContext";
import type { ProjectDto, UserDto } from "./types/api";
import type { Page, ProjectTab } from "./types/ui";

function DesktopShell({ user, onLogout }: { user: UserDto; onLogout: () => void }) {
  const { resolvedTheme } = useAppearance();
  const { toast } = useToast();
  const isAdmin = user.roleName === "Admin";

  const [page, setPage] = useState<Page>("overview");
  const [selectedProjectId, setSelectedProjectId] = useState<number | null>(null);
  const [selectedProjectCache, setSelectedProjectCache] = useState<ProjectDto | null>(null);
  const [projectTab, setProjectTab] = useState<ProjectTab>("analyses");
  const [query, setQuery] = useState("");
  const [showNewProject, setShowNewProject] = useState(false);
  const [profileMenu, setProfileMenu] = useState(false);
  const [dataRefreshKey, setDataRefreshKey] = useState(0);

  const searchInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (page === "users" && !isAdmin) {
      setPage("overview");
    }
  }, [page, isAdmin]);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        searchInputRef.current?.focus();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  function openProjectById(projectId: number, initialProject: ProjectDto | null = null, tab: ProjectTab = "analyses") {
    setSelectedProjectId(projectId);
    setSelectedProjectCache(initialProject);
    setProjectTab(tab);
    setPage("projects");
  }

  function navigate(next: Page) {
    if (next === "users" && !isAdmin) {
      setPage("overview");
      setProfileMenu(false);
      return;
    }
    if (next === "projects") {
      setSelectedProjectId(null);
      setSelectedProjectCache(null);
    }
    setPage(next);
    setProfileMenu(false);
  }

  const pageTitle: Record<Page, string> = {
    overview: "Главная",
    projects: selectedProjectCache ? selectedProjectCache.name : "Проекты",
    analyses: "Анализы",
    rules: "Правила",
    account: "Аккаунт",
    users: "Пользователи",
    settings: "Настройки"
  };

  const showPageContext = page === "account" || page === "users" || page === "settings";

  return (
    <div className={`app ${resolvedTheme}`}>
      <Topbar
        user={user}
        page={page}
        query={query}
        profileMenu={profileMenu}
        searchInputRef={searchInputRef}
        onNavigate={navigate}
        onQueryChange={setQuery}
        onOpenNewProject={() => setShowNewProject(true)}
        onToggleProfileMenu={() => setProfileMenu((v) => !v)}
        onCloseProfileMenu={() => setProfileMenu(false)}
        onLogout={onLogout}
      />

      <main className="main-shell">
        {page === "projects" && selectedProjectId !== null ? (
          <ProjectDetailPage
            projectId={selectedProjectId}
            initialProject={selectedProjectCache}
            projectTab={projectTab}
            onBack={() => {
              setSelectedProjectId(null);
              setSelectedProjectCache(null);
            }}
            onTabChange={setProjectTab}
            onProjectUpdated={(updated) => {
              setSelectedProjectCache(updated);
              setDataRefreshKey((k) => k + 1);
              toast(`Проект «${updated.name}» обновлён.`);
            }}
            onProjectDeleted={() => {
              setSelectedProjectId(null);
              setSelectedProjectCache(null);
              setDataRefreshKey((k) => k + 1);
              toast("Проект удалён.");
            }}
            onToast={toast}
          />
        ) : (
          <>
            {showPageContext && (
              <div className="page-context">
                <div className="context-breadcrumb">
                  <span>NetScope</span>
                  <ChevronRight size={14} />
                  <b>{pageTitle[page]}</b>
                </div>
              </div>
            )}
            {page === "overview" && (
              <OverviewPage
                user={user}
                refreshKey={dataRefreshKey}
                onOpenProject={(projectId) => openProjectById(projectId)}
                onNavigate={navigate}
                onNew={() => setShowNewProject(true)}
              />
            )}
            {page === "projects" && (
              <ProjectsPage
                isAdmin={isAdmin}
                query={query}
                refreshKey={dataRefreshKey}
                onQueryChange={setQuery}
                onSelect={(project) => openProjectById(project.id, project)}
                onNew={() => setShowNewProject(true)}
              />
            )}
            {page === "analyses" && (
              <AnalysesPage
                isAdmin={isAdmin}
                onOpenProject={(projectId) => openProjectById(projectId)}
                onToast={toast}
              />
            )}
            {page === "rules" && (
              <RulesPage
                isAdmin={isAdmin}
                onOpenProject={(projectId) => openProjectById(projectId, null, "rules")}
                onToast={toast}
              />
            )}
            {page === "account" && <AccountPage onToast={toast} />}
            {page === "users" && isAdmin && <UsersPage currentUser={user} onToast={toast} />}
            {page === "settings" && <SettingsPage />}
          </>
        )}
      </main>

      {showNewProject && (
        <NewProjectModal
          onClose={() => setShowNewProject(false)}
          onCreated={(created) => {
            setShowNewProject(false);
            setDataRefreshKey((k) => k + 1);
            openProjectById(created.id, created);
            toast(`Проект «${created.name}» создан.`);
          }}
        />
      )}
    </div>
  );
}

function ConnectionErrorScreen() {
  const { apiBaseUrl, connectionError, logout, refreshUser, updateApiBaseUrl } = useAuth();
  const { toast } = useToast();
  const [urlInput, setUrlInput] = useState(apiBaseUrl);

  const handleSaveAndRetry = () => {
    const normalized = normalizeApiBaseUrl(urlInput);
    if (!normalized) {
      toast("Некорректный URL (ожидается http:// или https://).");
      return;
    }
    updateApiBaseUrl(normalized);
    setUrlInput(normalized);
    void refreshUser();
  };

  return (
    <div className="auth-shell">
      <div className="auth-card standard-panel">
        <div className="alert-error" role="alert">
          <AlertCircle size={16} />
          <span>Не удалось подключиться к серверу NetScope.</span>
        </div>
        <p className="helper" style={{ marginTop: 10 }}>
          {connectionError ?? "Проверьте, что Backend запущен и доступен по указанному адресу."}
        </p>
        <div className="auth-server-row" style={{ marginTop: 12 }}>
          <input
            className="field mono"
            type="text"
            value={urlInput}
            onChange={(e) => setUrlInput(e.target.value)}
            placeholder="http://localhost:5000"
            aria-label="API Base URL"
          />
          <button type="button" className="gh-button primary" onClick={handleSaveAndRetry}>
            <RefreshCw size={13} /> Повторить
          </button>
        </div>
        <button type="button" className="gh-button full" onClick={logout} style={{ marginTop: 12 }}>
          <LogOut size={14} /> Выйти из аккаунта
        </button>
      </div>
    </div>
  );
}

function AuthGate() {
  const { status, user, logout } = useAuth();
  const { resolvedTheme } = useAppearance();

  if (status === "checking") {
    return (
      <div className={`app ${resolvedTheme}`}>
        <div className="auth-shell">
          <div className="checking-box">
            <Loader2 size={20} className="spin" />
            <span>Проверка сессии…</span>
          </div>
        </div>
      </div>
    );
  }

  if (status === "connection_error") {
    return (
      <div className={`app ${resolvedTheme}`}>
        <ConnectionErrorScreen />
      </div>
    );
  }

  if (status === "unauthenticated" || !user) {
    return (
      <div className={`app ${resolvedTheme}`}>
        <AuthPage />
      </div>
    );
  }

  return <DesktopShell user={user} onLogout={logout} />;
}

export function App() {
  return (
    <AppearanceProvider>
      <ToastProvider>
        <AuthProvider>
          <AuthGate />
          <ToastHost />
        </AuthProvider>
      </ToastProvider>
    </AppearanceProvider>
  );
}

export default App;
