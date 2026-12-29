import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AxiosError, AxiosHeaders } from 'axios';
import type { AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { authApi } from '../api/authApi';
import { AuthContext } from '../context/useAuth';
import type { AuthContextValue } from '../context/useAuth';
import type { UserProfile } from '../types/auth';
import { LoginPage } from './auth/LoginPage';
import { RegisterPage } from './auth/RegisterPage';
import { ProfilePage } from './profile/ProfilePage';

function createHttpError(status: number, detail: string): AxiosError {
  const config: InternalAxiosRequestConfig = {
    headers: new AxiosHeaders(),
  };
  const response: AxiosResponse = {
    status,
    statusText: 'Error',
    headers: {},
    config,
    data: {
      status,
      title: status === 401 ? 'No autorizado' : 'Solicitud inválida',
      detail,
    },
  };
  return new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, null, response);
}

function buildAuthValue(overrides: Partial<AuthContextValue> = {}): AuthContextValue {
  return {
    user: null,
    isAuthenticated: false,
    isInitializing: false,
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn().mockResolvedValue(undefined),
    refreshProfile: vi.fn(),
    ...overrides,
  };
}

describe('V1 LoginPage, V2 RegisterPage y V3 ProfilePage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('LoginPage no muestra alerta roja al cargar y la despliega ante un fallo 401', async () => {
    const user = userEvent.setup();
    const loginMock = vi
      .fn()
      .mockRejectedValueOnce(createHttpError(401, 'Credenciales inválidas.'));

    render(
      <MemoryRouter initialEntries={['/login']}>
        <AuthContext.Provider value={buildAuthValue({ login: loginMock })}>
          <Routes>
            <Route path="/login" element={<LoginPage />} />
            <Route path="/tickets" element={<div>Bandeja</div>} />
          </Routes>
        </AuthContext.Provider>
      </MemoryRouter>,
    );

    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    await user.type(screen.getByLabelText('Correo electrónico'), 'demo@resolvedesk.local');
    await user.type(screen.getByLabelText('Contraseña'), 'WrongPass123!');
    await user.click(screen.getByRole('button', { name: 'Ingresar' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Credenciales inválidas.');
    expect(loginMock).toHaveBeenCalledWith({
      email: 'demo@resolvedesk.local',
      password: 'WrongPass123!',
    });
  });

  it('RegisterPage muestra el aviso de rol Solicitante y valida contraseñas no coincidentes inline', async () => {
    const user = userEvent.setup();
    const registerMock = vi.fn();

    render(
      <MemoryRouter initialEntries={['/register']}>
        <AuthContext.Provider value={buildAuthValue({ register: registerMock })}>
          <Routes>
            <Route path="/register" element={<RegisterPage />} />
          </Routes>
        </AuthContext.Provider>
      </MemoryRouter>,
    );

    expect(
      screen.getByText('Las cuentas nuevas se crean con rol Solicitante'),
    ).toBeInTheDocument();

    await user.type(screen.getByLabelText('Nombre completo'), 'Sofía Ramírez');
    await user.type(screen.getByLabelText('Correo electrónico'), 'sofia@resolvedesk.local');
    await user.type(screen.getByLabelText('Contraseña'), 'Password123!');
    await user.type(screen.getByLabelText('Confirmar contraseña'), 'OtraClave456!');
    await user.click(screen.getByRole('button', { name: 'Registrarse' }));

    expect(
      screen.getByText('Las contraseñas ingresadas no coinciden.'),
    ).toBeInTheDocument();
    expect(registerMock).not.toHaveBeenCalled();
  });

  it('ProfilePage renderiza datos reales de UserProfile y valida/envía POST /api/auth/change-password', async () => {
    const user = userEvent.setup();
    const changePasswordSpy = vi
      .spyOn(authApi, 'changePassword')
      .mockResolvedValueOnce(undefined);

    const profile: UserProfile = {
      id: '00000000-0000-0000-0000-000000000003',
      fullName: 'Laura Gómez',
      email: 'laura.gomez@resolvedesk.local',
      role: 'Agente',
      isActive: true,
      createdAtUtc: '2025-03-14T15:30:00Z',
    };

    render(
      <MemoryRouter initialEntries={['/profile']}>
        <AuthContext.Provider
          value={buildAuthValue({ user: profile, isAuthenticated: true })}
        >
          <ProfilePage />
        </AuthContext.Provider>
      </MemoryRouter>,
    );

    expect(screen.getByText('Laura Gómez')).toBeInTheDocument();
    expect(screen.getByText('laura.gomez@resolvedesk.local')).toBeInTheDocument();
    expect(screen.getByText('Agente')).toBeInTheDocument();
    expect(screen.getByText('Activo')).toBeInTheDocument();
    expect(screen.getByText('14/03/2025')).toBeInTheDocument();

    // Validación cliente: nueva contraseña igual a la actual
    await user.type(screen.getByLabelText('Contraseña actual'), 'SamePass123!');
    await user.type(screen.getByLabelText('Nueva contraseña'), 'SamePass123!');
    await user.type(screen.getByLabelText('Confirmar nueva contraseña'), 'SamePass123!');
    await user.click(screen.getByRole('button', { name: 'Actualizar contraseña' }));

    expect(
      screen.getByText('La nueva contraseña debe ser diferente a la actual.'),
    ).toBeInTheDocument();
    expect(changePasswordSpy).not.toHaveBeenCalled();

    // Envío válido contra POST /api/auth/change-password
    await user.clear(screen.getByLabelText('Nueva contraseña'));
    await user.clear(screen.getByLabelText('Confirmar nueva contraseña'));
    await user.type(screen.getByLabelText('Nueva contraseña'), 'NewSecurePass456!');
    await user.type(
      screen.getByLabelText('Confirmar nueva contraseña'),
      'NewSecurePass456!',
    );
    await user.click(screen.getByRole('button', { name: 'Actualizar contraseña' }));

    expect(changePasswordSpy).toHaveBeenCalledWith({
      currentPassword: 'SamePass123!',
      newPassword: 'NewSecurePass456!',
    });

    expect(
      await screen.findByText('Contraseña actualizada correctamente.'),
    ).toBeInTheDocument();
    expect(screen.getByLabelText('Contraseña actual')).toHaveValue('');
    expect(screen.getByLabelText('Nueva contraseña')).toHaveValue('');
    expect(screen.getByLabelText('Confirmar nueva contraseña')).toHaveValue('');
  });

  it('ProfilePage muestra alerta de error del servidor cuando falla changePassword con 400', async () => {
    const user = userEvent.setup();
    vi.spyOn(authApi, 'changePassword').mockRejectedValueOnce(
      createHttpError(400, 'La contraseña actual es incorrecta.'),
    );

    const profile: UserProfile = {
      id: '00000000-0000-0000-0000-000000000004',
      fullName: 'Laura Gómez',
      email: 'laura.gomez@resolvedesk.local',
      role: 'Agente',
      isActive: true,
      createdAtUtc: '2025-03-14T15:30:00Z',
    };

    render(
      <MemoryRouter initialEntries={['/profile']}>
        <AuthContext.Provider
          value={buildAuthValue({ user: profile, isAuthenticated: true })}
        >
          <ProfilePage />
        </AuthContext.Provider>
      </MemoryRouter>,
    );

    await user.type(screen.getByLabelText('Contraseña actual'), 'WrongCurrent1!');
    await user.type(screen.getByLabelText('Nueva contraseña'), 'NewSecurePass456!');
    await user.type(
      screen.getByLabelText('Confirmar nueva contraseña'),
      'NewSecurePass456!',
    );
    await user.click(screen.getByRole('button', { name: 'Actualizar contraseña' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('La contraseña actual es incorrecta.');
  });
});
