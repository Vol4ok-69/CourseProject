import { ChevronRight } from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { FindingDrawer } from "./components/FindingDrawer";
import { NewProjectModal } from "./components/NewProjectModal";
import { ToastHost } from "./components/ToastHost";
import { Topbar } from "./components/Topbar";
import {
  initialAnalyses,
  initialDisabledRulesByProject,
  initialFindings,
  initialProjects,
  initialUsers
} from "./data/mockData";
import { AccountPage } from "./pages/AccountPage";
import { AnalysesPage } from "./pages/AnalysesPage";
import { OverviewPage } from "./pages/OverviewPage";
import { ProjectDetailPage } from "./pages/ProjectDetailPage";
import { ProjectsPage } from "./pages/ProjectsPage";
import { RulesPage } from "./pages/RulesPage";
import { SettingsPage } from "./pages/SettingsPage";
import { UsersPage } from "./pages/UsersPage";
import { AppearanceProvider, useAppearance } from "./state/AppearanceContext";
import { ToastProvider, useToast } from "./state/ToastContext";
import type { DemoAnalysisItem, DemoFinding, DemoProject, DemoUserItem, Page, ProjectTab } from "./types/ui";

function DesktopShell() {
  const { resolvedTheme } = useAppearance();
  const { toast } = useToast();

  const [page, setPage] = useState<Page>("overview");
  const [projectsList, setProjectsList] = useState<DemoProject[]>(initialProjects);
  const [analysesList, setAnalysesList] = useState<DemoAnalysisItem[]>(initialAnalyses);
  const [selectedProjectId, setSelectedProjectId] = useState<number | null>(null);
  const [projectTab, setProjectTab] = useState<ProjectTab>("analyses");
  const [selectedFinding, setSelectedFinding] = useState<DemoFinding>(initialFindings[0]);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [showNewProject, setShowNewProject] = useState(false);
  const [newProjectName, setNewProjectName] = useState("");
  const [newProjectUrl, setNewProjectUrl] = useState("");
  const [profileMenu, setProfileMenu] = useState(false);
  const [disabledRulesByProject, setDisabledRulesByProject] = useState<Record<number, string[]>>(initialDisabledRulesByProject);
  const [displayName, setDisplayName] = useState("Ivan Kizim");
  const [username, setUsername] = useState("ivankizim");
  const [githubConnected, setGithubConnected] = useState(true);
  const [usersList, setUsersList] = useState<DemoUserItem[]>(initialUsers);

  const searchInputRef = useRef<HTMLInputElement>(null);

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

  function openProject(project: DemoProject, tab: ProjectTab = "analyses") {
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

  function runDemoAnalysis(project: DemoProject) {
    const nextId = Math.max(...analysesList.map((a) => a.id), 284) + 1;
    const newAnalysis: DemoAnalysisItem = {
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
    setProjectsList((prev) =>
      prev.map((p) => (p.id === project.id ? { ...p, analyses: p.analyses + 1, updated: "Только что" } : p))
    );
    toast(`Демо-режим: анализ #${nextId} для ${project.name} добавлен локально.`);
  }

  function handleCreateProject() {
    const name = newProjectName.trim() || "NewNetScopeProject";
    const repo = newProjectUrl.trim().replace(/^https?:\/\/github\.com\//, "") || `ivankizim/${name}`;
    const nextId = Math.max(...projectsList.map((p) => p.id), 0) + 1;
    const created: DemoProject = {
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
      <Topbar
        page={page}
        query={query}
        displayName={displayName}
        username={username}
        profileMenu={profileMenu}
        searchInputRef={searchInputRef}
        onNavigate={navigate}
        onQueryChange={setQuery}
        onOpenNewProject={() => setShowNewProject(true)}
        onToggleProfileMenu={() => setProfileMenu((v) => !v)}
        onCloseProfileMenu={() => setProfileMenu(false)}
      />

      <main className="main-shell">
        {page === "projects" && selectedProject ? (
          <ProjectDetailPage
            project={selectedProject}
            projectTab={projectTab}
            analyses={analysesList}
            disabledIds={disabledRulesByProject[selectedProject.id] ?? []}
            onBack={() => setSelectedProjectId(null)}
            onTabChange={setProjectTab}
            onRunAnalysis={() => runDemoAnalysis(selectedProject)}
            onFinding={(f) => {
              setSelectedFinding(f);
              setDrawerOpen(true);
            }}
            onToggleRule={(ruleId) => toggleRuleForProject(selectedProject.id, ruleId)}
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
                projects={filteredProjects}
                analyses={analysesList}
                onProject={(p) => openProject(p)}
                onNavigate={navigate}
                onNew={() => setShowNewProject(true)}
              />
            )}
            {page === "projects" && (
              <ProjectsPage
                projects={filteredProjects}
                query={query}
                onQueryChange={setQuery}
                onSelect={(p) => openProject(p)}
                onNew={() => setShowNewProject(true)}
              />
            )}
            {page === "analyses" && (
              <AnalysesPage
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
              <RulesPage
                projects={projectsList}
                disabledRulesByProject={disabledRulesByProject}
                onToggleRule={toggleRuleForProject}
                onToast={toast}
              />
            )}
            {page === "account" && (
              <AccountPage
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
            {page === "settings" && <SettingsPage />}
          </>
        )}
      </main>

      {drawerOpen && (
        <FindingDrawer
          finding={selectedFinding}
          onClose={() => setDrawerOpen(false)}
          onOpenLocation={() => toast("Демо-режим: переход к локальному файлу будет доступен после подключения проекта.")}
        />
      )}

      {showNewProject && (
        <NewProjectModal
          name={newProjectName}
          url={newProjectUrl}
          onNameChange={setNewProjectName}
          onUrlChange={setNewProjectUrl}
          onClose={() => setShowNewProject(false)}
          onCreate={handleCreateProject}
        />
      )}

      <ToastHost />
    </div>
  );
}

export function App() {
  return (
    <AppearanceProvider>
      <ToastProvider>
        <DesktopShell />
      </ToastProvider>
    </AppearanceProvider>
  );
}

export default App;
