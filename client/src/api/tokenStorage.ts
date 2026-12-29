const REFRESH_TOKEN_STORAGE_KEY = 'resolvedesk.refreshToken';

let accessTokenInMemory: string | null = null;

export function getAccessToken(): string | null {
  return accessTokenInMemory;
}

export function setAccessToken(token: string | null): void {
  accessTokenInMemory = token && token.trim().length > 0 ? token : null;
}

export function getRefreshToken(): string | null {
  try {
    const token = window.sessionStorage.getItem(REFRESH_TOKEN_STORAGE_KEY);
    return token && token.trim().length > 0 ? token : null;
  } catch {
    return null;
  }
}

export function setRefreshToken(token: string | null): void {
  try {
    if (token && token.trim().length > 0) {
      window.sessionStorage.setItem(REFRESH_TOKEN_STORAGE_KEY, token);
    } else {
      window.sessionStorage.removeItem(REFRESH_TOKEN_STORAGE_KEY);
    }
  } catch {
    // Ignorar si sessionStorage no está disponible en el entorno actual.
  }
}

export function clearTokens(): void {
  accessTokenInMemory = null;
  try {
    window.sessionStorage.removeItem(REFRESH_TOKEN_STORAGE_KEY);
  } catch {
    // Ignorar si sessionStorage no está disponible en el entorno actual.
  }
}
