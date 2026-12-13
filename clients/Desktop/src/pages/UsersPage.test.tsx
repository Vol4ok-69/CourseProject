import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import * as adminUsersApi from "../api/adminUsersApi";
import { ApiError } from "../api/errors";
import type { UserDto } from "../types/api";
import { UsersPage } from "./UsersPage";

const adminUser: UserDto = {
  id: 1,
  username: "admin",
  roleId: 1,
  roleName: "Admin",
  projectsCount: 2,
  isGitHubConnected: true
};

const regularUser: UserDto = {
  id: 2,
  username: "developer",
  roleId: 2,
  roleName: "User",
  projectsCount: 1,
  isGitHubConnected: false
};

describe("UsersPage", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(adminUsersApi, "listUsers").mockResolvedValue({
      items: [adminUser, regularUser],
      totalCount: 2,
      page: 1,
      pageSize: 20
    });
  });

  it("renders users list and shows 409 USER_HAS_PROJECTS error on delete", async () => {
    vi.spyOn(adminUsersApi, "deleteUser").mockRejectedValueOnce(
      new ApiError({
        status: 409,
        code: "USER_HAS_PROJECTS",
        detail: "Нельзя удалить пользователя, у которого есть проекты."
      })
    );

    render(<UsersPage currentUser={adminUser} onToast={vi.fn()} />);

    expect(await screen.findByText("admin")).toBeInTheDocument();
    expect(screen.getByText("developer")).toBeInTheDocument();

    const deleteButtons = screen.getAllByRole("button", { name: /Удалить/i });
    fireEvent.click(deleteButtons[1]);

    const modalButtons = await screen.findAllByRole("button", { name: /^Удалить$/ });
    fireEvent.click(modalButtons[modalButtons.length - 1]);

    await waitFor(() => {
      expect(screen.getByRole("alert")).toHaveTextContent(
        "Нельзя удалить пользователя, у которого есть проекты."
      );
    });
  });

  it("shows 409 LAST_ADMIN_PROTECTED error when changing role of the last admin", async () => {
    vi.spyOn(adminUsersApi, "updateUserRole").mockRejectedValueOnce(
      new ApiError({
        status: 409,
        code: "LAST_ADMIN_PROTECTED",
        detail: "Нельзя понизить последнего администратора."
      })
    );

    render(<UsersPage currentUser={adminUser} onToast={vi.fn()} />);

    expect(await screen.findByText("admin")).toBeInTheDocument();

    const roleButtons = screen.getAllByRole("button", { name: /Сменить роль/i });
    fireEvent.click(roleButtons[0]);

    const select = await screen.findByRole("combobox");
    fireEvent.change(select, { target: { value: "2" } });
    fireEvent.click(screen.getByRole("button", { name: "Сохранить роль" }));

    await waitFor(() => {
      expect(screen.getByRole("alert")).toHaveTextContent(
        "Нельзя понизить последнего администратора."
      );
    });
  });
});
