import { PageHeader } from "../components/PageHeader";

export function AnalysesPage() {
  return (
    <>
      <PageHeader
        title="Анализы"
        description="История запусков и результаты статического анализа по всем доступным проектам."
      />
      <div className="standard-panel">
        <div className="empty-state">
          Раздел «Анализы» будет подключён к живому REST API (<code>GET /api/analyses</code> и{" "}
          <code>QUERY /api/analyses/&#123;id&#125;/results</code>) на Этапе 4.
        </div>
      </div>
    </>
  );
}
