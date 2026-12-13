import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import * as authApi from "../api/authApi";
import { ApiError } from "../api/errors";
import { AuthPage } from "./AuthPage";

const mockLogin = vi.fn();
const mockRegister = vi.fn();
const mockUpdateApiBaseUrl = vi.fn((u: string) => u);
const mockToast = vi.fn();

vi.mock("../state/AppearanceContext", () => ({
  useAppearance: () => ({
    resolvedTheme: "light",
    setThemeMode: vi.fn()
  })
}));

vi.mock("../state/AuthContext", () => ({
  useAuth: () => ({
    apiBaseUrl: "http://localhost:5000",
    login: mockLogin,
    register: mockRegister,
    updateApiBaseUrl: mockUpdateApiBaseUrl
  })
}));

vi.mock("../state/ToastContext", () => ({
  useToast: () => ({
    toast: mockToast
  })
}));

describe("AuthPage", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("switches between Login and Register tabs and validates registration fields", async () => {
    render(<AuthPage />);

    fireEvent.click(screen.getByRole("tab", { name: "Регистрация" }));
    expect(screen.getByLabelText("Подтвердите пароль")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Имя пользователя"), { target: { value: "ab" } });
    fireEvent.change(screen.getByLabelText("Пароль"), { target: { value: "123456" } });
    fireEvent.change(screen.getByLabelText("Подтвердите пароль"), { target: { value: "123456" } });
    fireEvent.click(screen.getByRole("button", { name: "Создать аккаунт" }));

    expect(
      await screen.findByText("Имя пользователя должно содержать от 3 до 50 символов.")
    ).toBeInTheDocument();
    expect(mockRegister).not.toHaveBeenCalled();
  });

  it("shows formatted ApiError when login fails", async () => {
    mockLogin.mockRejectedValueOnce(
      new ApiError({ status: 401, code: "INVALID_CREDENTIALS" })
    );

    render(<AuthPage />);

    fireEvent.change(screen.getByLabelText("Имя пользователя"), { target: { value: "alice" } });
    fireEvent.change(screen.getByLabelText("Пароль"), { target: { value: "wrongpass" } });
    fireEvent.click(screen.getByRole("button", { name: "Войти" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Неверное имя пользователя или пароль."
    );
  });

  it("checks GET /health and displays the health status pill", async () => {
    vi.spyOn(authApi, "checkHealth").mockResolvedValueOnce({
      ok: true,
      status: 200,
      message: "Сервер доступен (Healthy)."
    });

    render(<AuthPage />);

    fireEvent.click(screen.getByRole("button", { name: "Проверить" }));

    await waitFor(() => {
      expect(screen.getByText("Сервер доступен (Healthy).")).toBeInTheDocument();
    });
  });
});
