import { describe, expect, it } from "vitest";
import { ApiError, formatApiError } from "./errors";

describe("formatApiError", () => {
  it("formats known auth error codes", () => {
    expect(formatApiError(new ApiError({ status: 401, code: "INVALID_CREDENTIALS" }))).toBe(
      "Неверное имя пользователя или пароль."
    );
    expect(formatApiError(new ApiError({ status: 409, code: "USERNAME_ALREADY_EXISTS" }))).toBe(
      "Пользователь с таким именем уже существует."
    );
    expect(formatApiError(new ApiError({ status: 409, code: "ANALYSIS_NOT_COMPLETED" }))).toBe(
      "Один или оба сравниваемых анализа ещё не завершены. Выберите анализы со статусом Completed."
    );
  });

  it("formats rate limit errors with and without retryAfterSeconds", () => {
    expect(
      formatApiError(new ApiError({ status: 429, code: "RATE_LIMIT_EXCEEDED", retryAfterSeconds: 15 }))
    ).toBe("Слишком много запросов. Повторите попытку через 15 сек.");

    expect(formatApiError(new ApiError({ status: 429 }))).toBe(
      "Слишком много запросов. Повторите попытку чуть позже."
    );
  });

  it("flattens VALIDATION_FAILED errors", () => {
    const err = new ApiError({
      status: 400,
      code: "VALIDATION_FAILED",
      errors: {
        Name: ["Имя слишком короткое."],
        RepoUrl: ["Некорректный URL."]
      }
    });
    expect(formatApiError(err)).toBe("Имя слишком короткое. Некорректный URL.");
  });

  it("formats network errors, standard errors, and unknown values", () => {
    expect(
      formatApiError(new ApiError({ status: 0, detail: "Сервер недоступен.", isNetworkError: true }))
    ).toBe("Сервер недоступен.");
    expect(formatApiError(new Error("Что-то пошло не так"))).toBe("Что-то пошло не так");
    expect(formatApiError("unexpected")).toBe("Произошла непредвиденная ошибка.");
  });
});
