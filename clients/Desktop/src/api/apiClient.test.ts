import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { apiClient, setUnauthorizedHandler } from "./apiClient";
import { ApiError } from "./errors";
import * as runtime from "./runtime";
import * as storage from "./storage";

describe("apiClient", () => {
  let fetchSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.spyOn(storage, "loadApiBaseUrl").mockReturnValue("http://localhost:5000");
    vi.spyOn(storage, "loadAccessToken").mockReturnValue("jwt-test-token");
    fetchSpy = vi.spyOn(runtime, "platformFetch");
    setUnauthorizedHandler(null);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    setUnauthorizedHandler(null);
  });

  it("attaches Bearer token for protected requests and omits it when auth is false", async () => {
    fetchSpy.mockImplementation(async () =>
      new Response(JSON.stringify({ ok: true }), {
        status: 200,
        headers: { "content-type": "application/json" }
      })
    );

    await apiClient.get("/api/projects");
    const firstHeaders = (fetchSpy.mock.calls[0][1]?.headers ?? {}) as Record<string, string>;
    expect(firstHeaders.Authorization).toBe("Bearer jwt-test-token");

    await apiClient.get("/health", { auth: false });
    const secondHeaders = (fetchSpy.mock.calls[1][1]?.headers ?? {}) as Record<string, string>;
    expect(secondHeaders.Authorization).toBeUndefined();
  });

  it("sends HTTP QUERY method with JSON body and Content-Type header", async () => {
    fetchSpy.mockResolvedValueOnce(
      new Response(JSON.stringify({ items: [], totalCount: 0, page: 1, pageSize: 20 }), {
        status: 200,
        headers: { "content-type": "application/json" }
      })
    );

    const payload = { severities: ["Critical"], page: 1, pageSize: 20 };
    await apiClient.query("/api/analyses/10/results", payload);

    expect(fetchSpy).toHaveBeenCalledTimes(1);
    const [url, init] = fetchSpy.mock.calls[0];
    expect(url).toBe("http://localhost:5000/api/analyses/10/results");
    expect(init?.method).toBe("QUERY");
    expect(init?.body).toBe(JSON.stringify(payload));
    expect((init?.headers as Record<string, string>)["Content-Type"]).toBe("application/json");
  });

  it("handles 204 No Content responses", async () => {
    fetchSpy.mockResolvedValueOnce(new Response(null, { status: 204 }));
    const res = await apiClient.del("/api/projects/1");
    expect(res).toBeUndefined();
  });

  it("parses RFC 9457 ProblemDetails and ValidationProblemDetails", async () => {
    fetchSpy.mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          title: "Validation Failed",
          status: 400,
          detail: "Исправьте ошибки.",
          code: "VALIDATION_FAILED",
          traceId: "trace-123",
          errors: { Name: ["Обязательно"] }
        }),
        { status: 400, headers: { "content-type": "application/problem+json" } }
      )
    );

    await expect(apiClient.post("/api/projects", {})).rejects.toMatchObject({
      name: "ApiError",
      status: 400,
      code: "VALIDATION_FAILED",
      detail: "Исправьте ошибки.",
      traceId: "trace-123",
      errors: { Name: ["Обязательно"] }
    });
  });

  it("extracts Retry-After header on 429 responses", async () => {
    fetchSpy.mockResolvedValueOnce(
      new Response(JSON.stringify({ status: 429, code: "RATE_LIMIT_EXCEEDED" }), {
        status: 429,
        headers: {
          "content-type": "application/problem+json",
          "Retry-After": "42"
        }
      })
    );

    try {
      await apiClient.get("/api/projects");
      expect.unreachable("Should have thrown ApiError");
    } catch (err) {
      expect(err).toBeInstanceOf(ApiError);
      expect((err as ApiError).retryAfterSeconds).toBe(42);
    }
  });

  it("calls unauthorizedHandler on 401 for protected requests only", async () => {
    const onUnauthorized = vi.fn();
    setUnauthorizedHandler(onUnauthorized);

    fetchSpy.mockResolvedValueOnce(
      new Response(JSON.stringify({ status: 401, code: "INVALID_CREDENTIALS" }), {
        status: 401,
        headers: { "content-type": "application/problem+json" }
      })
    );
    await expect(apiClient.post("/api/auth/login", {}, { auth: false })).rejects.toBeInstanceOf(
      ApiError
    );
    expect(onUnauthorized).not.toHaveBeenCalled();

    fetchSpy.mockResolvedValueOnce(
      new Response(JSON.stringify({ status: 401 }), {
        status: 401,
        headers: { "content-type": "application/problem+json" }
      })
    );
    await expect(apiClient.get("/api/auth/me")).rejects.toBeInstanceOf(ApiError);
    expect(onUnauthorized).toHaveBeenCalledTimes(1);
  });
});
