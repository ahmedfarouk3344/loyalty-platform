/**
 * Thin client over the loyalty API.
 *
 * The base URL comes from NEXT_PUBLIC_API_BASE_URL. Nothing secret lives here: only NEXT_PUBLIC_
 * values are compiled into the browser bundle, and the only credential the browser holds is the
 * user's own access token.
 */

// An environment variable set to an empty string still counts as "set" for ??, which silently
// turns every call into a relative request to the frontend host. Treat blank as absent.
const configuredApiBaseUrl = process.env.NEXT_PUBLIC_API_BASE_URL?.trim();

export const API_BASE_URL = (
  configuredApiBaseUrl && configuredApiBaseUrl.length > 0
    ? configuredApiBaseUrl
    : "https://loyalty-platform-h45f.onrender.com"
).replace(/\/$/, "");

const ACCESS_TOKEN_KEY = "loyalty.accessToken";
const REFRESH_TOKEN_KEY = "loyalty.refreshToken";
const TENANT_KEY = "loyalty.tenant";

export type ApiErrorBody = {
  title?: string;
  detail?: string;
  status?: number;
};

export class ApiError extends Error {
  status: number;
  code: string;

  constructor(status: number, code: string, message: string) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

export const tokens = {
  get access(): string | null {
    if (typeof window === "undefined") return null;
    return window.localStorage.getItem(ACCESS_TOKEN_KEY);
  },
  get refresh(): string | null {
    if (typeof window === "undefined") return null;
    return window.localStorage.getItem(REFRESH_TOKEN_KEY);
  },
  save(access: string, refresh: string) {
    window.localStorage.setItem(ACCESS_TOKEN_KEY, access);
    window.localStorage.setItem(REFRESH_TOKEN_KEY, refresh);
  },
  clear() {
    window.localStorage.removeItem(ACCESS_TOKEN_KEY);
    window.localStorage.removeItem(REFRESH_TOKEN_KEY);
    window.localStorage.removeItem(TENANT_KEY);
  },
  get tenantSlug(): string | null {
    if (typeof window === "undefined") return null;
    return window.localStorage.getItem(TENANT_KEY);
  },
  saveTenant(slug: string) {
    window.localStorage.setItem(TENANT_KEY, slug);
  },
};

async function parse<T>(response: Response): Promise<T> {
  if (response.status === 204) return undefined as T;

  const text = await response.text();
  const body = text ? JSON.parse(text) : undefined;

  if (!response.ok) {
    const problem = (body ?? {}) as ApiErrorBody;
    throw new ApiError(
      response.status,
      problem.title ?? "request_failed",
      problem.detail ?? problem.title ?? `Request failed with ${response.status}`,
    );
  }

  return body as T;
}

/**
 * Every write goes through here. The UI never computes a balance: it sends an intent and renders
 * the balance the server returns.
 */
export async function api<T>(
  path: string,
  options: RequestInit & { anonymous?: boolean } = {},
): Promise<T> {
  const { anonymous, ...init } = options;
  const headers = new Headers(init.headers);
  headers.set("Accept", "application/json");

  if (init.body && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }

  if (!anonymous) {
    const token = tokens.access;
    if (token) headers.set("Authorization", `Bearer ${token}`);
  }

  const response = await fetch(`${API_BASE_URL}${path}`, { ...init, headers });

  // A 401 on an authenticated call means the session is gone; drop it so the UI redirects.
  if (response.status === 401 && !anonymous && typeof window !== "undefined") {
    tokens.clear();
  }

  return parse<T>(response);
}

export const apiGet = <T,>(path: string, anonymous = false) =>
  api<T>(path, { method: "GET", anonymous });

export const apiPost = <T,>(path: string, body?: unknown, anonymous = false) =>
  api<T>(path, {
    method: "POST",
    body: body === undefined ? undefined : JSON.stringify(body),
    anonymous,
  });

export const apiPut = <T,>(path: string, body: unknown) =>
  api<T>(path, { method: "PUT", body: JSON.stringify(body) });

export const apiDelete = <T,>(path: string) => api<T>(path, { method: "DELETE" });
