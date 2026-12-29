import { useState } from 'react';
import type { FormEvent } from 'react';
import { AlertCircle, Info, Loader2 } from 'lucide-react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { extractApiError } from '../../api/problemDetails';
import { PasswordInput } from '../../components/ui/PasswordInput';
import { ResolveDeskLogo } from '../../components/ui/ResolveDeskLogo';
import { useAuth } from '../../context/useAuth';

interface RegisterFieldErrors {
  fullName?: string;
  email?: string;
  password?: string;
  confirmPassword?: string;
}

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function RegisterPage() {
  const { isAuthenticated, isInitializing, register } = useAuth();
  const navigate = useNavigate();

  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [fieldErrors, setFieldErrors] = useState<RegisterFieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  if (!isInitializing && isAuthenticated) {
    return <Navigate to="/tickets" replace />;
  }

  function validate(): RegisterFieldErrors {
    const errors: RegisterFieldErrors = {};
    const trimmedName = fullName.trim();
    const trimmedEmail = email.trim();

    if (!trimmedName) {
      errors.fullName = 'El nombre completo es obligatorio.';
    } else if (trimmedName.length < 2 || trimmedName.length > 150) {
      errors.fullName = 'El nombre completo debe tener entre 2 y 150 caracteres.';
    }

    if (!trimmedEmail) {
      errors.email = 'El correo electrónico es obligatorio.';
    } else if (!EMAIL_PATTERN.test(trimmedEmail)) {
      errors.email = 'El correo electrónico no tiene un formato válido.';
    } else if (trimmedEmail.length > 200) {
      errors.email = 'El correo electrónico no puede superar los 200 caracteres.';
    }

    if (!password) {
      errors.password = 'La contraseña es obligatoria.';
    } else if (password.length < 8) {
      errors.password = 'La contraseña debe tener al menos 8 caracteres.';
    } else if (password.length > 128) {
      errors.password = 'La contraseña no puede superar los 128 caracteres.';
    }

    if (!confirmPassword) {
      errors.confirmPassword = 'Confirma tu contraseña.';
    } else if (password !== confirmPassword) {
      errors.confirmPassword = 'Las contraseñas ingresadas no coinciden.';
    }

    return errors;
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);

    const validationErrors = validate();
    if (Object.keys(validationErrors).length > 0) {
      setFieldErrors(validationErrors);
      return;
    }

    setFieldErrors({});
    setIsSubmitting(true);

    try {
      await register({
        fullName: fullName.trim(),
        email: email.trim(),
        password,
      });
      navigate('/tickets', { replace: true });
    } catch (error) {
      const apiError = extractApiError(error);
      setFieldErrors({
        fullName: apiError.fieldErrors.fullName?.[0],
        email: apiError.fieldErrors.email?.[0],
        password: apiError.fieldErrors.password?.[0],
      });
      setFormError(apiError.message);
    } finally {
      setIsSubmitting(false);
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-canvas p-4 lg:p-6">
      <section
        aria-labelledby="register-title"
        className="flex w-full max-w-md flex-col gap-5 rounded-default border border-border-subtle bg-surface p-6"
      >
        <ResolveDeskLogo variant="dark-icon" />

        <div className="flex flex-col gap-2">
          <h1
            id="register-title"
            className="text-headline-lg-mobile text-on-surface lg:text-headline-lg"
          >
            Crear cuenta
          </h1>

          <div className="flex items-center gap-2 rounded-sm border border-border-light bg-primary-soft px-3 py-2 text-on-primary-soft">
            <Info className="h-4 w-4 shrink-0 text-primary" aria-hidden="true" />
            <span className="text-body-sm">
              Las cuentas nuevas se crean con rol Solicitante
            </span>
          </div>
        </div>

        {formError ? (
          <div
            role="alert"
            className="flex items-start gap-2 rounded-sm border border-border-light bg-status-sla-breached-bg px-3 py-2 text-on-status-sla-breached-bg"
          >
            <AlertCircle
              className="mt-0.5 h-4 w-4 shrink-0 text-status-sla-breached"
              aria-hidden="true"
            />
            <span className="text-body-sm">{formError}</span>
          </div>
        ) : null}

        <form onSubmit={handleSubmit} className="flex flex-col gap-3.5" noValidate>
          <div className="flex w-full flex-col gap-1">
            <label
              htmlFor="register-fullname"
              className="text-label-md text-on-surface-subtle"
            >
              Nombre completo
            </label>
            <input
              id="register-fullname"
              name="fullName"
              type="text"
              autoComplete="name"
              placeholder="Ej. Sofía Ramírez"
              maxLength={150}
              value={fullName}
              onChange={(event) => {
                setFullName(event.target.value);
                if (fieldErrors.fullName) {
                  setFieldErrors((prev) => ({ ...prev, fullName: undefined }));
                }
              }}
              disabled={isSubmitting}
              aria-invalid={Boolean(fieldErrors.fullName)}
              aria-describedby={fieldErrors.fullName ? 'register-fullname-error' : undefined}
              className={`w-full rounded-sm border bg-surface px-3 py-2 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:outline-none focus:ring-2 disabled:cursor-not-allowed disabled:bg-surface-subtle disabled:opacity-60 ${
                fieldErrors.fullName
                  ? 'border-status-sla-breached focus:border-status-sla-breached focus:ring-status-sla-breached/30'
                  : 'border-border-subtle focus:border-primary focus:ring-primary'
              }`}
            />
            {fieldErrors.fullName ? (
              <p
                id="register-fullname-error"
                className="text-body-sm text-on-status-sla-breached-bg"
              >
                {fieldErrors.fullName}
              </p>
            ) : null}
          </div>

          <div className="flex w-full flex-col gap-1">
            <label
              htmlFor="register-email"
              className="text-label-md text-on-surface-subtle"
            >
              Correo electrónico
            </label>
            <input
              id="register-email"
              name="email"
              type="email"
              autoComplete="email"
              placeholder="nombre@empresa.com"
              maxLength={200}
              value={email}
              onChange={(event) => {
                setEmail(event.target.value);
                if (fieldErrors.email) {
                  setFieldErrors((prev) => ({ ...prev, email: undefined }));
                }
              }}
              disabled={isSubmitting}
              aria-invalid={Boolean(fieldErrors.email)}
              aria-describedby={fieldErrors.email ? 'register-email-error' : undefined}
              className={`w-full rounded-sm border bg-surface px-3 py-2 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:outline-none focus:ring-2 disabled:cursor-not-allowed disabled:bg-surface-subtle disabled:opacity-60 ${
                fieldErrors.email
                  ? 'border-status-sla-breached focus:border-status-sla-breached focus:ring-status-sla-breached/30'
                  : 'border-border-subtle focus:border-primary focus:ring-primary'
              }`}
            />
            {fieldErrors.email ? (
              <p
                id="register-email-error"
                className="text-body-sm text-on-status-sla-breached-bg"
              >
                {fieldErrors.email}
              </p>
            ) : null}
          </div>

          <PasswordInput
            id="register-password"
            name="password"
            label="Contraseña"
            value={password}
            onChange={(event) => {
              setPassword(event.target.value);
              if (fieldErrors.password) {
                setFieldErrors((prev) => ({ ...prev, password: undefined }));
              }
            }}
            placeholder="Mínimo 8 caracteres"
            autoComplete="new-password"
            maxLength={128}
            disabled={isSubmitting}
            error={fieldErrors.password}
          />

          <PasswordInput
            id="register-confirm-password"
            name="confirmPassword"
            label="Confirmar contraseña"
            value={confirmPassword}
            onChange={(event) => {
              setConfirmPassword(event.target.value);
              if (fieldErrors.confirmPassword) {
                setFieldErrors((prev) => ({ ...prev, confirmPassword: undefined }));
              }
            }}
            placeholder="Repite tu contraseña"
            autoComplete="new-password"
            maxLength={128}
            disabled={isSubmitting}
            error={fieldErrors.confirmPassword}
          />

          <button
            type="submit"
            disabled={isSubmitting}
            className="mt-1 inline-flex w-full items-center justify-center gap-2 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
          >
            {isSubmitting ? (
              <>
                <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                <span>Creando cuenta...</span>
              </>
            ) : (
              <span>Registrarse</span>
            )}
          </button>
        </form>

        <div className="border-t border-border-light pt-3 text-center">
          <p className="text-body-sm text-on-surface-subtle">
            ¿Ya tienes cuenta?{' '}
            <Link
              to="/login"
              className="rounded-sm text-label-md text-primary hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
            >
              Inicia sesión
            </Link>
          </p>
        </div>
      </section>
    </main>
  );
}
