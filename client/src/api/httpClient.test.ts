import { AxiosError, AxiosHeaders } from 'axios';
import type { AxiosAdapter, AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  httpClient,
  rawHttpClient,
  registerSessionExpiredHandler,
} from './httpClient';
import {
  clearTokens,
  getAccessToken,
  getRefreshToken,
  setAccessToken,
  setRefreshToken,
} from './tokenStorage';

function createAxiosError(
  status: number,
  config: InternalAxiosRequestConfig,
  data?: unknown,
): AxiosError {
  const response: AxiosResponse = {
    status,
    statusText: status === 401 ? 'Unauthorized' : 'Error',
    headers: {},
    config,
    data,
  };
  return new AxiosError(
    `Request failed with status code ${status}`,
    'ERR_BAD_REQUEST',
    config,
    null,
    response,
  );
}

describe('httpClient — refresh token single-flight y manejo de expiración', () => {
  const originalHttpAdapter = httpClient.defaults.adapter;
  const originalRawAdapter = rawHttpClient.defaults.adapter;

  beforeEach(() => {
    clearTokens();
    registerSessionExpiredHandler(null);
  });

  afterEach(() => {
    httpClient.defaults.adapter = originalHttpAdapter;
    rawHttpClient.defaults.adapter = originalRawAdapter;
    clearTokens();
    registerSessionExpiredHandler(null);
  });

  it('ejecuta POST /api/auth/refresh exactamente 1 vez ante dos 401 simultáneos y reintenta ambas peticiones con el nuevo accessToken', async () => {
    setAccessToken('expired-access-token');
    setRefreshToken('initial-refresh-token');

    let refreshCalls = 0;
    const retriedAuthHeaders: string[] = [];

    const rawAdapter: AxiosAdapter = async (config) => {
      if (config.url === '/api/auth/refresh') {
        refreshCalls += 1;
        await new Promise((resolve) => setTimeout(resolve, 20));
        return {
          status: 200,
          statusText: 'OK',
          headers: {},
          config,
          data: {
            accessToken: 'fresh-access-token',
            accessTokenExpiresAtUtc: '2026-12-29T01:30:00Z',
            refreshToken: 'rotated-refresh-token',
            refreshTokenExpiresAtUtc: '2027-01-05T01:15:00Z',
            user: {
              id: 'u-1',
              fullName: 'Laura Gómez',
              email: 'laura@resolvedesk.local',
              role: 'Agente',
            },
          },
        };
      }

      throw new Error(`Unexpected rawHttpClient call: ${config.url}`);
    };

    const apiAdapter: AxiosAdapter = async (config) => {
      const headers = AxiosHeaders.from(config.headers);
      const authHeader = String(headers.get('Authorization') ?? '');

      if (authHeader === 'Bearer expired-access-token') {
        throw createAxiosError(401, config, {
          status: 401,
          title: 'No autorizado',
          detail: 'Token expirado.',
        });
      }

      if (authHeader === 'Bearer fresh-access-token') {
        retriedAuthHeaders.push(authHeader);
        return {
          status: 200,
          statusText: 'OK',
          headers: {},
          config,
          data: { endpoint: config.url, ok: true },
        };
      }

      throw createAxiosError(401, config);
    };

    rawHttpClient.defaults.adapter = rawAdapter;
    httpClient.defaults.adapter = apiAdapter;

    const [ticketsResponse, categoriesResponse] = await Promise.all([
      httpClient.get<{ endpoint: string; ok: boolean }>('/api/tickets'),
      httpClient.get<{ endpoint: string; ok: boolean }>('/api/categories'),
    ]);

    expect(refreshCalls).toBe(1);
    expect(retriedAuthHeaders).toEqual([
      'Bearer fresh-access-token',
      'Bearer fresh-access-token',
    ]);
    expect(ticketsResponse.data).toEqual({ endpoint: '/api/tickets', ok: true });
    expect(categoriesResponse.data).toEqual({ endpoint: '/api/categories', ok: true });
    expect(getAccessToken()).toBe('fresh-access-token');
    expect(getRefreshToken()).toBe('rotated-refresh-token');
  });

  it('limpia tokens y dispara el callback de sesión expirada cuando falla POST /api/auth/refresh', async () => {
    setAccessToken('expired-access-token');
    setRefreshToken('revoked-refresh-token');

    const onSessionExpired = vi.fn();
    registerSessionExpiredHandler(onSessionExpired);

    const rawAdapter: AxiosAdapter = async (config) => {
      throw createAxiosError(401, config, {
        status: 401,
        title: 'No autorizado',
        detail: 'Refresh token inválido o expirado.',
      });
    };

    const apiAdapter: AxiosAdapter = async (config) => {
      throw createAxiosError(401, config);
    };

    rawHttpClient.defaults.adapter = rawAdapter;
    httpClient.defaults.adapter = apiAdapter;

    await expect(httpClient.get('/api/tickets')).rejects.toBeDefined();

    expect(getAccessToken()).toBeNull();
    expect(getRefreshToken()).toBeNull();
    expect(onSessionExpired).toHaveBeenCalledTimes(1);
  });

  it('no intenta refrescar cuando el 401 proviene de /api/auth/login', async () => {
    setRefreshToken('existing-refresh-token');

    let refreshCalls = 0;
    rawHttpClient.defaults.adapter = async (config) => {
      refreshCalls += 1;
      return { status: 200, statusText: 'OK', headers: {}, config, data: {} };
    };

    httpClient.defaults.adapter = async (config) => {
      throw createAxiosError(401, config, {
        status: 401,
        title: 'No autorizado',
        detail: 'Credenciales inválidas.',
      });
    };

    await expect(
      httpClient.post('/api/auth/login', {
        email: 'user@resolvedesk.local',
        password: 'wrong',
      }),
    ).rejects.toBeDefined();

    expect(refreshCalls).toBe(0);
    expect(getRefreshToken()).toBe('existing-refresh-token');
  });
});
