import { useEffect, useMemo, useRef, useState } from "react";
import {
  Activity, AlertTriangle, ArrowLeft, ArrowRight, ArrowUpRight, Check, CheckCircle2,
  ChevronDown, ChevronRight, Clock3, Code2, Command, FileCode2, Filter, FolderGit2,
  GitBranch, GitCommitHorizontal, Github, LayoutGrid, LockKeyhole, Monitor, Moon, Plus,
  Search, Settings, ShieldCheck, Sun, Users, X, Zap
} from "lucide-react";

import type { ReactNode } from "react";
import logoIcon from "./assets/netscope-logo-icon.svg";
import logoFull from "./assets/netscope-logo-full.svg";

type Page = "overview" | "projects" | "analyses" | "rules" | "account" | "users" | "settings";
type ProjectTab = "analyses" | "commits" | "rules";
type Severity = "Critical" | "High" | "Medium" | "Low" | "Info";
type ThemeMode = "system" | "light" | "dark";

type Project = {
  id: number;
  name: string;
  repo: string;
  language: string;
  updated: string;
  analyses: number;
  findings: number;
  status: string;
  branch: string;
  description: string;
  visibility: "Private" | "Public";
};

type Finding = {
  id: string;
  project: string;
  analysisId: number;
  rule: string;
  title: string;
  severity: Severity;
  analyzer: string;
  file: string;
  line: number;
  description: string;
};

type AnalysisItem = {
  id: number;
  project: string;
  commit: string;
  message: string;
  date: string;
  status: string;
  findings: number;
  duration: string;
};

type RuleItem = {
  id: string;
  name: string;
  analyzer: string;
  severity: Severity;
};

type UserItem = {
  name: string;
  login: string;
  role: "Admin" | "User";
};

const initialProjects: Project[] = [
  { id: 1, name: "CourseProject", repo: "ivankizim/CourseProject", language: "C#", updated: "12 минут назад", analyses: 18, findings: 24, status: "Completed", branch: "main", description: "Курсовой проект – система анализа структуры и качества программного кода.", visibility: "Private" },
  { id: 2, name: "DatabaseAnalyzer", repo: "ivankizim/DatabaseAnalyzer", language: "C#", updated: "Вчера", analyses: 12, findings: 8, status: "Completed", branch: "develop", description: "Инструменты анализа схем баз данных и проверки структурных правил.", visibility: "Private" },
  { id: 3, name: "NetScope", repo: "ivankizim/NetScope", language: "C# · TypeScript", updated: "5 декабря", analyses: 9, findings: 0, status: "Running", branch: "main", description: "Платформа статического анализа проектов и агрегирования результатов.", visibility: "Private" },
  { id: 4, name: "DesktopClient", repo: "ivankizim/DesktopClient", language: "TypeScript", updated: "4 декабря", analyses: 3, findings: 11, status: "Failed", branch: "feature/ui", description: "Клиентское приложение для работы с NetScope API.", visibility: "Private" }
];

const initialFindings: Finding[] = [
  { id: "RSL-1042", project: "CourseProject", analysisId: 284, rule: "SEC003", title: "Использование небезопасного TLS", severity: "Critical", analyzer: "Security", file: "src/Infrastructure/HttpClientFactory.cs", line: 84, description: "Обнаружена конфигурация, отключающая проверку сертификата сервера. Это может привести к атаке посредника." },
  { id: "RSL-1039", project: "CourseProject", analysisId: 284, rule: "DB04", title: "Отсутствует индекс внешнего ключа", severity: "High", analyzer: "Database", file: "src/Infrastructure/Configurations/OrderConfiguration.cs", line: 32, description: "Внешний ключ используется в связях, но индекс для соответствующего столбца не обнаружен." },
  { id: "RSL-1036", project: "CourseProject", analysisId: 284, rule: "CSHARP002", title: "Слишком длинный метод", severity: "Medium", analyzer: "CSharp", file: "src/Application/Services/ProjectService.cs", line: 118, description: "Метод превышает установленный порог сложности и размера. Рассмотрите разделение ответственности." },
  { id: "RSL-1028", project: "DatabaseAnalyzer", analysisId: 282, rule: "SQL002", title: "Потенциально неэффективный запрос", severity: "Low", analyzer: "Sql", file: "src/Infrastructure/Repositories/ProjectRepository.cs", line: 67, description: "Обнаружена конструкция запроса, которая может приводить к избыточной загрузке данных." },
  { id: "RSL-1021", project: "DesktopClient", analysisId: 281, rule: "SEC001", title: "Возможное хранение секрета", severity: "High", analyzer: "Security", file: "src/Api/appsettings.Development.json", line: 14, description: "В конфигурации обнаружена строка, похожая на секрет. Проверьте источник значения и способ хранения." }
];

const initialAnalyses: AnalysisItem[] = [
  { id: 284, project: "CourseProject", commit: "a7e163d", message: "feat(cli): add admin commands", date: "08.12.2026, 12:41", status: "Completed", findings: 24, duration: "2 мин 18 сек" },
  { id: 283, project: "NetScope", commit: "b83c21a", message: "fix(api): stabilize query filters", date: "07.12.2026, 18:06", status: "Running", findings: 0, duration: "Выполняется" },
  { id: 282, project: "DatabaseAnalyzer", commit: "9f1d8a2", message: "refactor: isolate metadata reader", date: "07.12.2026, 15:22", status: "Completed", findings: 8, duration: "1 мин 46 сек" },
  { id: 281, project: "DesktopClient", commit: "e21ac04", message: "feat: initial desktop shell", date: "06.12.2026, 11:06", status: "Failed", findings: 11, duration: "43 сек" }
];

const rulesCatalog: RuleItem[] = [
  { id: "CSHARP001", name: "Большой класс", analyzer: "CSharp", severity: "Medium" },
  { id: "CSHARP002", name: "Длинный метод", analyzer: "CSharp", severity: "Medium" },
  { id: "DB01", name: "Нарушение нормализации", analyzer: "Database", severity: "High" },
  { id: "DB04", name: "Отсутствует индекс внешнего ключа", analyzer: "Database", severity: "High" },
  { id: "SQL001", name: "Проблемная конструкция SQL", analyzer: "Sql", severity: "Medium" },
  { id: "SEC003", name: "Небезопасный TLS", analyzer: "Security", severity: "Critical" }
];

const initialDisabledRulesByProject: Record<number, string[]> = {
  1: ["CSHARP002", "DB04"],
  2: ["SQL001"],
  3: ["SEC003"]
};

const initialUsers: UserItem[] = [
  { name: "Ivan Kizim", login: "ivankizim", role: "Admin" },
  { name: "Developer", login: "developer", role: "User" },
  { name: "Test Account", login: "test-user", role: "User" }
];

function getInitialThemeMode(): ThemeMode {
  try {
    const saved = localStorage.getItem("netscope.theme");
    if (saved === "light" || saved === "dark" || saved === "system") {
      return saved;
    }
  } catch {
    // ignore storage errors
  }
  return "system";
}

function getSystemTheme(): "light" | "dark" {
  if (typeof window !== "undefined" && window.matchMedia) {
    return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }
  return "light";
}

function Status({ value }: { value: string }) {
  const map: Record<string, string> = { Completed: "success", Running: "running", Failed: "danger", Pending: "pending" };
  const labels: Record<string, string> = { Completed: "Завершён", Running: "Выполняется", Failed: "Ошибка", Pending: "В очереди" };
  return <span className={`status ${map[value] ?? "pending"}`}><i />{labels[value] ?? value}</span>;
}

function SeverityBadge({ value }: { value: Severity | string }) {
  return <span className={`severity ${value.toLowerCase()}`}>{value}</span>;
}

function Avatar({ initials = "IK" }: { initials?: string }) {
  return <span className="avatar">{initials}</span>;
}

function App() {
  const [themeMode, setThemeMode] = useState<ThemeMode>(getInitialThemeMode);
  const [systemTheme, setSystemTheme] = useState<"light" | "dark">(getSystemTheme);
  const resolvedTheme = themeMode === "system" ? systemTheme : themeMode;

  const [page, setPage] = useState<Page>("overview");
  const [projectsList, setProjectsList] = useState<Project[]>(initialProjects);
  const [analysesList, setAnalysesList] = useState<AnalysisItem[]>(initialAnalyses);
  const [selectedProjectId, setSelectedProjectId] = useState<number | null>(null);
  const [projectTab, setProjectTab] = useState<ProjectTab>("analyses");
  const [selectedFinding, setSelectedFinding] = useState<Finding>(initialFindings[0]);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [notice, setNotice] = useState("");
  const [showNewProject, setShowNewProject] = useState(false);
  const [newProjectName, setNewProjectName] = useState("");
  const [newProjectUrl, setNewProjectUrl] = useState("");
  const [profileMenu, setProfileMenu] = useState(false);
  const [disabledRulesByProject, setDisabledRulesByProject] = useState<Record<number, string[]>>(initialDisabledRulesByProject);
  const [displayName, setDisplayName] = useState("Ivan Kizim");
  const [username, setUsername] = useState("ivankizim");
  const [githubConnected, setGithubConnected] = useState(true);
  const [usersList, setUsersList] = useState<UserItem[]>(initialUsers);

  const searchInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    const media = window.matchMedia("(prefers-color-scheme: dark)");
    const handleChange = (e: MediaQueryListEvent) => setSystemTheme(e.matches ? "dark" : "light");
    setSystemTheme(media.matches ? "dark" : "light");
    media.addEventListener("change", handleChange);
    return () => media.removeEventListener("change", handleChange);
  }, []);

  useEffect(() => {
    try {
      localStorage.setItem("netscope.theme", themeMode);
    } catch {
      // ignore storage errors
    }
    const root = document.documentElement;
    root.classList.remove("light", "dark");
    root.classList.add(resolvedTheme);
    const meta = document.querySelector('meta[name="theme-color"]');
    if (meta) {
      meta.setAttribute("content", resolvedTheme === "dark" ? "#0d1117" : "#ffffff");
    }
  }, [themeMode, resolvedTheme]);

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

  const selectedProject = useMemo(
    () => projectsList.find((p) => p.id === selectedProjectId) ?? null,
    [projectsList, selectedProjectId]
  );

  const filteredProjects = useMemo(
    () => projectsList.filter((p) => `${p.name} ${p.repo} ${p.description} ${p.language}`.toLowerCase().includes(query.toLowerCase())),
    [projectsList, query]
  );

  function toast(message: string) {
    setNotice(message);
    window.setTimeout(() => setNotice(""), 3000);
  }

  function openProject(project: Project, tab: ProjectTab = "analyses") {
    setSelectedProjectId(project.id);
    setProjectTab(tab);
    setPage("projects");
  }

  function navigate(next: Page) {
    if (next === "projects") {
      setSelectedProjectId(null);
    }
    setPage(next);
    setProfileMenu(false);
  }

  function toggleRuleForProject(projectId: number, ruleId: string) {
    setDisabledRulesByProject((prev) => {
      const current = prev[projectId] ?? [];
      const exists = current.includes(ruleId);
      const updated = exists ? current.filter((id) => id !== ruleId) : [...current, ruleId];
      if (updated.length === 0) {
        const copy = { ...prev };
        delete copy[projectId];
        return copy;
      }
      return { ...prev, [projectId]: updated };
    });
  }

  function runDemoAnalysis(project: Project) {
    const nextId = Math.max(...analysesList.map((a) => a.id), 284) + 1;
    const newAnalysis: AnalysisItem = {
      id: nextId,
      project: project.name,
      commit: "c4f92e1",
      message: "chore: manual demo analysis run",
      date: "Только что",
      status: "Running",
      findings: 0,
      duration: "Выполняется"
    };
    setAnalysesList((prev) => [newAnalysis, ...prev]);
    setProjectsList((prev) => prev.map((p) => (p.id === project.id ? { ...p, analyses: p.analyses + 1, updated: "Только что" } : p)));
    toast(`Демо-режим: анализ #${nextId} для ${project.name} добавлен локально.`);
  }

  function handleCreateProject() {
    const name = newProjectName.trim() || "NewNetScopeProject";
    const repo = newProjectUrl.trim().replace(/^https?:\/\/github\.com\//, "") || `ivankizim/${name}`;
    const nextId = Math.max(...projectsList.map((p) => p.id), 0) + 1;
    const created: Project = {
      id: nextId,
      name,
      repo,
      language: "C#",
      updated: "Только что",
      analyses: 0,
      findings: 0,
      status: "Pending",
      branch: "main",
      description: "Локально созданный демонстрационный проект.",
      visibility: "Private"
    };
    setProjectsList((prev) => [created, ...prev]);
    setNewProjectName("");
    setNewProjectUrl("");
    setShowNewProject(false);
    openProject(created);
    toast(`Демо-режим: проект «${name}» создан локально (API не подключён).`);
  }

  const topLinks: { id: Page; label: string; icon: typeof LayoutGrid }[] = [
    { id: "overview", label: "Главная", icon: LayoutGrid },
    { id: "projects", label: "Проекты", icon: Code2 },
    { id: "analyses", label: "Анализы", icon: Activity },
    { id: "rules", label: "Правила", icon: ShieldCheck }
  ];

  const pageTitle: Record<Page, string> = {
    overview: "Главная",
    projects: selectedProject ? selectedProject.name : "Проекты",
    analyses: "Анализы",
    rules: "Правила",
    account: "Аккаунт",
    users: "Пользователи",
    settings: "Настройки"
  };

  const showPageContext = page === "account" || page === "users" || page === "settings";

  return (
    <div className={`app ${resolvedTheme}`}>
      <header className="global-header">
        <div className="global-header-inner">
          <button className="brand-mark" onClick={() => navigate("overview")} aria-label="NetScope – главная">
            <img src={logoIcon} alt="NetScope" width={20} height={20} />
          </button>
          <button className="brand-name" onClick={() => navigate("overview")}>NetScope</button>
          <span className="header-divider" />
          <nav className="global-nav">
            {topLinks.map((item) => {
              const Icon = item.icon;
              return (
                <button
                  key={item.id}
                  className={page === item.id ? "active" : ""}
                  onClick={() => navigate(item.id)}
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
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Поиск проектов…"
            />
            <kbd><Command size={10} /> K</kbd>
          </div>
          <div className="header-actions">
            <button className="header-icon" title="Создать проект" onClick={() => setShowNewProject(true)}>
              <Plus size={17} />
            </button>
            <span className="header-divider" />
            <div className="profile-wrap">
              <button className="profile-trigger" onClick={() => setProfileMenu((v) => !v)} aria-label="Меню профиля">
                <Avatar initials={displayName.split(" ").map((x) => x[0]).join("").slice(0, 2).toUpperCase()} />
                <ChevronDown size={13} />
              </button>
              {profileMenu && (
                <div className="profile-menu">
                  <div className="profile-menu-user">
                    <Avatar initials={displayName.split(" ").map((x) => x[0]).join("").slice(0, 2).toUpperCase()} />
                    <span>
                      <b>{displayName}</b>
                      <small>@{username}</small>
                    </span>
                  </div>
                  <div className="menu-separator" />
                  <button onClick={() => navigate("account")}>Ваш аккаунт</button>
                  <button onClick={() => navigate("users")}><Users size={14} /> Пользователи</button>
                  <button onClick={() => navigate("settings")}><Settings size={14} /> Настройки</button>
                  <button
                    onClick={() => {
                      setThemeMode(resolvedTheme === "light" ? "dark" : "light");
                      setProfileMenu(false);
                    }}
                  >
                    {resolvedTheme === "light" ? <Moon size={14} /> : <Sun size={14} />}
                    {resolvedTheme === "light" ? "Тёмная тема" : "Светлая тема"}
                  </button>
                </div>
              )}
            </div>
          </div>
        </div>
      </header>

      <main className="main-shell">
        {page === "projects" && selectedProject ? (
          <>
            <div className="repo-heading">
              <div className="repo-title-line">
                <div className="repo-avatar"><FolderGit2 size={20} /></div>
                <div className="repo-title">
                  <div className="repo-breadcrumb">
                    <button onClick={() => setSelectedProjectId(null)}>Проекты</button>
                    <span>/</span>
                    <h1>{selectedProject.name}</h1>
                    <span className="visibility">
                      {selectedProject.visibility === "Private" ? <LockKeyhole size={12} /> : null}
                      {selectedProject.visibility}
                    </span>
                  </div>
                  <p>{selectedProject.description}</p>
                </div>
              </div>
              <div className="repo-actions">
                <button className="gh-button" onClick={() => setSelectedProjectId(null)}>
                  <ArrowLeft size={14} /> Все проекты
                </button>
                <button className="gh-button" onClick={() => toast("Демо-режим: синхронизация проекта с GitHub будет доступна после подключения API.")}>
                  <GitCommitHorizontal size={14} /> Синхронизировать
                </button>
                <button className="gh-button primary" onClick={() => runDemoAnalysis(selectedProject)}>
                  <Zap size={14} /> Запустить анализ
                </button>
              </div>
            </div>
            <nav className="repo-tabs">
              {([
                { id: "analyses", label: "Анализы", icon: Activity },
                { id: "commits", label: "Коммиты", icon: GitCommitHorizontal },
                { id: "rules", label: "Правила", icon: ShieldCheck }
              ] as const).map((t) => {
                const Icon = t.icon;
                return (
                  <button
                    key={t.id}
                    className={projectTab === t.id ? "active" : ""}
                    onClick={() => setProjectTab(t.id)}
                  >
                    <Icon size={16} />
                    {t.label}
                    {t.id === "analyses" && <span className="tab-count">{selectedProject.analyses}</span>}
                  </button>
                );
              })}
            </nav>
            <div className="repo-content">
              {projectTab === "analyses" && (
                <ProjectAnalyses
                  project={selectedProject}
                  analyses={analysesList}
                  onRunAnalysis={() => runDemoAnalysis(selectedProject)}
                  onFinding={(f) => {
                    setSelectedFinding(f);
                    setDrawerOpen(true);
                  }}
                />
              )}
              {projectTab === "commits" && <ProjectCommits project={selectedProject} analyses={analysesList} onToast={toast} />}
              {projectTab === "rules" && (
                <ProjectRules
                  project={selectedProject}
                  disabledIds={disabledRulesByProject[selectedProject.id] ?? []}
                  onToggleRule={(ruleId) => toggleRuleForProject(selectedProject.id, ruleId)}
                />
              )}
            </div>
          </>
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
              <Home
                projects={filteredProjects}
                analyses={analysesList}
                onProject={(p) => openProject(p)}
                onNavigate={navigate}
                onNew={() => setShowNewProject(true)}
              />
            )}
            {page === "projects" && (
              <ProjectsList
                projects={filteredProjects}
                query={query}
                onQueryChange={setQuery}
                onSelect={(p) => openProject(p)}
                onNew={() => setShowNewProject(true)}
              />
            )}
            {page === "analyses" && (
              <Analyses
                analyses={analysesList}
                projects={projectsList}
                onRunAnalysis={runDemoAnalysis}
                onFinding={(f) => {
                  setSelectedFinding(f);
                  setDrawerOpen(true);
                }}
              />
            )}
            {page === "rules" && (
              <Rules
                projects={projectsList}
                disabledRulesByProject={disabledRulesByProject}
                onToggleRule={toggleRuleForProject}
                onToast={toast}
              />
            )}
            {page === "account" && (
              <Account
                displayName={displayName}
                username={username}
                githubConnected={githubConnected}
                onSave={(nextName, nextLogin) => {
                  setDisplayName(nextName);
                  setUsername(nextLogin);
                  toast("Демо-режим: данные профиля обновлены локально.");
                }}
                onToggleGithub={() => {
                  setGithubConnected((v) => !v);
                  toast("Демо-режим: статус подключения GitHub изменён локально.");
                }}
              />
            )}
            {page === "users" && (
              <UsersPage
                users={usersList}
                onAddUser={(u) => {
                  setUsersList((prev) => [...prev, u]);
                  toast(`Демо-режим: пользователь @${u.login} добавлен локально.`);
                }}
                onToggleRole={(login) => {
                  setUsersList((prev) =>
                    prev.map((u) => (u.login === login ? { ...u, role: u.role === "Admin" ? "User" : "Admin" } : u))
                  );
                  toast(`Демо-режим: роль пользователя @${login} изменена локально.`);
                }}
              />
            )}
            {page === "settings" && <SettingsPage themeMode={themeMode} setThemeMode={setThemeMode} resolvedTheme={resolvedTheme} />}
          </>
        )}
      </main>

      {drawerOpen && (
        <div className="drawer-backdrop" onMouseDown={() => setDrawerOpen(false)}>
          <aside className="finding-drawer" onMouseDown={(e) => e.stopPropagation()}>
            <div className="drawer-head">
              <span className="eyebrow">РЕЗУЛЬТАТ АНАЛИЗА · {selectedFinding.id}</span>
              <button className="header-icon" onClick={() => setDrawerOpen(false)}><X size={18} /></button>
            </div>
            <div className="drawer-title">
              <SeverityBadge value={selectedFinding.severity} />
              <h2>{selectedFinding.title}</h2>
              <p>{selectedFinding.description}</p>
            </div>
            <div className="detail-block">
              <label>ПРАВИЛО</label>
              <b>{selectedFinding.rule}</b>
              <small>{selectedFinding.analyzer} Analyzer</small>
            </div>
            <div className="detail-block">
              <label>РАСПОЛОЖЕНИЕ</label>
              <b className="mono">{selectedFinding.file}</b>
              <small>Строка {selectedFinding.line} · Проект {selectedFinding.project}</small>
            </div>
            <div className="detail-block">
              <label>РЕКОМЕНДАЦИЯ</label>
              <p>Проверьте участок кода и устраните причину обнаружения в соответствии с рекомендациями правила.</p>
            </div>
            <button
              className="gh-button primary full"
              onClick={() => toast("Демо-режим: переход к локальному файлу будет доступен после подключения проекта.")}
            >
              <FileCode2 size={15} /> Открыть расположение
            </button>
          </aside>
        </div>
      )}

      {showNewProject && (
        <div className="modal-backdrop" onMouseDown={() => setShowNewProject(false)}>
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">ПРОЕКТ</span>
                <h2>Создать проект</h2>
              </div>
              <button className="header-icon" onClick={() => setShowNewProject(false)}><X size={18} /></button>
            </div>
            <label>
              Название проекта
              <input
                className="field"
                value={newProjectName}
                onChange={(e) => setNewProjectName(e.target.value)}
                placeholder="Например, CourseProject"
              />
            </label>
            <div style={{ height: 10 }} />
            <label>
              GitHub repository URL
              <input
                className="field"
                value={newProjectUrl}
                onChange={(e) => setNewProjectUrl(e.target.value)}
                placeholder="https://github.com/owner/repository"
              />
            </label>
            <p className="helper">Демо-режим: проект будет добавлен в локальный список без обращения к серверу.</p>
            <div className="modal-actions">
              <button className="gh-button" onClick={() => setShowNewProject(false)}>Отмена</button>
              <button className="gh-button primary" onClick={handleCreateProject}>Создать проект</button>
            </div>
          </div>
        </div>
      )}

      {notice && (
        <div className="toast">
          <CheckCircle2 size={16} />
          {notice}
        </div>
      )}
    </div>
  );
}

function Home({
  projects: visibleProjects,
  analyses,
  onProject,
  onNavigate,
  onNew
}: {
  projects: Project[];
  analyses: AnalysisItem[];
  onProject: (p: Project) => void;
  onNavigate: (p: Page) => void;
  onNew: () => void;
}) {
  const totalFindings = visibleProjects.reduce((acc, p) => acc + p.findings, 0);
  const totalAnalyses = visibleProjects.reduce((acc, p) => acc + p.analyses, 0);

  return (
    <>
      <div className="home-welcome">
        <div>
          <h1>Добро пожаловать, Ivan</h1>
          <p>Ваше рабочее пространство анализов.</p>
        </div>
        <button className="gh-button primary" onClick={onNew}>
          <Plus size={15} /> Создать проект
        </button>
      </div>
      <div className="home-layout">
        <section className="home-main-column">
          <div className="section-heading">
            <h2>Недавние проекты</h2>
            <button className="link-button" onClick={() => onNavigate("projects")}>
              Все проекты <ArrowRight size={14} />
            </button>
          </div>
          <div className="repository-list">
            {visibleProjects.map((p) => (
              <button className="repository-list-item" key={p.id} onClick={() => onProject(p)}>
                <div className="repo-item-top">
                  <FolderGit2 size={17} />
                  <b>{p.name}</b>
                  <span className="visibility">{p.visibility}</span>
                </div>
                <p>{p.description}</p>
                <div className="repo-item-meta">
                  <span className={`language-dot ${p.language.startsWith("C#") ? "csharp" : "typescript"}`} />
                  <span>{p.language}</span>
                  <span><Activity size={13} />{p.analyses} анализов</span>
                  <span><AlertTriangle size={13} />{p.findings} проблем</span>
                  <span><Clock3 size={13} />{p.updated}</span>
                </div>
              </button>
            ))}
            {visibleProjects.length === 0 && <div className="empty-state">Проекты не найдены.</div>}
          </div>
          <div className="section-heading activity-heading">
            <h2>Недавняя активность</h2>
            <button className="link-button" onClick={() => onNavigate("analyses")}>
              Все анализы <ArrowRight size={14} />
            </button>
          </div>
          <div className="activity-feed">
            {analyses.slice(0, 3).map((a) => (
              <div className="activity-row" key={a.id}>
                <div className={`activity-mark ${a.status.toLowerCase()}`}>
                  {a.status === "Completed" ? <Check size={14} /> : a.status === "Running" ? <Activity size={14} /> : <X size={14} />}
                </div>
                <div>
                  <p><b>Анализ #{a.id}</b> · {a.project}</p>
                  <small>{a.message}</small>
                  <div className="activity-row-meta">
                    <span>{a.date}</span>
                    <Status value={a.status} />
                  </div>
                </div>
              </div>
            ))}
          </div>
        </section>
        <aside className="home-sidebar">
          <section className="side-card">
            <div className="side-card-heading">
              <h3>Сводка</h3>
              <span>За всё время</span>
            </div>
            <div className="summary-stat"><span>Проекты</span><b>{visibleProjects.length}</b></div>
            <div className="summary-stat"><span>Анализы</span><b>{totalAnalyses}</b></div>
            <div className="summary-stat"><span>Обнаружено проблем</span><b>{totalFindings}</b></div>
            <div className="summary-stat"><span>Критические</span><b className="critical-number">1</b></div>
            <button className="link-button side-link" onClick={() => onNavigate("analyses")}>
              Открыть аналитику <ArrowUpRight size={14} />
            </button>
          </section>
          <section className="side-card">
            <div className="side-card-heading"><h3>Быстрые ссылки</h3></div>
            <button className="quick-link" onClick={() => onNavigate("analyses")}>
              <Activity size={15} /> История анализов <ChevronRight size={14} />
            </button>
            <button className="quick-link" onClick={() => onNavigate("rules")}>
              <ShieldCheck size={15} /> Отключённые правила <ChevronRight size={14} />
            </button>
            <button className="quick-link" onClick={() => onNavigate("account")}>
              <Github size={15} /> Аккаунт и GitHub <ChevronRight size={14} />
            </button>
          </section>
        </aside>
      </div>
    </>
  );
}

function ProjectsList({
  projects,
  query,
  onQueryChange,
  onSelect,
  onNew
}: {
  projects: Project[];
  query: string;
  onQueryChange: (v: string) => void;
  onSelect: (p: Project) => void;
  onNew: () => void;
}) {
  const [statusFilter, setStatusFilter] = useState<string>("All");
  const visible = useMemo(
    () => projects.filter((p) => statusFilter === "All" || p.status === statusFilter),
    [projects, statusFilter]
  );

  return (
    <>
      <PageHeader
        title="Проекты"
        description="Список подключённых проектов и переход к их анализам, коммитам и правилам."
        action={
          <button className="gh-button primary" onClick={onNew}>
            <Plus size={14} /> Создать проект
          </button>
        }
      />
      <div className="projects-toolbar">
        <div className="projects-search">
          <Search size={15} />
          <input
            value={query}
            onChange={(e) => onQueryChange(e.target.value)}
            placeholder="Фильтр по названию или описанию проекта…"
          />
        </div>
        <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
          {(["All", "Completed", "Running", "Failed"] as const).map((st) => (
            <button
              key={st}
              className={`filter-pill ${statusFilter === st ? "active" : ""}`}
              onClick={() => setStatusFilter(st)}
            >
              {st === "All" ? "Все" : st === "Completed" ? "Завершён" : st === "Running" ? "Выполняется" : "Ошибка"}
            </button>
          ))}
        </div>
      </div>
      <div className="repository-list">
        {visible.map((p) => (
          <button className="repository-list-item" key={p.id} onClick={() => onSelect(p)}>
            <div className="repo-item-top">
              <FolderGit2 size={17} />
              <b>{p.name}</b>
              <span className="visibility">{p.visibility}</span>
              <span style={{ marginLeft: "auto" }}><Status value={p.status} /></span>
            </div>
            <p>{p.description}</p>
            <div className="repo-item-meta">
              <span className={`language-dot ${p.language.startsWith("C#") ? "csharp" : "typescript"}`} />
              <span>{p.language}</span>
              <span><GitBranch size={13} />{p.branch}</span>
              <span><Activity size={13} />{p.analyses} анализов</span>
              <span><AlertTriangle size={13} />{p.findings} проблем</span>
              <span><Clock3 size={13} />{p.updated}</span>
            </div>
          </button>
        ))}
        {visible.length === 0 && (
          <div className="empty-state">
            Проекты по заданным условиям не найдены.
          </div>
        )}
      </div>
    </>
  );
}

function ProjectAnalyses({
  project,
  analyses,
  onRunAnalysis,
  onFinding
}: {
  project: Project;
  analyses: AnalysisItem[];
  onRunAnalysis: () => void;
  onFinding: (f: Finding) => void;
}) {
  const [severityFilter, setSeverityFilter] = useState<string>("All");
  const projectAnalyses = analyses.filter((a) => a.project === project.name);
  const projectFindings = initialFindings.filter(
    (f) => f.project === project.name && (severityFilter === "All" || f.severity === severityFilter)
  );

  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>Анализы</h2>
          <p>Запуски статического анализа для {project.name}</p>
        </div>
        <button className="gh-button primary" onClick={onRunAnalysis}>
          <Zap size={14} /> Запустить анализ
        </button>
      </div>
      <div className="analysis-list">
        {projectAnalyses.map((a) => (
          <div className="analysis-list-row" key={a.id}>
            <div className="analysis-id">#{a.id}</div>
            <div className="analysis-list-main">
              <b>{a.message}</b>
              <small><code>{a.commit}</code> · {a.date} · {a.duration}</small>
            </div>
            <span className="analysis-findings">{a.findings} проблем</span>
            <Status value={a.status} />
          </div>
        ))}
        {projectAnalyses.length === 0 && (
          <div className="empty-state">Для этого проекта ещё не запускались анализы.</div>
        )}
      </div>
      <div className="repo-panel-heading findings-heading">
        <div>
          <h2>Обнаружения</h2>
          <p>Замечания, найденные анализатором</p>
        </div>
        <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
          {(["All", "Critical", "High", "Medium", "Low"] as const).map((sev) => (
            <button
              key={sev}
              className={`filter-pill ${severityFilter === sev ? "active" : ""}`}
              onClick={() => setSeverityFilter(sev)}
            >
              {sev === "All" ? "Все" : sev}
            </button>
          ))}
        </div>
      </div>
      <div className="finding-list">
        {projectFindings.map((f) => (
          <button className="finding-row" key={f.id} onClick={() => onFinding(f)}>
            <SeverityBadge value={f.severity} />
            <div>
              <b>{f.title}</b>
              <small>{f.rule} · {f.file}:{f.line}</small>
            </div>
            <ChevronRight size={15} />
          </button>
        ))}
        {projectFindings.length === 0 && (
          <div className="empty-state">Обнаружений с выбранным уровнем критичности нет.</div>
        )}
      </div>
    </section>
  );
}

function ProjectCommits({
  project,
  analyses,
  onToast
}: {
  project: Project;
  analyses: AnalysisItem[];
  onToast: (m: string) => void;
}) {
  const projectCommits = analyses.filter((a) => a.project === project.name);
  const items = projectCommits.length > 0 ? projectCommits : analyses.slice(0, 3);

  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>История коммитов</h2>
          <p>Изменения в ветке <b>{project.branch}</b></p>
        </div>
        <span className="branch-selector">
          <GitBranch size={14} />{project.branch}
        </span>
      </div>
      <div className="commit-list">
        {items.map((a) => (
          <div className="commit-list-row" key={a.id}>
            <div className="commit-graph"><span /></div>
            <div className="commit-list-message">
              <b>{a.message}</b>
              <small>Ivan Kizim · {a.date}</small>
            </div>
            <code>{a.commit}</code>
            <button
              className="gh-button compact"
              onClick={() => onToast(`Демо-режим: просмотр коммита ${a.commit} будет доступен после подключения API.`)}
            >
              Просмотр
            </button>
          </div>
        ))}
      </div>
    </section>
  );
}

function ProjectRules({
  project,
  disabledIds,
  onToggleRule
}: {
  project: Project;
  disabledIds: string[];
  onToggleRule: (ruleId: string) => void;
}) {
  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>Правила проекта {project.name}</h2>
          <p>По умолчанию все правила включены. Отключение применяется только к этому проекту.</p>
        </div>
        <span className="demo-badge">Отключено: {disabledIds.length}</span>
      </div>
      <div className="table-head rules-table">
        <span>ИДЕНТИФИКАТОР</span>
        <span>НАЗВАНИЕ</span>
        <span>АНАЛИЗАТОР</span>
        <span>УРОВЕНЬ</span>
        <span>АКТИВНО</span>
      </div>
      {rulesCatalog.map((r) => {
        const isEnabled = !disabledIds.includes(r.id);
        return (
          <div className="table-line rules-table" key={r.id}>
            <code>{r.id}</code>
            <b>{r.name}</b>
            <span>{r.analyzer}</span>
            <SeverityBadge value={r.severity} />
            <button
              className={`switch ${isEnabled ? "on" : ""}`}
              onClick={() => onToggleRule(r.id)}
              aria-label={`Переключить ${r.id} для ${project.name}`}
            >
              <i />
            </button>
          </div>
        );
      })}
    </section>
  );
}

function PageHeader({ title, description, action }: { title: string; description: string; action?: ReactNode }) {
  return (
    <div className="page-header">
      <div>
        <h1>{title}</h1>
        <p>{description}</p>
      </div>
      {action}
    </div>
  );
}

function Analyses({
  analyses,
  projects,
  onRunAnalysis,
  onFinding
}: {
  analyses: AnalysisItem[];
  projects: Project[];
  onRunAnalysis: (p: Project) => void;
  onFinding: (f: Finding) => void;
}) {
  const [active, setActive] = useState<number>(analyses[0]?.id ?? 284);
  const [statusFilter, setStatusFilter] = useState<string>("All");
  const [showFilter, setShowFilter] = useState(false);

  const filtered = useMemo(
    () => analyses.filter((a) => statusFilter === "All" || a.status === statusFilter),
    [analyses, statusFilter]
  );

  const current = filtered.find((a) => a.id === active) ?? filtered[0] ?? null;
  const currentFindings = current
    ? initialFindings.filter((f) => f.analysisId === current.id || f.project === current.project)
    : [];

  return (
    <>
      <PageHeader
        title="Анализы"
        description="История запусков и результаты статического анализа."
        action={
          <button
            className="gh-button primary"
            onClick={() => onRunAnalysis(projects[0])}
          >
            <Plus size={14} /> Новый анализ
          </button>
        }
      />
      <div className="standard-panel">
        <div className="panel-toolbar">
          <div>
            <b>История запусков</b>
            <small>Все проекты вашего пространства</small>
          </div>
          <button className="gh-button" onClick={() => setShowFilter((v) => !v)}>
            <Filter size={14} /> Фильтр
          </button>
        </div>
        {showFilter && (
          <div className="filter-bar">
            {(["All", "Completed", "Running", "Failed"] as const).map((st) => (
              <button
                key={st}
                className={`filter-pill ${statusFilter === st ? "active" : ""}`}
                onClick={() => setStatusFilter(st)}
              >
                {st === "All" ? "Все статусы" : st === "Completed" ? "Завершён" : st === "Running" ? "Выполняется" : "Ошибка"}
              </button>
            ))}
          </div>
        )}
        <div className="table-head analysis-table">
          <span>АНАЛИЗ</span>
          <span>КОММИТ</span>
          <span>ДАТА</span>
          <span>РЕЗУЛЬТАТ</span>
          <span>СТАТУС</span>
        </div>
        {filtered.map((a) => (
          <button
            className={`table-line analysis-table ${current?.id === a.id ? "selected" : ""}`}
            key={a.id}
            onClick={() => setActive(a.id)}
          >
            <span>
              <b>#{a.id} · {a.project}</b>
              <small>{a.message}</small>
            </span>
            <code>{a.commit}</code>
            <span>{a.date}</span>
            <span>{a.findings} проблем</span>
            <Status value={a.status} />
          </button>
        ))}
        {filtered.length === 0 && <div className="empty-state">Анализы с выбранным статусом не найдены.</div>}
      </div>

      {current && (
        <div className="standard-panel selected-analysis">
          <div className="panel-toolbar">
            <div>
              <b>Анализ #{current.id} · {current.project}</b>
              <small>{current.message}</small>
            </div>
            <Status value={current.status} />
          </div>
          <div className="finding-list">
            {currentFindings.map((f) => (
              <button className="finding-row" key={f.id} onClick={() => onFinding(f)}>
                <SeverityBadge value={f.severity} />
                <div>
                  <b>{f.title}</b>
                  <small>{f.rule} · {f.file}:{f.line}</small>
                </div>
                <ChevronRight size={15} />
              </button>
            ))}
            {currentFindings.length === 0 && (
              <div className="empty-state">Для выбранного анализа проблем не обнаружено.</div>
            )}
          </div>
        </div>
      )}
    </>
  );
}

function Rules({
  projects,
  disabledRulesByProject,
  onToggleRule,
  onToast
}: {
  projects: Project[];
  disabledRulesByProject: Record<number, string[]>;
  onToggleRule: (projectId: number, ruleId: string) => void;
  onToast: (m: string) => void;
}) {
  const [configuring, setConfiguring] = useState(false);
  const [targetProjectId, setTargetProjectId] = useState<number>(projects[0]?.id ?? 1);

  const groups = useMemo(() => {
    return projects
      .map((project) => {
        const disabledIds = disabledRulesByProject[project.id] ?? [];
        const disabledRules = rulesCatalog.filter((r) => disabledIds.includes(r.id));
        return { project, disabledRules };
      })
      .filter((g) => g.disabledRules.length > 0);
  }, [projects, disabledRulesByProject]);

  const modalDisabledIds = disabledRulesByProject[targetProjectId] ?? [];

  return (
    <>
      <PageHeader
        title="Правила"
        description="Отключённые правила, сгруппированные по проектам. По умолчанию все правила включены."
        action={
          <button className="gh-button primary" onClick={() => setConfiguring(true)}>
            <Settings size={14} /> Настроить правила
          </button>
        }
      />

      {groups.length === 0 ? (
        <div className="standard-panel">
          <div className="empty-state">
            Во всех проектах все правила включены. Отключённых правил нет.
          </div>
        </div>
      ) : (
        <div className="rules-groups">
          {groups.map(({ project, disabledRules }) => (
            <section className="rules-group" key={project.id}>
              <div className="rules-group-head">
                <div className="rules-group-title">
                  <FolderGit2 size={16} />
                  <span>{project.name}</span>
                </div>
                <span className="rules-group-count">Отключено правил: {disabledRules.length}</span>
              </div>
              {disabledRules.map((rule) => (
                <div className="disabled-rule-row" key={`${project.id}-${rule.id}`}>
                  <code>{rule.id}</code>
                  <b>{rule.name}</b>
                  <span>{rule.analyzer}</span>
                  <SeverityBadge value={rule.severity} />
                  <button
                    className="gh-button compact"
                    onClick={() => {
                      onToggleRule(project.id, rule.id);
                      onToast(`Правило ${rule.id} включено для проекта ${project.name}.`);
                    }}
                  >
                    Включить
                  </button>
                </div>
              ))}
            </section>
          ))}
        </div>
      )}

      {configuring && (
        <div className="modal-backdrop" onMouseDown={() => setConfiguring(false)}>
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">НАСТРОЙКА ПРАВИЛ</span>
                <h2>Правила проекта</h2>
              </div>
              <button className="header-icon" onClick={() => setConfiguring(false)}><X size={18} /></button>
            </div>
            <label>
              Выберите проект
              <select
                className="select-field"
                style={{ width: "100%", marginTop: 6 }}
                value={targetProjectId}
                onChange={(e) => setTargetProjectId(Number(e.target.value))}
              >
                {projects.map((p) => (
                  <option key={p.id} value={p.id}>{p.name}</option>
                ))}
              </select>
            </label>
            <div className="modal-list">
              {rulesCatalog.map((r) => {
                const isEnabled = !modalDisabledIds.includes(r.id);
                return (
                  <div className="modal-list-row" key={r.id}>
                    <div>
                      <b>{r.id} · {r.name}</b>
                      <small>{r.analyzer} · {r.severity}</small>
                    </div>
                    <button
                      className={`switch ${isEnabled ? "on" : ""}`}
                      onClick={() => onToggleRule(targetProjectId, r.id)}
                      aria-label={`Переключить ${r.id}`}
                    >
                      <i />
                    </button>
                  </div>
                );
              })}
            </div>
            <div className="modal-actions">
              <button className="gh-button primary" onClick={() => setConfiguring(false)}>Готово</button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}

function Account({
  displayName,
  username,
  githubConnected,
  onSave,
  onToggleGithub
}: {
  displayName: string;
  username: string;
  githubConnected: boolean;
  onSave: (name: string, login: string) => void;
  onToggleGithub: () => void;
}) {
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

function UsersPage({
  users,
  onAddUser,
  onToggleRole
}: {
  users: UserItem[];
  onAddUser: (u: UserItem) => void;
  onToggleRole: (login: string) => void;
}) {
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

function SettingsPage({
  themeMode,
  setThemeMode,
  resolvedTheme
}: {
  themeMode: ThemeMode;
  setThemeMode: (t: ThemeMode) => void;
  resolvedTheme: "light" | "dark";
}) {
  return (
    <>
      <PageHeader title="Настройки" description="Настройте внешний вид приложения." />
      <div className="standard-panel settings-card">
        <h3>Внешний вид</h3>
        <p>
          Выберите тему интерфейса. В системном режиме тема автоматически следует настройкам ОС (сейчас: {resolvedTheme === "dark" ? "тёмная" : "светлая"}).
        </p>
        <div className="theme-options">
          <button className={themeMode === "system" ? "chosen" : ""} onClick={() => setThemeMode("system")}>
            <Monitor size={17} /> Системная
          </button>
          <button className={themeMode === "light" ? "chosen" : ""} onClick={() => setThemeMode("light")}>
            <Sun size={17} /> Светлая
          </button>
          <button className={themeMode === "dark" ? "chosen" : ""} onClick={() => setThemeMode("dark")}>
            <Moon size={17} /> Тёмная
          </button>
        </div>
      </div>
      <div className="standard-panel settings-card" style={{ marginTop: 16 }}>
        <img src={logoFull} alt="NetScope" className="brand-logo-full" />
        <p style={{ marginTop: 10, marginBottom: 0 }}>
          NetScope Desktop · Демонстрационный макет настольного клиента.
        </p>
      </div>
    </>
  );
}

export default App;
