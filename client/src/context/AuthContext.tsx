import { useCallback, useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { authApi } from '../api/authApi';
import { refreshSessionSingleFlight, registerSessionExpiredHandler } from '../api/httpClient';
import {
  clearTokens,
  getAccessToken,
  getRefreshToken,
  setAccessToken,
  setRefreshToken,
} from '../api/tokenStorage';
import type { LoginRequest, RegisterRequest, UserProfile } from '../types/auth';
import { AuthContext } from './useAuth';
import type { AuthContextValue } from './useAuth';

interface AuthProviderProps {
  children: ReactNode;
}

export function AuthProvider({ children }: AuthProviderProps) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [isInitializing, setIsInitializing] = useState(true);

  useEffect(() => {
    registerSessionExpiredHandler(() => {
      setUser(null);
    });

    return () => {
      registerSessionExpiredHandler(null);
    };
  }, []);

  useEffect(() => {
    let isActive = true;

    async function bootstrapSession() {
      const existingAccessToken = getAccessToken();
      const existingRefreshToken = getRefreshToken();

      if (!existingAccessToken && !existingRefreshToken) {
        if (isActive) {
          setIsInitializing(false);
        }
        return;
      }

      try {
        if (!existingAccessToken) {
          await refreshSessionSingleFlight();
        }

        const profile = await authApi.getMe();
        if (isActive) {
          setUser(profile);
        }
      } catch {
        clearTokens();
        if (isActive) {
          setUser(null);
        }
      } finally {
        if (isActive) {
          setIsInitializing(false);
        }
      }
    }

    void bootstrapSession();

    return () => {
      isActive = false;
    };
  }, []);

  const hydrateAfterAuth = useCallback(async (accessToken: string, refreshToken: string) => {
    setAccessToken(accessToken);
    setRefreshToken(refreshToken);

    try {
      const profile = await authApi.getMe();
      setUser(profile);
      return profile;
    } catch (error) {
      clearTokens();
      setUser(null);
      throw error;
    }
  }, []);

  const login = useCallback(
    async (request: LoginRequest): Promise<UserProfile> => {
      const authResponse = await authApi.login(request);
      return hydrateAfterAuth(authResponse.accessToken, authResponse.refreshToken);
    },
    [hydrateAfterAuth],
  );

  const register = useCallback(
    async (request: RegisterRequest): Promise<UserProfile> => {
      const authResponse = await authApi.register(request);
      return hydrateAfterAuth(authResponse.accessToken, authResponse.refreshToken);
    },
    [hydrateAfterAuth],
  );

  const logout = useCallback(async (): Promise<void> => {
    const refreshToken = getRefreshToken();

    try {
      if (refreshToken) {
        await authApi.revoke({ refreshToken });
      }
    } catch {
      // Cierre de sesión best-effort: siempre limpiar estado local aunque falle la red.
    } finally {
      clearTokens();
      setUser(null);
    }
  }, []);

  const refreshProfile = useCallback(async (): Promise<UserProfile> => {
    const profile = await authApi.getMe();
    setUser(profile);
    return profile;
  }, []);

  const value = useMemo<AuthContextValue>(
    () => ({
      user,
      isAuthenticated: user !== null,
      isInitializing,
      login,
      register,
      logout,
      refreshProfile,
    }),
    [user, isInitializing, login, register, logout, refreshProfile],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
