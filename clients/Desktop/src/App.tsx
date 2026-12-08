import { useMemo, useState } from "react";
import {
  Activity, AlertTriangle, ArrowRight, ArrowUpRight, Bell, BookOpen, Check, CheckCircle2,
  ChevronDown, ChevronRight, Clock3, Code2, Command, File, FileCode2, Filter, Folder, FolderGit2,
  GitBranch, GitCommitHorizontal, Github, LayoutGrid, LockKeyhole, MoreHorizontal, Moon, Plus,
  Search, Settings, ShieldCheck, Sun, X, Zap
} from "lucide-react";

import type { ReactNode } from "react";

type Page = "overview" | "projects" | "analyses" | "rules" | "account" | "users" | "settings";
type RepoTab = "code" | "analyses" | "commits" | "rules";
type Severity = "Critical" | "High" | "Medium" | "Low" | "Info";

type Project = {
  id: number; name: string; repo: string; language: string; updated: string;
  analyses: number; findings: number; status: string; branch: string; description: string;
  visibility: "Private" | "Public";
};

const projects: Project[] = [
  { id: 1, name: "CourseProject", repo: "ivankizim/CourseProject", language: "C#", updated: "12 минут назад", analyses: 18, findings: 24, status: "Completed", branch: "main", description: "Курсовой проект – система анализа структуры и качества программного кода.", visibility: "Private" },
  { id: 2, name: "DatabaseAnalyzer", repo: "ivankizim/DatabaseAnalyzer", language: "C#", updated: "Вчера", analyses: 12, findings: 8, status: "Completed", branch: "develop", description: "Инструменты анализа схем баз данных и проверки структурных правил.", visibility: "Private" },
  { id: 3, name: "NetScope", repo: "ivankizim/NetScope", language: "C# · TypeScript", updated: "5 декабря", analyses: 9, findings: 0, status: "Running", branch: "main", description: "Платформа статического анализа проектов и агрегирования результатов.", visibility: "Private" },
  { id: 4, name: "DesktopClient", repo: "ivankizim/DesktopClient", language: "TypeScript", updated: "4 декабря", analyses: 3, findings: 11, status: "Failed", branch: "feature/ui", description: "Клиентское приложение для работы с NetScope API.", visibility: "Private" }
];

const findings: { id: string; rule: string; title: string; severity: Severity; analyzer: string; file: string; line: number; description: string }[] = [
  { id: "RSL-1042", rule: "SEC003", title: "Использование небезопасного TLS", severity: "Critical", analyzer: "Security", file: "src/Infrastructure/HttpClientFactory.cs", line: 84, description: "Обнаружена конфигурация, отключающая проверку сертификата сервера. Это может привести к атаке посредника." },
  { id: "RSL-1039", rule: "DB04", title: "Отсутствует индекс внешнего ключа", severity: "High", analyzer: "Database", file: "src/Infrastructure/Configurations/OrderConfiguration.cs", line: 32, description: "Внешний ключ используется в связях, но индекс для соответствующего столбца не обнаружен." },
  { id: "RSL-1036", rule: "CSHARP002", title: "Слишком длинный метод", severity: "Medium", analyzer: "CSharp", file: "src/Application/Services/ProjectService.cs", line: 118, description: "Метод превышает установленный порог сложности и размера. Рассмотрите разделение ответственности." },
  { id: "RSL-1028", rule: "SQL002", title: "Потенциально неэффективный запрос", severity: "Low", analyzer: "Sql", file: "src/Infrastructure/Repositories/ProjectRepository.cs", line: 67, description: "Обнаружена конструкция запроса, которая может приводить к избыточной загрузке данных." },
  { id: "RSL-1021", rule: "SEC001", title: "Возможное хранение секрета", severity: "High", analyzer: "Security", file: "src/Api/appsettings.Development.json", line: 14, description: "В конфигурации обнаружена строка, похожая на секрет. Проверьте источник значения и способ хранения." }
];

const analyses = [
  { id: 284, project: "CourseProject", commit: "a7e163d", message: "feat(cli): add admin commands", date: "08.12.2026, 12:41", status: "Completed", findings: 24, duration: "2 мин 18 сек" },
  { id: 283, project: "NetScope", commit: "b83c21a", message: "fix(api): stabilize query filters", date: "07.12.2026, 18:06", status: "Running", findings: 0, duration: "Выполняется" },
  { id: 282, project: "DatabaseAnalyzer", commit: "9f1d8a2", message: "refactor: isolate metadata reader", date: "07.12.2026, 15:22", status: "Completed", findings: 8, duration: "1 мин 46 сек" },
  { id: 281, project: "DesktopClient", commit: "e21ac04", message: "feat: initial desktop shell", date: "06.12.2026, 11:06", status: "Failed", findings: 11, duration: "43 сек" }
];

const rules = [
  { id: "CSHARP001", name: "Большой класс", analyzer: "CSharp", severity: "Medium", enabled: true },
  { id: "CSHARP002", name: "Длинный метод", analyzer: "CSharp", severity: "Medium", enabled: true },
  { id: "DB01", name: "Нарушение нормализации", analyzer: "Database", severity: "High", enabled: true },
  { id: "DB04", name: "Индекс внешнего ключа", analyzer: "Database", severity: "High", enabled: true },
  { id: "SQL001", name: "Проблемная конструкция SQL", analyzer: "Sql", severity: "Medium", enabled: true },
  { id: "SEC003", name: "Небезопасный TLS", analyzer: "Security", severity: "Critical", enabled: true }
];

const repoFiles = [
  { name: ".github", type: "folder", message: "ci: add build and test workflow", age: "2 days ago" },
  { name: "docs", type: "folder", message: "docs: update architecture overview", age: "yesterday" },
  { name: "src", type: "folder", message: "refactor(api): split endpoint groups", age: "12 minutes ago" },
  { name: "tests", type: "folder", message: "test: cover analysis orchestration", age: "2 days ago" },
  { name: ".editorconfig", type: "file", message: "chore: align formatting rules", age: "last week" },
  { name: ".gitignore", type: "file", message: "chore: ignore local artifacts", age: "last week" },
  { name: "Directory.Build.props", type: "file", message: "build: centralize project properties", age: "3 days ago" },
  { name: "NetScope.sln", type: "file", message: "feat: initialize solution structure", age: "last month" },
  { name: "README.md", type: "file", message: "docs: describe local development", age: "yesterday" }
];

function Status({ value }: { value: string }) {
  const map: Record<string, string> = { Completed: "success", Running: "running", Failed: "danger", Pending: "pending" };
  const labels: Record<string, string> = { Completed: "Завершён", Running: "Выполняется", Failed: "Ошибка", Pending: "В очереди" };
  return <span className={`status ${map[value] ?? "pending"}`}><i />{labels[value] ?? value}</span>;
}
function SeverityBadge({ value }: { value: Severity | string }) { return <span className={`severity ${value.toLowerCase()}`}>{value}</span>; }
function Avatar({ initials = "IK" }: { initials?: string }) { return <span className="avatar">{initials}</span>; }

function App() {
  const [theme, setTheme] = useState<"light" | "dark">("light");
  const [page, setPage] = useState<Page>("overview");
  const [selectedProject, setSelectedProject] = useState<Project>(projects[0]);
  const [repoTab, setRepoTab] = useState<RepoTab>("code");
  const [selectedFinding, setSelectedFinding] = useState(findings[0]);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [notice, setNotice] = useState("");
  const [showNewProject, setShowNewProject] = useState(false);
  const [profileMenu, setProfileMenu] = useState(false);

  const filteredProjects = useMemo(() => projects.filter(p => `${p.name} ${p.repo} ${p.description}`.toLowerCase().includes(query.toLowerCase())), [query]);
  function toast(message: string) { setNotice(message); window.setTimeout(() => setNotice(""), 2600); }
  function openProject(project: Project) { setSelectedProject(project); setRepoTab("code"); setPage("projects"); }
  function navigate(next: Page) { setPage(next); setProfileMenu(false); }

  const topLinks: { id: Page; label: string; icon: typeof LayoutGrid }[] = [
    { id: "overview", label: "Главная", icon: LayoutGrid },
    { id: "projects", label: "Репозитории", icon: Code2 },
    { id: "analyses", label: "Анализы", icon: Activity },
    { id: "rules", label: "Правила", icon: ShieldCheck }
  ];
  const pageTitle: Record<Page, string> = { overview: "Главная", projects: selectedProject.name, analyses: "Анализы", rules: "Каталог правил", account: "Аккаунт", users: "Пользователи", settings: "Настройки" };

  return <div className={`app ${theme}`}>
    <header className="global-header">
      <div className="global-header-inner">
        <button className="brand-mark" onClick={() => navigate("overview")} aria-label="NetScope – главная"><Activity size={21}/></button>
        <button className="brand-name" onClick={() => navigate("overview")}>NetScope</button>
        <span className="header-divider" />
        <nav className="global-nav">
          {topLinks.map(item => { const Icon = item.icon; return <button key={item.id} className={page === item.id || (page === "projects" && item.id === "projects") ? "active" : ""} onClick={() => navigate(item.id)}><Icon size={16}/>{item.label}</button>; })}
        </nav>
        <div className="global-search"><Search size={16}/><input value={query} onChange={e => setQuery(e.target.value)} placeholder="Поиск или переход к…"/><kbd><Command size={10}/> K</kbd></div>
        <div className="header-actions">
          <button className="header-icon" title="Создать проект" onClick={() => setShowNewProject(true)}><Plus size={17}/></button>
          <button className="header-icon" title="Уведомления" onClick={() => toast("Новых уведомлений нет.")}><Bell size={17}/></button>
          <span className="header-divider"/>
          <div className="profile-wrap">
            <button className="profile-trigger" onClick={() => setProfileMenu(v => !v)}><Avatar/><ChevronDown size={13}/></button>
            {profileMenu && <div className="profile-menu"><div className="profile-menu-user"><Avatar/><span><b>Ivan Kizim</b><small>@ivankizim</small></span></div><div className="menu-separator"/><button onClick={() => navigate("account")}>Ваш аккаунт</button><button onClick={() => navigate("settings")}>Настройки</button><button onClick={() => {setTheme(theme === "light" ? "dark" : "light");setProfileMenu(false);}}>{theme === "light" ? <Moon size={14}/> : <Sun size={14}/>}Сменить тему</button></div>}
          </div>
        </div>
      </div>
    </header>

    <main className="main-shell">
      {(page === "projects") ? <>
        <div className="repo-heading">
          <div className="repo-title-line"><div className="repo-avatar"><FolderGit2 size={20}/></div><div className="repo-title"><div className="repo-breadcrumb"><button onClick={() => navigate("overview")}>ivankizim</button><span>/</span><h1>{selectedProject.name}</h1><span className="visibility">{selectedProject.visibility === "Private" ? <LockKeyhole size={12}/> : null}{selectedProject.visibility === "Private" ? "Private" : "Public"}</span></div><p>{selectedProject.description}</p></div></div>
          <div className="repo-actions"><button className="gh-button" onClick={() => toast("Настройки репозитория будут доступны после подключения API.")}><Settings size={14}/> Настройки</button><button className="gh-button" onClick={() => toast("Синхронизация запрошена.")}><GitCommitHorizontal size={14}/> Синхронизировать</button><button className="gh-button primary" onClick={() => toast("Анализ поставлен в очередь.")}><Zap size={14}/> Запустить анализ</button></div>
        </div>
        <nav className="repo-tabs">
          {([{id:"code",label:"Код",icon:Code2},{id:"analyses",label:"Анализы",icon:Activity},{id:"commits",label:"Коммиты",icon:GitCommitHorizontal},{id:"rules",label:"Правила",icon:ShieldCheck}] as const).map(t => {const Icon=t.icon;return <button key={t.id} className={repoTab===t.id?"active":""} onClick={()=>setRepoTab(t.id)}><Icon size={16}/>{t.label}{t.id==="analyses"&&<span className="tab-count">{selectedProject.analyses}</span>}</button>;})}
        </nav>
        <div className="repo-content">
          {repoTab === "code" && <RepositoryCode project={selectedProject} onOpenAnalysis={() => setRepoTab("analyses")} />}
          {repoTab === "analyses" && <RepositoryAnalyses project={selectedProject} onFinding={f=>{setSelectedFinding(f);setDrawerOpen(true);}}/>}
          {repoTab === "commits" && <RepositoryCommits project={selectedProject}/>}
          {repoTab === "rules" && <RepositoryRules/>}
        </div>
      </> : <>
        <div className="page-context"><div className="context-breadcrumb"><span>NetScope</span><ChevronRight size={14}/><b>{pageTitle[page]}</b></div></div>
        {page === "overview" && <Home projects={filteredProjects} onProject={openProject} onNavigate={navigate} onNew={()=>setShowNewProject(true)}/>}
        {page === "analyses" && <Analyses onFinding={f=>{setSelectedFinding(f);setDrawerOpen(true);}}/>}
        {page === "rules" && <Rules/>}
        {page === "account" && <Account onAction={toast}/>}
        {page === "users" && <UsersPage onAction={toast}/>}
        {page === "settings" && <SettingsPage theme={theme} setTheme={setTheme}/>}
      </>}
    </main>

    {drawerOpen && <div className="drawer-backdrop" onMouseDown={()=>setDrawerOpen(false)}><aside className="finding-drawer" onMouseDown={e=>e.stopPropagation()}><div className="drawer-head"><span className="eyebrow">РЕЗУЛЬТАТ АНАЛИЗА · {selectedFinding.id}</span><button className="header-icon" onClick={()=>setDrawerOpen(false)}><X size={18}/></button></div><div className="drawer-title"><SeverityBadge value={selectedFinding.severity}/><h2>{selectedFinding.title}</h2><p>{selectedFinding.description}</p></div><div className="detail-block"><label>ПРАВИЛО</label><b>{selectedFinding.rule}</b><small>{selectedFinding.analyzer} Analyzer</small></div><div className="detail-block"><label>РАСПОЛОЖЕНИЕ</label><b className="mono">{selectedFinding.file}</b><small>Строка {selectedFinding.line}</small></div><div className="detail-block"><label>РЕКОМЕНДАЦИЯ</label><p>Проверьте участок кода и устраните причину обнаружения в соответствии с рекомендациями правила.</p></div><button className="gh-button primary full" onClick={()=>toast("Файл будет доступен после подключения локального проекта.")}><FileCode2 size={15}/> Открыть расположение</button></aside></div>}

    {showNewProject && <div className="modal-backdrop" onMouseDown={()=>setShowNewProject(false)}><div className="modal" onMouseDown={e=>e.stopPropagation()}><div className="modal-head"><div><span className="eyebrow">РЕПОЗИТОРИЙ</span><h2>Добавить проект</h2></div><button className="header-icon" onClick={()=>setShowNewProject(false)}><X size={18}/></button></div><label>GitHub repository URL</label><input className="field" placeholder="https://github.com/owner/repository"/><p className="helper">Подключите репозиторий, чтобы просматривать коммиты и запускать анализ.</p><div className="modal-actions"><button className="gh-button" onClick={()=>setShowNewProject(false)}>Отмена</button><button className="gh-button primary" onClick={()=>{setShowNewProject(false);toast("Не удалось добавить проект. Повторите попытку позже.");}}>Добавить проект</button></div></div></div>}
    {notice && <div className="toast"><CheckCircle2 size={16}/>{notice}</div>}
  </div>;
}

function Home({ projects: visibleProjects, onProject, onNavigate, onNew }: { projects: Project[]; onProject:(p:Project)=>void; onNavigate:(p:Page)=>void; onNew:()=>void }) {
  return <>
    <div className="home-welcome"><div><h1>Добро пожаловать, Ivan</h1><p>Ваше рабочее пространство разработки.</p></div><button className="gh-button primary" onClick={onNew}><Plus size={15}/> Новый репозиторий</button></div>
    <div className="home-layout">
      <section className="home-main-column">
        <div className="section-heading"><h2>Недавние репозитории</h2><button className="link-button" onClick={()=>onNavigate("projects")}>Все репозитории <ArrowRight size={14}/></button></div>
        <div className="repository-list">
          {visibleProjects.map(p=><button className="repository-list-item" key={p.id} onClick={()=>onProject(p)}><div className="repo-item-top"><FolderGit2 size={17}/><b>{p.name}</b><span className="visibility">{p.visibility}</span></div><p>{p.description}</p><div className="repo-item-meta"><span className={`language-dot ${p.language.startsWith("C#")?"csharp":"typescript"}`}/><span>{p.language}</span><span><Activity size={13}/>{p.analyses} анализов</span><span><AlertTriangle size={13}/>{p.findings} проблем</span><span><Clock3 size={13}/>{p.updated}</span></div></button>)}
          {visibleProjects.length===0 && <div className="empty-state">Репозитории не найдены.</div>}
        </div>
        <div className="section-heading activity-heading"><h2>Недавняя активность</h2><button className="link-button" onClick={()=>onNavigate("analyses")}>Все анализы <ArrowRight size={14}/></button></div>
        <div className="activity-feed">{analyses.slice(0,3).map(a=><div className="activity-row" key={a.id}><div className={`activity-mark ${a.status.toLowerCase()}`}>{a.status==="Completed"?<Check size={14}/>:a.status==="Running"?<Activity size={14}/>:<X size={14}/>}</div><div><p><b>Анализ #{a.id}</b> · {a.project}</p><small>{a.message}</small><div className="activity-row-meta"><span>{a.date}</span><Status value={a.status}/></div></div></div>)}</div>
      </section>
      <aside className="home-sidebar">
        <section className="side-card"><div className="side-card-heading"><h3>Сводка</h3><span>За всё время</span></div><div className="summary-stat"><span>Репозитории</span><b>4</b></div><div className="summary-stat"><span>Анализы</span><b>48</b></div><div className="summary-stat"><span>Обнаружено проблем</span><b>143</b></div><div className="summary-stat"><span>Критические</span><b className="critical-number">7</b></div><button className="link-button side-link" onClick={()=>onNavigate("analyses")}>Открыть аналитику <ArrowUpRight size={14}/></button></section>
        <section className="side-card"><div className="side-card-heading"><h3>Быстрые ссылки</h3></div><button className="quick-link" onClick={()=>onNavigate("analyses")}><Activity size={15}/> История анализов <ChevronRight size={14}/></button><button className="quick-link" onClick={()=>onNavigate("rules")}><ShieldCheck size={15}/> Каталог правил <ChevronRight size={14}/></button><button className="quick-link" onClick={()=>onNavigate("account")}><Github size={15}/> Аккаунт и GitHub <ChevronRight size={14}/></button></section>
      </aside>
    </div>
  </>;
}

function RepositoryCode({ project, onOpenAnalysis }: {project:Project;onOpenAnalysis:()=>void}) {
  return <div className="repo-grid">
    <section className="repo-main-column">
      <div className="repo-toolbar"><div className="branch-selector"><GitBranch size={15}/><b>{project.branch}</b><ChevronDown size={13}/></div><span className="branch-info">{project.analyses} анализов в репозитории</span><div className="repo-toolbar-actions"><button className="gh-button" onClick={()=>onOpenAnalysis()}><Activity size={14}/> Результаты анализа</button><button className="gh-button"><MoreHorizontal size={15}/></button></div></div>
      <div className="file-browser"><div className="file-browser-head"><div className="commit-author"><Avatar/><div><b>Ivan Kizim</b><span> Последнее обновление репозитория</span></div></div><div className="commit-head-meta"><code>a7e163d</code><span>Обновлено недавно</span><button className="gh-button compact">История <ArrowRight size={13}/></button></div></div>
        {repoFiles.map(f=><div className="file-row" key={f.name}><div className="file-name">{f.type==="folder"?<Folder size={16}/>:f.name.endsWith(".md")?<BookOpen size={16}/>:<File size={16}/>}<b>{f.name}</b></div><span className="file-message">{f.message}</span><span className="file-age">{f.age}</span></div>)}
      </div>
      <div className="readme-card"><div className="readme-title"><BookOpen size={16}/><b>README.md</b><span>Markdown</span></div><div className="readme-content"><h2>{project.name}</h2><p>{project.description}</p><div className="readme-rule"/><h3>О проекте</h3><p>Репозиторий подключён к NetScope для статического анализа исходного кода, проверки архитектурных ограничений и отслеживания результатов между версиями.</p><h3>Анализ кода</h3><p>Запуски анализа привязаны к коммитам. Результаты сгруппированы по правилам и уровню критичности, а каждое обнаружение содержит ссылку на файл и строку исходного кода.</p><button className="link-button" onClick={onOpenAnalysis}>Посмотреть результаты анализа <ArrowRight size={14}/></button></div></div>
    </section>
    <aside className="repo-sidebar"><section className="repo-about"><h3>О проекте</h3><p>{project.description}</p><div className="about-line"><Code2 size={14}/>{project.language}</div><div className="about-line"><GitBranch size={14}/>{project.branch}</div><div className="about-line"><Clock3 size={14}/>Обновлён {project.updated.toLowerCase()}</div></section><section className="repo-about"><h3>NetScope</h3><div className="repo-stats-line"><span><Activity size={14}/> Анализы</span><b>{project.analyses}</b></div><div className="repo-stats-line"><span><AlertTriangle size={14}/> Проблемы</span><b>{project.findings}</b></div><button className="link-button" onClick={onOpenAnalysis}>Перейти к результатам <ArrowUpRight size={13}/></button></section><section className="repo-about"><h3>Полезные разделы</h3><button className="quick-link" onClick={onOpenAnalysis}>История анализов <ChevronRight size={13}/></button><button className="quick-link">Настроенные правила <ChevronRight size={13}/></button></section></aside>
  </div>;
}

function RepositoryAnalyses({project,onFinding}:{project:Project;onFinding:(f:typeof findings[number])=>void}) {
  const projectAnalyses=analyses.filter(a=>a.project===project.name);
  return <section className="repo-panel"><div className="repo-panel-heading"><div><h2>Анализы</h2><p>Запуски статического анализа для {project.name}</p></div><button className="gh-button primary"><Zap size={14}/> Запустить анализ</button></div><div className="analysis-list">{(projectAnalyses.length?projectAnalyses:[{id:278,project:project.name,commit:"4d21a6c",message:"chore: update project structure",date:"02.12.2026, 10:15",status:"Completed",findings:project.findings,duration:"1 мин 24 сек"}]).map(a=><div className="analysis-list-row" key={a.id}><div className="analysis-id">#{a.id}</div><div className="analysis-list-main"><b>{a.message}</b><small><code>{a.commit}</code> · {a.date} · {a.duration}</small></div><span className="analysis-findings">{a.findings} проблем</span><Status value={a.status}/></div>)}</div><div className="repo-panel-heading findings-heading"><div><h2>Последние обнаружения</h2><p>Замечания, найденные анализатором</p></div><button className="gh-button"><Filter size={14}/> Фильтр</button></div><div className="finding-list">{findings.map(f=><button className="finding-row" key={f.id} onClick={()=>onFinding(f)}><SeverityBadge value={f.severity}/><div><b>{f.title}</b><small>{f.rule} · {f.file}</small></div><ChevronRight size={15}/></button>)}</div></section>;
}
function RepositoryCommits({project}:{project:Project}) {
  return <section className="repo-panel"><div className="repo-panel-heading"><div><h2>История коммитов</h2><p>Изменения в ветке <b>{project.branch}</b></p></div><button className="branch-selector"><GitBranch size={14}/>{project.branch}<ChevronDown size={13}/></button></div><div className="commit-list">{[...analyses,...analyses].slice(0,6).map((a,i)=><div className="commit-list-row" key={`${a.id}-${i}`}><div className="commit-graph"><span/></div><div className="commit-list-message"><b>{a.message}</b><small>Ivan Kizim committed on {a.date.split(",")[0]}</small></div><code>{a.commit}</code><button className="gh-button compact">Просмотр</button></div>)}</div></section>;
}
function RepositoryRules(){return <Rules/>;}

function PageHeader({title,description,action}:{title:string;description:string;action?:ReactNode}) {return <div className="page-header"><div><h1>{title}</h1><p>{description}</p></div>{action}</div>;}
function Analyses({onFinding}:{onFinding:(f:typeof findings[number])=>void}) {
  const [active,setActive]=useState(284); const current=analyses.find(a=>a.id===active)??analyses[0];
  return <><PageHeader title="Анализы" description="История запусков и результаты статического анализа." action={<button className="gh-button primary"><Plus size={14}/> Новый анализ</button>}/><div className="standard-panel"><div className="panel-toolbar"><div><b>История запусков</b><small>Все проекты вашего пространства</small></div><button className="gh-button"><Filter size={14}/> Фильтр</button></div><div className="table-head analysis-table"><span>АНАЛИЗ</span><span>КОММИТ</span><span>ДАТА</span><span>РЕЗУЛЬТАТ</span><span>СТАТУС</span></div>{analyses.map(a=><button className={`table-line analysis-table ${active===a.id?"selected":""}`} key={a.id} onClick={()=>setActive(a.id)}><span><b>#{a.id} · {a.project}</b><small>{a.message}</small></span><code>{a.commit}</code><span>{a.date}</span><span>{a.findings} проблем</span><Status value={a.status}/></button>)}</div><div className="standard-panel selected-analysis"><div className="panel-toolbar"><div><b>Анализ #{current.id} · {current.project}</b><small>{current.message}</small></div><Status value={current.status}/></div><div className="finding-list">{findings.map(f=><button className="finding-row" key={f.id} onClick={()=>onFinding(f)}><SeverityBadge value={f.severity}/><div><b>{f.title}</b><small>{f.rule} · {f.file}:{f.line}</small></div><ChevronRight size={15}/></button>)}</div></div></>;
}
function Rules(){const[enabled,setEnabled]=useState<Record<string,boolean>>({});return <><PageHeader title="Каталог правил" description="Правила анализаторов, применяемые при проверке репозиториев."/><div className="standard-panel"><div className="panel-toolbar"><div><b>Правила анализа</b><small>Управление правилами и уровнем критичности</small></div><button className="gh-button"><Filter size={14}/> Фильтр</button></div><div className="table-head rules-table"><span>ИДЕНТИФИКАТОР</span><span>НАЗВАНИЕ</span><span>АНАЛИЗАТОР</span><span>УРОВЕНЬ</span><span>АКТИВНО</span></div>{rules.map(r=><div className="table-line rules-table" key={r.id}><code>{r.id}</code><b>{r.name}</b><span>{r.analyzer}</span><SeverityBadge value={r.severity}/><button className={`switch ${enabled[r.id]??r.enabled?"on":""}`} onClick={()=>setEnabled(s=>({...s,[r.id]:!(s[r.id]??r.enabled)}))} aria-label={`Переключить ${r.id}`}><i/></button></div>)}</div></>;}
function Account({onAction}:{onAction:(m:string)=>void}){return <><PageHeader title="Аккаунт" description="Личная информация и подключение GitHub."/><div className="account-grid"><section className="standard-panel account-card"><div className="account-user"><Avatar/><div><h2>Ivan Kizim</h2><p>@ivankizim</p></div><button className="gh-button">Изменить профиль</button></div><div className="account-fields"><label>Отображаемое имя<input className="field" defaultValue="Ivan Kizim"/></label><label>Имя пользователя<input className="field" defaultValue="ivankizim"/></label><button className="gh-button primary" onClick={()=>onAction("Не удалось сохранить изменения.")}>Сохранить</button></div></section><section className="standard-panel account-card"><div className="panel-toolbar"><div><b>Подключённые сервисы</b><small>Связанные учётные записи</small></div></div><div className="connected-service"><div className="github-service"><Github size={25}/></div><div><b>GitHub</b><small>ivankizim</small></div><span className="connected-label">Подключён</span><button className="gh-button" onClick={()=>onAction("Не удалось обновить подключение.")}>Управлять</button></div></section></div></>;}
function UsersPage({onAction}:{onAction:(m:string)=>void}){return <><PageHeader title="Пользователи" description="Управление учётными записями и ролями."/><div className="standard-panel"><div className="panel-toolbar"><div><b>Пользователи</b><small>Участники рабочего пространства</small></div><button className="gh-button primary" onClick={()=>onAction("Приглашение пользователей станет доступно после подключения API.")}><Plus size={14}/> Пригласить</button></div>{[{name:"Ivan Kizim",login:"ivankizim",role:"Admin"},{name:"Developer",login:"developer",role:"User"},{name:"Test Account",login:"test-user",role:"User"}].map(u=><div className="member-row" key={u.login}><Avatar initials={u.name.split(" ").map(x=>x[0]).join("")}/><div><b>{u.name}</b><small>@{u.login}</small></div><span className="role-pill">{u.role}</span><button className="header-icon" onClick={()=>onAction("Действие недоступно.")}><MoreHorizontal size={17}/></button></div>)}</div></>;}
function SettingsPage({theme,setTheme}:{theme:"light"|"dark";setTheme:(t:"light"|"dark")=>void}){return <><PageHeader title="Настройки" description="Настройте внешний вид приложения."/><div className="standard-panel settings-card"><h3>Внешний вид</h3><p>Выберите тему интерфейса.</p><div className="theme-options"><button className={theme==="light"?"chosen":""} onClick={()=>setTheme("light")}><Sun size={17}/> Светлая</button><button className={theme==="dark"?"chosen":""} onClick={()=>setTheme("dark")}><Moon size={17}/> Тёмная</button></div></div></>;}

export default App;
