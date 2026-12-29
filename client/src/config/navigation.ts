import type { LucideIcon } from 'lucide-react';
import {
  BarChart3,
  Clock,
  FolderKanban,
  Inbox,
  PlusCircle,
  User,
  Users,
} from 'lucide-react';
import type { UserRole } from '../types/auth';

export interface NavigationItem {
  id: string;
  label: string;
  to: string;
  icon: LucideIcon;
  allowedRoles: readonly UserRole[];
  end?: boolean;
}

export interface NavigationSection {
  id: 'operation' | 'administration' | 'account';
  label?: string;
  items: readonly NavigationItem[];
}

export const ALL_ROLES: readonly UserRole[] = [
  'Solicitante',
  'Agente',
  'Administrador',
];

export const STAFF_ROLES: readonly UserRole[] = ['Agente', 'Administrador'];

export const ADMIN_ROLES: readonly UserRole[] = ['Administrador'];

export const NAVIGATION_SECTIONS: readonly NavigationSection[] = [
  {
    id: 'operation',
    items: [
      {
        id: 'tickets',
        label: 'Bandeja de Tickets',
        to: '/tickets',
        icon: Inbox,
        allowedRoles: ALL_ROLES,
        end: true,
      },
      {
        id: 'new-ticket',
        label: 'Nuevo Ticket',
        to: '/tickets/new',
        icon: PlusCircle,
        allowedRoles: ALL_ROLES,
        end: true,
      },
      {
        id: 'dashboard',
        label: 'Dashboard KPIs',
        to: '/dashboard',
        icon: BarChart3,
        allowedRoles: STAFF_ROLES,
        end: true,
      },
    ],
  },
  {
    id: 'administration',
    label: 'Administración',
    items: [
      {
        id: 'categories',
        label: 'Categorías',
        to: '/admin/categories',
        icon: FolderKanban,
        allowedRoles: ADMIN_ROLES,
        end: true,
      },
      {
        id: 'sla-policies',
        label: 'Políticas SLA',
        to: '/admin/sla-policies',
        icon: Clock,
        allowedRoles: ADMIN_ROLES,
        end: true,
      },
      {
        id: 'users',
        label: 'Usuarios y Roles',
        to: '/admin/users',
        icon: Users,
        allowedRoles: ADMIN_ROLES,
        end: true,
      },
    ],
  },
  {
    id: 'account',
    items: [
      {
        id: 'profile',
        label: 'Perfil',
        to: '/profile',
        icon: User,
        allowedRoles: ALL_ROLES,
        end: true,
      },
    ],
  },
];

export function getVisibleNavigationSections(role: UserRole): NavigationSection[] {
  return NAVIGATION_SECTIONS.map((section) => ({
    ...section,
    items: section.items.filter((item) => item.allowedRoles.includes(role)),
  })).filter((section) => section.items.length > 0);
}

export const ROUTE_TITLES: Record<string, string> = {
  '/tickets': 'Bandeja de Tickets',
  '/tickets/new': 'Nuevo Ticket',
  '/dashboard': 'Dashboard Gerencial',
  '/admin/categories': 'Gestión de Categorías',
  '/admin/sla-policies': 'Políticas SLA',
  '/admin/users': 'Usuarios y Roles',
  '/profile': 'Perfil y Credenciales',
};

export function getPageTitleByPathname(pathname: string): string {
  const normalizedPath =
    pathname.length > 1 && pathname.endsWith('/')
      ? pathname.slice(0, -1)
      : pathname;

  if (ROUTE_TITLES[normalizedPath]) {
    return ROUTE_TITLES[normalizedPath];
  }

  if (/^\/tickets\/[^/]+$/.test(normalizedPath)) {
    return 'Detalle de Ticket';
  }

  return 'ResolveDesk';
}
