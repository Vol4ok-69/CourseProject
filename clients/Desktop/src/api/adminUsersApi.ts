import type { PagedResultDto, UpdateUserDto, UpdateUserRoleDto, UserDto } from "../types/api";
import { apiClient } from "./apiClient";

function assertPositiveUserId(userId: number): void {
  if (!Number.isInteger(userId) || userId <= 0) {
    throw new Error("Идентификатор пользователя должен быть положительным целым числом.");
  }
}

export interface ListUsersParams {
  page?: number;
  pageSize?: number;
}

export function listUsers(params?: ListUsersParams): Promise<PagedResultDto<UserDto>> {
  const search = new URLSearchParams();
  if (params?.page !== undefined) {
    search.set("page", String(params.page));
  }
  if (params?.pageSize !== undefined) {
    search.set("pageSize", String(params.pageSize));
  }
  const query = search.toString();
  return apiClient.get<PagedResultDto<UserDto>>(`/api/admin/users${query ? `?${query}` : ""}`);
}

export function getUserById(userId: number): Promise<UserDto> {
  assertPositiveUserId(userId);
  return apiClient.get<UserDto>(`/api/admin/users/${userId}`);
}

export function updateUser(userId: number, dto: UpdateUserDto): Promise<UserDto> {
  assertPositiveUserId(userId);
  return apiClient.put<UserDto>(`/api/admin/users/${userId}`, dto);
}

export function updateUserRole(userId: number, dto: UpdateUserRoleDto): Promise<UserDto> {
  assertPositiveUserId(userId);
  return apiClient.put<UserDto>(`/api/admin/users/${userId}/role`, dto);
}

export function deleteUser(userId: number): Promise<void> {
  assertPositiveUserId(userId);
  return apiClient.del<void>(`/api/admin/users/${userId}`);
}
