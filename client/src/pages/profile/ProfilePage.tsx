import { useState } from 'react';
import type { FormEvent } from 'react';
import {
  AlertCircle,
  CheckCircle2,
  Headset,
  Loader2,
  Shield,
  User as UserIcon,
} from 'lucide-react';
import { authApi } from '../../api/authApi';
import { extractApiError } from '../../api/problemDetails';
import { PasswordInput } from '../../components/ui/PasswordInput';
import { useAuth } from '../../context/useAuth';
import type { UserRole } from '../../types/auth';

interface PasswordFieldErrors {
  currentPassword?: string;
  newPassword?: string;
  confirmNewPassword?: string;
}

function formatDateDdMmYyyy(isoDate: string): string {
  const parsed = new Date(isoDate);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const day = String(parsed.getUTCDate()).padStart(2, '0');
  const month = String(parsed.getUTCMonth() + 1).padStart(2, '0');
  const year = parsed.getUTCFullYear();
  return `${day}/${month}/${year}`;
}

function renderRoleIcon(role: UserRole) {
  switch (role) {
    case 'Administrador':
      return <Shield className="h-3.5 w-3.5 text-primary" aria-hidden="true" />;
    case 'Agente':
      return <Headset className="h-3.5 w-3.5 text-primary" aria-hidden="true" />;
    default:
      return <UserIcon className="h-3.5 w-3.5 text-primary" aria-hidden="true" />;
  }
}

export function ProfilePage() {
  const { user } = useAuth();

  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmNewPassword, setConfirmNewPassword] = useState('');
  const [fieldErrors, setFieldErrors] = useState<PasswordFieldErrors>({});
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  if (!user) {
    return null;
  }

  function validate(): PasswordFieldErrors {
    const errors: PasswordFieldErrors = {};

    if (!currentPassword) {
      errors.currentPassword = 'La contraseña actual es obligatoria.';
    }

    if (!newPassword) {
      errors.newPassword = 'La nueva contraseña es obligatoria.';
    } else if (newPassword.length < 8 || newPassword.length > 128) {
      errors.newPassword =
        'La nueva contraseña debe tener entre 8 y 128 caracteres.';
    } else if (currentPassword && newPassword === currentPassword) {
      errors.newPassword =
        'La nueva contraseña debe ser diferente a la actual.';
    }

    if (!confirmNewPassword) {
      errors.confirmNewPassword = 'Confirma tu nueva contraseña.';
    } else if (newPassword !== confirmNewPassword) {
      errors.confirmNewPassword =
        'La nueva contraseña y su confirmación no coinciden.';
    }

    return errors;
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setErrorMessage(null);
    setSuccessMessage(null);

    const validationErrors = validate();
    if (Object.keys(validationErrors).length > 0) {
      setFieldErrors(validationErrors);
      return;
    }

    setFieldErrors({});
    setIsSubmitting(true);

    try {
      await authApi.changePassword({
        currentPassword,
        newPassword,
      });

      setCurrentPassword('');
      setNewPassword('');
      setConfirmNewPassword('');
      setSuccessMessage('Contraseña actualizada correctamente.');
    } catch (error) {
      const apiError = extractApiError(error);
      setFieldErrors({
        currentPassword: apiError.fieldErrors.currentPassword?.[0],
        newPassword: apiError.fieldErrors.newPassword?.[0],
      });
      setErrorMessage(apiError.message);
    } finally {
      setIsSubmitting(false);
    }
  }

  return (
    <div className="mx-auto flex w-full max-w-3xl flex-col gap-6">
      <div>
        <h1 className="text-headline-lg-mobile text-on-surface lg:text-headline-lg">
          Perfil y Credenciales
        </h1>
      </div>

      <section
        aria-labelledby="account-info-title"
        className="flex flex-col gap-4 rounded-default border border-border-subtle bg-surface p-6"
      >
        <div className="flex items-center justify-between border-b border-border-light pb-3">
          <h2 id="account-info-title" className="text-headline-md text-on-surface">
            Información de la cuenta
          </h2>

          {user.isActive ? (
            <span
              role="status"
              className="inline-flex items-center gap-1.5 rounded-full bg-status-resolved-bg px-2.5 py-1 text-label-md text-on-status-resolved-bg"
            >
              <span
                className="h-1.5 w-1.5 rounded-full bg-status-resolved"
                aria-hidden="true"
              />
              <span>Activo</span>
            </span>
          ) : (
            <span
              role="status"
              className="inline-flex items-center gap-1.5 rounded-full bg-status-sla-breached-bg px-2.5 py-1 text-label-md text-on-status-sla-breached-bg"
            >
              <span
                className="h-1.5 w-1.5 rounded-full bg-status-sla-breached"
                aria-hidden="true"
              />
              <span>Inactivo</span>
            </span>
          )}
        </div>

        <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <div className="flex flex-col gap-1">
            <dt className="text-label-md text-on-surface-muted">
              Nombre completo
            </dt>
            <dd className="text-body-md text-on-surface">{user.fullName}</dd>
          </div>

          <div className="flex flex-col gap-1">
            <dt className="text-label-md text-on-surface-muted">
              Correo electrónico
            </dt>
            <dd className="text-body-md text-on-surface">{user.email}</dd>
          </div>

          <div className="flex flex-col gap-1">
            <dt className="text-label-md text-on-surface-muted">
              Rol asignado
            </dt>
            <dd>
              <span className="inline-flex items-center gap-1.5 rounded-full bg-primary-soft px-2.5 py-1 text-label-md text-on-primary-soft">
                {renderRoleIcon(user.role)}
                <span>{user.role}</span>
              </span>
            </dd>
          </div>

          <div className="flex flex-col gap-1">
            <dt className="text-label-md text-on-surface-muted">
              Fecha de registro
            </dt>
            <dd className="font-mono text-mono-md tabular-nums text-on-surface">
              {formatDateDdMmYyyy(user.createdAtUtc)}
            </dd>
          </div>
        </dl>
      </section>

      <section
        aria-labelledby="change-password-title"
        className="flex flex-col gap-4 rounded-default border border-border-subtle bg-surface p-6"
      >
        <div className="border-b border-border-light pb-3">
          <h2
            id="change-password-title"
            className="text-headline-md text-on-surface"
          >
            Cambiar contraseña
          </h2>
        </div>

        <form onSubmit={handleSubmit} className="flex flex-col gap-4" noValidate>
          <PasswordInput
            id="current-password"
            name="currentPassword"
            label="Contraseña actual"
            value={currentPassword}
            onChange={(event) => {
              setCurrentPassword(event.target.value);
              if (fieldErrors.currentPassword) {
                setFieldErrors((prev) => ({ ...prev, currentPassword: undefined }));
              }
            }}
            placeholder="Ingresa tu contraseña actual"
            autoComplete="current-password"
            disabled={isSubmitting}
            error={fieldErrors.currentPassword}
          />

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <PasswordInput
              id="new-password"
              name="newPassword"
              label="Nueva contraseña"
              value={newPassword}
              onChange={(event) => {
                setNewPassword(event.target.value);
                if (fieldErrors.newPassword) {
                  setFieldErrors((prev) => ({ ...prev, newPassword: undefined }));
                }
              }}
              placeholder="Mínimo 8 caracteres"
              autoComplete="new-password"
              maxLength={128}
              disabled={isSubmitting}
              error={fieldErrors.newPassword}
            />

            <PasswordInput
              id="confirm-new-password"
              name="confirmNewPassword"
              label="Confirmar nueva contraseña"
              value={confirmNewPassword}
              onChange={(event) => {
                setConfirmNewPassword(event.target.value);
                if (fieldErrors.confirmNewPassword) {
                  setFieldErrors((prev) => ({
                    ...prev,
                    confirmNewPassword: undefined,
                  }));
                }
              }}
              placeholder="Repite la nueva contraseña"
              autoComplete="new-password"
              maxLength={128}
              disabled={isSubmitting}
              error={fieldErrors.confirmNewPassword}
            />
          </div>

          {successMessage ? (
            <div
              role="status"
              className="flex items-center gap-2 rounded-sm bg-status-resolved-bg px-3 py-2 text-on-status-resolved-bg"
            >
              <CheckCircle2
                className="h-4 w-4 shrink-0 text-status-resolved"
                aria-hidden="true"
              />
              <span className="text-body-sm">{successMessage}</span>
            </div>
          ) : null}

          {errorMessage ? (
            <div
              role="alert"
              className="flex items-start gap-2 rounded-sm border border-border-light bg-status-sla-breached-bg px-3 py-2 text-on-status-sla-breached-bg"
            >
              <AlertCircle
                className="mt-0.5 h-4 w-4 shrink-0 text-status-sla-breached"
                aria-hidden="true"
              />
              <span className="text-body-sm">{errorMessage}</span>
            </div>
          ) : null}

          <div className="flex justify-end pt-1">
            <button
              type="submit"
              disabled={isSubmitting}
              className="inline-flex w-full items-center justify-center gap-2 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60 sm:w-auto"
            >
              {isSubmitting ? (
                <>
                  <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                  <span>Actualizando...</span>
                </>
              ) : (
                <span>Actualizar contraseña</span>
              )}
            </button>
          </div>
        </form>
      </section>
    </div>
  );
}
