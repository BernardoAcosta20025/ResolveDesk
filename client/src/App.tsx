import { useState } from 'react';
import { Loader2, LogOut, ShieldCheck } from 'lucide-react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { ResolveDeskLogo } from './components/ui/ResolveDeskLogo';
import { AuthProvider } from './context/AuthContext';
import { useAuth } from './context/useAuth';
import { LoginPage } from './pages/auth/LoginPage';
import { RegisterPage } from './pages/auth/RegisterPage';

function SessionLoadingScreen() {
  return (
    <main className="flex min-h-screen items-center justify-center bg-canvas p-4">
      <div className="flex items-center gap-3 rounded-default border border-border-subtle bg-surface px-5 py-4 text-body-md text-on-surface-subtle">
        <Loader2 className="h-5 w-5 animate-spin text-primary" aria-hidden="true" />
        <span>Verificando sesión...</span>
      </div>
    </main>
  );
}

function TemporaryTicketsScreen() {
  const { user, isAuthenticated, isInitializing, logout } = useAuth();
  const [isLoggingOut, setIsLoggingOut] = useState(false);

  if (isInitializing) {
    return <SessionLoadingScreen />;
  }

  if (!isAuthenticated || !user) {
    return <Navigate to="/login" replace />;
  }

  async function handleLogout() {
    setIsLoggingOut(true);
    await logout();
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-canvas p-4 lg:p-6">
      <section className="flex w-full max-w-lg flex-col gap-5 rounded-default border border-border-subtle bg-surface p-6">
        <div className="flex items-center justify-between border-b border-border-light pb-4">
          <ResolveDeskLogo variant="dark-icon" size="sm" />
          <span className="inline-flex items-center gap-1.5 rounded-full border border-border-light bg-primary-soft px-2.5 py-1 text-label-md text-on-primary-soft">
            <ShieldCheck className="h-3.5 w-3.5 text-primary" aria-hidden="true" />
            <span>{user.role}</span>
          </span>
        </div>

        <div className="flex flex-col gap-1">
          <h1 className="text-headline-md text-on-surface">
            Sesión iniciada correctamente
          </h1>
          <p className="text-body-sm text-on-surface-subtle">
            Vista temporal de Bandeja de Tickets (/tickets). El Layout Maestro, el menú dinámico por rol y la vista de Perfil se integrarán en el Bloque B.
          </p>
        </div>

        <dl className="grid grid-cols-1 gap-3 rounded-sm border border-border-light bg-surface-subtle p-4 sm:grid-cols-2">
          <div className="flex flex-col gap-0.5">
            <dt className="text-label-md text-on-surface-muted">Usuario</dt>
            <dd className="text-body-md text-on-surface">{user.fullName}</dd>
          </div>
          <div className="flex flex-col gap-0.5">
            <dt className="text-label-md text-on-surface-muted">Correo electrónico</dt>
            <dd className="text-body-md text-on-surface">{user.email}</dd>
          </div>
          <div className="flex flex-col gap-0.5">
            <dt className="text-label-md text-on-surface-muted">Rol</dt>
            <dd className="text-body-md text-on-surface">{user.role}</dd>
          </div>
          <div className="flex flex-col gap-0.5">
            <dt className="text-label-md text-on-surface-muted">Estado</dt>
            <dd className="text-body-md text-on-status-resolved-bg">
              {user.isActive ? 'Activo' : 'Inactivo'}
            </dd>
          </div>
        </dl>

        <div className="flex justify-end">
          <button
            type="button"
            onClick={() => void handleLogout()}
            disabled={isLoggingOut}
            className="inline-flex items-center justify-center gap-2 rounded-sm border border-border-subtle bg-surface px-4 py-2 text-label-lg text-status-sla-breached transition-colors duration-150 ease-state-change hover:bg-surface-subtle focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-60"
          >
            {isLoggingOut ? (
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
            ) : (
              <LogOut className="h-4 w-4" aria-hidden="true" />
            )}
            <span>Cerrar sesión</span>
          </button>
        </div>
      </section>
    </main>
  );
}

function DefaultRedirect() {
  const { isAuthenticated, isInitializing } = useAuth();

  if (isInitializing) {
    return <SessionLoadingScreen />;
  }

  return <Navigate to={isAuthenticated ? '/tickets' : '/login'} replace />;
}

export function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/register" element={<RegisterPage />} />
          <Route path="/tickets" element={<TemporaryTicketsScreen />} />
          <Route path="/" element={<DefaultRedirect />} />
          <Route path="*" element={<DefaultRedirect />} />
        </Routes>
      </AuthProvider>
    </BrowserRouter>
  );
}

export default App;
