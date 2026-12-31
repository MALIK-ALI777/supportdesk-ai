import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import {
  authApi,
  clearSession,
  getAccessToken,
  getStoredUser,
  SESSION_EVENT,
  storeSession,
} from '../api/client.js';

const AuthContext = createContext(null);

export function AuthProvider({ children }) {
  const [user, setUser] = useState(() => getStoredUser());
  // True while we verify a stored session against GET /api/auth/me,
  // so protected pages do not flash the login screen on reload.
  const [initialising, setInitialising] = useState(() => Boolean(getAccessToken()));

  useEffect(() => {
    if (!getAccessToken()) {
      setInitialising(false);
      return;
    }
    let cancelled = false;
    authApi
      .me()
      .then((freshUser) => {
        if (cancelled) return;
        setUser(freshUser);
        localStorage.setItem('supportdesk.user', JSON.stringify(freshUser));
      })
      .catch(() => {
        if (cancelled) return;
        clearSession();
        setUser(null);
      })
      .finally(() => {
        if (!cancelled) setInitialising(false);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    const onSession = (event) => setUser(event.detail);
    window.addEventListener(SESSION_EVENT, onSession);
    return () => window.removeEventListener(SESSION_EVENT, onSession);
  }, []);

  const login = useCallback(async (email, password) => {
    const authResponse = await authApi.login({ email, password });
    storeSession(authResponse);
    setUser(authResponse.user);
    return authResponse.user;
  }, []);

  const register = useCallback(async (payload) => {
    const authResponse = await authApi.register(payload);
    storeSession(authResponse);
    setUser(authResponse.user);
    return authResponse.user;
  }, []);

  const logout = useCallback(async () => {
    await authApi.logout();
    clearSession();
    setUser(null);
  }, []);

  const value = {
    user,
    initialising,
    isStaff: user?.role === 'Agent' || user?.role === 'Admin',
    isAdmin: user?.role === 'Admin',
    login,
    register,
    logout,
  };

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth must be used inside AuthProvider.');
  return context;
}
