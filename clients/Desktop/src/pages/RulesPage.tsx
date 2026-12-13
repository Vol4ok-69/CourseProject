import { PageHeader } from "../components/PageHeader";

export function RulesPage() {
  return (
    <>
      <PageHeader
        title="Правила"
        description="Сводка отключённых правил по проектам и управление настройками анализаторов."
      />
      <div className="standard-panel">
        <div className="empty-state">
          Раздел «Правила» будет подключён к живому REST API на Этапе 5.
        </div>
      </div>
    </>
  );
}
