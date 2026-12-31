// API client for the SupportDesk AI backend.
//
// Tokens are kept in localStorage. When a request comes back 401 the
// client tries the refresh endpoint once (the API rotates refresh
// tokens and detects reuse), then retries the original request. If
// refresh fails, the stored session is cleared and the app falls
// back to the login page.

export const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5000';

const ACCESS_TOKEN_KEY = 'supportdesk.accessToken';
const REFRESH_TOKEN_KEY = 'supportdesk.refreshToken';
const USER_KEY = 'supportdesk.user';

export function getAccessToken() {
  return localStorage.getItem(ACCESS_TOKEN_KEY);
}

export function getStoredUser() {
  try {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

// Fired whenever the server sends a new session, so the UI picks up a
// changed role without a reload.
export const SESSION_EVENT = 'supportdesk:session';

export function storeSession(authResponse) {
  localStorage.setItem(ACCESS_TOKEN_KEY, authResponse.accessToken);
  localStorage.setItem(REFRESH_TOKEN_KEY, authResponse.refreshToken);
  localStorage.setItem(USER_KEY, JSON.stringify(authResponse.user));
  globalThis.window?.dispatchEvent(new CustomEvent(SESSION_EVENT, { detail: authResponse.user }));
}

export function clearSession() {
  localStorage.removeItem(ACCESS_TOKEN_KEY);
  localStorage.removeItem(REFRESH_TOKEN_KEY);
  localStorage.removeItem(USER_KEY);
}

export class ApiError extends Error {
  constructor(message, status) {
    super(message);
    this.status = status;
  }
}

async function parseError(response) {
  try {
    const body = await response.json();
    if (body?.message) return body.message;
    // ASP.NET Core validation errors: { errors: { Field: ["..."] } }
    if (body?.errors) {
      const messages = Object.values(body.errors).flat();
      if (messages.length > 0) return messages.join(' ');
    }
    if (body?.title) return body.title;
  } catch {
    // Non-JSON error body; fall through to the generic message.
  }
  return `Request failed (${response.status}).`;
}

async function rawRequest(path, { method = 'GET', body, accessToken } = {}) {
  const headers = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;

  let response;
  try {
    response = await fetch(`${API_BASE_URL}${path}`, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError(
      'Could not reach the API. Is the backend running at ' + API_BASE_URL + '?',
      0,
    );
  }

  if (response.status === 204) return null;
  if (!response.ok) throw new ApiError(await parseError(response), response.status);
  return response.json();
}

let refreshInFlight = null;

async function tryRefresh() {
  const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);
  if (!refreshToken) return false;

  // Share one refresh call between concurrent 401s: the API rotates
  // the refresh token, so parallel refreshes would look like reuse.
  refreshInFlight ??= rawRequest('/api/auth/refresh', {
    method: 'POST',
    body: { refreshToken },
  })
    .then((authResponse) => {
      storeSession(authResponse);
      return true;
    })
    .catch(() => {
      clearSession();
      return false;
    })
    .finally(() => {
      refreshInFlight = null;
    });

  return refreshInFlight;
}

export async function apiRequest(path, options = {}) {
  try {
    return await rawRequest(path, { ...options, accessToken: getAccessToken() });
  } catch (error) {
    if (error instanceof ApiError && error.status === 401 && getAccessToken()) {
      if (await tryRefresh()) {
        return rawRequest(path, { ...options, accessToken: getAccessToken() });
      }
    }
    throw error;
  }
}

export const authApi = {
  register: (payload) =>
    rawRequest('/api/auth/register', { method: 'POST', body: payload }),
  login: (payload) =>
    rawRequest('/api/auth/login', { method: 'POST', body: payload }),
  logout: () => {
    const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);
    if (!refreshToken) return Promise.resolve();
    return rawRequest('/api/auth/logout', {
      method: 'POST',
      body: { refreshToken },
    }).catch(() => {
      // Logging out locally matters more than the server round-trip.
    });
  },
  me: () => apiRequest('/api/auth/me'),
};

function toQueryString(filters) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(filters)) {
    if (value === '' || value === null || value === undefined || value === false) {
      continue;
    }
    params.set(key, String(value));
  }
  const query = params.toString();
  return query ? `?${query}` : '';
}

export const ticketsApi = {
  list: (filters = {}) => apiRequest(`/api/tickets${toQueryString(filters)}`),
  stats: () => apiRequest('/api/tickets/stats'),
  getById: (id) => apiRequest(`/api/tickets/${id}`),
  create: (payload) =>
    apiRequest('/api/tickets', { method: 'POST', body: payload }),
  update: (id, payload) =>
    apiRequest(`/api/tickets/${id}`, { method: 'PUT', body: payload }),
  updateStatus: (id, status) =>
    apiRequest(`/api/tickets/${id}/status`, {
      method: 'PATCH',
      body: { status },
    }),
  assign: (id, agentId) =>
    apiRequest(`/api/tickets/${id}/assign`, {
      method: 'PATCH',
      body: { agentId },
    }),
  remove: (id) => apiRequest(`/api/tickets/${id}`, { method: 'DELETE' }),
  addMessage: (id, payload) =>
    apiRequest(`/api/tickets/${id}/messages`, {
      method: 'POST',
      body: payload,
    }),
};

export const workspaceApi = {
  get: () => apiRequest('/api/workspace'),
  members: () => apiRequest('/api/workspace/members'),
  changeRole: (id, role) =>
    apiRequest(`/api/workspace/members/${id}/role`, {
      method: 'PATCH',
      body: { role },
    }),
  replaceJoinCode: () => apiRequest('/api/workspace/join-code', { method: 'POST' }),
};

export const assistantApi = {
  // Proxied by the ASP.NET API (JWT required) to the Flask RAG service.
  // Response: { answer, mode, citations, history_saved, warning? }
  ask: (question) =>
    apiRequest('/api/assistant/ask', { method: 'POST', body: { question } }),
};
