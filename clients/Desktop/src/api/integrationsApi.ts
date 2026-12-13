import type {
  BotAccountStatusDto,
  BotLinkTokenResponseDto,
  GitHubIntegrationStatusDto,
  GitHubTokenRequestDto,
  UpdateBotNotificationsDto
} from "../types/api";
import { apiClient } from "./apiClient";

export function getGitHubStatus(): Promise<GitHubIntegrationStatusDto> {
  return apiClient.get<GitHubIntegrationStatusDto>("/api/auth/me/github");
}

export function setGitHubToken(dto: GitHubTokenRequestDto): Promise<GitHubIntegrationStatusDto> {
  return apiClient.put<GitHubIntegrationStatusDto>("/api/auth/me/github", dto);
}

export function removeGitHubToken(): Promise<GitHubIntegrationStatusDto> {
  return apiClient.del<GitHubIntegrationStatusDto>("/api/auth/me/github");
}

export function getBotStatus(): Promise<BotAccountStatusDto> {
  return apiClient.get<BotAccountStatusDto>("/api/auth/me/bot");
}

export function createBotLinkToken(): Promise<BotLinkTokenResponseDto> {
  return apiClient.post<BotLinkTokenResponseDto>("/api/auth/me/bot/link-token");
}

export function updateBotNotifications(
  dto: UpdateBotNotificationsDto
): Promise<BotAccountStatusDto> {
  return apiClient.put<BotAccountStatusDto>("/api/auth/me/bot/notifications", dto);
}

export function unlinkBotAccount(): Promise<void> {
  return apiClient.del<void>("/api/auth/me/bot");
}
