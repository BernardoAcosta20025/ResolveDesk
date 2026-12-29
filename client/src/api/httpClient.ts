import axios, { AxiosHeaders } from 'axios';
import type { AxiosError, InternalAxiosRequestConfig } from 'axios';
import type { AuthResponse, RefreshTokenRequest } from '../types/auth';
import {
  clearTokens,
  getAccessToken,
  getRefreshToken,
  setAccessToken,
  setRefreshToken,
} from './tokenStorage';

const DEFAULT_API_BASE_URL = 'http://localhost:5020';

const PUBLIC_AUTH_PATHS = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh'] as const;

export const API_BASE_URL =
  (import.meta.env.VITE_API_BASE_URL as string | undefined)?.trim() || DEFAULT_API_BASE_URL;

interface RetryableAxiosRequestConfig extends InternalAxiosRequestConfig {
  _retry?: boolean;
}

type SessionExpiredCallback = () => void;

let onSessionExpiredCallback: SessionExpiredCallback | null = null;
let inFlightRefreshPromise: Promise<AuthResponse> | null = null;

export function registerSessionExpiredHandler(callback: SessionExpiredCallback | null): void {
  onSessionExpiredCallback = callback;
}

export function isPublicAuthEndpoint(url?: string): boolean {
  if (!url) {
    return false;
  }

  const pathWithoutQuery = url.split('?')[0]?.toLowerCase() ?? '';
  return PUBLIC_AUTH_PATHS.some((path) => pathWithoutQuery.endsWith(path));
}

export const rawHttpClient = axios.create({
  baseURL: API_BASE_URL,
  headers: {
    Accept: 'application/json',
  },
});

export const httpClient = axios.create({
  baseURL: API_BASE_URL,
  headers: {
    Accept: 'application/json',
  },
});

export function refreshSessionSingleFlight(): Promise<AuthResponse> {
  if (inFlightRefreshPromise) {
    return inFlightRefreshPromise;
  }

  const currentRefreshToken = getRefreshToken();
  if (!currentRefreshToken) {
    clearTokens();
    onSessionExpiredCallback?.();
    return Promise.reject(new Error('No existe un refresh token disponible.'));
  }

  const payload: RefreshTokenRequest = { refreshToken: currentRefreshToken };

  inFlightRefreshPromise = rawHttpClient
    .post<AuthResponse>('/api/auth/refresh', payload)
    .then((response) => {
      const authData = response.data;
      setAccessToken(authData.accessToken);
      setRefreshToken(authData.refreshToken);
      return authData;
    })
    .catch((refreshError: unknown) => {
      clearTokens();
      onSessionExpiredCallback?.();
      throw refreshError;
    })
    .finally(() => {
      inFlightRefreshPromise = null;
    });

  return inFlightRefreshPromise;
}

httpClient.interceptors.request.use((config) => {
  if (!isPublicAuthEndpoint(config.url)) {
    const token = getAccessToken();
    if (token) {
      const headers = AxiosHeaders.from(config.headers);
      headers.set('Authorization', `Bearer ${token}`);
      config.headers = headers;
    }
  }

  return config;
});

httpClient.interceptors.response.use(
  (response) => response,
  async (error: AxiosError) => {
    const originalConfig = error.config as RetryableAxiosRequestConfig | undefined;

    if (
      error.response?.status !== 401 ||
      !originalConfig ||
      originalConfig._retry ||
      isPublicAuthEndpoint(originalConfig.url)
    ) {
      return Promise.reject(error);
    }

    if (!getRefreshToken()) {
      clearTokens();
      onSessionExpiredCallback?.();
      return Promise.reject(error);
    }

    originalConfig._retry = true;

    try {
      const refreshedAuth = await refreshSessionSingleFlight();
      const headers = AxiosHeaders.from(originalConfig.headers);
      headers.set('Authorization', `Bearer ${refreshedAuth.accessToken}`);
      originalConfig.headers = headers;
      return httpClient(originalConfig);
    } catch (refreshError) {
      return Promise.reject(refreshError);
    }
  },
);
