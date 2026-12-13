import type { Severity } from "../types/api";

export function SeverityBadge({ value }: { value: Severity }) {
  return <span className={`severity ${value.toLowerCase()}`}>{value}</span>;
}
