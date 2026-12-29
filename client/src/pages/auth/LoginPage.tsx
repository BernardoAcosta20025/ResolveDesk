import { useState } from 'react';
import type { FormEvent } from 'react';
import { AlertCircle, Loader2 } from 'lucide-react';
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom';
import { extractApiError } from '../../api/problemDetails';
import { PasswordInput } from '../../components/ui/PasswordInput';
import { ResolveDeskLogo } from '../../components/ui/ResolveDeskLogo';
import { useAuth } from '../../context/useAuth';

interface LoginFieldErrors {
  email?: string;
  password?: string;
}

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function LoginPage() {
  const { isAuthenticated, isInitializing, login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();

  const fromLocation = (location.state as { from?: { pathname?: string } } | null)?.from;
  const redirectTarget =
    fromLocation?.pathname &&
    fromLocation.pathname !== '/login' &&
    fromLocation.pathname !== '/register'
      ? fromLocation.pathname
      : '/tickets';

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [fieldErrors, setFieldErrors] = useState<LoginFieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  if (!isInitializing && isAuthenticated) {
    return <Navigate to={redirectTarget} replace />;
  }

  function validate(): LoginFieldErrors {
    const errors: LoginFieldErrors = {};
    const trimmedEmail = email.trim();

    if (!trimmedEmail) {
      errors.email = 'El correo electrónico es obligatorio.';
    } else if (!EMAIL_PATTERN.test(trimmedEmail)) {
      errors.email = 'Ingresa un correo electrónico válido.';
    }

    if (!password) {
      errors.password = 'La contraseña es obligatoria.';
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
      await login({
        email: email.trim(),
        password,
      });
      navigate(redirectTarget, { replace: true });
    } catch (error) {
      const apiError = extractApiError(error);
      setFieldErrors({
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
        aria-labelledby="login-title"
        className="flex w-full max-w-md flex-col gap-5 rounded-default border border-border-subtle bg-surface p-6"
      >
        <ResolveDeskLogo variant="dark-icon" />

        <div className="flex flex-col gap-1">
          <h1
            id="login-title"
            className="text-headline-lg-mobile text-on-surface lg:text-headline-lg"
          >
            Iniciar sesión
          </h1>
          <p className="text-body-sm text-on-surface-subtle">
            Accede a la mesa de ayuda con tus credenciales.
          </p>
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
              htmlFor="login-email"
              className="text-label-md text-on-surface-subtle"
            >
              Correo electrónico
            </label>
            <input
              id="login-email"
              name="email"
              type="email"
              autoComplete="email"
              placeholder="nombre@empresa.com"
              value={email}
              onChange={(event) => {
                setEmail(event.target.value);
                if (fieldErrors.email) {
                  setFieldErrors((prev) => ({ ...prev, email: undefined }));
                }
              }}
              disabled={isSubmitting}
              aria-invalid={Boolean(fieldErrors.email)}
              aria-describedby={fieldErrors.email ? 'login-email-error' : undefined}
              className={`w-full rounded-sm border bg-surface px-3 py-2 text-body-md text-on-surface placeholder:text-on-surface-muted transition-colors duration-150 ease-state-change focus:outline-none focus:ring-2 disabled:cursor-not-allowed disabled:bg-surface-subtle disabled:opacity-60 ${
                fieldErrors.email
                  ? 'border-status-sla-breached focus:border-status-sla-breached focus:ring-status-sla-breached/30'
                  : 'border-border-subtle focus:border-primary focus:ring-primary'
              }`}
            />
            {fieldErrors.email ? (
              <p
                id="login-email-error"
                className="text-body-sm text-on-status-sla-breached-bg"
              >
                {fieldErrors.email}
              </p>
            ) : null}
          </div>

          <PasswordInput
            id="login-password"
            name="password"
            label="Contraseña"
            value={password}
            onChange={(event) => {
              setPassword(event.target.value);
              if (fieldErrors.password) {
                setFieldErrors((prev) => ({ ...prev, password: undefined }));
              }
            }}
            placeholder="Ingresa tu contraseña"
            autoComplete="current-password"
            disabled={isSubmitting}
            error={fieldErrors.password}
          />

          <button
            type="submit"
            disabled={isSubmitting}
            className="mt-1 inline-flex w-full items-center justify-center gap-2 rounded-sm bg-primary px-4 py-2 text-label-lg text-on-primary transition-colors duration-150 ease-state-change hover:bg-primary-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
          >
            {isSubmitting ? (
              <>
                <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                <span>Ingresando...</span>
              </>
            ) : (
              <span>Ingresar</span>
            )}
          </button>
        </form>

        <div className="border-t border-border-light pt-3 text-center">
          <p className="text-body-sm text-on-surface-subtle">
            ¿No tienes cuenta?{' '}
            <Link
              to="/register"
              className="rounded-sm text-label-md text-primary hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
            >
              Regístrate como Solicitante
            </Link>
          </p>
        </div>
      </section>
    </main>
  );
}
