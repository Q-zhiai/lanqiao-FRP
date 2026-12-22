import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, jsonBody } from '../lib/api';

interface AuthValue {
  username: string | null;
  demo: boolean;
  loading: boolean;
  login: (username: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [username, setUsername] = useState<string | null>(null);
  const [demo, setDemo] = useState(false);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let active = true;
    api<{ user: { name: string }; demo?: boolean }>('/api/auth/me', {}, false)
      .then((result) => {
        if (!active) return;
        setUsername(result.user.name);
        setDemo(Boolean(result.demo));
      })
      .catch(() => {
        if (active) setUsername(null);
      })
      .finally(() => { if (active) setLoading(false); });
    const unauthorized = () => setUsername(null);
    window.addEventListener('lanqiao:unauthorized', unauthorized);
    return () => {
      active = false;
      window.removeEventListener('lanqiao:unauthorized', unauthorized);
    };
  }, []);

  const login = useCallback(async (name: string, password: string) => {
    const result = await api<{ user: { name: string } }>('/api/auth/login', {
      method: 'POST', ...jsonBody({ username: name, password }),
    }, false);
    setUsername(result.user.name);
  }, []);

  const logout = useCallback(async () => {
    try {
      await api('/api/auth/logout', { method: 'POST', ...jsonBody({}) });
    } finally {
      setUsername(null);
    }
  }, []);

  const value = useMemo(() => ({ username, demo, loading, login, logout }), [username, demo, loading, login, logout]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth 必须在 AuthProvider 中使用');
  return value;
}
