import type {
  AuthResponse,
  ChangePasswordRequest,
  LoginRequest,
  RefreshTokenRequest,
  RegisterRequest,
  RevokeTokenRequest,
  UserProfile,
} from '../types/auth';
import { httpClient, rawHttpClient } from './httpClient';

export const authApi = {
  async login(request: LoginRequest): Promise<AuthResponse> {
    const { data } = await httpClient.post<AuthResponse>('/api/auth/login', request);
    return data;
  },

  async register(request: RegisterRequest): Promise<AuthResponse> {
    const { data } = await httpClient.post<AuthResponse>('/api/auth/register', request);
    return data;
  },

  async refresh(request: RefreshTokenRequest): Promise<AuthResponse> {
    const { data } = await rawHttpClient.post<AuthResponse>('/api/auth/refresh', request);
    return data;
  },

  async revoke(request: RevokeTokenRequest): Promise<void> {
    await rawHttpClient.post('/api/auth/revoke', request);
  },

  async getMe(): Promise<UserProfile> {
    const { data } = await httpClient.get<UserProfile>('/api/auth/me');
    return data;
  },

  async changePassword(request: ChangePasswordRequest): Promise<void> {
    await httpClient.post('/api/auth/change-password', request);
  },
};
