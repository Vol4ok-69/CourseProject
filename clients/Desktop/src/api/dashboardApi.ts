import type { DashboardOverviewDto } from "../types/api";
import { apiClient } from "./apiClient";

export function getOverview(options?: { all?: boolean }): Promise<DashboardOverviewDto> {
  const params = new URLSearchParams();
  if (options?.all === true) {
    params.set("all", "true");
  }
  const query = params.toString();
  return apiClient.get<DashboardOverviewDto>(`/api/dashboard/overview${query ? `?${query}` : ""}`);
}
