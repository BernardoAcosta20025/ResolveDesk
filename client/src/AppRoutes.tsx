import { Navigate, Route, Routes } from 'react-router-dom';
import { ProtectedRoute } from './components/auth/ProtectedRoute';
import { RoleGuard } from './components/auth/RoleGuard';
import { MainLayout } from './components/layout/MainLayout';
import { ADMIN_ROLES, STAFF_ROLES } from './config/navigation';
import { LoginPage } from './pages/auth/LoginPage';
import { RegisterPage } from './pages/auth/RegisterPage';
import { PlaceholderPage } from './pages/PlaceholderPage';
import { ProfilePage } from './pages/profile/ProfilePage';

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />

      <Route element={<ProtectedRoute />}>
        <Route element={<MainLayout />}>
          <Route
            path="/tickets"
            element={
              <PlaceholderPage
                viewCode="V4"
                title="Bandeja de Tickets"
                description="Listado paginado con filtros por estado, prioridad, categoría, búsqueda por folio y vista responsiva para solicitantes y agentes."
                sprintBadge="Sprint 4 · Issue #14"
              />
            }
          />
          <Route
            path="/tickets/new"
            element={
              <PlaceholderPage
                viewCode="V5"
                title="Crear Ticket"
                description="Formulario de registro de incidencias con selección de categoría activa, prioridad y carga de archivos adjuntos."
                sprintBadge="Sprint 4 · Issue #14"
              />
            }
          />
          <Route
            path="/tickets/:id"
            element={
              <PlaceholderPage
                viewCode="V6"
                title="Detalle de Ticket"
                description="Vista operativa de ticket con hilo de comentarios públicos, notas internas, adjuntos, control de estados, SLA y bitácora en vivo."
                sprintBadge="Sprint 4 · Issue #14"
              />
            }
          />
          <Route path="/profile" element={<ProfilePage />} />

          <Route
            path="/dashboard"
            element={
              <RoleGuard allowedRoles={STAFF_ROLES}>
                <PlaceholderPage
                  viewCode="V7"
                  title="Dashboard Gerencial"
                  description="Indicadores KPI de volumen por estado, cumplimiento SLA, MTTR, carga de trabajo por agente y tickets en riesgo."
                  sprintBadge="Sprint 4 · Issue #15"
                />
              </RoleGuard>
            }
          />

          <Route
            path="/admin/categories"
            element={
              <RoleGuard allowedRoles={ADMIN_ROLES}>
                <PlaceholderPage
                  viewCode="V8"
                  title="Gestión de Categorías"
                  description="Administración del catálogo dinámico de categorías de soporte: creación, edición y activación o desactivación."
                  sprintBadge="Sprint 4 · Issue #15"
                />
              </RoleGuard>
            }
          />
          <Route
            path="/admin/sla-policies"
            element={
              <RoleGuard allowedRoles={ADMIN_ROLES}>
                <PlaceholderPage
                  viewCode="V9"
                  title="Políticas SLA"
                  description="Configuración de tiempos máximos de primera respuesta y resolución por nivel de prioridad."
                  sprintBadge="Sprint 4 · Issue #15"
                />
              </RoleGuard>
            }
          />
          <Route
            path="/admin/users"
            element={
              <RoleGuard allowedRoles={ADMIN_ROLES}>
                <PlaceholderPage
                  viewCode="V10"
                  title="Usuarios y Roles"
                  description="Directorio de usuarios, filtros por rol y estado, creación de cuentas, asignación de roles y activación o suspensión."
                  sprintBadge="Sprint 4 · Issue #15"
                />
              </RoleGuard>
            }
          />
        </Route>
      </Route>

      <Route path="/" element={<Navigate to="/tickets" replace />} />
      <Route path="*" element={<Navigate to="/tickets" replace />} />
    </Routes>
  );
}
