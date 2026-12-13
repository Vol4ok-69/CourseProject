export function StatusBadge({ value }: { value: string }) {
  const map: Record<string, string> = {
    Completed: "success",
    Running: "running",
    Failed: "danger",
    Pending: "pending"
  };
  const labels: Record<string, string> = {
    Completed: "Завершён",
    Running: "Выполняется",
    Failed: "Ошибка",
    Pending: "В очереди"
  };
  return (
    <span className={`status ${map[value] ?? "pending"}`}>
      <i />
      {labels[value] ?? value}
    </span>
  );
}
