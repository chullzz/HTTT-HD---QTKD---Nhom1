export class ApiError extends Error {
  constructor(status, message, payload = null) {
    super(message);
    this.status = status;
    this.payload = payload;
    this.errors = toFieldErrors(payload);
  }
}

export function toFieldErrors(problem) {
  const fieldErrors = {};
  for (const [key, messages] of Object.entries(problem?.errors ?? {})) {
    const field = key.charAt(0).toLowerCase() + key.slice(1);
    fieldErrors[field] = Array.isArray(messages) ? messages.join(' ') : String(messages);
  }
  return fieldErrors;
}

export async function toApiError(response, fallbackMessage = 'Yêu cầu không thành công.') {
  const payload = await response.json().catch(() => null);
  return new ApiError(
    response.status,
    payload?.detail ?? payload?.title ?? fallbackMessage,
    payload
  );
}

function readStorage(key) {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

export function createAuthClient({
  accessTokenKey,
  refreshTokenKey,
  userKey,
  eventName,
  eventDetailKey = 'user',
  loginPath,
  refreshEndpoint,
  skipRefreshPrefix,
  shouldSkipRefresh = null,
  includeRedirectOnLogin = false,
  onAfterRefresh = null,
  onErrorResponse = null,
  onSetSession = null,
  onClearSession = null,
}) {
  let refreshPromise = null;

  function getAccessToken() {
    return readStorage(accessTokenKey);
  }

  function getRefreshToken() {
    return readStorage(refreshTokenKey);
  }

  function getUser() {
    try {
      const raw = readStorage(userKey);
      return raw ? JSON.parse(raw) : null;
    } catch {
      return null;
    }
  }

  function isAuthenticated() {
    return Boolean(getAccessToken());
  }

  function setSession({ accessToken, refreshToken, user }) {
    try {
      if (accessToken) localStorage.setItem(accessTokenKey, accessToken);
      if (refreshToken) localStorage.setItem(refreshTokenKey, refreshToken);
      if (user) localStorage.setItem(userKey, JSON.stringify(user));
      onSetSession?.({ accessToken, refreshToken, user });
      window.dispatchEvent(new CustomEvent(eventName, { detail: { [eventDetailKey]: user } }));
    } catch {
      // Trình duyệt chặn lưu trữ
    }
  }

  function clearSession() {
    try {
      localStorage.removeItem(accessTokenKey);
      localStorage.removeItem(refreshTokenKey);
      localStorage.removeItem(userKey);
      onClearSession?.();
      window.dispatchEvent(new CustomEvent(eventName, { detail: { [eventDetailKey]: null } }));
    } catch {
      // Trình duyệt chặn lưu trữ
    }
  }

  async function tryRefreshToken({ clearOnFailure = true } = {}) {
    const refreshToken = getRefreshToken();
    if (!refreshToken) return null;

    if (!refreshPromise) {
      refreshPromise = (async () => {
        try {
          const response = await fetch(refreshEndpoint, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
            body: JSON.stringify({ refreshToken }),
          });

          if (!response.ok) {
            if (clearOnFailure) clearSession();
            return null;
          }

          const data = await response.json();
          const refreshedUser = onAfterRefresh
            ? await onAfterRefresh(data.accessToken, getUser())
            : getUser();

          setSession({
            accessToken: data.accessToken,
            refreshToken: data.refreshToken,
            user: refreshedUser,
          });
          return data.accessToken;
        } catch {
          if (clearOnFailure) clearSession();
          return null;
        } finally {
          refreshPromise = null;
        }
      })();
    }

    return refreshPromise;
  }

  function redirectToLogin() {
    if (window.location.pathname === loginPath) return;
    if (includeRedirectOnLogin) {
      const target = `${window.location.pathname}${window.location.search}`;
      window.location.href = `${loginPath}?redirect=${encodeURIComponent(target)}`;
    } else {
      window.location.href = loginPath;
    }
  }

  async function fetchWithRefresh(path, options = {}, extraHeaders = {}) {
    const buildHeaders = (token) => {
      const headers = { ...extraHeaders, ...options.headers };
      if (token) headers.Authorization = `Bearer ${token}`;
      return headers;
    };

    let response = await fetch(path, { ...options, headers: buildHeaders(getAccessToken()) });

    const skip = shouldSkipRefresh
      ? shouldSkipRefresh(path)
      : (skipRefreshPrefix && path.startsWith(skipRefreshPrefix));

    if (response.status === 401 && !skip) {
      const newToken = await tryRefreshToken();
      if (newToken) {
        response = await fetch(path, { ...options, headers: buildHeaders(newToken) });
      } else {
        redirectToLogin();
        return null;
      }
    }

    return response;
  }

  async function fetchJson(path, options = {}) {
    const extraHeaders = { Accept: 'application/json' };
    if (options.body && !(options.body instanceof FormData)) {
      extraHeaders['Content-Type'] = 'application/json';
    }

    const response = await fetchWithRefresh(path, options, extraHeaders);
    if (!response) return null;

    if (!response.ok) {
      const error = await toApiError(
        response,
        `${options.method ?? 'GET'} ${path} thất bại (${response.status})`
      );
      onErrorResponse?.(error);
      throw error;
    }

    return response.status === 204 ? null : response.json();
  }

  return {
    getAccessToken,
    getRefreshToken,
    getUser,
    isAuthenticated,
    setSession,
    clearSession,
    tryRefreshToken,
    fetchWithRefresh,
    fetchJson,
  };
}
